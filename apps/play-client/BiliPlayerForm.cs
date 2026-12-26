using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Integration;

namespace LanqiaoPlay
{
    /// <summary>WPF 视频渲染面：DrawingContext.DrawVideo 把 MediaPlayer 画面嵌进 WinForms 的 ElementHost。</summary>
    public class VideoSurface : System.Windows.FrameworkElement
    {
        readonly System.Windows.Media.MediaPlayer player;
        public VideoSurface(System.Windows.Media.MediaPlayer p) { player = p; ClipToBounds = true; }
        protected override void OnRender(System.Windows.Media.DrawingContext dc)
        {
            base.OnRender(dc);
            dc.DrawRectangle(System.Windows.Media.Brushes.Black, null, new System.Windows.Rect(0, 0, ActualWidth, ActualHeight));
            if (player != null && player.NaturalVideoWidth > 0) dc.DrawVideo(player, new System.Windows.Rect(0, 0, ActualWidth, ActualHeight));
        }
        protected override void OnRenderSizeChanged(System.Windows.SizeChangedInfo sizeInfo) { base.OnRenderSizeChanged(sizeInfo); InvalidateVisual(); }
    }

    /// <summary>岚桥内置 B 站播放器：调用后端 /api/user/bili/play 取音视频合一 MP4，用 WPF MediaPlayer 在软件窗口内播放（粉蓝星云播放器皮肤）。</summary>
    public class BiliPlayerForm : Form
    {
        readonly ApiClient api; readonly string bvid; readonly string fallbackTitle;
        System.Windows.Media.MediaPlayer player; VideoSurface surface; ElementHost host;
        Panel overlay;
        readonly Timer timer = new Timer { Interval = 120 };
        readonly List<string> queue = new List<string>();
        int queueIndex;
        bool loading = true; string errorText = ""; string title = ""; string qualityLabel = ""; string author = "";
        bool playing, fullscreen, draggingSeek, muted;
        Rectangle normalBounds; bool hasNormalBounds;
        const int TOP_H = 56, BAR_H = 64;
        bool dwmTried, dwmRounded;

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

        static string Str(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
        public string DebugState { get { return loading ? "loading" : (errorText != "" ? "error:" + errorText.Replace("\n", " ") : (playing ? "playing" : "paused")); } }
        public double DebugPosition { get { return PosSec; } }
        public double DebugTotal { get { return TotalSec; } }
        public string DebugTitle { get { return title + " | " + qualityLabel + " | " + author; } }

        public BiliPlayerForm(ApiClient api, string bvid, string fallbackTitle)
        {
            this.api = api; this.bvid = bvid; this.fallbackTitle = fallbackTitle ?? ""; title = this.fallbackTitle;
            Text = "岚桥播放器"; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            KeyPreview = true; BackColor = Color.FromArgb(40, 30, 54); DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ClientSize = new Size(1060, 680); MinimumSize = new Size(760, 500);
            host = new ElementHost { BackColor = Color.Black };
            overlay = new Panel { BackColor = Color.FromArgb(35, 26, 48) };
            overlay.Paint += OverlayPaint;
            Controls.Add(host); Controls.Add(overlay);
            overlay.BringToFront();
            timer.Tick += (s, e) => { if (!loading && player != null) Invalidate(); };
            Shown += async (s, e) => await LoadAsync();
            Resize += (s, e) => { ApplyDwmCorners(); LayoutVideo(); Invalidate(); };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { if (fullscreen) SetFullscreen(false); else Close(); }
                else if (e.KeyCode == Keys.Space) { TogglePlay(); e.Handled = true; }
                else if (e.KeyCode == Keys.F11 || e.KeyCode == Keys.F) { SetFullscreen(!fullscreen); e.Handled = true; }
            };
            FormClosing += (s, e) => CleanupPlayer();
        }

        void ApplyDwmCorners()
        {
            if (dwmTried) return; dwmTried = true;
            try
            {
                if (Environment.OSVersion.Version.Build >= 22000)
                {
                    int pref = 2;
                    if (DwmSetWindowAttribute(Handle, 33, ref pref, 4) == 0) { dwmRounded = true; try { int border = 0x00E6CCEE; DwmSetWindowAttribute(Handle, 34, ref border, 4); } catch { } }
                }
            }
            catch { }
        }

        int BarTop { get { return fullscreen ? 0 : TOP_H; } }
        int BarH { get { return fullscreen ? 0 : BAR_H; } }
        void LayoutVideo()
        {
            try
            {
                int h = Math.Max(40, ClientSize.Height - BarTop - BarH);
                var r = new Rectangle(0, BarTop, ClientSize.Width, h);
                host.Bounds = r; overlay.Bounds = r;
            }
            catch { }
        }

        void EnsurePlayer()
        {
            if (player != null) return;
            player = new System.Windows.Media.MediaPlayer();
            player.Volume = 0.9; player.IsMuted = false;
            player.MediaOpened += (s, e) => { try { BeginInvoke(new Action(() => { loading = false; errorText = ""; overlay.Visible = false; host.Visible = true; host.BringToFront(); playing = true; timer.Start(); Invalidate(); })); } catch { } };
            player.MediaFailed += (s, e) => { try { BeginInvoke(new Action(() => OnMediaFailed(e.ErrorException != null ? e.ErrorException.Message : "解码失败"))); } catch { } };
            player.MediaEnded += (s, e) => { try { BeginInvoke(new Action(() => { playing = false; timer.Stop(); Invalidate(); })); } catch { } };
            player.BufferingStarted += (s, e) => { try { BeginInvoke(new Action(() => Invalidate())); } catch { } };
            player.BufferingEnded += (s, e) => { try { BeginInvoke(new Action(() => Invalidate())); } catch { } };
            surface = new VideoSurface(player);
            host.Child = surface;
            LayoutVideo();
        }

        string loadingLabel = "", loadingSub = "";
        double dlProgress = -1;
        long dlDone, dlTotal;
        static readonly string CacheDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "lanqiao-play", "bili");

        async Task LoadAsync()
        {
            loading = true; errorText = ""; playing = false; queue.Clear(); queueIndex = 0; dlProgress = -1; dlDone = 0; dlTotal = 0;
            loadingLabel = "正在取播放地址"; loadingSub = title;
            overlay.Visible = true; overlay.BringToFront(); overlay.Invalidate(); Invalidate();
            try
            {
                var u = await api.GetAsync<Dictionary<string, object>>("/api/user/bili/play?bvid=" + Uri.EscapeDataString(bvid));
                string url = Str(u, "url");
                if (url == "") throw new Exception("这个视频暂时没有可用的播放地址");
                string t = Str(u, "title"); if (t != "") title = t;
                author = Str(u, "author"); qualityLabel = Str(u, "quality_label");
                queue.Add(url);
                object backups;
                if (u.TryGetValue("backup_urls", out backups) && backups is System.Collections.IEnumerable && !(backups is string))
                    foreach (var b in (System.Collections.IEnumerable)backups) { var sb = Convert.ToString(b); if (!string.IsNullOrEmpty(sb) && !queue.Contains(sb)) queue.Add(sb); }
                await DownloadAndPlayAsync();
            }
            catch (Exception ex)
            {
                loading = false; errorText = ex.Message; overlay.Visible = true; overlay.BringToFront(); overlay.Invalidate(); Invalidate();
            }
        }

        async Task DownloadAndPlayAsync()
        {
            string reason = "";
            for (int i = 0; i < queue.Count; i++)
            {
                try
                {
                    loading = true; errorText = ""; dlProgress = -1; dlDone = 0; dlTotal = 0;
                    loadingLabel = "正在把视频搬进小云的播放器"; loadingSub = title;
                    overlay.Visible = true; overlay.BringToFront(); overlay.Invalidate(); Invalidate();
                    System.IO.Directory.CreateDirectory(CacheDir);
                    try
                    {
                        foreach (var old in System.IO.Directory.GetFiles(CacheDir, "bili-*.mp4"))
                            if (System.IO.File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddHours(-12)) { try { System.IO.File.Delete(old); } catch { } }
                    }
                    catch { }
                    string safeName = "bili-" + System.Text.RegularExpressions.Regex.Replace(bvid + "-" + (author != "" ? author : "up"), @"[^A-Za-z0-9_-]", "_") + ".mp4";
                    string path = System.IO.Path.Combine(CacheDir, safeName);
                    bool reuse = System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length > 50000;
                    if (!reuse)
                    {
                        string tmp = path + ".part";
                        using (var hc = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromMinutes(15) })
                        {
                            hc.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
                            hc.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://www.bilibili.com/");
                            using (var resp = await hc.GetAsync(queue[i], System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
                            {
                                if (!resp.IsSuccessStatusCode) throw new Exception("视频 CDN 返回 " + (int)resp.StatusCode);
                                dlTotal = resp.Content.Headers.ContentLength ?? 0; dlDone = 0;
                                using (var src = await resp.Content.ReadAsStreamAsync())
                                using (var fs = new System.IO.FileStream(tmp, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None, 65536, true))
                                {
                                    var buf = new byte[131072]; int n; int tick = 0;
                                    while ((n = await src.ReadAsync(buf, 0, buf.Length)) > 0)
                                    {
                                        fs.Write(buf, 0, n); dlDone += n;
                                        if ((++tick % 4) == 0 || dlTotal <= 0 || dlDone >= dlTotal)
                                        {
                                            dlProgress = dlTotal > 0 ? (double)dlDone / dlTotal : 0;
                                            loadingSub = title + (dlTotal > 0 ? "  ·  " + ((double)dlDone / 1048576.0).ToString("0.0") + " / " + ((double)dlTotal / 1048576.0).ToString("0.0") + " MB" : "  ·  " + ((double)dlDone / 1048576.0).ToString("0.0") + " MB");
                                            overlay.Invalidate(); Invalidate();
                                        }
                                    }
                                }
                            }
                        }
                        if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
                        System.IO.File.Move(tmp, path);
                    }
                    OpenLocal(path);
                    return;
                }
                catch (Exception ex) { reason = ex.Message; }
            }
            throw new Exception("视频下载失败，请检查网络后重试。（" + reason + "）");
        }

        void OpenLocal(string path)
        {
            try
            {
                loading = true; errorText = ""; dlProgress = -1; loadingLabel = "马上就好"; loadingSub = title;
                overlay.Visible = true; overlay.BringToFront(); overlay.Invalidate(); Invalidate();
                EnsurePlayer();
                try { player.Stop(); player.Close(); } catch { }
                player.Open(new Uri(path, UriKind.Absolute));
                player.Play();
                playing = true;
            }
            catch (Exception ex) { OnMediaFailed(ex.Message); }
        }

        void OnMediaFailed(string reason)
        {
            loading = false; playing = false; timer.Stop();
            errorText = "视频播放失败，可能受版权 / 清晰度限制或系统解码器缺失。\n" + (reason ?? "");
            overlay.Visible = true; overlay.BringToFront(); overlay.Invalidate(); Invalidate();
        }

        void CleanupPlayer()
        {
            try { timer.Stop(); timer.Dispose(); } catch { }
            try { if (player != null) { player.Stop(); player.Close(); player = null; } } catch { }
        }

        bool HasDuration { get { try { return player != null && player.NaturalDuration.HasTimeSpan && player.NaturalDuration.TimeSpan.TotalSeconds > 0.1; } catch { return false; } } }
        double TotalSec { get { try { return HasDuration ? player.NaturalDuration.TimeSpan.TotalSeconds : 0; } catch { return 0; } } }
        double PosSec { get { try { return player != null && player.Position.TotalSeconds > 0 ? player.Position.TotalSeconds : 0; } catch { return 0; } } }

        void TogglePlay()
        {
            if (errorText != "") { _ = LoadAsync(); return; }
            if (player == null || loading) return;
            try
            {
                if (playing) { player.Pause(); playing = false; }
                else { if (TotalSec > 0 && PosSec >= TotalSec - 0.4) { player.Position = TimeSpan.Zero; } player.Play(); playing = true; }
                Invalidate();
            }
            catch { }
        }

        void SetFullscreen(bool on)
        {
            if (fullscreen == on) return;
            fullscreen = on;
            if (on) { normalBounds = Bounds; hasNormalBounds = true; WindowState = FormWindowState.Normal; FormBorderStyle = FormBorderStyle.None; WindowState = FormWindowState.Maximized; }
            else { WindowState = FormWindowState.Normal; if (hasNormalBounds) Bounds = normalBounds; }
            LayoutVideo(); Invalidate();
        }

        Rectangle PlayRect() { return new Rectangle(18, Height - BAR_H + 12, 40, 40); }
        Rectangle SeekRect() { return new Rectangle(76, Height - BAR_H + 26, Math.Max(60, Width - 76 - 270), 12); }
        Rectangle MuteRect() { return new Rectangle(Width - 160, Height - BAR_H + 17, 62, 30); }
        Rectangle FullRect() { return new Rectangle(Width - 92, Height - BAR_H + 17, 76, 30); }
        Rectangle CloseRect() { return new Rectangle(Width - 46, 12, 32, 32); }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            Hb.BodyK = 1f; Hb.TitleK = 1f;
            int W = Width, H = Height;
            if (!fullscreen)
            {
                // 顶部标题条：深紫渐变 + 樱粉→天蓝渐变小金标
                using (var bg = new LinearGradientBrush(new Rectangle(0, 0, W, TOP_H + 1), Color.FromArgb(70, 48, 94), Color.FromArgb(46, 34, 70), 0f)) g.FillRectangle(bg, 0, 0, W, TOP_H);
                using (var br = new LinearGradientBrush(new Rectangle(18, 16, 26, 26), Hb.Pink, Hb.Sky, 45f)) g.FillEllipse(br, 18, 16, 26, 26);
                Hb.DrawNoteIcon(g, 31.5f, 30f, 0.68f, Color.White);
                string t = title; if (t.Length > 42) t = t.Substring(0, 41) + "…";
                Hb.Text(g, t, Hb.Title(16f), Color.FromArgb(255, 255, 247, 252), new RectangleF(56, 8, Math.Max(80, W - 400), 26), StringAlignment.Near, StringAlignment.Center);
                string sub = (author != "" ? "UP：" + author : "") + (qualityLabel != "" ? "  ·  " + qualityLabel : "") + "  ·  软件内播放";
                Hb.Text(g, sub, Hb.Body(10.8f), Color.FromArgb(210, 208, 190, 232), new RectangleF(57, 31, Math.Max(80, W - 390), 18), StringAlignment.Near, StringAlignment.Center);
                if (qualityLabel != "")
                {
                    float qw = Math.Max(72f, qualityLabel.Length * 11f + 20f); var qr = new RectangleF(W - 58 - qw, 16, qw, 24);
                    Hb.FillRound(g, Color.FromArgb(42, 255, 255, 255), qr, 12f);
                    Hb.Text(g, qualityLabel, Hb.Body(10.5f, FontStyle.Bold), Color.FromArgb(255, 255, 196, 220), qr, StringAlignment.Center, StringAlignment.Center);
                }
                // 关闭按钮
                var cr = CloseRect(); bool ch = cr.Contains(PointToClient(Cursor.Position));
                using (var cb = new SolidBrush(ch ? Hb.PinkDeep : Color.FromArgb(54, 255, 255, 255))) g.FillEllipse(cb, cr);
                using (var pen = new Pen(Color.FromArgb(245, 255, 255, 255), 1.8f)) { g.DrawLine(pen, cr.X + 11, cr.Y + 11, cr.Right - 11, cr.Bottom - 11); g.DrawLine(pen, cr.Right - 11, cr.Y + 11, cr.X + 11, cr.Bottom - 11); }
                using (var line = new Pen(Color.FromArgb(150, 244, 143, 172), 1.2f) { DashStyle = DashStyle.Dash }) g.DrawLine(line, 0, TOP_H - 1, W, TOP_H - 1);
                // 底部控制条
                int by = H - BAR_H;
                using (var bb = new LinearGradientBrush(new Rectangle(0, by, W, BAR_H), Color.FromArgb(46, 34, 70), Color.FromArgb(35, 26, 54), 90f)) g.FillRectangle(bb, 0, by, W, BAR_H);
                using (var line = new Pen(Color.FromArgb(120, 127, 184, 229), 1.1f) { DashStyle = DashStyle.Dash }) g.DrawLine(line, 0, by, W, by);
                // 播放/暂停
                var pr = PlayRect();
                using (var pgb = new LinearGradientBrush(pr, Hb.Pink, Hb.Sky, 45f)) g.FillEllipse(pgb, pr);
                using (var pp = new Pen(Color.White, 1.8f)) g.DrawEllipse(pp, pr.X + 1, pr.Y + 1, pr.Width - 2, pr.Height - 2);
                if (errorText != "") { using (var tri = new SolidBrush(Color.White)) g.FillPolygon(tri, new[] { new PointF(pr.X + 16, pr.Y + 11), new PointF(pr.X + 16, pr.Y + 29), new PointF(pr.X + 30, pr.Y + 20) }); }
                else if (playing) { using (var wb = new SolidBrush(Color.White)) { g.FillRectangle(wb, pr.X + 14, pr.Y + 12, 4.5f, 16); g.FillRectangle(wb, pr.X + 22, pr.Y + 12, 4.5f, 16); } }
                else { using (var tri = new SolidBrush(Color.White)) g.FillPolygon(tri, new[] { new PointF(pr.X + 15, pr.Y + 10), new PointF(pr.X + 15, pr.Y + 30), new PointF(pr.X + 30, pr.Y + 20) }); }
                // 进度条
                var sr = SeekRect(); float ratio = TotalSec > 0 ? (float)Math.Max(0, Math.Min(1, PosSec / TotalSec)) : 0f;
                using (var track = new SolidBrush(Color.FromArgb(72, 255, 255, 255))) using (var tg = Hb.Round(sr, 6f)) g.FillPath(track, tg);
                if (ratio > 0.001f)
                {
                    var fill = new RectangleF(sr.X, sr.Y, Math.Max(8f, sr.Width * ratio), sr.Height);
                    using (var fb = Hb.PinkSkyBrush(fill, 0f)) using (var fg = Hb.Round(fill, 6f)) g.FillPath(fb, fg);
                }
                float kx = sr.X + sr.Width * ratio;
                using (var kb = new SolidBrush(Color.White)) g.FillEllipse(kb, kx - 7f, sr.Y + sr.Height / 2f - 7f, 14, 14);
                using (var kr = new SolidBrush(Hb.Pink)) g.FillEllipse(kr, kx - 4.5f, sr.Y + sr.Height / 2f - 4.5f, 9, 9);
                string cur = loading ? "--:--" : Fmt(PosSec), tot = TotalSec > 0 ? Fmt(TotalSec) : (loading ? "--:--" : "LIVE");
                Hb.Text(g, cur + " / " + tot, Hb.Body(11.5f, FontStyle.Bold), Color.FromArgb(235, 240, 232, 250), new RectangleF(sr.Right + 10, by, 112, BAR_H), StringAlignment.Near, StringAlignment.Center);
                // 音量 & 全屏
                var mr = MuteRect(); var fr = FullRect();
                Hb.FillStrokeRound(g, Color.FromArgb(36, 255, 255, 255), Color.FromArgb(120, 255, 255, 255), mr, 15f, 1.1f);
                Hb.Text(g, muted ? "静音" : "音量", Hb.Body(11f, FontStyle.Bold), Color.FromArgb(240, 244, 228, 250), mr, StringAlignment.Center, StringAlignment.Center);
                Hb.FillStrokeRound(g, Color.FromArgb(36, 255, 255, 255), Color.FromArgb(120, 255, 255, 255), fr, 15f, 1.1f);
                Hb.Text(g, fullscreen ? "退出全屏" : "全屏", Hb.Body(10.8f, FontStyle.Bold), Color.FromArgb(240, 244, 228, 250), fr, StringAlignment.Center, StringAlignment.Center);
            }
            else
            {
                // 全屏模式：仅在底部浮现一条极简半透明提示（不占视频区域）
                var hint = new RectangleF(W / 2f - 160, H - 44, 320, 28);
                using (var sb = new SolidBrush(Color.FromArgb(130, 30, 22, 46))) using (var gp = Hb.Round(hint, 14f)) g.FillPath(sb, gp);
                Hb.Text(g, "按 F 或 Esc 退出全屏 · 空格 暂停/继续", Hb.Body(10.8f, FontStyle.Bold), Color.FromArgb(230, 255, 255, 255), hint, StringAlignment.Center, StringAlignment.Center);
            }
        }

        void OverlayPaint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            Hb.BodyK = 1f; Hb.TitleK = 1f;
            int w = overlay.Width, h = overlay.Height;
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, w), Math.Max(1, h)), Color.FromArgb(52, 38, 74), Color.FromArgb(33, 25, 49), 75f)) g.FillRectangle(bg, 0, 0, w, h);
            Hb.RadialGlow(g, new RectangleF(w * 0.28f, h * 0.18f, w * 0.44f, h * 0.55f), Color.FromArgb(64, 244, 143, 172), Color.FromArgb(0, 244, 143, 172));
            if (loading)
            {
                int dots = (Environment.TickCount / 380) % 4;
                Hb.Cloud(g, new RectangleF(w / 2f - 58, h / 2f - 86, 116, 50), Color.FromArgb(225, 255, 255, 255));
                string lab = (string.IsNullOrEmpty(loadingLabel) ? "正在准备视频" : loadingLabel) + new string('·', dots);
                Hb.Text(g, lab, Hb.Title(21f), Color.FromArgb(255, 255, 236, 247), new RectangleF(0, h / 2f - 18, w, 34), StringAlignment.Center, StringAlignment.Center);
                string subline = string.IsNullOrEmpty(loadingSub) ? title : loadingSub;
                if (subline.Length > 46) subline = subline.Substring(0, 45) + "…";
                Hb.Text(g, subline, Hb.Body(12.5f), Color.FromArgb(215, 224, 204, 240), new RectangleF(24, h / 2f + 20, w - 48, 24), StringAlignment.Center, StringAlignment.Center);
                if (dlProgress >= 0)
                {
                    var bar = new RectangleF(w / 2f - 190, h / 2f + 58, 380, 10);
                    using (var tb = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) using (var tg = Hb.Round(bar, 5f)) g.FillPath(tb, tg);
                    var fill = new RectangleF(bar.X, bar.Y, Math.Max(10f, (float)(bar.Width * Math.Max(0, Math.Min(1, dlProgress)))), bar.Height);
                    using (var fb = Hb.PinkSkyBrush(fill, 0f)) using (var fg = Hb.Round(fill, 5f)) g.FillPath(fb, fg);
                    Hb.Text(g, ((int)(dlProgress * 100)) + "%", Hb.Body(11.5f, FontStyle.Bold), Color.FromArgb(245, 255, 212, 230), new RectangleF(bar.X, bar.Bottom + 6, bar.Width, 22), StringAlignment.Center, StringAlignment.Center);
                }
            }
            else if (errorText != "")
            {
                Hb.Cloud(g, new RectangleF(w / 2f - 50, h / 2f - 118, 100, 46), Color.FromArgb(210, 255, 255, 255));
                Hb.Text(g, "这个视频暂时放不了 ♡", Hb.Title(23f), Color.FromArgb(255, 255, 212, 230), new RectangleF(0, h / 2f - 56, w, 36), StringAlignment.Center, StringAlignment.Center);
                int y = (int)(h / 2f - 12);
                foreach (var raw in (errorText ?? "").Split('\n'))
                {
                    string line = raw.Trim();
                    while (line.Length > 0)
                    {
                        int n = Math.Min(44, line.Length); string part = line.Substring(0, n); line = line.Substring(n);
                        Hb.Text(g, part, Hb.Body(13f), Color.FromArgb(235, 232, 218, 242), new RectangleF(30, y, w - 60, 24), StringAlignment.Center, StringAlignment.Center); y += 24;
                    }
                }
                Hb.Text(g, "点左下角 ▶ 重试 · 部分番剧/付费内容受 B 站登录或版权限制", Hb.Body(11.5f), Color.FromArgb(190, 196, 180, 220), new RectangleF(20, y + 12, w - 40, 22), StringAlignment.Center, StringAlignment.Center);
            }
        }

        static string Fmt(double sec)
        {
            if (sec < 0 || double.IsNaN(sec) || double.IsInfinity(sec)) sec = 0;
            int s = (int)sec; int h = s / 3600, m = (s % 3600) / 60, ss = s % 60;
            return h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, ss) : string.Format("{0:00}:{1:00}", m, ss);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!fullscreen && e.Y < TOP_H && e.Button == MouseButtons.Left)
            {
                if (CloseRect().Contains(e.Location)) { Close(); return; }
                ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero); return; // 拖动标题栏移动窗口
            }
            if (!fullscreen && e.Y >= Height - BAR_H)
            {
                if (PlayRect().Contains(e.Location)) { TogglePlay(); return; }
                if (MuteRect().Contains(e.Location)) { muted = !muted; try { if (player != null) player.IsMuted = muted; } catch { } Invalidate(); return; }
                if (FullRect().Contains(e.Location)) { SetFullscreen(true); return; }
                if (e.Button == MouseButtons.Left && e.X >= SeekRect().X - 8 && e.X <= SeekRect().Right + 8) { draggingSeek = true; SeekAt(e.X); }
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingSeek) { SeekAt(e.X); return; }
            bool hand = (!fullscreen && (CloseRect().Contains(e.Location) || PlayRect().Contains(e.Location) || MuteRect().Contains(e.Location) || FullRect().Contains(e.Location))) || (!fullscreen && Math.Abs(e.Y - (SeekRect().Y + SeekRect().Height / 2)) <= 10 && e.Y >= Height - BAR_H);
            Cursor = hand ? Cursors.Hand : Cursors.Default;
        }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); draggingSeek = false; }
        void SeekAt(int x)
        {
            try
            {
                if (player == null || !HasDuration) return;
                var sr = SeekRect(); double r = Math.Max(0, Math.Min(1, (x - (double)sr.X) / sr.Width));
                player.Position = TimeSpan.FromSeconds(TotalSec * r);
            }
            catch { }
            Invalidate();
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyDwmCorners(); }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } }
    }
}

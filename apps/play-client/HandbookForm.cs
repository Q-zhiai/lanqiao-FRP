using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    // ================= 数据契约 =================
    public class TunRule { public string id { get; set; } public string type { get; set; } public string name { get; set; } public string domain { get; set; } public string local_ip { get; set; } public int local_port { get; set; } public int remote_port { get; set; } }
    public class Tun { public string id { get; set; } public string name { get; set; } public string node { get; set; } public List<TunRule> rules { get; set; } }
    public class TunList { public List<Tun> tunnels { get; set; } public string server { get; set; } }
    public class TrafficDto { public long today_in { get; set; } public long today_out { get; set; } public int online { get; set; } public int rules_total { get; set; } public int cur_conns { get; set; } }
    public class TunConfig { public string name { get; set; } public string config { get; set; } }

    /// <summary>手账贴纸风 Windows 客户端主窗体（A8 定稿：过桥小云 Logo、贴纸导航、便签统计卡、车票隧道卡、幽幽 ONPU）。</summary>
    public partial class HandbookForm : Form
    {
        readonly ApiClient api = new ApiClient();
        readonly FrpEngine frp = new FrpEngine();
        string frpExe; string activeTun; readonly List<string> logs = new List<string>();
        public UserDto user; public string page = "overview"; string toast = ""; DateTime toastAt = DateTime.MinValue;
        public TunList tunData = new TunList { tunnels = new List<Tun>() };
        public TrafficDto traffic; bool busy; string engineMsg = "";
        readonly Dictionary<string, RectangleF> hits = new Dictionary<string, RectangleF>();
        readonly Timer timer = new Timer { Interval = 50 };
        float uiScale = 1f, uiOx = 0f, uiOy = 0f, uiK = 1f;
        float VW { get { return ClientSize.Width / uiK; } }
        float VH { get { return ClientSize.Height / uiK; } }
        object wmp; bool dragging; Bitmap mainBg; int mainBgW, mainBgH; int pageAnimStart = -100000; int pageDir = 1; const int PageAnimMs = 260; readonly string[] PageOrder = { "overview", "frp", "rooms", "music", "bili", "profile" };
        int animTick; string authMode = "password"; string authHover = ""; string winHover = ""; bool musicPlaying; string musicNow = ""; int authFocus = -1; string srvStatus = ""; int srvMs = 0; bool pinging;
        Panel authPanel; TextBox emailBox, passBox, codeBox; Label authMsg; Button loginBtn;
        Image igHero, igRoom, igChibi1, igChibi2;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int wp, int lp);

        public HandbookForm()
        {
            Text = "岚桥 LANQIAO · 手账工作台";
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1280, 800); MinimumSize = new Size(960, 600); DoubleBuffered = true; BackColor = Hb.Paper; Font = Hb.Body(13f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            LoadImages();
            UpdateRegion();
            frp.StateChanged += r => { InvokeIfNeeded(() => { if (!r) activeTun = null; Invalidate(); }); };
            frp.Log += l => { InvokeIfNeeded(() => { logs.Add(l); if (logs.Count > 60) logs.RemoveAt(0); Invalidate(); }); };
            BuildAuth();
            UpdateLayout();
            timer.Tick += (s, e) => { if (dragging) return; animTick++; if (animTick % 300 == 0 && authPanel != null && authPanel.Visible && !pinging) _ = PingServerAsync(); if (toast != "" && (DateTime.Now - toastAt).TotalSeconds > 3.5) toast = ""; if (authPanel != null && authPanel.Visible) { authPanel.Invalidate(); if (winHover != "") Invalidate(); } else if (musicPlaying || toast != "" || (Environment.TickCount - pageAnimStart) < PageAnimMs) Invalidate(); timer.Interval = (authPanel != null && authPanel.Visible) ? 33 : (((Environment.TickCount - pageAnimStart) < PageAnimMs || musicPlaying) ? 16 : 50); };
            timer.Start();
            AutoLogin.RegisterProtocol();
            _ = PingServerAsync();
            Shown += async (s, e) => await TryAutoLogin();
        }

        void InvokeIfNeeded(Action a) { try { if (IsHandleCreated) BeginInvoke(a); } catch { } }

        void LoadImages()
        {
            // 背景/贴纸：优先 exe 同目录 assets\*.jpg，其次内嵌资源
            igHero = Img("anime-hero.jpg"); igRoom = Img("anime-room.jpg"); igChibi1 = Img("anime-chibi.jpg"); igChibi2 = Img("anime-chibi2.jpg");
        }
        Image Img(string name)
        {
            try
            {
                var p = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", name);
                if (System.IO.File.Exists(p)) { using (var fs = new System.IO.FileStream(p, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite)) using (var tmp = Image.FromStream(fs)) return new Bitmap(tmp); }
                var asm = typeof(HandbookForm).Assembly;
                foreach (var rn in asm.GetManifestResourceNames()) if (rn.EndsWith(name, StringComparison.OrdinalIgnoreCase)) { using (var st = asm.GetManifestResourceStream(rn)) using (var tmp = Image.FromStream(st)) return new Bitmap(tmp); }
            }
            catch { }
            return null;
        }

        async Task TryAutoLogin()
        {
            var tok = AutoLogin.LoadToken();
            if (string.IsNullOrEmpty(tok)) { ShowAuth(); return; }
            api.Token = tok;
            try
            {
                var me = await api.GetAsync<MeResp>("/api/me");
                user = me.user; ShowMain(); await LoadData();
            }
            catch { api.Token = null; ShowAuth(); }
        }
        void ShowAuth() { authPanel.Visible = true; authPanel.BringToFront(); Invalidate(); }
        public void ShowMain() { authPanel.Visible = false; page = "overview"; Invalidate(); }

        void BuildAuth()
        {
            authPanel = new BufferedPanel { Size = new Size(600, 660), Location = new Point(340, 70), BackColor = Hb.Paper };
            
            authPanel.Paint += (s, e) => { try { var gg = e.Graphics; gg.SmoothingMode = SmoothingMode.AntiAlias; gg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; gg.PixelOffsetMode = PixelOffsetMode.HighQuality; gg.ScaleTransform(uiScale, uiScale); Hb.BodyK = 1f; Hb.TitleK = 1f; DrawAuthCard(gg); } catch (Exception ex) { try { e.Graphics.Clear(Hb.Paper); Hb.Text(e.Graphics, "登录界面绘制出错：" + ex.Message, Hb.Body(13f), Color.FromArgb(190, 60, 60), new RectangleF(20, 20, 560, 60)); } catch { } } };
            emailBox = MkBox(70, 302, 460); passBox = MkBox(70, 388, 460); passBox.UseSystemPasswordChar = true; codeBox = MkBox(70, 388, 266);
            emailBox.Enter += (s, e) => { authFocus = 0; authPanel.Invalidate(); }; passBox.Enter += (s, e) => { authFocus = 1; authPanel.Invalidate(); }; codeBox.Enter += (s, e) => { authFocus = 1; authPanel.Invalidate(); };
            emailBox.Leave += (s, e) => { authFocus = -1; authPanel.Invalidate(); }; passBox.Leave += (s, e) => { authFocus = -1; authPanel.Invalidate(); }; codeBox.Leave += (s, e) => { authFocus = -1; authPanel.Invalidate(); };
            passBox.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await DoLogin(); } };
            codeBox.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await DoCodeLogin(); } };
            authPanel.Controls.AddRange(new Control[] { emailBox, passBox, codeBox });
            authPanel.MouseClick += (s, e) => { AuthClick(new PointF(e.X / uiScale, e.Y / uiScale)); };
            authPanel.MouseMove += (s, e) =>
            {
                var p = new PointF(e.X / uiScale, e.Y / uiScale); string h = "";
                if (R(48, 218, 246, 46).Contains(p)) h = "tabPwd";
                else if (R(306, 218, 246, 46).Contains(p)) h = "tabCode";
                else if (R(48, 454, 504, 58).Contains(p)) h = "login";
                else if (authMode == "code" && R(392, 376, 160, 56).Contains(p)) h = "send";
                else if (R(48, 164, 504, 42).Contains(p)) h = "server";
                else if (R(48, 532, 150, 30).Contains(p)) h = "reg";
                else if (R(214, 532, 150, 30).Contains(p)) h = "forgot";
                else if (R(400, 532, 152, 30).Contains(p)) h = "web";
                if (h != authHover) { authHover = h; authPanel.Invalidate(); }
                authPanel.Cursor = h == "" ? Cursors.Default : Cursors.Hand;
                Cursor = h == "" ? Cursors.Default : Cursors.Hand;
            };
            authPanel.MouseLeave += (s, e) => { if (authHover != "") { authHover = ""; authPanel.Invalidate(); } };
            Controls.Add(authPanel);
            ApplyAuthMode();
        }
        void ApplyAuthMode()
        {
            bool code = authMode == "code";
            if (passBox != null) passBox.Visible = !code;
            if (codeBox != null) codeBox.Visible = code;
            if (authPanel != null) authPanel.Invalidate();
        }
        void AuthClick(PointF p)
        {
            if (R(48, 218, 246, 46).Contains(p)) { authMode = "password"; ApplyAuthMode(); }
            else if (R(306, 218, 246, 46).Contains(p)) { authMode = "code"; ApplyAuthMode(); }
            else if (R(48, 454, 504, 58).Contains(p)) { if (authMode == "code") _ = DoCodeLogin(); else _ = DoLogin(); }
            else if (authMode == "code" && R(392, 376, 160, 56).Contains(p)) _ = SendLoginCode();
            else if (R(48, 164, 504, 42).Contains(p)) OpenServerDialog();
            else if (R(48, 532, 150, 30).Contains(p)) RegisterDialog();
            else if (R(214, 532, 150, 30).Contains(p)) ForgotDialog();
            else if (R(400, 532, 152, 30).Contains(p)) OpenWeb("/");
        }
        static RectangleF R(float x, float y, float w, float h) { return new RectangleF(x, y, w, h); }
        TextBox MkBox(int x, int y, int w)
        {
            return new TextBox { Location = new Point(x, y), Width = w, BorderStyle = BorderStyle.None, BackColor = Color.White, ForeColor = Hb.TextC, Font = Hb.Body(16f) };
        }
        void DrawAuthCard(Graphics g)
        {
            var cardR = new RectangleF(0.5f, 0.5f, 599, 659);
            using (var gp = Hb.Round(cardR, 30)) using (var pen = new Pen(Hb.LinePink, 1.2f)) g.DrawPath(pen, gp);
            var clip = g.Clip;
            using (var cardPath = Hb.Round(new RectangleF(0, 0, 600, 660), 30)) g.SetClip(cardPath, System.Drawing.Drawing2D.CombineMode.Intersect);
            // 顶部和纸胶带
            var st = g.Save(); g.TranslateTransform(300, 4); g.RotateTransform(-4);
            Hb.FillRound(g, Color.FromArgb(255, 227, 239), new RectangleF(-56, -15, 112, 28), 3);
            using (var bb = new SolidBrush(Color.FromArgb(255, 172, 204))) for (int k = -2; k <= 2; k++) g.FillRectangle(bb, k * 21 - 3, -15, 6, 28);
            g.Restore(st);
            float bob = (float)Math.Sin(animTick / 18.0) * 2.5f;
            // 品牌区
            Hb.DrawLogo(g, new RectangleF(44, 36, 64, 64));
            Hb.Text(g, "岚桥", Hb.Title(38f), Hb.TextC, new RectangleF(120, 32, 170, 52));
            using (var fEn = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel)) Hb.Text(g, "L A N Q I A O", fEn, Hb.MintDeep, new RectangleF(126, 86, 200, 18));
            Hb.Text(g, "手账工作台 · 与网页版同账号，登录后自动同步", Hb.Body(13.5f), Color.FromArgb(190, 74, 63, 69), new RectangleF(46, 128, 410, 24));
            // 右上叠贴组（更紧凑，避开服务器栏）
            var sp = g.Save(); g.TranslateTransform(510, 84 + bob); g.RotateTransform(5);
            Hb.FillRound(g, Color.FromArgb(34, 74, 63, 69), new RectangleF(-45, -57, 96, 118), 6);
            Hb.FillRound(g, Color.White, new RectangleF(-48, -59, 96, 118), 6);
            Hb.DrawCropped(g, igChibi1, new RectangleF(-40, -51, 80, 82), 0.5f, 0.45f);
            Hb.Text(g, "今日もかわいい ♪", Hb.Body(9.5f, FontStyle.Bold), Color.FromArgb(184, 74, 122), new RectangleF(-44, 34, 88, 16), StringAlignment.Center);
            g.Restore(sp);
            float ab = (float)Math.Sin(animTick / 18.0 + 1.2) * 2f;
            using (var wb = new SolidBrush(Color.White)) g.FillEllipse(wb, 413, 92 + ab, 66, 66);
            using (var pen = new Pen(Hb.LinePink, 1.6f)) g.DrawEllipse(pen, 414.5f, 93.5f + ab, 63, 63);
            Hb.DrawCircleImage(g, igChibi2, new RectangleF(419, 98 + ab, 54, 54), 0.5f, 0.12f);
            // 服务器选择 + 连接状态胶囊
            var sv = R(48, 164, 504, 42); bool svh = authHover == "server";
            Hb.FillStrokeRound(g, Color.White, svh ? Hb.PinkDeep : Hb.LinePink, sv, 21, svh ? 2f : 1.5f);
            Color dot; string stat; Color statCol;
            if (srvStatus == "ok") { dot = Hb.Mint; stat = "● 已连接 · " + srvMs + "ms"; statCol = Hb.MintDeep; }
            else if (srvStatus == "fail") { dot = Color.FromArgb(230, 96, 96); stat = "● 连接失败"; statCol = Color.FromArgb(200, 70, 70); }
            else { dot = Color.FromArgb(243, 207, 133); stat = "● 检测中…"; statCol = Color.FromArgb(160, 120, 40); }
            using (var b = new SolidBrush(dot)) g.FillEllipse(b, sv.X + 16, sv.Y + 16, 10, 10);
            Hb.Text(g, "服务器", Hb.Body(12.5f, FontStyle.Bold), Hb.Muted, new RectangleF(sv.X + 34, sv.Y, 60, sv.Height), StringAlignment.Near, StringAlignment.Center);
            string host = ServerConfig.Base.Replace("https://", "").Replace("http://", "");
            Hb.Text(g, host, Hb.Body(14.5f, FontStyle.Bold), Hb.TextC, new RectangleF(sv.X + 92, sv.Y, 210, sv.Height), StringAlignment.Near, StringAlignment.Center);
            Hb.Text(g, stat, Hb.Body(12.5f, FontStyle.Bold), statCol, new RectangleF(sv.X + 292, sv.Y, 150, sv.Height), StringAlignment.Far, StringAlignment.Center);
            Hb.Text(g, "切换 ⌄", Hb.Body(12.5f, FontStyle.Bold), svh ? Hb.PinkDeep : Color.FromArgb(184, 74, 122), new RectangleF(sv.X + 448, sv.Y, 48, sv.Height), StringAlignment.Center, StringAlignment.Center);
            // 登录方式切换标签
            for (int k = 0; k < 2; k++)
            {
                bool active = (k == 0 && authMode == "password") || (k == 1 && authMode == "code");
                var tab = R(k == 0 ? 48 : 306, 218, 246, 46);
                bool hov = (k == 0 && authHover == "tabPwd") || (k == 1 && authHover == "tabCode");
                if (active) { Hb.FillRound(g, Color.FromArgb(255, 118, 168), new RectangleF(tab.X, tab.Y + 3, tab.Width, tab.Height), 23); Hb.FillRound(g, Hb.PinkDeep, tab, 23); Hb.Text(g, k == 0 ? "密码登录" : "验证码登录", Hb.Body(17f, FontStyle.Bold), Color.White, tab, StringAlignment.Center, StringAlignment.Center); }
                else { Hb.FillStrokeRound(g, hov ? Color.FromArgb(255, 243, 248) : Color.White, Color.FromArgb(255, 158, 196), tab, 23, 1.6f); Hb.Text(g, k == 0 ? "密码登录" : "验证码登录", Hb.Body(16.5f, FontStyle.Bold), Color.FromArgb(184, 74, 122), tab, StringAlignment.Center, StringAlignment.Center); }
            }
            // 输入框
            Hb.Text(g, "邮箱", Hb.Body(13.5f, FontStyle.Bold), Hb.Muted, new RectangleF(56, 268, 200, 20));
            Hb.FillStrokeRound(g, Color.White, authFocus == 0 ? Hb.Mint : Hb.LinePink, new RectangleF(48, 290, 504, 56), 16, authFocus == 0 ? 2.2f : 1.5f);
            if (authMode == "password")
            {
                Hb.Text(g, "密码", Hb.Body(13.5f, FontStyle.Bold), Hb.Muted, new RectangleF(56, 354, 200, 20));
                Hb.FillStrokeRound(g, Color.White, authFocus == 1 ? Hb.Mint : Hb.LinePink, new RectangleF(48, 376, 504, 56), 16, authFocus == 1 ? 2.2f : 1.5f);
            }
            else
            {
                Hb.Text(g, "邮箱验证码", Hb.Body(13.5f, FontStyle.Bold), Hb.Muted, new RectangleF(56, 354, 240, 20));
                Hb.FillStrokeRound(g, Color.White, authFocus == 1 ? Hb.Mint : Hb.LinePink, new RectangleF(48, 376, 330, 56), 16, authFocus == 1 ? 2.2f : 1.5f);
                var send = R(392, 376, 160, 56);
                Hb.FillRound(g, authHover == "send" ? Color.FromArgb(255, 211, 227) : Color.FromArgb(255, 227, 239), send, 16);
                Hb.Text(g, "发送验证码", Hb.Body(15.5f, FontStyle.Bold), Hb.MintDeep, send, StringAlignment.Center, StringAlignment.Center);
            }
            // 主按钮
            var lb = R(48, 454, 504, 58);
            bool lh = authHover == "login";
            Hb.FillRound(g, Color.FromArgb(lh ? 90 : 55, 247, 96, 154), new RectangleF(lb.X, lb.Y + 4, lb.Width, lb.Height), 22);
            using (var br = new LinearGradientBrush(new RectangleF(lb.X, lb.Y, lb.Width, lb.Height), lh ? Color.FromArgb(255, 160, 197) : Color.FromArgb(255, 145, 188), lh ? Color.FromArgb(247, 88, 148) : Color.FromArgb(250, 104, 160), 0f))
            using (var gp = Hb.Round(lb, 22)) g.FillPath(br, gp);
            Hb.Text(g, "登  录", Hb.Body(19f, FontStyle.Bold), Color.White, lb, StringAlignment.Center, StringAlignment.Center);
            // 底部链接
            Hb.Text(g, "注册账号", Hb.Body(14f, FontStyle.Bold), authHover == "reg" ? Hb.PinkDeep : Hb.MintDeep, R(48, 532, 150, 30), StringAlignment.Near, StringAlignment.Center);
            Hb.Text(g, "忘记密码？", Hb.Body(14f, FontStyle.Bold), authHover == "forgot" ? Hb.PinkDeep : Hb.MintDeep, R(214, 532, 150, 30), StringAlignment.Center, StringAlignment.Center);
            Hb.Text(g, "打开网页版 →", Hb.Body(14f, FontStyle.Bold), authHover == "web" ? Hb.PinkDeep : Hb.MintDeep, R(400, 532, 152, 30), StringAlignment.Far, StringAlignment.Center);
            // 提示条
            var tip = R(48, 584, 504, 36);
            string tmsg = (toast != "" && (DateTime.Now - toastAt).TotalSeconds <= 5) ? toast : "内置 frpc 引擎 · 自动登录已就绪 · 登录后点左下角小头像放歌 ♪";
            if (tmsg.Length > 42) tmsg = tmsg.Substring(0, 42) + "…";
            bool ok = tmsg.Contains("已发送");
            Hb.FillRound(g, ok ? Color.FromArgb(58, 47, 211, 154) : Color.FromArgb(70, 243, 207, 133), tip, 18);
            Hb.Text(g, tmsg, Hb.Body(12.5f, FontStyle.Bold), ok ? Hb.MintDeep : Hb.TextC, tip, StringAlignment.Center, StringAlignment.Center);
            float tw = (float)(0.55 + 0.45 * Math.Sin(animTick / 9.0));
            using (var b = new SolidBrush(Color.FromArgb((int)(200 * tw), 255, 158, 196))) { g.FillEllipse(b, 548, 196, 7, 7); g.FillEllipse(b, 38, 556, 6, 6); }
            g.Clip = clip;
        }
        async Task PingServerAsync()
        {
            if (pinging) return; pinging = true; string baseUrl = ServerConfig.Base; srvStatus = "checking";
            if (authPanel != null && authPanel.Visible) { try { authPanel.Invalidate(); } catch { } }
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) })
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var r = await http.GetAsync(baseUrl + "/api/health");
                    sw.Stop();
                    if (r.IsSuccessStatusCode) { srvStatus = "ok"; srvMs = (int)sw.ElapsedMilliseconds; } else srvStatus = "fail";
                }
            }
            catch { srvStatus = "fail"; }
            finally { pinging = false; if (authPanel != null && authPanel.Visible) { try { authPanel.Invalidate(); authPanel.Refresh(); } catch { } } }
        }
        void OpenServerDialog()
        {
            var r = ShowForm("选择服务器", new[] { "服务器地址（例如 https://play.example.com）" }, new[] { ServerConfig.Base });
            if (r == null) return;
            var n = ServerConfig.Normalize(r[0]);
            if (n == null) { Flash("地址格式不正确，例如 https://play.example.com"); return; }
            if (n != ServerConfig.Base) { ServerConfig.Save(n); AutoLogin.ClearToken(); api.Token = null; }
            srvStatus = ""; _ = PingServerAsync();
            if (authPanel != null) authPanel.Invalidate();
            Invalidate();
        }

        Button Btn(string text, Point loc, Size size, Color bg, Color fg, Action onClick)
        {
            var b = new Button { Text = text, Location = loc, Size = size, FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = fg, Font = Hb.Title(15f), Cursor = Cursors.Hand, TabStop = false };
            b.FlatAppearance.BorderSize = 0; if (bg == Color.Transparent) b.BackColor = Hb.Paper;
            b.Click += (s, e) => onClick();
            return b;
        }
        void OpenWeb(string path) { try { Process.Start(new ProcessStartInfo(ServerConfig.Base + path) { UseShellExecute = true }); } catch { } }

        async Task DoLogin()
        {
            if (busy) return; var em = emailBox.Text.Trim(); var pw = passBox.Text;
            if (em == "" || pw == "") { Flash("请填写邮箱和密码"); return; }
            busy = true;
            try
            {
                var r = await api.PostAsync<AuthResp>("/api/auth/login", new { email = em, password = pw });
                api.Token = r.token; AutoLogin.SaveToken(r.token); user = r.user; ShowMain(); await LoadData();
            }
            catch (Exception ex) { authPanel.Visible = true; authPanel.BringToFront(); Flash("登录失败：" + ex.Message); }
            finally { busy = false; }
        }
        void Flash(string m) { toast = m; toastAt = DateTime.Now; if (authPanel != null && authPanel.Visible) { authPanel.Refresh(); } Invalidate(); }
        async Task SendLoginCode()
        {
            var em = emailBox.Text.Trim(); if (em == "") { Flash("先在邮箱栏填好邮箱再发验证码"); return; }
            try { await api.PostAsync<OkResp>("/api/auth/send-login-code", new { email = em }); Flash("验证码已发送，请查收邮箱（10 分钟内有效）"); }
            catch (Exception ex) { Flash("发送失败：" + ex.Message); }
        }
        async Task DoCodeLogin()
        {
            var em = emailBox.Text.Trim(); var cd = codeBox.Text.Trim();
            if (em == "" || cd == "") { Flash("请填写邮箱和邮箱验证码"); return; }
            if (busy) return; busy = true;
            try { var r = await api.PostAsync<AuthResp>("/api/auth/login-code", new { email = em, code = cd }); api.Token = r.token; AutoLogin.SaveToken(r.token); user = r.user; ShowMain(); await LoadData(); }
            catch (Exception ex) { Flash("登录失败：" + ex.Message); }
            finally { busy = false; }
        }


        async Task LoadData()
        {
            try { tunData = await api.GetAsync<TunList>("/api/user/tunnels"); if (tunData == null) tunData = new TunList(); if (tunData.tunnels == null) tunData.tunnels = new List<Tun>(); } catch { }
            try { traffic = await api.GetAsync<TrafficDto>("/api/user/traffic"); } catch { }
            Invalidate();
        }

        // ================= 绘制 =================
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var gbase = e.Graphics;
            if (authPanel != null && authPanel.Visible)
            {
                gbase.SmoothingMode = SmoothingMode.AntiAlias; gbase.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                gbase.Clear(Color.FromArgb(255, 242, 247));
                gbase.TranslateTransform(uiOx, uiOy); gbase.ScaleTransform(uiScale, uiScale);
                Hb.BodyK = 1f; Hb.TitleK = 1f;
                DrawAuthBackdrop(gbase);
                gbase.ResetTransform();
                DrawWindowChrome(gbase);
                return;
            }
            gbase.Clear(Hb.Paper);
            var mbg = EnsureMainBg();
            if (mbg != null) gbase.DrawImageUnscaled(mbg, 0, 0);
            gbase.SmoothingMode = SmoothingMode.AntiAlias; gbase.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            gbase.ScaleTransform(uiK, uiK);
            Hb.BodyK = 1.16f; Hb.TitleK = 1.05f;
            var g = gbase;
            hits.Clear();
            DrawTitlebar(g);
            DrawSidebar(g);
            float pt = Math.Min(1f, (Environment.TickCount - pageAnimStart) / (float)PageAnimMs);
            bool pageAnim = pt < 1f;
            if (pageAnim)
            {
                float ee = 1f - (float)Math.Pow(1f - pt, 3);
                float dx = (1f - ee) * 48f * pageDir;
                var gsp = g.Save();
                g.TranslateTransform(dx, 0);
                if (page=="overview") DrawOverview(g); else if (page=="frp") DrawTunnels(g); else if (page=="rooms") DrawRooms(g); else if (page=="music") DrawMusic(g); else if (page=="bili") DrawBili(g); else if (page=="profile") DrawProfile(g);
                g.Restore(gsp);
                // 过渡时的小星星拖尾，让切换更轻盈
                using (var sb = new SolidBrush(Color.FromArgb((int)(150 * (1f - pt)), 255, 143, 184)))
                {
                    for (int i = 0; i < 5; i++) { float sy = 130 + i * 88 + (float)Math.Sin(i * 1.7) * 18; float sx = (pageDir > 0 ? 268 : VW - 60) - dx * 1.6f - i * 26 * pageDir; g.FillEllipse(sb, sx, sy, 6 - i % 3, 6 - i % 3); }
                }
            }
            else
            {
                if (page=="overview") DrawOverview(g); else if (page=="frp") DrawTunnels(g); else if (page=="rooms") DrawRooms(g); else if (page=="music") DrawMusic(g); else if (page=="bili") DrawBili(g); else if (page=="profile") DrawProfile(g);
            }
            if (toast != "") { var r = new RectangleF((VW - 480) / 2f, VH - 66, 480, 36); Hb.FillStrokeRound(g, Color.FromArgb(240, 74, 63, 69), Color.White, r, 18, 1.5f); Hb.Text(g, toast, Hb.Body(12.5f), Color.White, r, StringAlignment.Center, StringAlignment.Center); }
            gbase.ResetTransform();
            DrawWindowChrome(gbase);
        }

        void DrawAuthBackdrop(Graphics g)
        {
            using (var b = new LinearGradientBrush(ClientRectangle, Color.FromArgb(255, 238, 245), Color.FromArgb(226, 250, 240), 25f)) g.FillRectangle(b, ClientRectangle);
            if (igRoom != null) { using (var attr = new System.Drawing.Imaging.ImageAttributes()) { attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.55f }); g.DrawImage(igRoom, new Rectangle(-40, 0, 800, 800), 0, 0, igRoom.Width, igRoom.Height, GraphicsUnit.Pixel, attr); } }
            if (igHero != null) { using (var attr = new System.Drawing.Imaging.ImageAttributes()) { attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.55f }); g.DrawImage(igHero, new Rectangle(540, 0, 780, 800), 0, 0, igHero.Width, igHero.Height, GraphicsUnit.Pixel, attr); } }
            using (var wb = new LinearGradientBrush(ClientRectangle, Color.FromArgb(150, 255, 253, 247), Color.FromArgb(95, 255, 253, 247), 90f)) g.FillRectangle(wb, ClientRectangle);
            // 飘动花瓣 / 光点（动画）
            for (int i = 0; i < 16; i++)
            {
                float sp = 0.35f + (i % 4) * 0.17f;
                float x = ((i * 173 + animTick * sp * 0.55f) % 1360) - 40;
                float y = 60 + ((i * 131 + animTick * sp) % 700);
                float px = (float)(Math.Sin(animTick / 22.0 + i) * 18);
                int al = 90 + (i % 3) * 40;
                Color c = i % 3 == 0 ? Color.FromArgb(al, 255, 143, 184) : (i % 3 == 1 ? Color.FromArgb(al, 255, 255, 255) : Color.FromArgb(al, 47, 211, 154));
                var sv = g.Save(); g.TranslateTransform(x + px, y); g.RotateTransform((animTick * 1.2f + i * 37) % 360);
                using (var b = new SolidBrush(c)) g.FillEllipse(b, -6, -3.2f, 12, 6.4f);
                g.Restore(sv);
            }
            DrawDots(g);
            // 左下：简约薄荷音符徽章（无表情）+ 提示胶囊
            float bob = (float)Math.Sin(animTick / 16.0) * 3f;
            var badge = new RectangleF(128, 652 + bob, 60, 60);
            using (var b = new SolidBrush(Color.FromArgb(60, 255, 118, 168))) g.FillEllipse(b, badge.X - 5, badge.Y - 3, badge.Width + 10, badge.Height + 10);
            using (var wb = new SolidBrush(Color.White)) g.FillEllipse(wb, badge.X - 4, badge.Y - 4, badge.Width + 8, badge.Height + 8);
            using (var b = new SolidBrush(Hb.Mint)) g.FillEllipse(b, badge.X, badge.Y, badge.Width, badge.Height);
            Hb.DrawNoteIcon(g, badge.X + 33, badge.Y + 36, 1.55f, Color.White);
            var pill = new RectangleF(200, 668 + bob, 128, 30);
            Hb.FillRound(g, Color.FromArgb(240, 255, 253, 247), pill, 15);
            using (var pen = new Pen(Hb.Pink, 1.2f) { DashPattern = new[] { 2f, 2f } }) using (var gp = Hb.Round(pill, 15)) g.DrawPath(pen, gp);
            Hb.Text(g, "岚桥电台 ♪", Hb.Body(13f, FontStyle.Bold), Hb.TextC, pill, StringAlignment.Center, StringAlignment.Center);
        }

        Bitmap EnsureMainBg()
        {
            try
            {
                int w = Math.Max(1, ClientSize.Width), h = Math.Max(1, ClientSize.Height);
                if (mainBg != null && mainBgW == w && mainBgH == h) return mainBg;
                if (mainBg != null) { try { mainBg.Dispose(); } catch { } mainBg = null; }
                var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; DrawBackground(g); }
                mainBg = bmp; mainBgW = w; mainBgH = h; return mainBg;
            }
            catch { return null; }
        }
        void DrawBackground(Graphics g)
        {
            g.Clear(Hb.Paper);
            float W = VW, H = VH;
            if (igHero != null)
            {
                float rw = Math.Min(Math.Max(520, W * 0.46f), (H - 56) * (igHero.Width / (float)igHero.Height));
                var dest = new RectangleF(W - rw, 56, rw, H - 56);
                using (var attr = new System.Drawing.Imaging.ImageAttributes()) { attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.84f }); g.DrawImage(igHero, Rectangle.Round(dest), 0, 0, igHero.Width, igHero.Height, GraphicsUnit.Pixel, attr); }
                using (var lb = new LinearGradientBrush(new RectangleF(dest.X, 56, 120, H - 56), Hb.Paper, Color.FromArgb(0, 255, 253, 247), 0f)) { g.SetClip(new RectangleF(dest.X, 56, 120, H - 56)); g.FillRectangle(lb, dest.X, 56, 120, H - 56); g.ResetClip(); }
            }
            if (igRoom != null)
            {
                float lw = Math.Min(Math.Max(440, W * 0.40f) + 60, (H - 56) * (igRoom.Width / (float)igRoom.Height));
                var dest = new RectangleF(0, 56, lw, H - 56);
                using (var attr = new System.Drawing.Imaging.ImageAttributes()) { attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.52f }); g.DrawImage(igRoom, Rectangle.Round(dest), 0, 0, igRoom.Width, igRoom.Height, GraphicsUnit.Pixel, attr); }
                float fx = lw * 0.56f;
                using (var lb = new LinearGradientBrush(new RectangleF(fx, 56, lw - fx, H - 56), Color.FromArgb(0, 255, 253, 247), Hb.Paper, 0f)) { g.SetClip(new RectangleF(fx, 56, lw - fx, H - 56)); g.FillRectangle(lb, fx, 56, lw - fx, H - 56); g.ResetClip(); }
            }
            DrawDots(g);
            using (var b = new SolidBrush(Color.FromArgb(56, 255, 255, 255))) { g.FillEllipse(b, 200, 120, 92, 34); g.FillEllipse(b, 224, 100, 44, 40); g.FillEllipse(b, W - 320, 70, 70, 26); g.FillEllipse(b, W - 302, 54, 32, 30); }
        }
        void DrawDots(Graphics g)
        {
            using (var p = new Pen(Color.FromArgb(50, 255, 180, 205), 1f))
                for (int x = 8; x < VW; x += 22) for (int y = 64; y < VH; y += 22) g.DrawEllipse(p, x, y, 1.6f, 1.6f);
        }

        void DrawTitlebar(Graphics g)
        {
            using (var b = new SolidBrush(Color.FromArgb(235, 255, 253, 247))) g.FillRectangle(b, 0, 0, VW, 58);
            using (var p = new Pen(Color.FromArgb(160, 255, 158, 196), 1.5f) { DashStyle = DashStyle.Dash }) g.DrawLine(p, 0, 58, ClientSize.Width, 58);
            Hb.DrawLogo(g, new RectangleF(20, 9, 40, 40));
            Hb.Text(g, "岚桥", Hb.Title(23f), Hb.TextC, new RectangleF(68, 10, 90, 30));
            Hb.Text(g, "LANQIAO PLAY · 手账工作台", Hb.Body(9.5f), Color.FromArgb(184, 169, 178), new RectangleF(70, 38, 220, 16));
            // 右侧：自动登录徽章 + 用户 + 窗口键
            var badge = new RectangleF(VW - 344, 14, 206, 30); Hb.FillStrokeRound(g, Color.FromArgb(255, 243, 221), Color.FromArgb(243, 207, 133), badge, 15, 1.4f);
            Hb.Text(g, "♡ 已与网页版自动登录 · " + (user != null ? (user.nickname ?? "我") : ""), Hb.Body(11f, FontStyle.Bold), Color.FromArgb(138, 106, 31), badge, StringAlignment.Center, StringAlignment.Center);
            using (var p = new Pen(Color.FromArgb(60, 74, 63, 69), 1.2f) { DashStyle = DashStyle.Dash }) g.DrawLine(p, VW - 364, 12, VW - 364, 46);
        }
        void AddHit(string key, RectangleF r, Action a) { hits[key] = r; hitActions[key] = a; }
        readonly Dictionary<string, Action> hitActions = new Dictionary<string, Action>();

        void DrawSidebar(Graphics g)
        {
            var items = new[] { new[] { "overview", "◈", "概览" }, new[] { "frp", "◎", "我的 FRP 隧道" }, new[] { "rooms", "✿", "游戏房间" }, new[] { "music", "♪", "摸鱼电台" }, new[] { "bili", "▣", "追番 / B 站" }, new[] { "profile", "♡", "个人资料" } };
            float y = 74;
            foreach (var it in items)
            {
                var key = it[0]; var r = new RectangleF(28, y, 182, 42);
                bool on = page == key;
                if (on) Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, r, 21, 2.2f); else Hb.FillStrokeRound(g, Color.FromArgb(245, 255, 255, 255), Hb.Pink, r, 21, 2f);
                if (on) { using (var b = new SolidBrush(Color.FromArgb(255, 255, 255, 80))) g.FillEllipse(b, 38, y + 10, 22, 22); }
                else { using (var b = new SolidBrush(Hb.SoftPink)) g.FillEllipse(b, 38, y + 10, 22, 22); }
                Hb.Text(g, it[1], Hb.Body(11f, FontStyle.Bold), on ? Color.White : Hb.PinkDeep, new RectangleF(38, y + 10, 22, 22), StringAlignment.Center, StringAlignment.Center);
                Hb.Text(g, it[2], Hb.Body(13f, FontStyle.Bold), on ? Color.White : Hb.MintDeep, new RectangleF(68, y, 130, 42), StringAlignment.Near, StringAlignment.Center);
                AddHit("nav:" + key, r, () => { if (page != key) { int a = Array.IndexOf(PageOrder, page), b = Array.IndexOf(PageOrder, key); pageDir = (b >= a) ? 1 : -1; page = key; pageAnimStart = Environment.TickCount; Invalidate(); } if (key == "rooms") _ = LoadRooms(); else if (key == "music") _ = LoadMusic(); else if (key == "bili") _ = LoadBili(); });
                y += 50;
            }
            // 流量检测卡
            var tc = new RectangleF(28, y + 6, 182, 96);
            Hb.FillStrokeRound(g, Color.FromArgb(235, 255, 251, 244), Color.FromArgb(189, 235, 217), tc, 16, 1.5f);
            Hb.Text(g, "◈ 流量检测", Hb.Title(13f), Hb.MintDeep, new RectangleF(40, y + 14, 140, 20));
            Hb.Text(g, "今日上行  " + FmtBytes(traffic != null ? traffic.today_in : 0), Hb.Body(11f), Color.FromArgb(60, 107, 92), new RectangleF(40, y + 38, 170, 18));
            Hb.Text(g, "今日下行  " + FmtBytes(traffic != null ? traffic.today_out : 0), Hb.Body(11f), Color.FromArgb(60, 107, 92), new RectangleF(40, y + 56, 170, 18));
            Hb.Text(g, "在线映射  " + (traffic != null ? traffic.online : 0), Hb.Body(11f), Color.FromArgb(60, 107, 92), new RectangleF(40, y + 74, 170, 18));
            // 和纸胶带贴纸
            var tape = new RectangleF(20, VH - 88, 62, 15);
var gsTape = g.Save();             g.TranslateTransform(tape.X + tape.Width / 2, tape.Y + tape.Height / 2); g.RotateTransform(-14);
            for (int i = -3; i < 4; i++) { using (var b = new SolidBrush(i % 2 == 0 ? Color.FromArgb(255, 182, 209) : Color.White)) g.FillRectangle(b, i * 10, -8, 10, 16); }
g.Restore(gsTape);
            // 便签：今日の予定
            var note = new RectangleF(110, VH - 164, 104, 92);
var gsNote = g.Save();             g.TranslateTransform(note.X + note.Width / 2, note.Y + note.Height / 2); g.RotateTransform(3);
            Hb.FillStrokeRound(g, Color.FromArgb(255, 246, 216), Hb.Yellow, new RectangleF(-52, -46, 104, 92), 3, 1.5f);
            Hb.Text(g, "今日の予定", Hb.Title(12f), Color.FromArgb(183, 121, 31), new RectangleF(-46, -40, 92, 18));
            Hb.Text(g, "☑ 挂上隧道 ✓\n☐ 摸鱼听歌\n☐ 刷会儿 B 站\n☐ 早点睡", Hb.Body(10.5f), Color.FromArgb(138, 106, 31), new RectangleF(-46, -20, 96, 72));
g.Restore(gsNote);
            // 左下：二次元小头像 = 音乐按钮（点击放歌，有反馈）
            float mbob = musicPlaying ? (float)(Math.Sin(animTick / 9.0) * 3) : (float)(Math.Sin(animTick / 26.0) * 1.5);
            var avR = new RectangleF(24, VH - 94 + mbob, 66, 66);
            if (musicPlaying)
            {
                float ph = (animTick % 18) / 18f;
                using (var pen = new Pen(Color.FromArgb((int)(150 * (1 - ph)), 255, 118, 168), 2f)) g.DrawEllipse(pen, avR.X - 4 - ph * 9, avR.Y - 4 - ph * 9, avR.Width + 8 + ph * 18, avR.Height + 8 + ph * 18);
            }
            using (var wb = new SolidBrush(Color.White)) g.FillEllipse(wb, avR.X - 4, avR.Y - 4, avR.Width + 8, avR.Height + 8);
            using (var pen = new Pen(musicPlaying ? Hb.Mint : Hb.Pink, 2.4f)) g.DrawEllipse(pen, avR.X - 3.5f, avR.Y - 3.5f, avR.Width + 7, avR.Height + 7);
            Hb.DrawCircleImage(g, igChibi2, avR, 0.5f, 0.12f);
            var nb = new RectangleF(avR.X + 46, avR.Y + 42, 26, 26); Hb.FillRound(g, Hb.Mint, nb, 13f); Hb.DrawNoteIcon(g, nb.X + 13, nb.Y + 13, 0.66f, Color.White);
            string label = musicPlaying ? "正在播放 ♪" : "点我放歌 ♪";
            var pill = new RectangleF(100, VH - 70 + mbob * 0.5f, 110, 30);
            Hb.FillRound(g, Color.FromArgb(245, 255, 253, 247), pill, 15);
            using (var pen = new Pen(Hb.Pink, 1.2f) { DashPattern = new[] { 2f, 2f } }) using (var gp = Hb.Round(pill, 15)) g.DrawPath(pen, gp);
            Hb.Text(g, label, Hb.Body(12.5f, FontStyle.Bold), Hb.TextC, pill, StringAlignment.Center, StringAlignment.Center);
            AddHit("musicav", new RectangleF(18, VH - 104, 84, 84), () => { _ = PlayFromMascot(); });
            // 左下拍立得贴纸（用 chibi 图如果可用）
            var pol = new RectangleF(32, VH - 196, 64, 82);
var gsPol = g.Save();             g.TranslateTransform(pol.X + 32, pol.Y + 41); g.RotateTransform(-5);
            Hb.FillRound(g, Color.White, new RectangleF(-34, -42, 68, 84), 6);
            if (igChibi1 != null) Hb.DrawCropped(g, igChibi1, new RectangleF(-29, -37, 58, 62), 0.5f, 0.45f); else Hb.FillRound(g, Hb.SoftPink, new RectangleF(-29, -37, 58, 62), 4);
            Hb.Text(g, "今日も元気 ♪", Hb.Title(9f), Color.FromArgb(184, 74, 122), new RectangleF(-32, 26, 64, 12), StringAlignment.Center);
g.Restore(gsPol);
        }
        static string FmtBytes(long n) { if (n <= 0) return "0 B"; string[] u = { "B", "KB", "MB", "GB", "TB" }; double v = n; int i = 0; while (v >= 1024 && i < 4) { v /= 1024; i++; } return v.ToString("0.##") + " " + u[i]; }

        void DrawMainHeader(Graphics g, string h1, string sub)
        {
            Hb.Text(g, h1, Hb.Title(26f), Hb.TextC, new RectangleF(232, 68, 500, 34));
            Hb.Text(g, sub, Hb.Body(12f), Hb.Muted, new RectangleF(232, 102, 800, 20));
        }
        void DrawStatCard(Graphics g, RectangleF r, string label, string val)
        {
            Hb.Shadow(g, r, 15, Color.FromArgb(255, 246, 225, 234), 4, 4);
            Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), r, 15, 1.5f);
            Hb.Text(g, label, Hb.Body(11f), Color.FromArgb(123, 140, 132), new RectangleF(r.X + 14, r.Y + 10, r.Width - 40, 16));
            Hb.Text(g, val, Hb.Title(25f), Color.FromArgb(18, 58, 46), new RectangleF(r.X + 14, r.Y + 28, r.Width - 24, 36));
            using (var b = new SolidBrush(Hb.Pink)) g.FillEllipse(b, r.Right - 22, r.Y + 12, 8, 8);
        }
        string RuleText(TunRule t) { return t.type == "http" ? (t.domain ?? "") : ((t.remote_port > 0 ? (t.remote_port.ToString() + "/") : "") + (t.type ?? "").ToUpperInvariant()); }

        void DrawOverview(Graphics g)
        {
            DrawMainHeader(g, "你好，" + (user != null ? (user.nickname ?? "朋友") : "朋友"), "手账工作台 · 内置 frpc 引擎，建完隧道点一下 ▶ 就能用，不用再下载 frp 文件");
            float cw = VW - 232 - 32;
            int tunCount = tunData.tunnels != null ? tunData.tunnels.Count : 0; int ruleCount = 0; foreach (var t in tunData.tunnels ?? new List<Tun>()) ruleCount += t.rules != null ? t.rules.Count : 0;
            long tr = traffic != null ? traffic.today_in + traffic.today_out : 0;
            float w = (cw - 3 * 12) / 4f;
            DrawStatCard(g, new RectangleF(232, 132, w, 70), "我的隧道", tunCount + " / 2");
            DrawStatCard(g, new RectangleF(232 + (w + 12), 132, w, 70), "映射总数", ruleCount + " / 20");
            DrawStatCard(g, new RectangleF(232 + 2 * (w + 12), 132, w, 70), "今日流量", FmtBytes(tr));
            DrawStatCard(g, new RectangleF(232 + 3 * (w + 12), 132, w, 70), "状态", frp.Running ? "运行中" : "空闲");
            Hb.Text(g, "我的 FRP 隧道", Hb.Title(19f), Hb.MintDeep, new RectangleF(232, 216, 300, 24));
            Hb.Text(g, "运行状态实时显示 · 点映射地址可复制 / 打开", Hb.Body(11f), Hb.Muted, new RectangleF(390, 222, 420, 18));
            float y = 246;
            if (tunData.tunnels == null || tunData.tunnels.Count == 0)
            {
                Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), new RectangleF(232, y, cw, 90), 16, 1.5f);
                Hb.Text(g, "还没有隧道～ 请到网页版「我的 FRP 隧道」新建一条，然后回到客户端一键启动。", Hb.Body(12.5f), Hb.Muted, new RectangleF(256, y + 32, 960, 24));
                return;
            }
            foreach (var t in tunData.tunnels)
            {
                if (y > VH - 96) break;
                bool running = frp.Running && activeTun == t.id;
                var card = new RectangleF(232, y, cw, 132);
                Hb.Shadow(g, card, 16, Color.FromArgb(255, 246, 225, 234), 4, 4);
                Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), card, 16, 1.5f);
                using (var b = new SolidBrush(running ? Hb.Mint : Color.FromArgb(185, 198, 192))) g.FillEllipse(b, card.X + 22, card.Y + 20, 9, 9);
                Hb.Text(g, t.name ?? "隧道", Hb.Title(18f), Hb.InkDeep, new RectangleF(card.X + 38, card.Y + 10, 220, 26));
                var tag = new RectangleF(card.X + 38 + 150, card.Y + 14, 92, 22);
                if (running) { Hb.FillRound(g, Color.FromArgb(227, 251, 241), tag, 11); Hb.Text(g, "● 运行中", Hb.Body(10.5f, FontStyle.Bold), Hb.MintDeep, tag, StringAlignment.Center, StringAlignment.Center); }
                else { Hb.FillRound(g, Color.FromArgb(241, 243, 242), tag, 11); Hb.Text(g, "已停止", Hb.Body(10.5f, FontStyle.Bold), Color.FromArgb(124, 139, 132), tag, StringAlignment.Center, StringAlignment.Center); }
                Hb.Text(g, "内置 frpc v" + FrpEngine.FrpVersion + " · 配置自动生成（无需手动下载 frp）", Hb.Body(11f), Hb.Muted, new RectangleF(card.X + 38, card.Y + 36, 560, 18));
                float ry = card.Y + 60; int shown = 0;
                foreach (var ru in t.rules ?? new List<TunRule>())
                {
                    if (shown >= 2 || ry > card.Bottom - 22) break;
                    string rt = RuleText(ru);
                    var chip = new RectangleF(card.X + 38, ry, 560, 24);
                    Hb.FillStrokeRound(g, Color.FromArgb(250, 253, 252), Color.FromArgb(227, 240, 234), chip, 8, 1f);
                    Hb.FillRound(g, ru.type == "http" ? Hb.Mint : Color.FromArgb(124, 140, 255), new RectangleF(chip.X + 4, chip.Y + 4, 42, 16), 5);
                    Hb.Text(g, (ru.type ?? "").ToUpperInvariant(), Hb.Body(9f, FontStyle.Bold), Color.White, new RectangleF(chip.X + 4, chip.Y + 4, 42, 16), StringAlignment.Center, StringAlignment.Center);
                    Hb.Text(g, rt + (ru.type == "http" ? "  → 打开链接" : ""), Hb.Body(11.5f), Hb.MintDeep, new RectangleF(chip.X + 52, chip.Y, 330, 24), StringAlignment.Near, StringAlignment.Center);
                    Hb.Text(g, ru.type == "http" ? "复制 / 打开" : "复制", Hb.Body(10f, FontStyle.Bold), Hb.PinkDeep, new RectangleF(chip.Right - 86, chip.Y, 80, 24), StringAlignment.Far, StringAlignment.Center);
                    if (ru.type == "http" && !string.IsNullOrEmpty(ru.domain)) { var url = "https://" + ru.domain; AddHit("open:" + t.id + ":" + rt, new RectangleF(chip.X + 52, chip.Y, 300, 24), () => OpenWebUrl(url)); }
                    AddHit("copy:" + t.id + ":" + rt, new RectangleF(chip.Right - 90, chip.Y, 86, 24), () => CopyText(ru.type == "http" ? ("https://" + ru.domain) : ((tunData.server ?? ServerConfig.Base) + ":" + ru.remote_port)));
                    ry += 27; shown++;
                }
                // 启动/停止按钮
                var btn = new RectangleF(card.Right - 158, card.Y + 44, 136, 46);
                bool can = !busy && (running || frpExe != null || !string.IsNullOrEmpty(engineMsg) || true);
                if (running) Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, btn, 15, 2f); else Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, btn, 15, 2f);
                Hb.Text(g, running ? "■ 停止隧道" : "▶ 启动隧道", Hb.Title(17f), Color.White, btn, StringAlignment.Center, StringAlignment.Center);
                AddHit("toggle:" + t.id, btn, () => { if (running) { StopTunnel(); } else _ = StartTunnel(t); });
                Hb.Text(g, running ? "内置 frpc 运行中" : "自动准备 frpc · 就绪", Hb.Body(10.5f), Hb.Muted, new RectangleF(card.Right - 166, card.Y + 96, 154, 16), StringAlignment.Center);
                // 日志
                Hb.Text(g, "日志 ▸ " + (logs.Count > 0 ? logs[logs.Count - 1] : (running ? "start proxy success" : (engineMsg != "" ? engineMsg : "已停止 · 点击 ▶ 启动（自动拉起内置 frpc）"))), Hb.Body(10.5f), Color.FromArgb(123, 140, 132), new RectangleF(card.X + 38, card.Y + 100, card.Width - 240, 16));
                y += 142;
            }
        }
        void DrawTunnels(Graphics g)
        {
            DrawMainHeader(g, "我的 FRP 隧道", "客户端内直接新建隧道 / 添加映射 / 删除，再一键 ▶ 启动内置 frpc（无需网页）");
            float cw = VW - 232 - 32;
            var nb = R(232 + cw - 150, 78, 150, 40); Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, nb, 15, 2f); Hb.Text(g, "＋ 新建隧道", Hb.Body(14f, FontStyle.Bold), Color.White, nb, StringAlignment.Center, StringAlignment.Center); AddHit("newtun", nb, CreateTunnelDialog);
            float y = 148;
            if (tunData.tunnels == null || tunData.tunnels.Count == 0) { Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), new RectangleF(232, y, cw, 96), 16, 1.5f); Hb.Text(g, "还没有隧道～ 点右上角「＋ 新建隧道」，或到网页版新建，然后在这里一键启动。", Hb.Body(14f), Hb.Muted, new RectangleF(256, y + 34, cw - 40, 26)); return; }
            foreach (var t in tunData.tunnels)
            {
                bool running = frp.Running && activeTun == t.id;
                var card = new RectangleF(232, y, cw, 268);
                Hb.Shadow(g, card, 16, Color.FromArgb(255, 246, 225, 234), 4, 4); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), card, 16, 1.5f);
                Hb.Text(g, t.name ?? "隧道", Hb.Title(20f), Hb.InkDeep, new RectangleF(card.X + 22, card.Y + 12, 300, 28));
                Hb.Text(g, running ? "● 运行中 · 节点 " + (t.node ?? "主节点") : "已停止 · 点右侧 ▶ 启动，自动拉起内置 frpc", Hb.Body(12.5f), running ? Hb.MintDeep : Hb.Muted, new RectangleF(card.X + 22, card.Y + 42, cw - 480, 20));
                var btn = new RectangleF(card.Right - 158, card.Y + 16, 136, 42);
                if (running) Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, btn, 14, 2f); else Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, btn, 14, 2f);
                Hb.Text(g, running ? "■ 停止" : "▶ 启动", Hb.Title(16f), Color.White, btn, StringAlignment.Center, StringAlignment.Center);
                AddHit("toggle2:" + t.id, btn, () => { if (running) StopTunnel(); else _ = StartTunnel(t); });
                var addrb = R(btn.X - 134, card.Y + 20, 122, 36); Hb.FillStrokeRound(g, Color.FromArgb(255, 240, 247), Hb.Pink, addrb, 14, 1.8f); Hb.Text(g, "＋ 添加映射", Hb.Body(13f, FontStyle.Bold), Hb.PinkDeep, addrb, StringAlignment.Center, StringAlignment.Center); AddHit("addrule:" + t.id, addrb, () => AddRuleDialog(t));
                var deltb = R(btn.X - 230, card.Y + 20, 86, 36); Hb.FillStrokeRound(g, Color.White, Hb.LinePink, deltb, 14, 1.5f); Hb.Text(g, "删除隧道", Hb.Body(12.5f, FontStyle.Bold), Hb.Muted, deltb, StringAlignment.Center, StringAlignment.Center); AddHit("deltun:" + t.id, deltb, () => DeleteTunnelDialog(t));
                float ry = card.Y + 70; int cnt = 0;
                var rules = t.rules ?? new List<TunRule>();
                if (rules.Count == 0) Hb.Text(g, "还没有映射～ 点「＋ 添加映射」加一条 HTTP / TCP / UDP 吧", Hb.Body(13f), Hb.Muted, new RectangleF(card.X + 22, ry + 6, cw - 50, 24));
                foreach (var ru in rules)
                {
                    if (ry > card.Y + 168) break;
                    var chip = new RectangleF(card.X + 22, ry, cw - 200, 28);
                    Hb.FillStrokeRound(g, Color.FromArgb(250, 253, 252), Color.FromArgb(227, 240, 234), chip, 9, 1f);
                    Hb.FillRound(g, ru.type == "http" ? Hb.Mint : Color.FromArgb(124, 140, 255), new RectangleF(chip.X + 5, chip.Y + 5, 48, 18), 6);
                    Hb.Text(g, (ru.type ?? "").ToUpperInvariant(), Hb.Body(10f, FontStyle.Bold), Color.White, new RectangleF(chip.X + 5, chip.Y + 5, 48, 18), StringAlignment.Center, StringAlignment.Center);
                    Hb.Text(g, RuleText(ru), Hb.Body(13f), Hb.MintDeep, new RectangleF(chip.X + 62, chip.Y, chip.Width - 180, 28), StringAlignment.Near, StringAlignment.Center);
                    var cpb = R(chip.Right - 112, chip.Y + 2, 54, 24); Hb.FillRound(g, Color.FromArgb(255, 236, 243), cpb, 12); Hb.Text(g, "复制", Hb.Body(11.5f, FontStyle.Bold), Hb.PinkDeep, cpb, StringAlignment.Center, StringAlignment.Center);
                    AddHit("copy2:" + t.id + ":" + RuleText(ru), cpb, () => CopyText(ru.type == "http" ? ("https://" + ru.domain) : ((tunData.server ?? ServerConfig.Base) + ":" + ru.remote_port)));
                    var rmb = R(chip.Right - 52, chip.Y + 2, 50, 24); Hb.Text(g, "删除", Hb.Body(11.5f, FontStyle.Bold), Color.FromArgb(200, 96, 96), rmb, StringAlignment.Center, StringAlignment.Center);
                    AddHit("delrule:" + t.id + ":" + (ru.id ?? RuleText(ru)), rmb, () => DeleteRuleDialog(t, ru));
                    ry += 32; cnt++;
                }
                var logRect = new RectangleF(card.X + 22, card.Y + 174, card.Width - 44, 80);
                Hb.FillRound(g, Color.FromArgb(246, 250, 248), logRect, 10);
                string lt = logs.Count > 0 ? string.Join("\n", logs.GetRange(Math.Max(0, logs.Count - 3), Math.Min(3, logs.Count))) : (running ? "start proxy success ..." : (engineMsg != "" ? engineMsg : "日志：已停止（点 ▶ 启动后这里显示内置 frpc 实时日志）"));
                Hb.Text(g, lt, new Font("Consolas", 10f), Color.FromArgb(90, 110, 100), new RectangleF(logRect.X + 10, logRect.Y + 6, logRect.Width - 20, logRect.Height - 10), StringAlignment.Near, StringAlignment.Near, true);
                y += 280; if (y + 272 > VH) break;
            }
        }
        void DrawPlaceholder(Graphics g)
        {
            string title = page == "rooms" ? "游戏房间" : page == "music" ? "摸鱼电台" : page == "bili" ? "追番 / B 站" : "个人资料";
            DrawMainHeader(g, title, "该页面客户端版正在接入（当前先完成概览 + 我的 FRP 隧道）· 点下面按钮可先用网页版");
            var card = new RectangleF(232, 150, 1010, 200);
            Hb.Shadow(g, card, 16, Color.FromArgb(255, 246, 225, 234), 4, 4); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), card, 16, 1.5f);
            Hb.Text(g, "「" + title + "」在网页版已经可用（与客户端同一账号，已自动登录）", Hb.Body(13f), Hb.TextC, new RectangleF(card.X + 24, card.Y + 24, 900, 24));
            var btn = new RectangleF(card.X + 24, card.Y + 70, 220, 46);
            Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, btn, 16, 2f);
            Hb.Text(g, "在网页版打开 →", Hb.Title(16f), Color.White, btn, StringAlignment.Center, StringAlignment.Center);
            AddHit("web:" + page, btn, async () => { await OpenWebLoggedIn("/"); });
            var btn2 = new RectangleF(card.X + 264, card.Y + 70, 220, 46);
            Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, btn2, 16, 2f);
            Hb.Text(g, "退出登录", Hb.Title(16f), Color.White, btn2, StringAlignment.Center, StringAlignment.Center);
            AddHit("logout", btn2, () => { try { api.PostAsync<OkResp>("/api/auth/logout", new { }); } catch { } AutoLogin.ClearToken(); api.Token = null; user = null; ShowAuth(); });
        }
        async Task OpenWebLoggedIn(string path)
        {
            try
            {
                var code = await AutoLogin.CreateCodeAsync(api);
                if (!string.IsNullOrEmpty(code)) { Process.Start(new ProcessStartInfo(ServerConfig.Base + "/auth/bridge?code=" + Uri.EscapeDataString(code)) { UseShellExecute = true }); return; }
            }
            catch { }
            OpenWeb(path);
        }
        void OpenWebUrl(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }
        void CopyText(string s) { try { Clipboard.SetText(s ?? ""); Flash("已复制：" + s); } catch { } }

        async Task StartTunnel(Tun t)
        {
            if (busy) return; busy = true; engineMsg = "正在准备内置 frpc…"; Invalidate();
            try
            {
                if (frpExe == null) frpExe = await frp.EnsureFrpcAsync(m => { engineMsg = m; InvokeIfNeeded(Invalidate); });
                var cfg = await api.GetAsync<TunConfig>("/api/user/tunnels/" + Uri.EscapeDataString(t.id) + "/config");
                if (cfg == null || string.IsNullOrEmpty(cfg.config)) throw new Exception("服务端没有返回 frpc 配置");
                frp.Start(cfg.config, frpExe); activeTun = t.id; engineMsg = "启动中…"; Flash("▶ 已启动隧道：" + t.name);
            }
            catch (Exception ex) { engineMsg = "启动失败：" + ex.Message; Flash("启动失败：" + ex.Message); }
            finally { busy = false; Invalidate(); }
        }
        void StopTunnel() { frp.Stop(); activeTun = null; engineMsg = "已停止"; Flash("■ 隧道已停止"); Invalidate(); }

        // ================= 鼠标/窗口 =================
        RectangleF WinRect(int i) { return new RectangleF(ClientSize.Width - 54 - (2 - i) * 42, 10, 36, 32); }
        void DrawWindowChrome(Graphics g)
        {
            string[] keys = { "min", "max", "close" };
            for (int i = 0; i < 3; i++)
            {
                var r = WinRect(i); bool h = winHover == keys[i];
                Color fill = i == 2 && h ? Hb.Pink : (h ? Color.FromArgb(255, 244, 248) : Color.FromArgb(240, 255, 255, 255));
                Hb.FillStrokeRound(g, fill, Color.FromArgb(h ? 255 : 70, 255, 158, 196), r, 11, 1.4f);
                Color ic = (i == 2 && h) ? Color.White : (h ? Hb.PinkDeep : Hb.TextC);
                if (i == 0) { using (var pen = new Pen(ic, 1.9f)) g.DrawLine(pen, r.X + 10, r.Y + 18, r.Right - 10, r.Y + 18); }
                else if (i == 1) { using (var pen = new Pen(ic, 1.8f)) g.DrawRectangle(pen, r.X + 11, r.Y + 11, 13, 12); }
                else { using (var pen = new Pen(ic, 1.9f)) { g.DrawLine(pen, r.X + 12, r.Y + 11, r.Right - 12, r.Y + 23); g.DrawLine(pen, r.Right - 12, r.Y + 11, r.X + 12, r.Y + 23); } }
            }
        }
        void UpdateRegion()
        {
            try
            {
                if (WindowState == FormWindowState.Maximized) { Region = null; return; }
                using (var gp = Hb.Round(new RectangleF(0, 0, Width, Height), 24)) { var old = Region; Region = new System.Drawing.Region(gp); if (old != null) old.Dispose(); }
            }
            catch { }
        }
        void UpdateLayout()
        {
            try
            {
                float sc = Math.Min(1.6f, Math.Min(ClientSize.Width / 1280f, ClientSize.Height / 800f)); if (sc <= 0) sc = 1f;
                uiK = (float)Math.Max(1.0, Math.Min(1.75, Math.Sqrt((ClientSize.Width * (double)ClientSize.Height) / (1280.0 * 800.0))));
                uiScale = sc; uiOx = (ClientSize.Width - 1280f * sc) / 2f; uiOy = (ClientSize.Height - 800f * sc) / 2f;
                if (authPanel != null)
                {
                    authPanel.Bounds = new Rectangle((int)Math.Round(uiOx + 340 * sc), (int)Math.Round(uiOy + 70 * sc), (int)Math.Round(600 * sc), (int)Math.Round(660 * sc));
                    using (var gp = Hb.Round(new RectangleF(0, 0, authPanel.Width, authPanel.Height), 30 * sc)) { var old = authPanel.Region; authPanel.Region = new System.Drawing.Region(gp); if (old != null) old.Dispose(); }
                    Hb.BodyK = 1f; Hb.TitleK = 1f;
                    emailBox.Location = new Point((int)Math.Round(70 * sc), (int)Math.Round(302 * sc)); emailBox.Width = (int)Math.Round(460 * sc); emailBox.Font = Hb.Body(16f * sc); emailBox.Height = (int)Math.Round(26 * sc);
                    passBox.Location = new Point((int)Math.Round(70 * sc), (int)Math.Round(388 * sc)); passBox.Width = (int)Math.Round(460 * sc); passBox.Font = Hb.Body(16f * sc); passBox.Height = (int)Math.Round(26 * sc);
                    codeBox.Location = new Point((int)Math.Round(70 * sc), (int)Math.Round(388 * sc)); codeBox.Width = (int)Math.Round(266 * sc); codeBox.Font = Hb.Body(16f * sc); codeBox.Height = (int)Math.Round(26 * sc);
                }
            }
            catch { }
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); mainBg = null; if (dragging) return; UpdateRegion(); UpdateLayout(); Invalidate(); }
        PointF ToVirtual(int x, int y) { return new PointF((x - uiOx) / uiScale, (y - uiOy) / uiScale); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var devPt = new PointF(e.X, e.Y);
            var pt = (authPanel != null && authPanel.Visible) ? ToVirtual(e.X, e.Y) : new PointF(e.X / uiK, e.Y / uiK);
            for (int i = 0; i < 3; i++)
            {
                if (WinRect(i).Contains(devPt))
                {
                    if (i == 0) WindowState = FormWindowState.Minimized;
                    else if (i == 1) WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
                    else Close();
                    return;
                }
            }
            if (pt.Y < 58 && pt.Y >= 0)
            {
                if (e.Clicks >= 2 && e.Button == MouseButtons.Left) { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; return; }
                try { ReleaseCapture(); SendMessage(Handle, 0xA1, 0x2, 0); } catch { }
                return;
            }
            if (authPanel != null && authPanel.Visible) return;
            foreach (var kv in hits)
            {
                if (kv.Value.Contains(pt))
                {
                    Action a; if (hitActions.TryGetValue(kv.Key, out a)) { try { a(); } catch { } }
                    return;
                }
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var devP = new PointF(e.X, e.Y);
            var p = (authPanel != null && authPanel.Visible) ? ToVirtual(e.X, e.Y) : new PointF(e.X / uiK, e.Y / uiK); string wh = "";
            string[] keys = { "min", "max", "close" };
            for (int i = 0; i < 3; i++) if (WinRect(i).Contains(devP)) wh = keys[i];
            if (wh != winHover) { winHover = wh; Invalidate(); if (authPanel != null && authPanel.Visible) { try { authPanel.Invalidate(); } catch { } } }
            Cursor = Cursors.Default;
            if (authPanel != null && authPanel.Visible) return;
            if (wh != "") { Cursor = Cursors.Hand; return; }
            foreach (var kv in hits) if (kv.Value.Contains(p)) { Cursor = Cursors.Hand; break; }
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (winHover != "") { winHover = ""; Invalidate(); }
        }
        async Task PlayFromMascot()
        {
            if (musicPlaying) { StopInApp(); musicPlaying = false; Flash("已停止播放，再点我换一首 ♪"); Invalidate(); return; }
            if (musicLoading) return;
            if (musicItems.Count == 0) await LoadMusic();
            if (musicItems.Count == 0) { Flash("没拿到歌单，稍后再试～"); return; }
            int idx = new Random().Next(Math.Min(10, musicItems.Count));
            var m = musicItems[idx]; musicNow = S(m, "song") + " - " + S(m, "singer");
            musicPlaying = true; Invalidate();
            Flash("♪ 正在播放：" + musicNow);
            await PlayMusicAt(idx);
            Invalidate();
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x231) { dragging = true; }
            else if (m.Msg == 0x232)
            {
                dragging = false;
                try { UpdateRegion(); UpdateLayout(); Invalidate(); if (authPanel != null) { authPanel.Invalidate(); authPanel.Refresh(); } } catch { }
                base.WndProc(ref m); return;
            }
            if (m.Msg == 0x84 && WindowState == FormWindowState.Normal)
            {
                try
                {
                    long lp = m.LParam.ToInt64();
                    int sx = (short)(lp & 0xFFFF), sy = (short)((lp >> 16) & 0xFFFF);
                    var p = PointToClient(new Point(sx, sy));
                    int b = 7; bool left = p.X < b, right = p.X >= ClientSize.Width - b, top = p.Y < b, bottom = p.Y >= ClientSize.Height - b;
                    if (left || right || top || bottom)
                    {
                        int ht = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17 : left ? 10 : right ? 11 : top ? 12 : 15;
                        m.Result = (IntPtr)ht; return;
                    }
                }
                catch { }
            }
            base.WndProc(ref m);
        }
        void PlayInApp(string url)
        {
            try
            {
                if (wmp == null)
                {
                    var t = Type.GetTypeFromProgID("WMPlayer.OCX");
                    if (t == null) throw new Exception("没有内置播放组件");
                    wmp = Activator.CreateInstance(t);
                }
                dynamic w = wmp; w.settings.volume = 100; w.URL = url; w.controls.play();
            }
            catch
            {
                StopInApp();
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); Flash("内置播放组件不可用，已改用系统默认播放器播放"); } catch { Flash("播放失败：没有可用的播放器"); }
            }
        }
        void StopInApp()
        {
            try { if (wmp != null) { dynamic w = wmp; w.controls.stop(); } } catch { }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { try { timer.Dispose(); frp.Dispose(); StopInApp(); if (mainBg != null) mainBg.Dispose(); } catch { } }
            base.Dispose(disposing);
        }
    }

    /// <summary>双缓冲面板：动画重绘不闪烁。</summary>
    public class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            UpdateStyles();
        }
    }
}

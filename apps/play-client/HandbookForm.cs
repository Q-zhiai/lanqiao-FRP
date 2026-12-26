using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Net.Http;
using System.Runtime.InteropServices;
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

    /// <summary>星云手账风（粉蓝云朵）Windows 客户端主窗体：兔耳云朵 Logo、粉蓝渐变胶囊导航、糖果投影白卡片、渐变音符徽章、幽幽 ONPU。</summary>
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
        object wmp; bool dragging; Bitmap mainBg; bool dwmRounded, dwmTried; readonly Random rng = new Random(); string playingId = ""; int playSeq, lastRandKw = -1, lastPlayIdx = -1; int mainBgW, mainBgH; int pageAnimStart = -100000; int pageDir = 1; const int PageAnimMs = 260; readonly string[] PageOrder = { "overview", "frp", "rooms", "music", "bili", "profile" };
        int animTick; string authMode = "password"; string authHover = ""; string winHover = ""; bool musicPlaying; string musicNow = ""; int authFocus = -1; string srvStatus = ""; int srvMs = 0; bool pinging;
        Panel authPanel; TextBox emailBox, passBox, codeBox; Label authMsg; Button loginBtn;
        Image igHero, igRoom, igChibi1, igChibi2;
        // 之前收集的二次元插画（userweb/assets/anime-bg*.jpg）：用于背景照片墙、空隧道拼贴、登录页拍立得
        Image[] photoPool = new Image[0];
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int wp, int lp);

        public HandbookForm()
        {
            Text = "岚桥 · 手账星球";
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
            var pool = new List<Image>();
            foreach (var n in new[] { "anime-bg4.jpg", "anime-bg6.jpg", "anime-bg7.jpg", "anime-bg10.jpg", "anime-bg12.jpg", "anime-bg13.jpg", "anime-bg14.jpg", "anime-bg17.jpg", "anime-bg19.jpg", "anime-bg20.jpg" })
            {
                var im = Img(n); if (im != null) pool.Add(im);
            }
            photoPool = pool.ToArray();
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
            authPanel = new BufferedPanel { Size = new Size(600, 660), Location = new Point(340, 70), BackColor = Color.Transparent }; // 透明底 + DrawAuthCard 抗锯齿圆角，避免 Region 锯齿
            
            authPanel.Paint += (s, e) => { try { var gg = e.Graphics; gg.SmoothingMode = SmoothingMode.AntiAlias; gg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; gg.PixelOffsetMode = PixelOffsetMode.HighQuality; gg.ScaleTransform(uiScale, uiScale); Hb.BodyK = 1f; Hb.TitleK = 1f; DrawAuthCard(gg); } catch (Exception ex) { try { e.Graphics.Clear(Hb.Paper); Hb.Text(e.Graphics, "登录界面绘制出错：" + ex.Message, Hb.Body(13f), Hb.PinkInk, new RectangleF(20, 20, 560, 60)); } catch { } } };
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
            using (var cardPath = Hb.Round(new RectangleF(0.5f, 0.5f, 599, 659), 30))
            using (var fill = new LinearGradientBrush(new RectangleF(0, 0, 600, 660), Color.FromArgb(255, 255, 255, 255), Color.FromArgb(255, 249, 251, 255), 90f))
                g.FillPath(fill, cardPath);
            // 顶部和纸胶带（樱粉条纹）
            var st = g.Save(); g.TranslateTransform(300, 3); g.RotateTransform(-3.5f);
            Hb.FillRound(g, Color.FromArgb(252, 255, 222, 235), new RectangleF(-58, -15, 116, 28), 4);
            using (var bb = new SolidBrush(Color.FromArgb(232, 244, 143, 172))) for (int k = -2; k <= 2; k++) g.FillRectangle(bb, k * 22 - 3, -15, 6, 28);
            g.Restore(st);
            float bob = (float)Math.Sin(animTick / 18.0) * 2.5f;
            // 品牌区：兔耳云朵 Logo + 岚桥 + 手账星球副标
            Hb.DrawLogo(g, new RectangleF(42, 30, 70, 70));
            Hb.Text(g, "岚桥", Hb.Title(38f), Hb.TextC, new RectangleF(124, 27, 180, 52));
            using (var fEn = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold, GraphicsUnit.Pixel)) Hb.Text(g, "手账星球 · LANQIAO HOME", fEn, Hb.SkyInk, new RectangleF(127, 81, 270, 18));
            Hb.Text(g, "与网页版同账号 · 登录后自动同步手账与隧道", Hb.Body(13.5f), Hb.Muted, new RectangleF(48, 127, 380, 24));
            // 右上叠贴组（更紧凑，避开服务器栏）：手账照片 + 圆形头像
            var sp = g.Save(); g.TranslateTransform(510, 86 + bob); g.RotateTransform(5);
            Hb.FillRound(g, Color.FromArgb(44, 244, 143, 172), new RectangleF(-46, -57, 96, 118), 9);
            Hb.FillStrokeRound(g, Color.White, Hb.LinePink, new RectangleF(-48, -59, 96, 118), 9, 1.6f);
            Hb.FillRound(g, Hb.SoftSky2, new RectangleF(-40, -51, 80, 82), 5);
            Hb.DrawCropped(g, igChibi1, new RectangleF(-40, -51, 80, 82), 0.5f, 0.45f);
            Hb.Text(g, "今日もかわいい ♪", Hb.Body(9.5f, FontStyle.Bold), Hb.PinkText, new RectangleF(-44, 34, 88, 16), StringAlignment.Center);
            Hb.WashiTape(g, 0, -59, 46, 14, -7, Color.FromArgb(238, 220, 239, 254), Color.FromArgb(160, 255, 255, 255), 5);
            g.Restore(sp);
            float ab = (float)Math.Sin(animTick / 18.0 + 1.2) * 2f;
            using (var sb = new SolidBrush(Color.FromArgb(46, 244, 143, 172))) g.FillEllipse(sb, 414, 96 + ab, 66, 66);
            using (var wb = new SolidBrush(Color.White)) g.FillEllipse(wb, 413, 92 + ab, 66, 66);
            using (var br = Hb.PinkSkyBrush(new RectangleF(414.5f, 93.5f + ab, 63, 63))) using (var pen = new Pen(br, 2.6f)) g.DrawEllipse(pen, 414.5f, 93.5f + ab, 63, 63);
            Hb.DrawCircleImage(g, igChibi2, new RectangleF(419, 98 + ab, 54, 54), 0.5f, 0.12f);
            using (var bb = new SolidBrush(Color.White)) { g.FillEllipse(bb, 546, 102 + ab, 8, 8); g.FillEllipse(bb, 412, 146 + ab, 5, 5); }

            // 服务器选择 + 连接状态胶囊
            var sv = R(48, 164, 504, 42); bool svh = authHover == "server";
            Hb.SoftPill(g, sv, svh ? Hb.SoftSky2 : Color.White, svh ? Hb.Sky : Hb.LineSky, svh ? 2f : 1.5f, true);
            Color dot; string stat; Color statCol;
            if (srvStatus == "ok") { dot = Hb.Mint; stat = "● 已连接 · " + srvMs + "ms"; statCol = Hb.MintDeep; }
            else if (srvStatus == "fail") { dot = Hb.Danger; stat = "● 连接失败"; statCol = Hb.Danger; }
            else { dot = Hb.Honey; stat = "● 检测中…"; statCol = Hb.HoneyInk; }
            using (var b = new SolidBrush(dot)) g.FillEllipse(b, sv.X + 16, sv.Y + 16, 10, 10);
            Hb.Text(g, "服务器", Hb.Body(12.5f, FontStyle.Bold), Hb.Muted, new RectangleF(sv.X + 34, sv.Y, 60, sv.Height), StringAlignment.Near, StringAlignment.Center);
            string host = ServerConfig.Base.Replace("https://", "").Replace("http://", "");
            Hb.Text(g, host, Hb.Body(14.5f, FontStyle.Bold), Hb.TextC, new RectangleF(sv.X + 92, sv.Y, 210, sv.Height), StringAlignment.Near, StringAlignment.Center);
            Hb.Text(g, stat, Hb.Body(12.5f, FontStyle.Bold), statCol, new RectangleF(sv.X + 292, sv.Y, 150, sv.Height), StringAlignment.Far, StringAlignment.Center);
            Hb.Text(g, "切换 ⌄", Hb.Body(12.5f, FontStyle.Bold), svh ? Hb.PinkInk : Hb.SkyInk, new RectangleF(sv.X + 448, sv.Y, 48, sv.Height), StringAlignment.Center, StringAlignment.Center);

            // 登录方式切换标签（选中 = 樱粉→天蓝渐变胶囊）
            for (int k = 0; k < 2; k++)
            {
                bool active = (k == 0 && authMode == "password") || (k == 1 && authMode == "code");
                var tab = R(k == 0 ? 48 : 306, 218, 246, 46);
                bool hov = (k == 0 && authHover == "tabPwd") || (k == 1 && authHover == "tabCode");
                if (active) { Hb.GradientPill(g, tab, 23f, false, true, 4f); Hb.PillText(g, k == 0 ? "密码登录" : "验证码登录", Hb.Body(17f, FontStyle.Bold), tab); }
                else { Hb.SoftPill(g, tab, hov ? Hb.SoftSky2 : Color.White, hov ? Hb.Sky : Hb.LineSky, 1.6f, false); Hb.Text(g, k == 0 ? "密码登录" : "验证码登录", Hb.Body(16.5f, FontStyle.Bold), hov ? Hb.SkyInk : Hb.PinkInk, tab, StringAlignment.Center, StringAlignment.Center); }
            }

            // 输入框（白底 + 粉蓝描边，聚焦时樱粉高亮）
            bool f0 = authFocus == 0, f1 = authFocus == 1;
            Hb.Text(g, "邮箱", Hb.Body(13.5f, FontStyle.Bold), f0 ? Hb.PinkInk : Hb.Muted, new RectangleF(56, 268, 200, 20));
            if (f0) Hb.StrokeRound(g, Color.FromArgb(92, 244, 143, 172), new RectangleF(45, 287, 510, 62), 19, 1.4f);
            Hb.FillStrokeRound(g, Color.White, f0 ? Hb.PinkDeep : Hb.LinePink, new RectangleF(48, 290, 504, 56), 16, f0 ? 2.2f : 1.5f);
            if (authMode == "password")
            {
                Hb.Text(g, "密码", Hb.Body(13.5f, FontStyle.Bold), f1 ? Hb.PinkInk : Hb.Muted, new RectangleF(56, 354, 200, 20));
                if (f1) Hb.StrokeRound(g, Color.FromArgb(92, 244, 143, 172), new RectangleF(45, 373, 510, 62), 19, 1.4f);
                Hb.FillStrokeRound(g, Color.White, f1 ? Hb.PinkDeep : Hb.LinePink, new RectangleF(48, 376, 504, 56), 16, f1 ? 2.2f : 1.5f);
            }
            else
            {
                Hb.Text(g, "邮箱验证码", Hb.Body(13.5f, FontStyle.Bold), f1 ? Hb.PinkInk : Hb.Muted, new RectangleF(56, 354, 240, 20));
                if (f1) Hb.StrokeRound(g, Color.FromArgb(92, 244, 143, 172), new RectangleF(45, 373, 336, 62), 19, 1.4f);
                Hb.FillStrokeRound(g, Color.White, f1 ? Hb.PinkDeep : Hb.LinePink, new RectangleF(48, 376, 330, 56), 16, f1 ? 2.2f : 1.5f);
                var send = R(392, 376, 160, 56);
                Hb.SoftPill(g, send, authHover == "send" ? Color.FromArgb(255, 220, 239, 254) : Color.FromArgb(255, 238, 248, 255), authHover == "send" ? Hb.Sky : Color.FromArgb(190, 196, 225, 247), 1.6f, false);
                Hb.Text(g, "发送验证码", Hb.Body(15.5f, FontStyle.Bold), Hb.SkyInk, send, StringAlignment.Center, StringAlignment.Center);
            }

            // 主按钮：樱粉 → 天蓝渐变胶囊 + 白描边 + 糖果投影
            var lb = R(48, 454, 504, 58);
            bool lh = authHover == "login";
            Hb.GradientPill(g, lh ? new RectangleF(lb.X, lb.Y - 1, lb.Width, lb.Height) : lb, 29f, lh, true, lh ? 5f : 4f);
            var lbt = lh ? new RectangleF(lb.X, lb.Y - 1, lb.Width, lb.Height) : lb;
            using (var sb = new SolidBrush(Color.FromArgb(205, 255, 255, 255)))
            {
                Hb.DrawStar4Straight(g, lbt.X + 42, lbt.Y + lbt.Height / 2f, 6.2f, Color.FromArgb(215, 255, 255, 255));
                Hb.DrawStar4Straight(g, lbt.X + 58, lbt.Y + lbt.Height / 2f + 12, 2.8f, Color.FromArgb(170, 255, 255, 255));
                Hb.DrawStar4Straight(g, lbt.Right - 44, lbt.Y + lbt.Height / 2f, 4.6f, Color.FromArgb(190, 255, 255, 255));
            }
            Hb.PillText(g, "登  录", Hb.Body(19f, FontStyle.Bold), lbt);

            // 底部链接
            Hb.Text(g, "注册账号", Hb.Body(14f, FontStyle.Bold), authHover == "reg" ? Hb.PinkInk : Hb.SkyInk, R(48, 532, 150, 30), StringAlignment.Near, StringAlignment.Center);
            Hb.Text(g, "忘记密码？", Hb.Body(14f, FontStyle.Bold), authHover == "forgot" ? Hb.PinkInk : Hb.SkyInk, R(214, 532, 150, 30), StringAlignment.Center, StringAlignment.Center);
            Hb.Text(g, "打开网页版 →", Hb.Body(14f, FontStyle.Bold), authHover == "web" ? Hb.PinkInk : Hb.SkyInk, R(400, 532, 152, 30), StringAlignment.Far, StringAlignment.Center);

            // 提示条（薰衣草便签 / 成功 = 柔和绿 / 失败 = 柔粉红）
            var tip = R(48, 584, 504, 36);
            string tmsg = (toast != "" && (DateTime.Now - toastAt).TotalSeconds <= 5) ? toast : "内置 frpc 引擎 · 自动登录已就绪 · 登录后点左下角小头像放歌 ♪";
            if (tmsg.Length > 42) tmsg = tmsg.Substring(0, 42) + "…";
            bool ok = tmsg.Contains("已发送");
            bool bad = tmsg.Contains("失败") || tmsg.Contains("不正确") || tmsg.Contains("不能为空") || tmsg.Contains("请填写") || tmsg.Contains("请先");
            Color tipBg = ok ? Hb.SoftMint : (bad ? Hb.SoftDanger : Hb.SoftLavender);
            Color tipFg = ok ? Hb.MintDeep : (bad ? Hb.Danger : Color.FromArgb(255, 92, 76, 138));
            Hb.FillStrokeRound(g, tipBg, Color.White, tip, 18, 2f);
            Hb.Text(g, tmsg, Hb.Body(12.5f, FontStyle.Bold), tipFg, tip, StringAlignment.Center, StringAlignment.Center);

            // 一闪一闪的小星星（右下樱粉 / 左下天蓝）
            float tw = (float)(0.55 + 0.45 * Math.Sin(animTick / 9.0));
            using (var b = new SolidBrush(Color.FromArgb((int)(225 * tw), Hb.PinkDeep))) Hb.DrawStar4Straight(g, 553, 199, 5.6f, Color.FromArgb((int)(225 * tw), Hb.PinkDeep));
            using (var b = new SolidBrush(Color.FromArgb((int)(215 * tw), Hb.SkyDeep))) Hb.DrawStar4Straight(g, 40, 558, 4.6f, Color.FromArgb((int)(215 * tw), Hb.SkyDeep));
            using (var pen = new Pen(Color.FromArgb(235, 243, 215, 227), 1.8f)) g.DrawPath(pen, Hb.Round(cardR, 30));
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

        // ================= 系统圆角（Win11 DWM 抗锯齿圆角；旧系统回退 Region） =================
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        void ApplyDwmCorners()
        {
            if (dwmTried) return; dwmTried = true;
            try
            {
                if (Environment.OSVersion.Version.Build >= 22000)
                {
                    int pref = 2; // DWMWCP_ROUND
                    if (DwmSetWindowAttribute(Handle, 33, ref pref, 4) == 0)
                    {
                        dwmRounded = true;
                        try { int border = 0x00E6CCEE; DwmSetWindowAttribute(Handle, 34, ref border, 4); } catch { } // 淡樱粉描边
                    }
                }
            }
            catch { }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyDwmCorners(); }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW：无边框窗口加柔和系统投影
                return cp;
            }
        }

        // ================= 绘制 =================
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var gbase = e.Graphics;
            if (authPanel != null && authPanel.Visible)
            {
                gbase.SmoothingMode = SmoothingMode.AntiAlias; gbase.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                gbase.Clear(Hb.Paper);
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
                using (var sb = new SolidBrush(Color.FromArgb((int)(150 * (1f - pt)), 244, 143, 172)))
                {
                    for (int i = 0; i < 5; i++) { float sy = 130 + i * 88 + (float)Math.Sin(i * 1.7) * 18; float sx = (pageDir > 0 ? 268 : VW - 60) - dx * 1.6f - i * 26 * pageDir; g.FillEllipse(sb, sx, sy, 6 - i % 3, 6 - i % 3); if (i % 2 == 1) Hb.DrawStar4Straight(g, sx + 2, sy + 2, 3.4f, Color.FromArgb((int)(150 * (1f - pt)), 127, 184, 229)); }
                }
            }
            else
            {
                if (page=="overview") DrawOverview(g); else if (page=="frp") DrawTunnels(g); else if (page=="rooms") DrawRooms(g); else if (page=="music") DrawMusic(g); else if (page=="bili") DrawBili(g); else if (page=="profile") DrawProfile(g);
            }
            if (toast != "") { var r = new RectangleF((VW - 480) / 2f, VH - 66, 480, 36); Hb.CandyShadow(g, r, 18f, 3f); Hb.FillStrokeRound(g, Color.FromArgb(246, 74, 59, 85), Color.White, r, 18, 2f); Hb.Text(g, toast, Hb.Body(12.5f, FontStyle.Bold), Color.White, r, StringAlignment.Center, StringAlignment.Center); }
            gbase.ResetTransform();
            DrawWindowChrome(gbase);
        }

        void DrawAuthBackdrop(Graphics g)
        {
            int W = Math.Max(1, ClientSize.Width), H = Math.Max(1, ClientSize.Height);
            var full = new RectangleF(0, 0, W, H);
            // 1) 粉蓝天空渐变：樱粉晨雾 → 奶粉 → 薰衣草薄雾 → 天蓝
            using (var bg = new LinearGradientBrush(full, Color.FromArgb(255, 255, 226, 241), Color.FromArgb(255, 205, 233, 254), 30f))
            {
                bg.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(255, 255, 226, 241), Color.FromArgb(255, 255, 240, 249), Color.FromArgb(255, 244, 238, 255), Color.FromArgb(255, 223, 241, 255), Color.FromArgb(255, 203, 231, 253) },
                    Positions = new[] { 0f, 0.28f, 0.50f, 0.76f, 1f }
                };
                g.FillRectangle(bg, full);
            }
            // 2) 星云柔光：左上樱粉、右侧天蓝、底部薰衣草
            Hb.RadialGlow(g, new RectangleF(-W * 0.12f, -H * 0.22f, W * 0.70f, H * 0.86f), Color.FromArgb(120, 255, 170, 206), Color.FromArgb(0, 255, 170, 206));
            Hb.RadialGlow(g, new RectangleF(W * 0.58f, H * 0.02f, W * 0.62f, H * 0.92f), Color.FromArgb(120, 146, 204, 248), Color.FromArgb(0, 146, 204, 248));
            Hb.RadialGlow(g, new RectangleF(W * 0.20f, H * 0.60f, W * 0.60f, H * 0.52f), Color.FromArgb(72, 190, 168, 242), Color.FromArgb(0, 190, 168, 242));
            Hb.RadialGlow(g, new RectangleF(W * 0.36f, -H * 0.26f, W * 0.28f, H * 0.50f), Color.FromArgb(85, 255, 228, 170), Color.FromArgb(0, 255, 228, 170));

            // 3) 大朵软云（先淡蓝云影再白云，半透明不抢登录卡片）
            AuthCloud(g, 26, 46, 250, 108, 155);
            AuthCloud(g, 182, 28, 128, 58, 120);
            AuthCloud(g, 4, 406, 292, 128, 140);
            AuthCloud(g, 158, 372, 148, 74, 110);
            AuthCloud(g, -18, 678, 372, 154, 178);
            AuthCloud(g, 992, 58, 260, 114, 160);
            AuthCloud(g, 1132, 152, 156, 74, 120);
            AuthCloud(g, 1048, 346, 238, 106, 122);
            AuthCloud(g, 920, 672, 352, 148, 182);
            AuthCloud(g, 860, 730, 170, 76, 110);

            DrawDots(g);

            // 4) 飘动的花瓣与小星星（只在登录卡片之外可见）
            for (int i = 0; i < 22; i++)
            {
                float sp = 0.35f + (i % 4) * 0.17f;
                float x = ((i * 173 + animTick * sp * 0.55f) % 1420) - 40;
                float y = 50 + ((i * 137 + animTick * sp) % 714);
                float px = (float)(Math.Sin(animTick / 22.0 + i) * 20);
                int al = 110 + (i % 3) * 36;
                var sv = g.Save();
                g.TranslateTransform(x + px, y);
                g.RotateTransform((animTick * 1.2f + i * 37) % 360);
                switch (i % 5)
                {
                    case 0:
                        using (var b = new SolidBrush(Color.FromArgb(al, 255, 151, 190))) g.FillEllipse(b, -6.5f, -3.4f, 13, 6.8f);
                        break;
                    case 1:
                        using (var b = new SolidBrush(Color.FromArgb(al, 127, 184, 229))) g.FillEllipse(b, -6f, -3f, 12, 6f);
                        break;
                    case 2:
                        using (var b = new SolidBrush(Color.FromArgb(Math.Min(230, al + 50), 255, 255, 255))) g.FillEllipse(b, -5.5f, -2.8f, 11, 5.6f);
                        break;
                    case 3:
                        using (var b = new SolidBrush(Color.FromArgb(al, 188, 164, 244))) g.FillEllipse(b, -5f, -2.6f, 10, 5.2f);
                        break;
                    default:
                        g.RotateTransform(25);
                        Hb.DrawStar4Straight(g, 0, 0, 4.2f, Color.FromArgb(Math.Min(235, al + 70), 247, 190, 104));
                        break;
                }
                g.Restore(sv);
            }

            // 5) 边缘和纸胶带（粉 / 蓝 / 薰衣草）
            Hb.WashiTape(g, 62, 150, 98, 22, -35, Color.FromArgb(225, 255, 210, 228), Color.FromArgb(235, 255, 255, 255), 5);
            Hb.WashiTape(g, 1228, 250, 104, 22, 35, Color.FromArgb(225, 214, 237, 252), Color.FromArgb(235, 255, 255, 255), 5);
            Hb.WashiTape(g, 78, 600, 94, 21, -30, Color.FromArgb(220, 232, 220, 250), Color.FromArgb(230, 255, 255, 255), 5);

            // 5.5) 之前收集的二次元照片：左右两侧的手账拍立得（不挡登录卡片与底部音乐胶囊）
            DrawPolaroid(g, BgPhoto(9), 108, 462, 134, -6f, "ゆっくりでいいよ ♡", 0.5f, 0.2f, 2);
            DrawPolaroid(g, BgPhoto(1), 1070, 254, 158, 5f, "今日もかわいい♡", 0.5f, 0.2f, 1);
            DrawPolaroid(g, BgPhoto(5), 1150, 548, 140, -5f, "おつかれさま ♡", 0.5f, 0.18f, 0);
            Hb.DrawStar4Straight(g, 992, 166, 5.4f, Color.FromArgb(220, 247, 190, 104));
            Hb.DrawStar4Straight(g, 1236, 420, 4.6f, Color.FromArgb(210, 244, 143, 172));
            Hb.DrawStar4Straight(g, 191, 404, 4.2f, Color.FromArgb(210, 127, 184, 229));

            // 6) 左下：粉蓝渐变音符徽章 + 提示胶囊
            float bob = (float)Math.Sin(animTick / 16.0) * 3f;
            var badge = new RectangleF(128, 652 + bob, 60, 60);
            using (var sb = new SolidBrush(Color.FromArgb(26, 127, 184, 229))) g.FillEllipse(sb, badge.X - 6, badge.Y - 2 + 3, badge.Width + 12, badge.Height + 12);
            using (var sb = new SolidBrush(Color.FromArgb(56, 244, 143, 172))) g.FillEllipse(sb, badge.X, badge.Y + 4, badge.Width, badge.Height);
            using (var br = new LinearGradientBrush(new RectangleF(badge.X - 3, badge.Y - 3, badge.Width + 6, badge.Height + 6), Hb.Pink, Hb.Sky, 45f)) g.FillEllipse(br, badge.X - 3, badge.Y - 3, badge.Width + 6, badge.Height + 6);
            using (var pen = new Pen(Color.White, 2.4f)) g.DrawEllipse(pen, badge.X - 2.4f, badge.Y - 2.4f, badge.Width + 4.8f, badge.Height + 4.8f);
            Hb.DrawNoteIcon(g, badge.X + 33.5f, badge.Y + 36.5f, 1.55f, Color.White);
            using (var sb = new SolidBrush(Color.White)) { g.FillEllipse(sb, badge.X + 46, badge.Y + 2, 15, 15); Hb.DrawStar4Straight(g, badge.X + 53.5f, badge.Y + 9.5f, 4.6f, Hb.Honey); }
            var pill = new RectangleF(200, 668 + bob, 128, 30);
            using (var sb = new SolidBrush(Color.FromArgb(40, 244, 143, 172))) g.FillEllipse(sb, pill.X, pill.Y + 3, pill.Width, pill.Height);
            Hb.FillRound(g, Color.FromArgb(244, 255, 253, 255), pill, 15);
            using (var pen = new Pen(Hb.Pink, 1.3f) { DashPattern = new[] { 2f, 2f } }) using (var gp = Hb.Round(pill, 15)) g.DrawPath(pen, gp);
            Hb.Text(g, "岚桥电台 ♪", Hb.Body(13f, FontStyle.Bold), Hb.TextC, pill, StringAlignment.Center, StringAlignment.Center);
            Hb.DrawStar4Straight(g, pill.Right + 12, pill.Y + 4, 4.4f, Color.FromArgb(220, 127, 184, 229));
            Hb.DrawStar4Straight(g, pill.X - 10, pill.Bottom - 3, 3.2f, Color.FromArgb(210, 247, 201, 122));
        }

        void AuthCloud(Graphics g, float x, float y, float w, float h, int alpha)
        {
            // 淡蓝云影 + 柔白云体
            Hb.Cloud(g, new RectangleF(x - w * 0.02f, y + h * 0.10f, w * 1.04f, h), Color.FromArgb(alpha * 22 / 100, 164, 205, 245));
            Hb.Cloud(g, new RectangleF(x, y, w, h), Color.FromArgb(alpha, 255, 255, 255));
        }

        // ================= 以前收集的二次元照片：手账照片墙绘制件 =================
        Image BgPhoto(int i) { return photoPool != null && i >= 0 && i < photoPool.Length ? photoPool[i] : null; }

        /// <summary>拍立得照片：旋转的白边相纸 + 樱粉硬投影 + 和纸胶带 + 手写小字。所有尺寸随 w 自适应。</summary>
        void DrawPolaroid(Graphics g, Image img, float cx, float cy, float w, float rot, string caption, float fx = 0.5f, float fy = 0.22f, int tape = 0)
        {
            if (img == null || w <= 4f) return;
            float h = w * 1.34f, pad = Math.Max(4.5f, w * 0.048f), capBand = string.IsNullOrEmpty(caption) ? pad * 1.05f : Math.Max(16f, w * 0.16f), rad = Math.Max(6f, w * 0.065f);
            var state = g.Save();
            g.TranslateTransform(cx, cy); g.RotateTransform(rot);
            var frame = new RectangleF(-w / 2f, -h / 2f, w, h);
            Hb.CandyShadow(g, frame, rad, Math.Max(3f, w * 0.032f));
            Hb.FillRound(g, Color.FromArgb(255, 255, 250, 253), frame, rad);
            using (var pen = new Pen(Color.FromArgb(255, 245, 211, 226), Math.Max(1.2f, w * 0.011f))) using (var fp = Hb.Round(frame, rad)) g.DrawPath(pen, fp);
            var inner = new RectangleF(-(w - pad * 2f) / 2f, -h / 2f + pad, w - pad * 2f, h - pad * 2f - capBand);
            using (var gp = Hb.Round(inner, rad * 0.58f))
            {
                var st = g.Save(); g.SetClip(gp, CombineMode.Intersect);
                Hb.DrawCropped(g, img, inner, fx, fy);
                // 相纸内照片下缘淡粉白渐隐，与手账纸色融合
                using (var vb = new LinearGradientBrush(new RectangleF(inner.X, inner.Bottom - inner.Height * 0.18f, inner.Width, inner.Height * 0.18f + 1f), Color.FromArgb(0, 255, 247, 251), Color.FromArgb(42, 255, 247, 251), 90f))
                    g.FillRectangle(vb, inner.X, inner.Bottom - inner.Height * 0.18f, inner.Width, inner.Height * 0.18f + 1f);
                g.Restore(st);
            }
            if (!string.IsNullOrEmpty(caption))
            {
                float fs = Math.Max(8.2f, w * 0.070f);
                Hb.Text(g, caption, Hb.Title(fs), Hb.PinkText, new RectangleF(-w / 2f + 2f, h / 2f - capBand + 1f, w - 4f, capBand - 3f), StringAlignment.Center, StringAlignment.Center);
            }
            if (tape > 0)
            {
                float tw = w * 0.34f, th = Math.Max(10f, w * 0.095f);
                if (tape == 1) Hb.WashiTape(g, 0, -h / 2f + 1f, tw, th, -4f, Color.FromArgb(235, 255, 207, 225), Color.FromArgb(235, 255, 255, 255), 5);
                else if (tape == 2) Hb.WashiTape(g, 0, -h / 2f + 1f, tw, th, 3f, Color.FromArgb(228, 207, 235, 252), Color.FromArgb(235, 255, 255, 255), 5);
                else Hb.WashiTape(g, 0, -h / 2f + 1f, tw, th, -2f, Color.FromArgb(230, 232, 219, 250), Color.FromArgb(235, 255, 255, 255), 5);
            }
            g.Restore(state);
        }

        /// <summary>柔焦照片水印：大图低对比融进天空底色，只做氛围不抢文字。</summary>
        void DrawSoftPortrait(Graphics g, Image img, RectangleF dest, float alpha, float fx = 0.5f, float fy = 0.22f, float rad = 28f)
        {
            if (img == null) return;
            using (var gp = Hb.Round(dest, rad))
            {
                var st = g.Save(); g.SetClip(gp, CombineMode.Intersect);
                Hb.DrawCropped(g, img, dest, fx, fy);
                using (var wash = new SolidBrush(Color.FromArgb((int)(255f * (1f - alpha)), 255, 246, 251))) g.FillRectangle(wash, dest);
                g.Restore(st);
            }
            using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), Math.Max(2f, dest.Width * 0.012f))) using (var bp = Hb.Round(dest, rad)) g.DrawPath(pen, bp);
        }

        /// <summary>主界面背景照片墙：柔焦大写真 + 右下角拍立得双照片 + 花瓣星点。仅在 uiK 虚拟坐标内绘制，随窗口缩放。</summary>
        void DrawBackgroundPhotoWall(Graphics g)
        {
            if (photoPool == null || photoPool.Length == 0) return;
            float vw = VW, vh = VH, k = uiK > 0.05f ? uiK : 1f;
            var state = g.Save(); g.ScaleTransform(k, k);
            Hb.BodyK = 1.16f; Hb.TitleK = 1.05f;
            // 大幅写真：秋冬樱粉（右上淡入）/ 紫藤和服（左下淡入）
            DrawSoftPortrait(g, BgPhoto(4), new RectangleF(vw - 472, vh - 520, 336, 456), 0.30f, 0.5f, 0.22f, 34f);
            DrawSoftPortrait(g, BgPhoto(9), new RectangleF(262, vh - 392, 232, 316), 0.22f, 0.5f, 0.24f, 28f);
            // 左下角小花与星点（照片之间）
            Hb.DrawStar4Straight(g, vw - 320, vh - 448, 6.2f, Color.FromArgb(220, 247, 190, 104));
            Hb.DrawStar4Straight(g, vw - 42, vh - 392, 5.2f, Color.FromArgb(210, 244, 143, 172));
            Hb.DrawStar4Straight(g, vw - 300, vh - 46, 4.4f, Color.FromArgb(205, 127, 184, 229));
            Hb.DrawStar4Straight(g, 310, vh - 330, 4.8f, Color.FromArgb(205, 244, 143, 172));
            // 右下角拍立得双照片：白毛和服少女 + 蓝发和服少女
            DrawPolaroid(g, BgPhoto(6), vw - 253, vh - 110, 116, -6f, "おつかれさま ♡", 0.5f, 0.2f, 1);
            DrawPolaroid(g, BgPhoto(8), vw - 126, vh - 162, 136, 6f, "ゆっくりでいいよ ♪", 0.5f, 0.2f, 2);
            // 柔和花瓣（不抢眼）
            using (var petal = new SolidBrush(Color.FromArgb(135, 255, 190, 214)))
            {
                g.FillEllipse(petal, vw - 405, vh - 108, 11, 5.4f); g.FillEllipse(petal, vw - 448, vh - 70, 8, 4f); g.FillEllipse(petal, vw - 364, vh - 58, 7, 3.6f);
                g.FillEllipse(petal, 274, vh - 60, 8, 4f); g.FillEllipse(petal, 492, vh - 34, 7, 3.6f);
            }
            g.Restore(state);
        }

        /// <summary>概览空隧道时的「小云拍照角」：拍立得照片墙 + 三步引导便签 + 兔耳云朵，填满下方空白。</summary>
        void DrawEmptyOverviewGarden(Graphics g, float x, float y, float w, float h)
        {
            if (photoPool == null || photoPool.Length == 0 || w < 240f || h < 120f) return;
            // 右下角留给 DrawBackgroundPhotoWall 的照片；这里在左侧与中部构图
            float availW = w - 98f;
            float s = Math.Min(1.06f, Math.Min(availW / 780f, h / 380f));
            if (s < 0.79f)
            {
                // 小窗口（如 960×600）：紧凑版，照片 + 一条便签胶囊，保证文字可读
                float sm = Math.Max(0.55f, Math.Min(0.95f, h / 270f));
                float py = y + h * 0.56f;
                DrawPolaroid(g, BgPhoto(1), x + 74f * sm + 10, py, 130f * sm, -4f, "今日もかわいい♡", 0.5f, 0.2f, 1);
                DrawPolaroid(g, BgPhoto(5), x + 206f * sm + 10, py + 14f * sm, 116f * sm, 4f, "おつかれさま ♡", 0.5f, 0.18f, 2);
                DrawPolaroid(g, BgPhoto(2), x + 326f * sm + 10, py, 112f * sm, -2f, "がんばって！♪", 0.5f, 0.2f, 0);
                var tip = new RectangleF(x + 10, y + 4, Math.Min(w - 30, 470), 32);
                Hb.FillRound(g, Color.FromArgb(240, 255, 253, 255), tip, 16);
                using (var pen = new Pen(Hb.Pink, 1.4f) { DashPattern = new[] { 2.2f, 2.2f } }) using (var gp = Hb.Round(tip, 16)) g.DrawPath(pen, gp);
                Hb.Text(g, "☁ 去 play.fmjj.top 新建第一条隧道吧～ 小云在这里等你 ♪", Hb.Body(11.6f, FontStyle.Bold), Hb.TextC, tip, StringAlignment.Center, StringAlignment.Center);
                return;
            }
            var st = g.Save();
            g.TranslateTransform(x, y + 2f); g.ScaleTransform(s, s);
            // 1) 顶部手账小标签
            var pill = new RectangleF(2, 0, 248, 30);
            Hb.FillRound(g, Color.FromArgb(242, 255, 253, 255), pill, 15);
            using (var pen = new Pen(Color.FromArgb(220, 127, 184, 229), 1.4f) { DashPattern = new[] { 2.2f, 2.2f } }) using (var gp = Hb.Round(pill, 15)) g.DrawPath(pen, gp);
            Hb.DrawStar4Straight(g, 20, 15, 4.6f, Hb.Honey);
            Hb.Text(g, "小云的拍照角 · 今日もかわいい ♡", Hb.Body(11.5f, FontStyle.Bold), Hb.LavenderInk, new RectangleF(32, 0, 212, 30), StringAlignment.Near, StringAlignment.Center);
            // 2) 云朵兔兔趴底（在照片后面露出）
            Hb.Cloud(g, new RectangleF(6, 286, 214, 72), Color.FromArgb(205, 255, 255, 255));
            Hb.Cloud(g, new RectangleF(150, 306, 148, 52), Color.FromArgb(180, 255, 255, 255));
            Hb.DrawStar4Straight(g, 436, 314, 5.2f, Color.FromArgb(210, 244, 143, 172));
            Hb.DrawStar4Straight(g, 20, 262, 4.6f, Color.FromArgb(210, 247, 190, 104));
            // 3) 三张拍立得照片（粉和服 / 蓝发双饮 / 紫藤和服）
            DrawPolaroid(g, BgPhoto(1), 80, 212, 162, -4.5f, "今日もかわいい♡", 0.5f, 0.2f, 1);
            DrawPolaroid(g, BgPhoto(2), 362, 204, 148, -2f, "がんばって！♪", 0.5f, 0.2f, 0);
            DrawPolaroid(g, BgPhoto(5), 226, 230, 140, 4f, "おつかれさま ♡", 0.5f, 0.18f, 2);
            // 4) 手写贴纸小气泡（照片上方）
            var bubble = new RectangleF(92, 50, 174, 28);
            var gb = g.Save(); g.TranslateTransform(bubble.X + bubble.Width / 2f, bubble.Y + bubble.Height / 2f); g.RotateTransform(-3f);
            Hb.FillRound(g, Color.FromArgb(60, 244, 143, 172), new RectangleF(-bubble.Width / 2f, -bubble.Height / 2f + 4f, bubble.Width, bubble.Height), 14f);
            Hb.FillRound(g, Color.White, new RectangleF(-bubble.Width / 2f, -bubble.Height / 2f, bubble.Width, bubble.Height), 14f);
            Hb.Text(g, "今天也要元气满满 ♪", Hb.Title(12.2f), Hb.PinkInk, new RectangleF(-bubble.Width / 2f, -bubble.Height / 2f, bubble.Width, bubble.Height), StringAlignment.Center, StringAlignment.Center);
            g.Restore(gb);
            // 5) 三步引导便签卡（右侧）
            var note = new RectangleF(452, 42, 300, 210);
            var gs = g.Save(); g.TranslateTransform(note.X + note.Width / 2f, note.Y + note.Height / 2f); g.RotateTransform(1.3f);
            var local = new RectangleF(-note.Width / 2f, -note.Height / 2f, note.Width, note.Height);
            Hb.CardPanel(g, local, 22f, 4f);
            Hb.WashiTape(g, -48, -note.Height / 2f + 1f, 96, 18, -5f, Color.FromArgb(232, 255, 207, 225), Color.FromArgb(235, 255, 255, 255), 5);
            Hb.Text(g, "✦ 还没有隧道？", Hb.Body(11.2f, FontStyle.Bold), Hb.LavenderInk, new RectangleF(-note.Width / 2f + 20, -note.Height / 2f + 18, 220, 18));
            Hb.Text(g, "三步开启第一条隧道 ♪", Hb.Title(16.5f), Hb.PinkInk, new RectangleF(-note.Width / 2f + 20, -note.Height / 2f + 38, note.Width - 40, 26));
            string[] steps = { "打开 play.fmjj.top 登录手账星球", "到「我的 FRP 隧道」新建一条", "回到这里，点一下就能启动 ♪" };
            Color[] numCols = { Hb.Pink, Hb.Sky, Hb.Lavender };
            for (int i = 0; i < steps.Length; i++)
            {
                float sy = -note.Height / 2f + 76 + i * 30f;
                using (var b = new SolidBrush(Color.FromArgb(235, numCols[i]))) g.FillEllipse(b, -note.Width / 2f + 20, sy, 20, 20);
                Hb.Text(g, (i + 1).ToString(), Hb.Body(10.5f, FontStyle.Bold), Color.White, new RectangleF(-note.Width / 2f + 20, sy, 20, 20), StringAlignment.Center, StringAlignment.Center);
                Hb.Text(g, steps[i], Hb.Body(11.5f, FontStyle.Bold), Color.FromArgb(255, 78, 66, 102), new RectangleF(-note.Width / 2f + 48, sy - 1, note.Width - 66, 22), StringAlignment.Near, StringAlignment.Center);
            }
            using (var pen = new Pen(Color.FromArgb(225, 244, 200, 218), 1.3f) { DashPattern = new[] { 2.4f, 2.4f } }) g.DrawLine(pen, -note.Width / 2f + 20, note.Height / 2f - 44, note.Width / 2f - 20, note.Height / 2f - 44);
            Hb.Text(g, "小云会一直在这里等你哦 ♡", Hb.Body(11f, FontStyle.Bold), Hb.SkyInk, new RectangleF(-note.Width / 2f + 20, note.Height / 2f - 38, note.Width - 40, 22), StringAlignment.Center, StringAlignment.Center);
            Hb.DrawStar4Straight(g, note.Width / 2f - 22, -note.Height / 2f + 24, 5.4f, Hb.Honey);
            g.Restore(gs);
            // 6) 便签右上角：蓝发猫耳女仆圆头像贴纸 + 应援气泡
            var av = new RectangleF(704, 20, 68, 68);
            Hb.CandyShadow(g, av, 34f, 4f);
            using (var wb = new SolidBrush(Color.White)) g.FillEllipse(wb, av.X - 4, av.Y - 4, 76, 76);
            using (var br = Hb.PinkSkyBrush(new RectangleF(av.X - 3, av.Y - 3, 74, 74), 45f)) using (var pen = new Pen(br, 3f)) g.DrawEllipse(pen, av.X - 3, av.Y - 3, 74, 74);
            Hb.DrawCircleImage(g, BgPhoto(0), av, 0.5f, 0.18f);
            var cheer = new RectangleF(646, 5, 112, 24);
            Hb.FillRound(g, Color.White, cheer, 12);
            using (var pen = new Pen(Hb.Pink, 1.3f) { DashPattern = new[] { 2f, 2f } }) using (var gp = Hb.Round(cheer, 12)) g.DrawPath(pen, gp);
            Hb.Text(g, "がんばって ♪", Hb.Body(10.5f, FontStyle.Bold), Hb.PinkInk, cheer, StringAlignment.Center, StringAlignment.Center);
            g.Restore(st);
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

        /// <summary>主界面背景：只在窗口尺寸变化时重绘进 mainBg 缓存位图，拖拽/动画帧只做一次 blit。</summary>
        void DrawBackground(Graphics g)
        {
            int W = Math.Max(1, ClientSize.Width), H = Math.Max(1, ClientSize.Height);
            var full = new RectangleF(0, 0, W, H);
            // 1) 粉蓝天空渐变：樱粉纸底 → 奶粉 → 薰衣草 → 浅天蓝
            using (var bg = new LinearGradientBrush(full, Color.FromArgb(255, 255, 242, 250), Color.FromArgb(255, 216, 237, 254), 28f))
            {
                bg.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { Color.FromArgb(255, 255, 242, 250), Color.FromArgb(255, 255, 231, 243), Color.FromArgb(255, 245, 240, 255), Color.FromArgb(255, 229, 244, 255), Color.FromArgb(255, 216, 237, 254) },
                    Positions = new[] { 0f, 0.28f, 0.52f, 0.78f, 1f }
                };
                g.FillRectangle(bg, full);
            }
            // 2) 星云柔光团
            Hb.RadialGlow(g, new RectangleF(-W * 0.10f, -H * 0.20f, W * 0.60f, H * 0.86f), Color.FromArgb(94, 255, 186, 215), Color.FromArgb(0, 255, 186, 215));
            Hb.RadialGlow(g, new RectangleF(W * 0.56f, -H * 0.06f, W * 0.62f, H * 0.98f), Color.FromArgb(100, 157, 211, 248), Color.FromArgb(0, 157, 211, 248));
            Hb.RadialGlow(g, new RectangleF(W * 0.22f, H * 0.62f, W * 0.56f, H * 0.50f), Color.FromArgb(64, 196, 174, 244), Color.FromArgb(0, 196, 174, 244));

            // 3) 背景云朵与静态小星点（内容卡片都以不透明糖纸覆盖其上，这里只做氛围）
            AuthCloud(g, W * 0.545f, 68, W * 0.30f, H * 0.13f, 165);
            AuthCloud(g, W * 0.535f, 112, W * 0.12f, H * 0.07f, 130);
            AuthCloud(g, W * 0.775f, 54, W * 0.11f, H * 0.055f, 135);
            AuthCloud(g, W * 0.90f, H - 142, W * 0.16f, H * 0.115f, 168);
            AuthCloud(g, W * 0.26f, H - 126, W * 0.17f, H * 0.085f, 128);
            AuthCloud(g, W * 0.405f, H - 96, W * 0.10f, H * 0.058f, 140);
            AuthCloud(g, W * 0.60f, 226, W * 0.065f, H * 0.045f, 110);

            DrawDots(g);
            // 静态闪星（樱粉 / 天蓝 / 薰衣草 / 蜜糖金）
            Hb.DrawStar4Straight(g, W * 0.585f, 88, 5.2f, Color.FromArgb(210, 244, 143, 172));
            Hb.DrawStar4Straight(g, W * 0.905f, 92, 6.2f, Color.FromArgb(235, 247, 192, 106));
            Hb.DrawStar4Straight(g, W * 0.955f, 104, 3.0f, Color.FromArgb(220, 127, 184, 229));
            Hb.DrawStar4Straight(g, W * 0.968f, H - 34, 5.4f, Color.FromArgb(215, 238, 145, 178));
            Hb.DrawStar4Straight(g, W * 0.47f, H - 26, 4.2f, Color.FromArgb(205, 145, 178, 231));
            Hb.DrawStar4Straight(g, W * 0.865f, H - 62, 3.2f, Color.FromArgb(205, 127, 184, 229));
            Hb.DrawStar4Straight(g, W * 0.532f, H - 44, 2.8f, Color.FromArgb(215, 247, 190, 104));
            using (var b = new SolidBrush(Color.FromArgb(180, 255, 255, 255)))
            {
                g.FillEllipse(b, W * 0.572f, 100, 3.2f, 3.2f); g.FillEllipse(b, W * 0.922f, H - 58, 3.6f, 3.6f); g.FillEllipse(b, W * 0.345f, H - 40, 3f, 3f);
            }
            // 4) 之前收集的二次元照片：大幅柔焦写真 + 右下角拍立得照片墙
            DrawBackgroundPhotoWall(g);
        }

        void DrawDots(Graphics g)
        {
            int W = Math.Max(1, ClientSize.Width), H = Math.Max(1, ClientSize.Height);
            using (var pink = new SolidBrush(Color.FromArgb(62, 244, 143, 172)))
            using (var blue = new SolidBrush(Color.FromArgb(54, 127, 184, 229)))
            {
                int ix = 0;
                for (int x = 8; x < W; x += 22, ix++)
                {
                    int iy = 0;
                    for (int y = 64; y < H; y += 22, iy++)
                    {
                        if (((ix + iy) & 1) == 0) g.FillEllipse(pink, x, y, 1.8f, 1.8f);
                        else if (ix % 3 == 0) g.FillEllipse(blue, x + 1, y + 1, 1.5f, 1.5f);
                    }
                }
            }
        }

        void DrawTitlebar(Graphics g)
        {
            // 奶白 → 淡天蓝的半透明胶带标题条 + 粉蓝渐变虚线
            using (var tb = new LinearGradientBrush(new RectangleF(0, 0, Math.Max(1, VW), 58), Color.FromArgb(236, 255, 246, 252), Color.FromArgb(228, 238, 248, 255), 0f)) g.FillRectangle(tb, 0, 0, VW, 58);
            using (var br = Hb.PinkSkyBrush(new RectangleF(0, 57, Math.Max(1, VW), 2), 0f))
            using (var p = new Pen(br, 1.6f) { DashStyle = DashStyle.Dash }) g.DrawLine(p, 0, 58, VW, 58);
            Hb.DrawLogo(g, new RectangleF(20, 8, 42, 42));
            Hb.Text(g, "岚桥", Hb.Title(23f), Hb.TextC, new RectangleF(68, 9, 90, 30));
            Hb.Text(g, "手账星球 · LANQIAO HOME", Hb.Body(9.5f, FontStyle.Bold), Hb.SkyInk, new RectangleF(70, 37, 260, 16));
            Hb.DrawStar4Straight(g, 264, 45, 3.2f, Color.FromArgb(220, 247, 190, 104));

            // 右侧：自动登录徽章（粉→蓝柔光胶囊）+ 分隔虚线；窗口键由 DrawWindowChrome 负责
            var badge = new RectangleF(VW - 352, 13, 214, 32);
            using (var sb = new SolidBrush(Color.FromArgb(44, 244, 143, 172))) g.FillEllipse(sb, badge.X, badge.Y + 3, badge.Width, badge.Height);
            using (var br = new LinearGradientBrush(badge, Color.FromArgb(255, 255, 228, 239), Color.FromArgb(255, 220, 239, 254), 0f))
            using (var gp = Hb.Round(badge, 16)) g.FillPath(br, gp);
            Hb.StrokeRound(g, Color.White, badge, 16, 2f);
            string nick = user != null ? (user.nickname ?? "我") : "";
            Hb.Text(g, "♡ 已与网页版自动登录 · " + nick, Hb.Body(11f, FontStyle.Bold), Color.FromArgb(255, 156, 65, 101), badge, StringAlignment.Center, StringAlignment.Center);
            using (var p = new Pen(Color.FromArgb(110, 244, 143, 172), 1.3f) { DashStyle = DashStyle.Dash }) g.DrawLine(p, VW - 364, 13, VW - 364, 45);
        }

        void AddHit(string key, RectangleF r, Action a) { hits[key] = r; hitActions[key] = a; }
        readonly Dictionary<string, Action> hitActions = new Dictionary<string, Action>();

        void DrawSidebar(Graphics g)
        {
            var items = new[] { new[] { "overview", "◈", "概览" }, new[] { "frp", "◎", "我的 FRP 隧道" }, new[] { "rooms", "✿", "游戏房间" }, new[] { "music", "♪", "摸鱼电台" }, new[] { "bili", "▣", "追番 / B 站" }, new[] { "profile", "♡", "个人资料" } };
            Color[] tint = { Color.FromArgb(255, 255, 228, 239), Color.FromArgb(255, 220, 239, 254), Color.FromArgb(255, 240, 234, 255), Color.FromArgb(255, 255, 228, 239), Color.FromArgb(255, 220, 239, 254), Color.FromArgb(255, 240, 234, 255) };
            Color[] ink = { Hb.PinkInk, Hb.SkyInk, Hb.LavenderInk, Hb.PinkInk, Hb.SkyInk, Hb.LavenderInk };
            float y = 74; int idx = 0;
            foreach (var it in items)
            {
                var key = it[0]; var r = new RectangleF(28, y, 182, 42);
                bool on = page == key;
                if (on) Hb.GradientPill(g, r, 21f, false, true, 3.5f);
                else Hb.SoftPill(g, r, Color.FromArgb(246, 255, 255, 255), Hb.LinePink, 1.8f, true);
                if (on) { using (var b = new SolidBrush(Color.FromArgb(232, 255, 255, 255))) g.FillEllipse(b, 38, y + 10, 22, 22); }
                else { using (var b = new SolidBrush(tint[idx])) g.FillEllipse(b, 38, y + 10, 22, 22); }
                Hb.Text(g, it[1], Hb.Body(11f, FontStyle.Bold), on ? Hb.PinkInk : ink[idx], new RectangleF(38, y + 10, 22, 22), StringAlignment.Center, StringAlignment.Center);
                if (on) Hb.PillText(g, it[2], Hb.Body(13f, FontStyle.Bold), new RectangleF(68, y, 130, 42), Hb.TextC);
                else Hb.Text(g, it[2], Hb.Body(13f, FontStyle.Bold), Hb.TextC, new RectangleF(68, y, 130, 42), StringAlignment.Near, StringAlignment.Center);
                AddHit("nav:" + key, r, () => { if (page != key) { int a = Array.IndexOf(PageOrder, page), b = Array.IndexOf(PageOrder, key); pageDir = (b >= a) ? 1 : -1; page = key; pageAnimStart = Environment.TickCount; Invalidate(); } if (key == "rooms") _ = LoadRooms(); else if (key == "music") _ = LoadMusic(); else if (key == "bili") _ = LoadBili(); });
                y += 50; idx++;
            }

            // 流量检测卡：粉蓝渐变糖纸卡片（白描边 + 糖果投影）
            var tc = new RectangleF(28, y + 6, 182, 96);
            Hb.CandyShadow(g, tc, 22f, 4f);
            using (var tbr = new LinearGradientBrush(tc, Color.FromArgb(255, 255, 243, 250), Color.FromArgb(255, 234, 246, 255), 90f))
            using (var tp = Hb.Round(tc, 22f)) g.FillPath(tbr, tp);
            Hb.StrokeRound(g, Color.White, tc, 22f, 2f);
            Hb.Text(g, "◈ 流量检测", Hb.Title(13f), Hb.PinkInk, new RectangleF(42, y + 15, 140, 20));
            Hb.DrawStar4Straight(g, tc.Right - 24, tc.Y + 24, 5.6f, Hb.Honey);
            Color tcInk = Color.FromArgb(255, 84, 71, 108);
            Hb.Text(g, "今日上行  " + FmtBytes(traffic != null ? traffic.today_in : 0), Hb.Body(11f), tcInk, new RectangleF(42, y + 38, 164, 18));
            Hb.Text(g, "今日下行  " + FmtBytes(traffic != null ? traffic.today_out : 0), Hb.Body(11f), tcInk, new RectangleF(42, y + 56, 164, 18));
            Hb.Text(g, "在线映射  " + (traffic != null ? traffic.online : 0), Hb.Body(11f), tcInk, new RectangleF(42, y + 74, 164, 18));
            using (var b = new SolidBrush(Color.FromArgb(210, 127, 184, 229))) g.FillEllipse(b, tc.Right - 36, tc.Y + 46, 3.2f, 3.2f);
            using (var b = new SolidBrush(Color.FromArgb(210, 244, 143, 172))) { g.FillEllipse(b, tc.Right - 31, tc.Y + 56, 2.4f, 2.4f); g.FillEllipse(b, tc.Right - 40, tc.Y + 66, 2.4f, 2.4f); }

            if (VH >= 682f)   // 矮窗口（如 960×600）隐藏底部拍立得/便签，避免压住流量检测卡与音乐按钮
            {
            // 和纸胶带贴纸（樱粉斜纹）
            Hb.WashiTape(g, 51, VH - 80, 68, 18, -14, Color.FromArgb(236, 255, 214, 230), Color.FromArgb(236, 255, 255, 255), 5);
            // 便签：今日の予定（薰衣草 → 天蓝渐变便签）
            var note = new RectangleF(110, VH - 171, 104, 92);
            var gsNote = g.Save(); g.TranslateTransform(note.X + note.Width / 2, note.Y + note.Height / 2); g.RotateTransform(3);
            Hb.FillRound(g, Color.FromArgb(52, 244, 143, 172), new RectangleF(-52, -42, 104, 92), 13);
            using (var nbr = new LinearGradientBrush(new RectangleF(-52, -46, 104, 92), Color.FromArgb(255, 246, 240, 255), Color.FromArgb(255, 232, 244, 255), 90f))
            using (var np = Hb.Round(new RectangleF(-52, -46, 104, 92), 13f)) g.FillPath(nbr, np);
            Hb.StrokeRound(g, Color.White, new RectangleF(-52, -46, 104, 92), 13f, 2f);
            Hb.DrawStar4Straight(g, 35, -36, 4.2f, Color.FromArgb(225, 247, 190, 104));
            Hb.Text(g, "今日の予定", Hb.Title(12f), Hb.LavenderInk, new RectangleF(-44, -38, 84, 18));
            Hb.Text(g, "☑ 挂上隧道 ✓\n☐ 摸鱼听歌\n☐ 刷会儿 B 站\n☐ 早点睡", Hb.Body(10.5f), Color.FromArgb(255, 78, 66, 102), new RectangleF(-44, -19, 94, 70));
            g.Restore(gsNote);

            // 左下：二次元小头像 = 音乐按钮（点击放歌，有反馈）；粉蓝渐变圆环 + 糖果投影
            float mbob = musicPlaying ? (float)(Math.Sin(animTick / 9.0) * 3) : (float)(Math.Sin(animTick / 26.0) * 1.5);
            var avR = new RectangleF(24, VH - 94 + mbob, 66, 66);
            if (musicPlaying)
            {
                float ph = (animTick % 18) / 18f;
                using (var pen = new Pen(Color.FromArgb((int)(160 * (1 - ph)), 238, 126, 164), 2.2f)) g.DrawEllipse(pen, avR.X - 4 - ph * 9, avR.Y - 4 - ph * 9, avR.Width + 8 + ph * 18, avR.Height + 8 + ph * 18);
            }
            using (var sb = new SolidBrush(Color.FromArgb(26, 127, 184, 229))) g.FillEllipse(sb, avR.X - 5, avR.Y + 2, avR.Width + 10, avR.Height + 10);
            using (var sb = new SolidBrush(Color.FromArgb(56, 244, 143, 172))) g.FillEllipse(sb, avR.X - 4, avR.Y + 2, avR.Width + 8, avR.Height + 8);
            using (var wb = new SolidBrush(Color.White)) g.FillEllipse(wb, avR.X - 4, avR.Y - 4, avR.Width + 8, avR.Height + 8);
            using (var br = Hb.PinkSkyBrush(new RectangleF(avR.X - 3.5f, avR.Y - 3.5f, avR.Width + 7, avR.Height + 7), 45f))
            using (var pen = new Pen(br, 2.8f)) g.DrawEllipse(pen, avR.X - 3.5f, avR.Y - 3.5f, avR.Width + 7, avR.Height + 7);
            Hb.DrawCircleImage(g, igChibi2, avR, 0.5f, 0.12f);
            var nb = new RectangleF(avR.X + 46, avR.Y + 42, 26, 26);
            Hb.FillRound(g, Color.FromArgb(56, 244, 143, 172), new RectangleF(nb.X, nb.Y + 2, nb.Width, nb.Height), 13f);
            using (var nbr = new LinearGradientBrush(nb, Hb.PinkDeep, Hb.SkyDeep, 45f)) g.FillEllipse(nbr, nb);
            using (var pen = new Pen(Color.White, 1.8f)) g.DrawEllipse(pen, nb.X + 1f, nb.Y + 1f, nb.Width - 2f, nb.Height - 2f);
            Hb.DrawNoteIcon(g, nb.X + 13, nb.Y + 13, 0.66f, Color.White);
            string label = musicPlaying ? "换一首 ♪" : "点我放歌 ♪";
            var pill = new RectangleF(100, VH - 70 + mbob * 0.5f, 110, 30);
            using (var sb = new SolidBrush(Color.FromArgb(40, 244, 143, 172))) g.FillEllipse(sb, pill.X, pill.Y + 3, pill.Width, pill.Height);
            Hb.FillRound(g, Color.FromArgb(246, 255, 253, 255), pill, 15);
            using (var pen = new Pen(musicPlaying ? Hb.Sky : Hb.Pink, 1.3f) { DashPattern = new[] { 2f, 2f } }) using (var gp = Hb.Round(pill, 15)) g.DrawPath(pen, gp);
            Hb.Text(g, label, Hb.Body(12.5f, FontStyle.Bold), Hb.TextC, pill, StringAlignment.Center, StringAlignment.Center);
            AddHit("musicav", new RectangleF(18, VH - 104, 84, 84), () => { _ = PlayFromMascot(); });

            // 左下拍立得贴纸（白边 + 粉硬阴影 + 樱粉手写小字）
            var pol = new RectangleF(32, VH - 196, 64, 82);
            var gsPol = g.Save(); g.TranslateTransform(pol.X + 32, pol.Y + 41); g.RotateTransform(-5);
            Hb.FillRound(g, Color.FromArgb(52, 244, 143, 172), new RectangleF(-34, -38, 68, 84), 9);
            Hb.FillStrokeRound(g, Color.White, Hb.LinePink, new RectangleF(-34, -42, 68, 84), 9, 1.6f);
            var polImg = BgPhoto(7) ?? igChibi1;
            if (polImg != null) { Hb.FillRound(g, Hb.SoftSky2, new RectangleF(-29, -37, 58, 62), 5); Hb.DrawCropped(g, polImg, new RectangleF(-29, -37, 58, 62), 0.5f, 0.24f); } else Hb.FillRound(g, Hb.SoftPink, new RectangleF(-29, -37, 58, 62), 5);
            Hb.Text(g, "かわいい♡", Hb.Title(9f), Hb.PinkText, new RectangleF(-32, 26, 64, 12), StringAlignment.Center);
            g.Restore(gsPol);
            }
        }

        static string FmtBytes(long n) { if (n <= 0) return "0 B"; string[] u = { "B", "KB", "MB", "GB", "TB" }; double v = n; int i = 0; while (v >= 1024 && i < 4) { v /= 1024; i++; } return v.ToString("0.##") + " " + u[i]; }

        void DrawMainHeader(Graphics g, string h1, string sub)
        {
            Hb.Text(g, h1, Hb.Title(26f), Hb.TextC, new RectangleF(232, 68, 500, 34));
            Hb.Text(g, sub, Hb.Body(12f), Hb.Muted, new RectangleF(232, 102, 800, 20));
        }

        void DrawStatCard(Graphics g, RectangleF r, string label, string val, int accent = 0)
        {
            Color[] accents = { Hb.Pink, Hb.Sky, Hb.Lavender, Hb.Honey };
            Color ac = accents[((accent % accents.Length) + accents.Length) % accents.Length];
            Hb.CardPanel(g, r, 22f, 4f);
            // 右上角同色系柔光斑 + 四角星角标（不压文字）
            using (var gp = Hb.Round(r, 22f))
            {
                var st = g.Save();
                g.SetClip(gp, CombineMode.Intersect);
                using (var b = new SolidBrush(Color.FromArgb(56, ac))) g.FillEllipse(b, r.Right - 72, r.Y - 24, 98, 82);
                using (var b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillEllipse(b, r.Right - 48, r.Y - 12, 52, 48);
                g.Restore(st);
            }
            Hb.StrokeRound(g, Color.White, r, 22f, 2f);
            Hb.Text(g, label, Hb.Body(11f), Hb.Muted, new RectangleF(r.X + 16, r.Y + 10, r.Width - 54, 16));
            Hb.Text(g, val, Hb.Title(25f), Hb.TextC, new RectangleF(r.X + 16, r.Y + 28, r.Width - 30, 36));
            Hb.DrawStar4Straight(g, r.Right - 25, r.Y + 20, accent == 3 ? 6.6f : 6f, ac);
            using (var b = new SolidBrush(Color.FromArgb(200, 255, 255, 255))) g.FillEllipse(b, r.Right - 30, r.Y + 15, 2.2f, 2.2f);
        }
        string RuleText(TunRule t) { return t.type == "http" ? (t.domain ?? "") : ((t.remote_port > 0 ? (t.remote_port.ToString() + "/") : "") + (t.type ?? "").ToUpperInvariant()); }

        void DrawOverview(Graphics g)
        {
            DrawMainHeader(g, "你好，" + (user != null ? (user.nickname ?? "朋友") : "朋友"), "手账星球 · 内置 frpc 引擎，建完隧道点一下 ▶ 就能用，不用再下载 frp 文件");
            float cw = VW - 232 - 32;
            int tunCount = tunData.tunnels != null ? tunData.tunnels.Count : 0; int ruleCount = 0; foreach (var t in tunData.tunnels ?? new List<Tun>()) ruleCount += t.rules != null ? t.rules.Count : 0;
            long tr = traffic != null ? traffic.today_in + traffic.today_out : 0;
            float w = (cw - 3 * 12) / 4f;
            DrawStatCard(g, new RectangleF(232, 132, w, 70), "我的隧道", tunCount + " / 2", 0);
            DrawStatCard(g, new RectangleF(232 + (w + 12), 132, w, 70), "映射总数", ruleCount + " / 20", 1);
            DrawStatCard(g, new RectangleF(232 + 2 * (w + 12), 132, w, 70), "今日流量", FmtBytes(tr), 2);
            DrawStatCard(g, new RectangleF(232 + 3 * (w + 12), 132, w, 70), "状态", frp.Running ? "运行中" : "空闲", 3);
            Hb.Text(g, "我的 FRP 隧道", Hb.Title(19f), Hb.PinkInk, new RectangleF(232, 216, 300, 24));
            Hb.Text(g, "运行状态实时显示 · 点映射地址可复制 / 打开", Hb.Body(11f), Hb.Muted, new RectangleF(390, 222, 420, 18));
            float y = 246;
            if (tunData.tunnels == null || tunData.tunnels.Count == 0)
            {
                var emptyR = new RectangleF(232, y, cw, 90);
                Hb.CardPanel(g, emptyR, 22f, 4f);
                Hb.DrawStar4Straight(g, emptyR.X + 26, emptyR.Y + 28, 5.2f, Color.FromArgb(215, 244, 143, 172));
                Hb.Text(g, "还没有隧道～ 请到网页版「我的 FRP 隧道」新建一条，然后回到客户端一键启动。", Hb.Body(12.5f), Hb.Muted, new RectangleF(256, y + 32, 960, 24));
                // 下方空区：用以前收集的二次元照片布置「小云拍照角」+ 三步引导便签 + 兔耳云朵
                float gy = y + 106f, gh = Math.Max(0f, VH - gy - 22f);
                DrawEmptyOverviewGarden(g, 244f, gy, cw - 12f, gh);
                return;
            }
            foreach (var t in tunData.tunnels)
            {
                if (y > VH - 96) break;
                bool running = frp.Running && activeTun == t.id;
                var card = new RectangleF(232, y, cw, 132);
                Hb.CardPanel(g, card, 24f, 4f);
                // 运行中 = 柔和绿（状态语义色）；空闲 = 淡薰衣草
                using (var b = new SolidBrush(running ? Hb.Mint : Color.FromArgb(255, 198, 182, 219))) g.FillEllipse(b, card.X + 22, card.Y + 20, 9, 9);
                if (running) using (var pen = new Pen(Color.FromArgb(80, 47, 169, 140), 1.4f)) g.DrawEllipse(pen, card.X + 18, card.Y + 16, 17, 17);
                Hb.Text(g, t.name ?? "隧道", Hb.Title(18f), Hb.TextC, new RectangleF(card.X + 38, card.Y + 10, 220, 26));
                var tag = new RectangleF(card.X + 38 + 150, card.Y + 14, 92, 22);
                if (running) { Hb.FillRound(g, Hb.SoftMint, tag, 11); Hb.Text(g, "● 运行中", Hb.Body(10.5f, FontStyle.Bold), Hb.MintDeep, tag, StringAlignment.Center, StringAlignment.Center); }
                else { Hb.FillRound(g, Color.FromArgb(255, 241, 237, 251), tag, 11); Hb.Text(g, "已停止", Hb.Body(10.5f, FontStyle.Bold), Color.FromArgb(255, 118, 104, 144), tag, StringAlignment.Center, StringAlignment.Center); }
                Hb.Text(g, "内置 frpc v" + FrpEngine.FrpVersion + " · 配置自动生成（无需手动下载 frp）", Hb.Body(11f), Hb.Muted, new RectangleF(card.X + 38, card.Y + 36, 560, 18));
                float ry = card.Y + 58; int shown = 0;
                foreach (var ru in t.rules ?? new List<TunRule>())
                {
                    if (shown >= 2 || ry > card.Bottom - 22) break;
                    string rt = RuleText(ru);
                    bool http = ru.type == "http";
                    var chip = new RectangleF(card.X + 38, ry, 560, 24);
                    Hb.FillStrokeRound(g, Color.FromArgb(255, 252, 250, 254), http ? Hb.LineSky : Hb.LinePink, chip, 12, 1.1f);
                    var badge = new RectangleF(chip.X + 4, chip.Y + 4, 42, 16);
                    Hb.FillRound(g, http ? Hb.SoftSky : Hb.SoftPink, badge, 8);
                    Hb.Text(g, (ru.type ?? "").ToUpperInvariant(), Hb.Body(9f, FontStyle.Bold), http ? Hb.SkyInk : Hb.PinkInk, badge, StringAlignment.Center, StringAlignment.Center);
                    Hb.Text(g, rt + (http ? "  → 打开链接" : ""), Hb.Body(11.5f), http ? Hb.SkyInk : Hb.TextC, new RectangleF(chip.X + 52, chip.Y, 330, 24), StringAlignment.Near, StringAlignment.Center);
                    Hb.Text(g, http ? "复制 / 打开" : "复制", Hb.Body(10f, FontStyle.Bold), Hb.PinkInk, new RectangleF(chip.Right - 86, chip.Y, 80, 24), StringAlignment.Far, StringAlignment.Center);
                    if (http && !string.IsNullOrEmpty(ru.domain)) { var url = "https://" + ru.domain; AddHit("open:" + t.id + ":" + rt, new RectangleF(chip.X + 52, chip.Y, 300, 24), () => OpenWebUrl(url)); }
                    AddHit("copy:" + t.id + ":" + rt, new RectangleF(chip.Right - 90, chip.Y, 86, 24), () => CopyText(http ? ("https://" + ru.domain) : ((tunData.server ?? ServerConfig.Base) + ":" + ru.remote_port)));
                    ry += 27; shown++;
                }
                // 启动/停止按钮（全胶囊）：启动 = 樱粉→天蓝渐变；运行中停止 = 软粉描边胶囊
                var btn = new RectangleF(card.Right - 158, card.Y + 44, 136, 46);
                bool can = !busy && (running || frpExe != null || !string.IsNullOrEmpty(engineMsg) || true);
                if (running) { Hb.SoftPill(g, btn, Color.FromArgb(255, 255, 234, 242), Hb.Pink, 2f, true); Hb.Text(g, "■ 停止隧道", Hb.Title(17f), Hb.PinkInk, btn, StringAlignment.Center, StringAlignment.Center); }
                else { Hb.GradientPill(g, btn, btn.Height / 2f, false, true, 4f); Hb.PillText(g, "▶ 启动隧道", Hb.Title(17f), btn); }
                AddHit("toggle:" + t.id, btn, () => { if (running) { StopTunnel(); } else _ = StartTunnel(t); });
                Hb.Text(g, running ? "内置 frpc 运行中" : "自动准备 frpc · 就绪", Hb.Body(10.5f), running ? Hb.MintDeep : Hb.Muted, new RectangleF(card.Right - 166, card.Y + 96, 154, 16), StringAlignment.Center);
                // 日志
                Hb.Text(g, "日志 ▸ " + (logs.Count > 0 ? logs[logs.Count - 1] : (running ? "start proxy success" : (engineMsg != "" ? engineMsg : "已停止 · 点击 ▶ 启动（自动拉起内置 frpc）"))), Hb.Body(10.5f), running ? Hb.MintDeep : Hb.Muted, new RectangleF(card.X + 38, card.Y + 112, card.Width - 240, 16));
                y += 142;
            }
        }
        void DrawTunnels(Graphics g)
        {
            DrawMainHeader(g, "我的 FRP 隧道", "客户端内直接新建隧道 / 添加映射 / 删除，再一键 ▶ 启动内置 frpc（无需网页）");
            float cw = VW - 232 - 32;
            var nb = R(232 + cw - 150, 78, 150, 40);
            Hb.GradientPill(g, nb, 20f, false, true, 4f);
            Hb.PillText(g, "＋ 新建隧道", Hb.Body(14f, FontStyle.Bold), nb);
            AddHit("newtun", nb, CreateTunnelDialog);
            float y = 148;
            if (tunData.tunnels == null || tunData.tunnels.Count == 0)
            {
                var emptyR = new RectangleF(232, y, cw, 96);
                Hb.CardPanel(g, emptyR, 24f, 4f);
                Hb.DrawStar4Straight(g, emptyR.X + 26, emptyR.Y + 30, 5.2f, Color.FromArgb(215, 244, 143, 172));
                Hb.Text(g, "还没有隧道～ 点右上角「＋ 新建隧道」，或到网页版新建，然后在这里一键启动。", Hb.Body(14f), Hb.Muted, new RectangleF(256, y + 34, cw - 40, 26));
                float gy = emptyR.Bottom + 18f, gh = Math.Max(0f, VH - gy - 22f);
                DrawEmptyOverviewGarden(g, 244f, gy, cw - 12f, gh);
                return;
            }
            foreach (var t in tunData.tunnels)
            {
                bool running = frp.Running && activeTun == t.id;
                var card = new RectangleF(232, y, cw, 268);
                Hb.CardPanel(g, card, 26f, 5f);
                using (var b = new SolidBrush(running ? Hb.Mint : Color.FromArgb(255, 198, 182, 219))) g.FillEllipse(b, card.X + 24, card.Y + 42 + 5, 9, 9);
                Hb.Text(g, t.name ?? "隧道", Hb.Title(20f), Hb.TextC, new RectangleF(card.X + 40, card.Y + 12, 300, 28));
                Hb.Text(g, running ? "运行中 · 节点 " + (t.node ?? "主节点") : "已停止 · 点右侧 ▶ 启动，自动拉起内置 frpc", Hb.Body(12.5f), running ? Hb.MintDeep : Hb.Muted, new RectangleF(card.X + 40, card.Y + 42, cw - 480, 20));
                // 全胶囊按钮：启动 = 渐变大按钮；运行中停止 = 软粉描边
                var btn = new RectangleF(card.Right - 158, card.Y + 16, 136, 42);
                if (running) { Hb.SoftPill(g, btn, Color.FromArgb(255, 255, 234, 242), Hb.Pink, 2f, true); Hb.Text(g, "■ 停止", Hb.Title(16f), Hb.PinkInk, btn, StringAlignment.Center, StringAlignment.Center); }
                else { Hb.GradientPill(g, btn, btn.Height / 2f, false, true, 4f); Hb.PillText(g, "▶ 启动", Hb.Title(16f), btn); }
                AddHit("toggle2:" + t.id, btn, () => { if (running) StopTunnel(); else _ = StartTunnel(t); });
                var addrb = R(btn.X - 134, card.Y + 20, 122, 36);
                Hb.SoftPill(g, addrb, Color.FromArgb(255, 255, 234, 242), Hb.Pink, 1.8f, true);
                Hb.Text(g, "＋ 添加映射", Hb.Body(13f, FontStyle.Bold), Hb.PinkInk, addrb, StringAlignment.Center, StringAlignment.Center);
                AddHit("addrule:" + t.id, addrb, () => AddRuleDialog(t));
                var deltb = R(btn.X - 230, card.Y + 20, 86, 36);
                Hb.SoftPill(g, deltb, Color.White, Hb.LinePink, 1.6f, true);
                Hb.Text(g, "删除隧道", Hb.Body(12.5f, FontStyle.Bold), Hb.Muted, deltb, StringAlignment.Center, StringAlignment.Center);
                AddHit("deltun:" + t.id, deltb, () => DeleteTunnelDialog(t));
                float ry = card.Y + 70; int cnt = 0;
                var rules = t.rules ?? new List<TunRule>();
                if (rules.Count == 0) Hb.Text(g, "还没有映射～ 点「＋ 添加映射」加一条 HTTP / TCP / UDP 吧", Hb.Body(13f), Hb.Muted, new RectangleF(card.X + 22, ry + 6, cw - 50, 24));
                foreach (var ru in rules)
                {
                    if (ry > card.Y + 168) break;
                    bool http = ru.type == "http";
                    var chip = new RectangleF(card.X + 22, ry, cw - 200, 28);
                    Hb.FillStrokeRound(g, Color.FromArgb(255, 252, 250, 254), http ? Hb.LineSky : Hb.LinePink, chip, 14, 1.1f);
                    var badge = new RectangleF(chip.X + 5, chip.Y + 5, 48, 18);
                    Hb.FillRound(g, http ? Hb.SoftSky : Hb.SoftPink, badge, 9);
                    Hb.Text(g, (ru.type ?? "").ToUpperInvariant(), Hb.Body(10f, FontStyle.Bold), http ? Hb.SkyInk : Hb.PinkInk, badge, StringAlignment.Center, StringAlignment.Center);
                    Hb.Text(g, RuleText(ru), Hb.Body(13f), http ? Hb.SkyInk : Hb.TextC, new RectangleF(chip.X + 62, chip.Y, chip.Width - 180, 28), StringAlignment.Near, StringAlignment.Center);
                    var cpb = R(chip.Right - 112, chip.Y + 2, 54, 24);
                    Hb.FillRound(g, Hb.SoftSky2, cpb, 12); Hb.Text(g, "复制", Hb.Body(11.5f, FontStyle.Bold), Hb.SkyInk, cpb, StringAlignment.Center, StringAlignment.Center);
                    AddHit("copy2:" + t.id + ":" + RuleText(ru), cpb, () => CopyText(http ? ("https://" + ru.domain) : ((tunData.server ?? ServerConfig.Base) + ":" + ru.remote_port)));
                    var rmb = R(chip.Right - 52, chip.Y + 2, 50, 24); Hb.Text(g, "删除", Hb.Body(11.5f, FontStyle.Bold), Hb.Danger, rmb, StringAlignment.Center, StringAlignment.Center);
                    AddHit("delrule:" + t.id + ":" + (ru.id ?? RuleText(ru)), rmb, () => DeleteRuleDialog(t, ru));
                    ry += 32; cnt++;
                }
                var logRect = new RectangleF(card.X + 22, card.Y + 174, card.Width - 44, 80);
                Hb.FillStrokeRound(g, Color.FromArgb(255, 246, 248, 255), Hb.LineSky, logRect, 14f, 1.2f);
                using (var lb = new LinearGradientBrush(logRect, Color.FromArgb(255, 250, 244, 255), Color.FromArgb(255, 238, 248, 255), 0f)) using (var lp = Hb.Round(new RectangleF(logRect.X + 1.5f, logRect.Y + 1.5f, logRect.Width - 3, logRect.Height - 3), 13f)) g.FillPath(lb, lp);
                string lt = logs.Count > 0 ? string.Join("\n", logs.GetRange(Math.Max(0, logs.Count - 3), Math.Min(3, logs.Count))) : (running ? "start proxy success ..." : (engineMsg != "" ? engineMsg : "日志：已停止（点 ▶ 启动后这里显示内置 frpc 实时日志）"));
                Hb.Text(g, lt, new Font("Consolas", 10f), Color.FromArgb(255, 94, 82, 122), new RectangleF(logRect.X + 12, logRect.Y + 7, logRect.Width - 24, logRect.Height - 12), StringAlignment.Near, StringAlignment.Near, true);
                y += 280; if (y + 272 > VH) break;
            }
        }
        void DrawPlaceholder(Graphics g)
        {
            string title = page == "rooms" ? "游戏房间" : page == "music" ? "摸鱼电台" : page == "bili" ? "追番 / B 站" : "个人资料";
            DrawMainHeader(g, title, "该页面客户端版正在接入（当前先完成概览 + 我的 FRP 隧道）· 点下面按钮可先用网页版");
            var card = new RectangleF(232, 150, 1010, 200);
            Hb.CardPanel(g, card, 26f, 5f);
            Hb.Text(g, "「" + title + "」在网页版已经可用（与客户端同一账号，已自动登录）", Hb.Body(13f), Hb.TextC, new RectangleF(card.X + 24, card.Y + 24, 900, 24));
            var btn = new RectangleF(card.X + 24, card.Y + 70, 220, 46);
            Hb.GradientPill(g, btn, btn.Height / 2f, false, true, 4f);
            Hb.PillText(g, "在网页版打开 →", Hb.Title(16f), btn);
            AddHit("web:" + page, btn, async () => { await OpenWebLoggedIn("/"); });
            var btn2 = new RectangleF(card.X + 264, card.Y + 70, 220, 46);
            Hb.SoftPill(g, btn2, Color.FromArgb(255, 238, 248, 255), Hb.Sky, 1.8f, true);
            Hb.Text(g, "退出登录", Hb.Title(16f), Hb.SkyInk, btn2, StringAlignment.Center, StringAlignment.Center);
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
                float rad = r.Height / 2f;
                Color fill, border, ic;
                if (i == 2 && h) { fill = Hb.PinkDeep; border = Color.White; ic = Color.White; }
                else if (h) { fill = i == 2 ? Hb.SoftPink : Hb.SoftSky2; border = i == 1 ? Hb.Sky : Hb.Pink; ic = Hb.PinkInk; }
                else { fill = Color.FromArgb(242, 255, 253, 254); border = Hb.LinePink; ic = Hb.TextC; }
                Hb.FillRound(g, Color.FromArgb(h ? 46 : 26, 244, 143, 172), new RectangleF(r.X, r.Y + (h ? 2.4f : 1.8f), r.Width, r.Height), rad);
                Hb.FillStrokeRound(g, fill, border, r, rad, h ? 1.8f : 1.3f);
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
                if (!dwmTried) ApplyDwmCorners();
                if (dwmRounded) { var oldR = Region; Region = null; if (oldR != null) oldR.Dispose(); return; } // Win11：交给 DWM 抗锯齿圆角，避免 1-bit Region 锯齿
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
                    if (authPanel.Region != null) { try { authPanel.Region.Dispose(); } catch { } authPanel.Region = null; } // 不再用 1-bit Region 裁切：透明面板上直接抗锯齿绘制圆角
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
            // 点左下小头像 = 从随机关键词歌单里随机换一首（排除当前正在播的这首，避免总是同一首）
            await PlayRandomSong(true);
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
        bool PlayInApp(string url)
        {
            try
            {
                if (wmp == null)
                {
                    var t = Type.GetTypeFromProgID("WMPlayer.OCX");
                    if (t == null) throw new Exception("没有内置播放组件");
                    wmp = Activator.CreateInstance(t);
                }
                dynamic w = wmp;
                // WMP COM 切歌必须 stop + 清空 currentPlaylist，否则第二次设置 URL 可能仍停在上一首
                try { w.controls.stop(); } catch { }
                try { w.currentPlaylist.clear(); } catch { }
                try { w.settings.volume = 100; w.settings.autoStart = true; } catch { }
                w.URL = url;
                w.controls.play();
                return true;
            }
            catch
            {
                StopInApp();
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); Flash("内置播放组件不可用，已改用系统默认播放器播放"); return true; } catch { Flash("播放失败：没有可用的播放器"); return false; }
            }
        }
        void StopInApp()
        {
            try { if (wmp != null) { dynamic w = wmp; w.controls.stop(); } } catch { }
        }
        void StopMusic(bool notify = true)
        {
            playSeq++;
            StopInApp();
            musicPlaying = false; playingId = "";
            if (notify) Flash("已停止播放 ♪");
            Invalidate();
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
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            UpdateStyles();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    // ================= 数据契约 =================
    public class TunRule { public string type { get; set; } public string domain { get; set; } public int remote_port { get; set; } }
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
        UserDto user; string page = "overview"; string toast = ""; DateTime toastAt = DateTime.MinValue;
        TunList tunData = new TunList { tunnels = new List<Tun>() };
        TrafficDto traffic; bool busy; string engineMsg = "";
        readonly Dictionary<string, RectangleF> hits = new Dictionary<string, RectangleF>();
        readonly Timer timer = new Timer { Interval = 500 };
        Panel authPanel; TextBox emailBox, passBox, codeBox; Label authMsg; Button loginBtn;
        Image igHero, igRoom, igChibi1, igChibi2;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int wp, int lp);

        public HandbookForm()
        {
            Text = "岚桥 LANQIAO · 手账工作台";
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1280, 800); DoubleBuffered = true; BackColor = Hb.Paper; Font = Hb.Body(13f);
            LoadImages();
            frp.StateChanged += r => { InvokeIfNeeded(() => { if (!r) activeTun = null; Invalidate(); }); };
            frp.Log += l => { InvokeIfNeeded(() => { logs.Add(l); if (logs.Count > 60) logs.RemoveAt(0); Invalidate(); }); };
            BuildAuth();
            timer.Tick += (s, e) => { if (toast != "" && (DateTime.Now - toastAt).TotalSeconds > 3.2) { toast = ""; } Invalidate(); };
            timer.Start();
            AutoLogin.RegisterProtocol();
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
        void ShowMain() { authPanel.Visible = false; page = "overview"; Invalidate(); }

        void BuildAuth()
        {
            authPanel = new Panel { Size = new Size(600, 566), Location = new Point(340, 112), BackColor = Hb.Paper };
            using (var gp = Hb.Round(new RectangleF(0, 0, 600, 566), 28)) authPanel.Region = new System.Drawing.Region(gp);
            authPanel.Paint += (s, e) => { try { var gg = e.Graphics; gg.SmoothingMode = SmoothingMode.AntiAlias; gg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; gg.PixelOffsetMode = PixelOffsetMode.HighQuality; DrawAuthCard(gg); } catch (Exception ex) { try { e.Graphics.Clear(Hb.Paper); Hb.Text(e.Graphics, "登录界面绘制出错：" + ex.Message, Hb.Body(12f), Color.FromArgb(190, 60, 60), new RectangleF(20, 20, 560, 60)); } catch { } } };
            emailBox = MkBox(66, 230, 470); passBox = MkBox(66, 290, 320); passBox.UseSystemPasswordChar = true; codeBox = MkBox(66, 350, 470);
            emailBox.Enter += (s, e) => { authFocus = 0; authPanel.Invalidate(); }; passBox.Enter += (s, e) => { authFocus = 1; authPanel.Invalidate(); }; codeBox.Enter += (s, e) => { authFocus = 2; authPanel.Invalidate(); };
            emailBox.Leave += (s, e) => { authFocus = -1; authPanel.Invalidate(); }; passBox.Leave += (s, e) => { authFocus = -1; authPanel.Invalidate(); }; codeBox.Leave += (s, e) => { authFocus = -1; authPanel.Invalidate(); };
            authPanel.Controls.AddRange(new Control[] { emailBox, passBox, codeBox });
            passBox.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await DoLogin(); } };
            codeBox.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await DoCodeLogin(); } };
            authPanel.MouseClick += (s, e) =>
            {
                var p = new PointF(e.X, e.Y);
                if (R(48, 410, 322, 52).Contains(p)) _ = DoLogin();
                else if (R(386, 410, 166, 52).Contains(p)) _ = DoCodeLogin();
                else if (R(404, 278, 148, 48).Contains(p)) _ = SendLoginCode();
                else if (R(48, 482, 150, 24).Contains(p)) OpenWeb("/");
                else if (R(210, 482, 150, 24).Contains(p)) OpenWeb("/");
                else if (R(400, 482, 152, 24).Contains(p)) OpenWeb("/");
            };
            authPanel.MouseMove += (s, e) =>
            {
                var p = new PointF(e.X, e.Y);
                bool hit = R(48, 410, 322, 52).Contains(p) || R(386, 410, 166, 52).Contains(p) || R(404, 278, 148, 48).Contains(p) || R(48, 482, 504, 24).Contains(p);
                authPanel.Cursor = hit ? Cursors.Hand : Cursors.Default;
            };
            Controls.Add(authPanel);
        }
        int authFocus = -1;
        static RectangleF R(float x, float y, float w, float h) { return new RectangleF(x, y, w, h); }
        TextBox MkBox(int x, int y, int w)
        {
            return new TextBox { Location = new Point(x, y), Width = w, BorderStyle = BorderStyle.None, BackColor = Color.White, ForeColor = Hb.TextC, Font = Hb.Body(14f) };
        }
        void DrawAuthCard(Graphics g)
        {
            // 卡片整体：纸白底 + 1px 粉线（圆角由 Panel.Region 裁切）
            var cardR = new RectangleF(0.5f, 0.5f, 599, 565);
            using (var gp = Hb.Round(cardR, 28)) using (var pen = new Pen(Hb.LinePink, 1f)) g.DrawPath(pen, gp);
            var clip = g.Clip;
            using (var cardPath = Hb.Round(new RectangleF(0, 0, 600, 566), 28)) g.SetClip(cardPath, System.Drawing.Drawing2D.CombineMode.Intersect);
            // 顶部和纸胶带：246,-9,108,26 旋转 -4°，#FFE3EF 底 + 四条粉竖纹
            var st = g.Save(); g.TranslateTransform(300, 4); g.RotateTransform(-4);
            Hb.FillRound(g, Color.FromArgb(255, 227, 239), new RectangleF(-54, -14, 108, 26), 3);
            using (var bb = new SolidBrush(Color.FromArgb(255, 182, 209))) for (int k = -2; k <= 2; k++) g.FillRectangle(bb, k * 20 - 3, -14, 6, 26);
            g.Restore(st);
            // 左上：Logo + 字标
            Hb.DrawLogo(g, new RectangleF(48, 48, 56, 56));
            Hb.Text(g, "岚桥", Hb.Title(32f), Hb.TextC, new RectangleF(118, 45, 120, 44));
            using (var fEn = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel)) Hb.Text(g, "L A N Q I A O", fEn, Hb.MintDeep, new RectangleF(121, 92, 160, 18));
            Hb.Text(g, "手账工作台 · 与网页版同账号，登录后自动同步", Hb.Body(12f), Color.FromArgb(178, 74, 63, 69), new RectangleF(48, 132, 360, 22));
            // 右上叠贴组：拍立得 + 圆头像 + 幽幽
            var sp = g.Save(); g.TranslateTransform(499.5f, 104); g.RotateTransform(5);
            Hb.FillRound(g, Color.FromArgb(36, 74, 63, 69), new RectangleF(-50, -58, 105, 132), 6);
            Hb.FillRound(g, Color.White, new RectangleF(-52.5f, -66, 105, 132), 6);
            Hb.DrawCropped(g, igChibi1, new RectangleF(-43.5f, -57, 87, 91), 0.5f, 0.45f);
            Hb.Text(g, "今日もかわいい ♪", Hb.Body(9.5f, FontStyle.Bold), Color.FromArgb(184, 74, 122), new RectangleF(-48, 38, 96, 16), StringAlignment.Center);
            g.Restore(sp);
            using (var wb = new SolidBrush(Color.White)) g.FillEllipse(wb, 399, 113, 76, 76);
            using (var pen = new Pen(Hb.LinePink, 1.4f)) g.DrawEllipse(pen, 400.5f, 114.5f, 73, 73);
            Hb.DrawCircleImage(g, igChibi2, new RectangleF(406, 120, 62, 62), 0.5f, 0.12f);
            var so = g.Save(); g.TranslateTransform(533, 181); g.RotateTransform(-6); Hb.DrawOnpu(g, new RectangleF(-23, -27, 46, 54), true); g.Restore(so);
            // 输入框三行
            for (int k = 0; k < 3; k++)
            {
                float y = 218 + k * 60; float w = (k == 1) ? 344 : 504;
                Hb.FillStrokeRound(g, Color.White, k == 0 && authFocus == k ? Hb.Mint : (authFocus == k ? Hb.Mint : Hb.LinePink), new RectangleF(48, y, w, 48), 14, authFocus == k ? 1.6f : 1f);
            }
            // 发验证码按钮 404,278,148,48
            var send = R(404, 278, 148, 48);
            Hb.FillRound(g, Color.FromArgb(255, 227, 239), send, 14);
            Hb.Text(g, "发送验证码", Hb.Body(13f, FontStyle.Bold), Hb.MintDeep, send, StringAlignment.Center, StringAlignment.Center);
            // 主按钮「登录」48,410,322,52 R18 #FF76A8
            var lb = R(48, 410, 322, 52);
            Hb.FillRound(g, Color.FromArgb(60, 247, 96, 154), new RectangleF(lb.X, lb.Y + 4, lb.Width, lb.Height), 18);
            Hb.FillRound(g, Color.FromArgb(255, 118, 168), lb, 18);
            Hb.Text(g, "登 录", Hb.Body(16f, FontStyle.Bold), Color.White, lb, StringAlignment.Center, StringAlignment.Center);
            // 次按钮「验证码登录」386,410,166,52 R18 #FFE3EF
            var cb = R(386, 410, 166, 52);
            Hb.FillRound(g, Color.FromArgb(255, 227, 239), cb, 18);
            Hb.Text(g, "验证码登录", Hb.Body(14f, FontStyle.Bold), Hb.MintDeep, cb, StringAlignment.Center, StringAlignment.Center);
            // 底部链接
            Hb.Text(g, "注册账号", Hb.Body(11f, FontStyle.Bold), Hb.MintDeep, R(48, 482, 150, 22));
            Hb.Text(g, "忘记密码？", Hb.Body(11f, FontStyle.Bold), Hb.MintDeep, R(210, 482, 150, 22));
            Hb.Text(g, "打开网页版 →", Hb.Body(11f, FontStyle.Bold), Hb.MintDeep, R(400, 482, 152, 22), StringAlignment.Far);
            // 提示条 48,522,504,24 R12 #F3CF85 25%
            var tip = R(48, 522, 504, 24);
            string tmsg = (toast != "" && (DateTime.Now - toastAt).TotalSeconds <= 5) ? toast : "内置 frpc 引擎 · 自动登录已就绪 · 幽幽在右上陪你 ♪";
            if (tmsg.Length > 40) tmsg = tmsg.Substring(0, 40) + "…";
            bool ok = tmsg.Contains("已发送");
            Hb.FillRound(g, ok ? Color.FromArgb(60, 47, 211, 154) : Color.FromArgb(64, 243, 207, 133), tip, 12);
            Hb.Text(g, tmsg, Hb.Body(10.5f), ok ? Hb.MintDeep : Hb.TextC, tip, StringAlignment.Center, StringAlignment.Center);
            g.Clip = clip;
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
            busy = true; loginBtn.Enabled = false; loginBtn.Text = "登录中…";
            try
            {
                var r = await api.PostAsync<AuthResp>("/api/auth/login", new { email = em, password = pw });
                api.Token = r.token; AutoLogin.SaveToken(r.token); user = r.user; ShowMain(); await LoadData();
            }
            catch (Exception ex) { authPanel.Visible = true; authPanel.BringToFront(); Flash("登录失败：" + ex.Message); }
            finally { busy = false; loginBtn.Enabled = true; loginBtn.Text = "登 录"; }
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
            if (busy) return; busy = true; loginBtn.Enabled = false;
            try { var r = await api.PostAsync<AuthResp>("/api/auth/login-code", new { email = em, code = cd }); api.Token = r.token; AutoLogin.SaveToken(r.token); user = r.user; ShowMain(); await LoadData(); }
            catch (Exception ex) { Flash("登录失败：" + ex.Message); }
            finally { busy = false; loginBtn.Enabled = true; }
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
            if (authPanel != null && authPanel.Visible) { DrawAuthBackdrop(e.Graphics); return; }
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            hits.Clear();
            DrawBackground(g);
            DrawTitlebar(g);
            DrawSidebar(g);
            if (page=="overview") DrawOverview(g); else if (page=="frp") DrawTunnels(g); else if (page=="rooms") DrawRooms(g); else if (page=="music") DrawMusic(g); else if (page=="bili") DrawBili(g); else if (page=="profile") DrawProfile(g);
            if (toast != "") { var r = new RectangleF(400, 740, 480, 36); Hb.FillStrokeRound(g, Color.FromArgb(240, 74, 63, 69), Color.White, r, 18, 1.5f); Hb.Text(g, toast, Hb.Body(12.5f), Color.White, r, StringAlignment.Center, StringAlignment.Center); }
        }

        void DrawAuthBackdrop(Graphics g)
        {
            using (var b = new LinearGradientBrush(ClientRectangle, Color.FromArgb(255, 240, 246), Color.FromArgb(231, 250, 242), 25f)) g.FillRectangle(b, ClientRectangle);
            if (igRoom != null) { using (var attr = new System.Drawing.Imaging.ImageAttributes()) { attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.55f }); g.DrawImage(igRoom, new Rectangle(0, 0, 760, 800), 0, 0, igRoom.Width, igRoom.Height, GraphicsUnit.Pixel, attr); } }
            if (igHero != null) { using (var attr = new System.Drawing.Imaging.ImageAttributes()) { attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.55f }); g.DrawImage(igHero, new Rectangle(520, 0, 760, 800), 0, 0, igHero.Width, igHero.Height, GraphicsUnit.Pixel, attr); } }
            using (var wb = new LinearGradientBrush(ClientRectangle, Color.FromArgb(170, 255, 253, 247), Color.FromArgb(120, 255, 253, 247), 90f)) g.FillRectangle(wb, ClientRectangle);
            DrawDots(g);
            // 飘浮小贴纸
            Hb.DrawOnpu(g, new RectangleF(118, 628, 70, 84), true);
            Hb.Text(g, "幽幽：点我点歌 ♪", Hb.Title(13f), Color.FromArgb(184, 74, 122), new RectangleF(196, 660, 140, 24));
            using (var bb = new SolidBrush(Color.FromArgb(48, 255, 158, 196))) { g.FillEllipse(bb, 980, 130, 46, 46); g.FillEllipse(bb, 1100, 640, 30, 30); g.FillEllipse(bb, 90, 120, 26, 26); }
        }

        void DrawBackground(Graphics g)
        {
            g.Clear(Hb.Paper);
            // 右侧人物（柔化）
            if (igHero != null)
            {
                var dest = new RectangleF(690, 56, 590, 744);
                using (var attr = new System.Drawing.Imaging.ImageAttributes()) { attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.84f }); g.DrawImage(igHero, Rectangle.Round(dest), 0, 0, igHero.Width, igHero.Height, GraphicsUnit.Pixel, attr); }
                using (var lb = new LinearGradientBrush(new RectangleF(680, 56, 120, 744), Hb.Paper, Color.FromArgb(0, 255, 253, 247), 0f)) { g.SetClip(new RectangleF(680, 56, 120, 744)); g.FillRectangle(lb, 680, 56, 120, 744); g.ResetClip(); }
            }
            if (igRoom != null)
            {
                var dest = new RectangleF(0, 56, 560, 744);
                using (var attr = new System.Drawing.Imaging.ImageAttributes()) { attr.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.50f }); g.DrawImage(igRoom, Rectangle.Round(dest), 0, 0, igRoom.Width, igRoom.Height, GraphicsUnit.Pixel, attr); }
                using (var lb = new LinearGradientBrush(new RectangleF(300, 56, 262, 744), Color.FromArgb(0, 255, 253, 247), Hb.Paper, 0f)) { g.SetClip(new RectangleF(300, 56, 262, 744)); g.FillRectangle(lb, 300, 56, 262, 744); g.ResetClip(); }
            }
            DrawDots(g);
            // 云朵（淡）
            using (var b = new SolidBrush(Color.FromArgb(56, 255, 255, 255))) { g.FillEllipse(b, 200, 120, 92, 34); g.FillEllipse(b, 224, 100, 44, 40); g.FillEllipse(b, 960, 70, 70, 26); g.FillEllipse(b, 978, 54, 32, 30); }
        }
        void DrawDots(Graphics g)
        {
            using (var p = new Pen(Color.FromArgb(50, 255, 180, 205), 1f))
                for (int x = 8; x < ClientSize.Width; x += 22) for (int y = 64; y < ClientSize.Height; y += 22) g.DrawEllipse(p, x, y, 1.6f, 1.6f);
        }

        void DrawTitlebar(Graphics g)
        {
            using (var b = new SolidBrush(Color.FromArgb(235, 255, 253, 247))) g.FillRectangle(b, 0, 0, ClientSize.Width, 58);
            using (var p = new Pen(Color.FromArgb(160, 255, 158, 196), 1.5f) { DashStyle = DashStyle.Dash }) g.DrawLine(p, 0, 58, ClientSize.Width, 58);
            Hb.DrawLogo(g, new RectangleF(20, 9, 40, 40));
            Hb.Text(g, "岚桥", Hb.Title(23f), Hb.TextC, new RectangleF(68, 10, 90, 30));
            Hb.Text(g, "LANQIAO PLAY · 手账工作台", Hb.Body(9.5f), Color.FromArgb(184, 169, 178), new RectangleF(70, 38, 220, 16));
            // 右侧：自动登录徽章 + 用户 + 窗口键
            var badge = new RectangleF(940, 14, 210, 30); Hb.FillStrokeRound(g, Color.FromArgb(255, 243, 221), Color.FromArgb(243, 207, 133), badge, 15, 1.4f);
            Hb.Text(g, "♡ 已与网页版自动登录 · " + (user != null ? (user.nickname ?? "我") : ""), Hb.Body(11f, FontStyle.Bold), Color.FromArgb(138, 106, 31), badge, StringAlignment.Center, StringAlignment.Center);
            using (var p = new Pen(Color.FromArgb(60, 74, 63, 69), 1.2f) { DashStyle = DashStyle.Dash }) g.DrawLine(p, 900, 12, 900, 46);
            AddHit("min", new RectangleF(1180, 14, 30, 30), () => WindowState = FormWindowState.Minimized);
            AddHit("close", new RectangleF(1218, 14, 30, 30), () => Close());
            Hb.FillStrokeRound(g, Color.White, Color.FromArgb(43, 26, 22, 22), new RectangleF(1180, 14, 30, 30), 9, 1.4f); Hb.Text(g, "—", Hb.Body(13f, FontStyle.Bold), Hb.TextC, new RectangleF(1180, 14, 30, 30), StringAlignment.Center, StringAlignment.Center);
            Hb.FillStrokeRound(g, Color.White, Color.FromArgb(43, 26, 22, 22), new RectangleF(1218, 14, 30, 30), 9, 1.4f); Hb.Text(g, "✕", Hb.Body(12f, FontStyle.Bold), Hb.TextC, new RectangleF(1218, 14, 30, 30), StringAlignment.Center, StringAlignment.Center);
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
                AddHit("nav:" + key, r, () => { page = key; Invalidate(); if (key == "rooms") _ = LoadRooms(); else if (key == "music") _ = LoadMusic(); else if (key == "bili") _ = LoadBili(); });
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
            var tape = new RectangleF(20, 712, 62, 15);
            g.TranslateTransform(tape.X + tape.Width / 2, tape.Y + tape.Height / 2); g.RotateTransform(-14);
            for (int i = -3; i < 4; i++) { using (var b = new SolidBrush(i % 2 == 0 ? Color.FromArgb(255, 182, 209) : Color.White)) g.FillRectangle(b, i * 10, -8, 10, 16); }
            g.ResetTransform();
            // 便签：今日の予定
            var note = new RectangleF(110, 636, 104, 92);
            g.TranslateTransform(note.X + note.Width / 2, note.Y + note.Height / 2); g.RotateTransform(3);
            Hb.FillStrokeRound(g, Color.FromArgb(255, 246, 216), Hb.Yellow, new RectangleF(-52, -46, 104, 92), 3, 1.5f);
            Hb.Text(g, "今日の予定", Hb.Title(12f), Color.FromArgb(183, 121, 31), new RectangleF(-46, -40, 92, 18));
            Hb.Text(g, "☑ 挂上隧道 ✓\n☐ 摸鱼听歌\n☐ 刷会儿 B 站\n☐ 早点睡", Hb.Body(10.5f), Color.FromArgb(138, 106, 31), new RectangleF(-46, -20, 96, 72));
            g.ResetTransform();
            // 幽幽 ONPU（左下）
            Hb.DrawOnpu(g, new RectangleF(24, 726, 56, 66), frp.Running);
            Hb.Text(g, "幽幽 · 点我点歌 ♪", Hb.Title(10.5f), Color.FromArgb(184, 74, 122), new RectangleF(76, 770, 130, 18));
            AddHit("onpu", new RectangleF(24, 720, 60, 72), () => { page = "music"; Invalidate(); });
            // 左下拍立得贴纸（用 chibi 图如果可用）
            var pol = new RectangleF(32, 604, 64, 82);
            g.TranslateTransform(pol.X + 32, pol.Y + 41); g.RotateTransform(-5);
            Hb.FillRound(g, Color.White, new RectangleF(-34, -42, 68, 84), 6);
            if (igChibi1 != null) { using (var tb = new TextureBrush(igChibi1)) { g.SetClip(new RectangleF(-29, -37, 58, 62)); g.FillRectangle(tb, -29, -37, 58, 62); g.ResetClip(); } } else Hb.FillRound(g, Hb.SoftPink, new RectangleF(-29, -37, 58, 62), 4);
            Hb.Text(g, "今日も元気 ♪", Hb.Title(9f), Color.FromArgb(184, 74, 122), new RectangleF(-32, 26, 64, 12), StringAlignment.Center);
            g.ResetTransform();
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
            int tunCount = tunData.tunnels != null ? tunData.tunnels.Count : 0; int ruleCount = 0; foreach (var t in tunData.tunnels ?? new List<Tun>()) ruleCount += t.rules != null ? t.rules.Count : 0;
            long tr = traffic != null ? traffic.today_in + traffic.today_out : 0;
            float w = (1010 - 3 * 12) / 4f;
            DrawStatCard(g, new RectangleF(232, 132, w, 70), "我的隧道", tunCount + " / 2");
            DrawStatCard(g, new RectangleF(232 + (w + 12), 132, w, 70), "映射总数", ruleCount + " / 20");
            DrawStatCard(g, new RectangleF(232 + 2 * (w + 12), 132, w, 70), "今日流量", FmtBytes(tr));
            DrawStatCard(g, new RectangleF(232 + 3 * (w + 12), 132, w, 70), "状态", frp.Running ? "运行中" : "空闲");
            Hb.Text(g, "我的 FRP 隧道", Hb.Title(19f), Hb.MintDeep, new RectangleF(232, 216, 300, 24));
            Hb.Text(g, "运行状态实时显示 · 点映射地址可复制 / 打开", Hb.Body(11f), Hb.Muted, new RectangleF(390, 222, 420, 18));
            float y = 246;
            if (tunData.tunnels == null || tunData.tunnels.Count == 0)
            {
                Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), new RectangleF(232, y, 1010, 90), 16, 1.5f);
                Hb.Text(g, "还没有隧道～ 请到网页版「我的 FRP 隧道」新建一条，然后回到客户端一键启动。", Hb.Body(12.5f), Hb.Muted, new RectangleF(256, y + 32, 960, 24));
                return;
            }
            foreach (var t in tunData.tunnels)
            {
                if (y > 700) break;
                bool running = frp.Running && activeTun == t.id;
                var card = new RectangleF(232, y, 1010, 132);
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
            DrawMainHeader(g, "我的 FRP 隧道", "内置 frpc 引擎 · ▶ 一键启动 / ■ 停止 · 日志实时显示 · 不用自己下载 frp 文件");
            float y = 140; if (tunData.tunnels == null || tunData.tunnels.Count == 0) { Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), new RectangleF(232, 140, 1010, 90), 16, 1.5f); Hb.Text(g, "还没有隧道～ 到网页版新建一条，再回来这里一键启动。", Hb.Body(13f), Hb.Muted, new RectangleF(256, 172, 900, 24)); return; }
            foreach (var t in tunData.tunnels)
            {
                bool running = frp.Running && activeTun == t.id;
                var card = new RectangleF(232, y, 1010, 260);
                Hb.Shadow(g, card, 16, Color.FromArgb(255, 246, 225, 234), 4, 4); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), card, 16, 1.5f);
                Hb.Text(g, t.name ?? "隧道", Hb.Title(19f), Hb.InkDeep, new RectangleF(card.X + 20, card.Y + 12, 240, 26));
                Hb.Text(g, running ? "● 运行中 · 节点 " + (t.node ?? "主节点") : "已停止 · 点击右侧 ▶ 启动，自动拉起内置 frpc", Hb.Body(11f), running ? Hb.MintDeep : Hb.Muted, new RectangleF(card.X + 20, card.Y + 40, 640, 18));
                var btn = new RectangleF(card.Right - 158, card.Y + 18, 136, 42);
                if (running) Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, btn, 14, 2f); else Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, btn, 14, 2f);
                Hb.Text(g, running ? "■ 停止" : "▶ 启动", Hb.Title(16f), Color.White, btn, StringAlignment.Center, StringAlignment.Center);
                AddHit("toggle2:" + t.id, btn, () => { if (running) StopTunnel(); else _ = StartTunnel(t); });
                float ry = card.Y + 66;
                foreach (var ru in t.rules ?? new List<TunRule>())
                {
                    if (ry > card.Y + 150) break;
                    var chip = new RectangleF(card.X + 20, ry, 660, 24); Hb.FillStrokeRound(g, Color.FromArgb(250, 253, 252), Color.FromArgb(227, 240, 234), chip, 8, 1f);
                    Hb.FillRound(g, ru.type == "http" ? Hb.Mint : Color.FromArgb(124, 140, 255), new RectangleF(chip.X + 4, chip.Y + 4, 42, 16), 5);
                    Hb.Text(g, (ru.type ?? "").ToUpperInvariant(), Hb.Body(9f, FontStyle.Bold), Color.White, new RectangleF(chip.X + 4, chip.Y + 4, 42, 16), StringAlignment.Center, StringAlignment.Center);
                    Hb.Text(g, RuleText(ru), Hb.Body(11.5f), Hb.MintDeep, new RectangleF(chip.X + 52, chip.Y, 420, 24), StringAlignment.Near, StringAlignment.Center);
                    AddHit("copy2:" + t.id + ":" + RuleText(ru), new RectangleF(chip.Right - 90, chip.Y, 86, 24), () => CopyText(ru.type == "http" ? ("https://" + ru.domain) : ((tunData.server ?? ServerConfig.Base) + ":" + ru.remote_port)));
                    Hb.Text(g, "复制", Hb.Body(10f, FontStyle.Bold), Hb.PinkDeep, new RectangleF(chip.Right - 86, chip.Y, 80, 24), StringAlignment.Far, StringAlignment.Center);
                    ry += 27;
                }
                // 日志区
                var logRect = new RectangleF(card.X + 20, card.Y + 158, card.Width - 40, 88);
                Hb.FillRound(g, Color.FromArgb(246, 250, 248), logRect, 10);
                string lt = logs.Count > 0 ? string.Join("\n", logs.GetRange(Math.Max(0, logs.Count - 5), Math.Min(5, logs.Count))) : (running ? "start proxy success ..." : (engineMsg != "" ? engineMsg : "日志：已停止"));
                Hb.Text(g, lt, new Font("Consolas", 9.5f), Color.FromArgb(90, 110, 100), new RectangleF(logRect.X + 10, logRect.Y + 6, logRect.Width - 20, logRect.Height - 10), StringAlignment.Near, StringAlignment.Near, true);
                y += 272; if (y > 560) break;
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
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (authPanel != null && authPanel.Visible) return;
            if (e.Y < 58) { try { ReleaseCapture(); SendMessage(Handle, 0xA1, 0x2, 0); } catch { } return; }
            var p = new PointF(e.X, e.Y);
            foreach (var kv in hits)
            {
                if (kv.Value.Contains(p))
                {
                    Action a; if (hitActions.TryGetValue(kv.Key, out a)) { try { a(); } catch { } }
                    return;
                }
            }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = Cursors.Default;
            if (authPanel != null && authPanel.Visible) return;
            var p = new PointF(e.X, e.Y);
            foreach (var kv in hits) if (kv.Value.Contains(p)) { Cursor = Cursors.Hand; break; }
            if (page == "overview" || page == "frp")
                foreach (var t in tunData.tunnels ?? new List<Tun>()) foreach (var ru in t.rules ?? new List<TunRule>()) if (ru.type == "http" && !string.IsNullOrEmpty(ru.domain)) { }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { try { timer.Dispose(); frp.Dispose(); } catch { } }
            base.Dispose(disposing);
        }
    }
}

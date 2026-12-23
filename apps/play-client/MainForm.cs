using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    /// <summary>岚桥联机 · 原生 WinForms 客户端（圆角自绘 UI，无 WebView2；常驻内存约 40 MB）。</summary>
    public class MainForm : Form
    {
        static Color Forest { get { return UiTheme.Forest; } }
        static Color Green { get { return UiTheme.Green; } }
        static Color GreenDark { get { return UiTheme.GreenDark; } }
        static Color Lime { get { return UiTheme.Lime; } }
        static Color Paper { get { return UiTheme.Paper; } }
        static Color Card { get { return UiTheme.Card; } }
        static Color Ink { get { return UiTheme.Ink; } }
        static Color Muted { get { return UiTheme.Muted; } }
        static Color Danger { get { return UiTheme.Danger; } }
        static Color SoftGreen { get { return UiTheme.SoftGreen; } }

        // ---- 状态 ----
        readonly ApiClient api = new ApiClient();
        readonly PresenceClient presence = new PresenceClient();
        readonly RelayBridge relay;
        readonly Updater updater = new Updater();
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        readonly Timer pollTimer = new Timer { Interval = 5000 };
        readonly Timer toastTimer = new Timer { Interval = 2600 };

        string token;
        UserDto me;
        bool smtpEnabled;
        bool presenceOnline;
        FriendsDto friends = new FriendsDto();
        RoomDto room;
        UpdateDto pendingUpdate;
        string relayState = "stopped", relayMode = "", relayReason = "";
        int relayPort;
        int hostPortValue = 25565, memberPortValue = 25565;
        float uiK = 1f;
        Action layoutAuth;

        // ---- 控件：认证 ----
        Panel authView, authRight, loginPanel, regPanel;
        RoundPanel card;
        RoundInput loginEmail, loginPass, regEmail, regNick, regPass, regPass2, regCode;
        RoundButton tabLoginBtn, tabRegBtn, loginBtn, registerBtn, sendCodeBtn;
        Label authMsg;
        RoundButton brandMark;
        Label serverLabel;
        RoundButton serverBtn;
        readonly HttpClient probeHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };

        // ---- 控件：主界面 ----
        Panel mainView, topBar, leftPanel, contentHost, updateBanner;
        Label presenceLabel, meLabel, versionLabel, bannerText, toastLabel;
        LinkLabel helpLink;
        RoundButton logoutBtn, helpBtn, navFriends, navRoom, bannerBtn, bannerDismiss;

        // ---- 控件：好友 ----
        Panel friendsPanel;
        RoundPanel myCodeCard;
        Label myCodeLabel;
        RoundInput addFriendInput;
        RoundButton addFriendBtn, copyCodeBtn;
        FlowLayoutPanel friendsFlow;

        // ---- 控件：房间 ----
        Panel roomPanel, noRoomBox, inRoomBox, hostBox, memberBox;
        RoundPanel roomHead, relayCard, membersCard, connectBox;
        RoundInput roomName, joinCode, hostPort, memberPort;
        ComboBox roomMax;
        RoundButton createRoomBtn, joinRoomBtn, copyRoomCodeBtn, leaveRoomBtn, closeRoomBtn;
        Label roomCodeLabel, roomMetaLabel, relayTitle, relayDesc, hostStatus, memberStatus, connectAddr, memberCountLabel;
        RoundButton hostStartBtn, hostStopBtn, memberStartBtn, memberStopBtn, copyAddrBtn;
        FlowLayoutPanel membersFlow;

        public MainForm()
        {
            relay = new RelayBridge(this);
            Text = "岚桥联机";
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Microsoft YaHei UI", 9.5F);
            BackColor = Paper;
            ClientSize = new Size(1084, 672);
            StartPosition = FormStartPosition.Manual;
            try { using (var s = typeof(MainForm).Assembly.GetManifestResourceStream("LanqiaoPlay.icon.ico")) { if (s != null) Icon = new Icon(s); } } catch { }
            DoubleBuffered = true;

            BuildAuth();
            BuildMain();
            authView.Dock = DockStyle.Fill;
            mainView.Dock = DockStyle.Fill;
            Controls.Add(authView);
            Controls.Add(mainView);
            mainView.Visible = false;

            presence.OnMessage = OnPresenceMessage;
            presence.OnState = (st) => Ui(() => { presenceOnline = st == "online"; RenderPresence(); });

            pollTimer.Tick += async (s, e) => { if (token != null) { await SafeRefreshFriends(); await SafeRefreshRoom(); } };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); toastLabel.Visible = false; };

            LoadSettings();
            Shown += async (s, e) =>
            {
                FitToScreen();
                if (!string.IsNullOrEmpty(token)) await TryResumeAsync(); else ShowAuth();
            };
            FormClosing += (s, e) => { try { presence.Stop(); relay.Stop(); pollTimer.Stop(); } catch { } };
        }

        // ============================ 基础设施 ============================

        void Ui(Action a)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke(a); } catch { } return; }
            a();
        }

        void Toast(string msg)
        {
            Ui(() => { toastLabel.Text = msg; toastLabel.Visible = true; toastLabel.BringToFront(); toastTimer.Stop(); toastTimer.Start(); });
        }

        static Label Lbl(string text, float size, Color color, bool bold = false, int x = 0, int y = 0)
        {
            return new Label
            {
                Text = text, AutoSize = true, Location = new Point(x, y), ForeColor = color,
                Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
                BackColor = Color.Transparent
            };
        }

        static RoundButton Btn(string text, bool primary = false, int w = 110, int h = 34, bool small = false, Color? bg = null)
        {
            var b = new RoundButton
            {
                Text = text, Width = w, Height = h, Radius = small ? 7 : 9,
                Font = new Font("Microsoft YaHei UI", small ? 9F : 9.5F, primary ? FontStyle.Bold : FontStyle.Regular),
                BackColor = bg ?? Card
            };
            if (primary) { b.Fill = Green; b.HoverFill = GreenDark; b.PressFill = GreenDark; b.TextColor = Color.White; }
            else { b.Fill = Color.White; b.HoverFill = SoftGreen; b.PressFill = Color.FromArgb(0xdf, 0xea, 0xe2); b.Outline = UiTheme.Line; b.TextColor = Ink; }
            return b;
        }

        static RoundInput Inp(int x, int y, int w, int h = 36, bool pw = false, bool mono = false, Color? bg = null)
        {
            var r = new RoundInput { Location = new Point(x, y), Size = new Size(w, h), Radius = 9, BackColor = bg ?? Card };
            r.Box.Font = new Font(mono ? "Consolas" : "Microsoft YaHei UI", 10.5F);
            r.Password = pw;
            r.RefreshLayout();
            return r;
        }

        static RoundPanel CardBox(int x, int y, int w, int h, int radius = 14)
        {
            return new RoundPanel { Location = new Point(x, y), Size = new Size(w, h), Radius = radius, Fill = Card, Border = UiTheme.Line, Outer = Paper, BackColor = Card };
        }

        static void ClearFlow(FlowLayoutPanel flow)
        {
            var old = new List<Control>();
            foreach (Control c in flow.Controls) old.Add(c);
            flow.Controls.Clear();
            foreach (var c in old) { try { c.Dispose(); } catch { } }
        }

        void SetTabVisual(RoundButton b, bool on, bool onDark)
        {
            if (onDark)
            {
                b.Fill = on ? UiTheme.Stat : Forest;
                b.HoverFill = UiTheme.Stat;
                b.PressFill = UiTheme.Stat;
                b.TextColor = on ? Lime : Color.FromArgb(190, 238, 244, 239);
                b.Outline = Color.Empty;
                b.BackColor = Forest;
            }
            else
            {
                b.Fill = on ? Color.White : Color.FromArgb(0xec, 0xea, 0xe2);
                b.HoverFill = on ? Color.White : Color.FromArgb(0xe4, 0xe1, 0xd8);
                b.PressFill = b.Fill;
                b.TextColor = on ? Ink : Muted;
                b.Outline = on ? UiTheme.Line : Color.Empty;
                b.BackColor = Card;
            }
            b.Invalidate();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int GetDpiForWindow(IntPtr hwnd);

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                int dpi = GetDpiForWindow(Handle);
                float sf = dpi > 0 ? dpi / 96f : 1f;
                if (sf > 1.05f)
                {
                    uiK = sf;
                    SuspendLayout();
                    Scale(new SizeF(sf, sf));
                    ClientSize = new Size((int)Math.Round(1084 * sf), (int)Math.Round(672 * sf));
                    ResumeLayout(true);
                    layoutAuth?.Invoke();
                    versionLabel.Left = 16; helpLink.Left = 16;
                    versionLabel.Top = Math.Max(120, leftPanel.ClientSize.Height - 46);
                    helpLink.Top = Math.Max(140, leftPanel.ClientSize.Height - 26);
                }
            }
            catch { }
        }

        // ============================ 窗口尺寸 ============================

        void FitToScreen()
        {
            var wa = Screen.FromControl(this).WorkingArea;
            if (Width > wa.Width) Width = wa.Width;
            if (Height > wa.Height) Height = wa.Height;
            Left = wa.Left + Math.Max(0, (wa.Width - Width) / 2);
            Top = wa.Top + Math.Max(0, (wa.Height - Height) / 2);
        }

        // ============================ 认证界面 ============================

        void BuildAuth()
        {
            authView = new Panel { BackColor = Paper };
            var hero = new Panel { Location = new Point(0, 0), Size = new Size(420, 800), BackColor = Forest };
            authView.Controls.Add(hero);
            brandMark = new RoundButton { Text = "岚", Width = 44, Height = 44, Radius = 11, Fill = Lime, HoverFill = Lime, PressFill = Lime, TextColor = Forest, BackColor = Forest, Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold), TabStop = false, Location = new Point(52, 52) };
            hero.Controls.Add(brandMark);
            hero.Controls.Add(Lbl("岚桥联机  LANQIAO PLAY", 12.5F, Color.White, true, 108, 62));
            hero.Controls.Add(new Label { Text = "和朋友，\n像在同一个局域网。", AutoSize = true, ForeColor = Color.White, Font = new Font("Microsoft YaHei UI", 24F, FontStyle.Bold), Location = new Point(52, 170) });
            hero.Controls.Add(new Label
            {
                Text = "装上客户端、注册账号，加好友或输入 6 位房间码，\n就能加入朋友的《我的世界》世界。房间流量由岚桥\n服务端中转，双方都不需要公网 IP。",
                AutoSize = true, ForeColor = Color.FromArgb(200, 238, 244, 239),
                Font = new Font("Microsoft YaHei UI", 10.5F), Location = new Point(52, 310)
            });
            hero.Controls.Add(new Label
            {
                Text = "●  Minecraft Java 版 · 对局域网开放 / 专用服都能连\n●  房间码 + 好友，不用折腾端口映射\n●  服务端中转，家宽 NAT 也能连通",
                AutoSize = true, ForeColor = Color.FromArgb(225, 238, 244, 239),
                Font = new Font("Microsoft YaHei UI", 10F), Location = new Point(52, 420)
            });
            hero.Controls.Add(new Label { Text = "v" + Program.Version + " · 岚桥联机 · 轻量原生客户端", AutoSize = true, ForeColor = Color.FromArgb(120, 238, 244, 239), Font = new Font("Microsoft YaHei UI", 8.5F), Location = new Point(52, 600) });

            authRight = new Panel { BackColor = Paper, Location = new Point(420, 0), Size = new Size(680, 800) };
            authView.Controls.Add(authRight);
            card = new RoundPanel { Size = new Size(400, 520), Radius = 18, Fill = Card, Border = UiTheme.Line, Outer = Paper, BackColor = Card };
            authRight.Controls.Add(card);

            serverLabel = new Label { AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 9F), BackColor = Color.Transparent, Text = ServerLabelText() };
            serverBtn = Btn("切换服务器", false, 96, 28, true);
            serverBtn.Click += (s, e) => ShowServerDialog();
            authRight.Controls.Add(serverLabel);
            authRight.Controls.Add(serverBtn);

            tabLoginBtn = Btn("登录", false, 120, 34);
            tabRegBtn = Btn("注册", false, 120, 34);
            tabLoginBtn.Location = new Point(22, 20); tabRegBtn.Location = new Point(148, 20);
            tabLoginBtn.Click += (s, e) => ShowAuthTab(true);
            tabRegBtn.Click += (s, e) => ShowAuthTab(false);
            card.Controls.Add(tabLoginBtn); card.Controls.Add(tabRegBtn);

            loginPanel = new Panel { Location = new Point(22, 70), Size = new Size(356, 330), BackColor = Card };
            loginPanel.Controls.Add(Lbl("邮箱", 9F, Muted, false, 0, 0));
            loginEmail = Inp(0, 22, 356, 38); loginPanel.Controls.Add(loginEmail);
            loginPanel.Controls.Add(Lbl("密码", 9F, Muted, false, 0, 74));
            loginPass = Inp(0, 96, 356, 38, true); loginPanel.Controls.Add(loginPass);
            loginBtn = Btn("登录", true, 356, 42); loginBtn.Location = new Point(0, 152);
            loginBtn.Click += async (s, e) => await DoLoginAsync();
            loginPanel.Controls.Add(loginBtn);
            loginPass.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; loginBtn.PerformClick(); } };
            card.Controls.Add(loginPanel);

            regPanel = new Panel { Location = new Point(22, 70), Size = new Size(356, 400), BackColor = Card, Visible = false };
            regPanel.Controls.Add(Lbl("邮箱 *", 9F, Muted, false, 0, 0));
            regEmail = Inp(0, 20, 356, 36); regPanel.Controls.Add(regEmail);
            regPanel.Controls.Add(Lbl("昵称（可留空）", 9F, Muted, false, 0, 62));
            regNick = Inp(0, 82, 356, 36); regPanel.Controls.Add(regNick);
            regPanel.Controls.Add(Lbl("密码 *（至少 8 位）", 9F, Muted, false, 0, 124));
            regPass = Inp(0, 144, 356, 36, true); regPanel.Controls.Add(regPass);
            regPanel.Controls.Add(Lbl("确认密码 *", 9F, Muted, false, 0, 186));
            regPass2 = Inp(0, 206, 356, 36, true); regPanel.Controls.Add(regPass2);
            regPanel.Controls.Add(Lbl("邮箱验证码（已开启邮箱验证，点“发送验证码”查收）", 9F, Muted, false, 0, 248));
            regCode = Inp(0, 268, 190, 36); regPanel.Controls.Add(regCode);
            sendCodeBtn = Btn("发送验证码", false, 158, 36, true); sendCodeBtn.Location = new Point(198, 268);
            sendCodeBtn.Click += async (s, e) => await DoSendCodeAsync();
            regPanel.Controls.Add(sendCodeBtn);
            registerBtn = Btn("注册并登录", true, 356, 42); registerBtn.Location = new Point(0, 316);
            registerBtn.Click += async (s, e) => await DoRegisterAsync();
            regPanel.Controls.Add(registerBtn);
            card.Controls.Add(regPanel);

            authMsg = new Label { AutoSize = false, Location = new Point(22, 478), Size = new Size(356, 30), ForeColor = Danger, Font = new Font("Microsoft YaHei UI", 9F), BackColor = Color.Transparent };
            card.Controls.Add(authMsg);

            layoutAuth = () =>
            {
                int w = Math.Max((int)(560 * uiK), authView.ClientSize.Width);
                int h = Math.Max((int)(300 * uiK), authView.ClientSize.Height);
                int heroW = Math.Min((int)Math.Round(420 * uiK), Math.Max(0, w - (int)Math.Round(460 * uiK)));
                hero.SetBounds(0, 0, heroW, h);
                hero.Visible = heroW > (int)(100 * uiK);
                authRight.SetBounds(heroW, 0, w - heroW, h);
                card.Left = Math.Max(0, (authRight.ClientSize.Width - card.Width) / 2);
                card.Top = Math.Max(0, (authRight.ClientSize.Height - card.Height) / 2);
                PositionServerBar();
            };
            authView.Resize += (s, e) => layoutAuth();
            authRight.Resize += (s, e) => { card.Left = Math.Max(0, (authRight.ClientSize.Width - card.Width) / 2); card.Top = Math.Max(0, (authRight.ClientSize.Height - card.Height) / 2); PositionServerBar(); };

            ShowAuthTab(true);
        }

        void ShowAuthTab(bool login)
        {
            loginPanel.Visible = login; regPanel.Visible = !login;
            SetTabVisual(tabLoginBtn, login, false); SetTabVisual(tabRegBtn, !login, false);
            authMsg.Text = "";
            try
            {
                card.Height = (int)Math.Round((login ? 360 : 520) * uiK);
                authMsg.Top = (int)Math.Round((login ? 214 : 478) * uiK);
                layoutAuth?.Invoke();
            }
            catch { }
        }

        void SetAuthMsg(string msg, bool ok = false)
        {
            authMsg.ForeColor = ok ? GreenDark : Danger;
            authMsg.Text = msg;
        }

        void ShowAuth()
        {
            mainView.Visible = false;
            authView.Visible = true;
            authView.BringToFront();
            authView.PerformLayout();
        }

        void DoLogout()
        {
            token = null; api.Token = null;
            me = null; room = null; friends = new FriendsDto(); pendingUpdate = null;
            relayState = "stopped"; relayPort = 0;
            presence.Stop(); pollTimer.Stop(); relay.Stop();
            SaveSettings();
            ShowAuth();
            ShowAuthTab(true);
        }

        // ============================ 主界面 ============================

        void BuildMain()
        {
            mainView = new Panel { BackColor = Paper };
            contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Paper, AutoScroll = true };
            leftPanel = new Panel { Dock = DockStyle.Left, Width = 160, BackColor = Forest };
            updateBanner = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Color.FromArgb(0xff, 0xf6, 0xdd), Visible = false };
            topBar = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Card };
            toastLabel = new Label { Dock = DockStyle.Bottom, Height = 28, BackColor = Ink, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Microsoft YaHei UI", 9.5F), Visible = false };

            mainView.Controls.Add(contentHost);
            mainView.Controls.Add(leftPanel);
            mainView.Controls.Add(updateBanner);
            mainView.Controls.Add(topBar);
            mainView.Controls.Add(toastLabel);

            topBar.Paint += (s, e) => { using (var pen = new Pen(UiTheme.Line)) e.Graphics.DrawLine(pen, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1); };
            topBar.Controls.Add(new RoundButton { Text = "岚", Width = 30, Height = 30, Radius = 8, Fill = Lime, HoverFill = Lime, PressFill = Lime, TextColor = Forest, BackColor = Card, Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold), TabStop = false, Location = new Point(20, 13) });
            topBar.Controls.Add(Lbl("岚桥联机", 12.5F, Ink, true, 58, 16));

            var topRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Card, Padding = new Padding(0, 12, 16, 0) };
            logoutBtn = Btn("退出", false, 64, 32, true); logoutBtn.Click += (s, e) => DoLogout();
            helpBtn = Btn("怎么联机？", false, 96, 32, true); helpBtn.Click += (s, e) => ShowHelp();
            meLabel = Lbl("", 9.5F, Ink, true); meLabel.AutoSize = true; meLabel.Margin = new Padding(0, 7, 12, 0);
            presenceLabel = Lbl("● 连接中…", 9F, Muted); presenceLabel.AutoSize = true; presenceLabel.Margin = new Padding(0, 7, 12, 0);
            topRight.Controls.Add(logoutBtn); topRight.Controls.Add(helpBtn); topRight.Controls.Add(meLabel); topRight.Controls.Add(presenceLabel);
            topBar.Controls.Add(topRight);

            navFriends = new RoundButton { Text = "好友", Width = 142, Height = 40, Radius = 10, Font = new Font("Microsoft YaHei UI", 10F), Location = new Point(9, 18), TabStop = true };
            navRoom = new RoundButton { Text = "联机房间", Width = 142, Height = 40, Radius = 10, Font = new Font("Microsoft YaHei UI", 10F), Location = new Point(9, 66), TabStop = true };
            navFriends.Click += (s, e) => SwitchTab(0);
            navRoom.Click += (s, e) => SwitchTab(1);
            leftPanel.Controls.Add(navFriends); leftPanel.Controls.Add(navRoom);
            versionLabel = Lbl("v" + Program.Version, 8F, Color.FromArgb(120, 238, 244, 239), false, 16, 580);
            leftPanel.Controls.Add(versionLabel);
            helpLink = new LinkLabel { Text = "怎么联机？", AutoSize = true, Location = new Point(16, 600), LinkColor = Color.FromArgb(160, 198, 241, 109), ActiveLinkColor = Lime, Font = new Font("Microsoft YaHei UI", 8.5F), BackColor = Color.Transparent };
            helpLink.LinkClicked += (s, e) => ShowHelp();
            leftPanel.Controls.Add(helpLink);
            leftPanel.Resize += (s, e) =>
            {
                versionLabel.Left = 16; helpLink.Left = 16;
                versionLabel.Top = Math.Max(120, leftPanel.ClientSize.Height - 46);
                helpLink.Top = Math.Max(140, leftPanel.ClientSize.Height - 26);
            };

            bannerText = Lbl("发现新版本", 9.5F, Ink, false, 16, 9);
            bannerBtn = Btn("查看并更新", true, 96, 26, true, Color.FromArgb(0xff, 0xf6, 0xdd)); bannerDismiss = Btn("稍后", false, 56, 26, true, Color.FromArgb(0xff, 0xf6, 0xdd));
            bannerBtn.Click += (s, e) => ShowUpdateDialog();
            bannerDismiss.Click += (s, e) => { updateBanner.Visible = false; };
            updateBanner.Controls.Add(bannerText); updateBanner.Controls.Add(bannerBtn); updateBanner.Controls.Add(bannerDismiss);
            updateBanner.Resize += (s, e) =>
            {
                bannerBtn.Left = updateBanner.ClientSize.Width - 16 - bannerBtn.Width;
                bannerDismiss.Left = bannerBtn.Left - 8 - bannerDismiss.Width;
                bannerBtn.Top = 5; bannerDismiss.Top = 5;
            };

            BuildFriendsPanel();
            BuildRoomPanel();
            contentHost.Controls.Add(friendsPanel);
            contentHost.Controls.Add(roomPanel);
            SwitchTab(0);
        }

        void SwitchTab(int idx)
        {
            friendsPanel.Visible = idx == 0; roomPanel.Visible = idx == 1;
            SetTabVisual(navFriends, idx == 0, true);
            SetTabVisual(navRoom, idx == 1, true);
            if (idx == 1 && token != null) { _ = SafeRefreshRoom(); }
            if (idx == 0 && token != null) { _ = SafeRefreshFriends(); }
        }

        void RenderMe()
        {
            if (me == null) return;
            meLabel.Text = me.nickname + "  " + me.friend_code;
        }

        void RenderPresence()
        {
            presenceLabel.Text = presenceOnline ? "● 在线" : "● 离线";
            presenceLabel.ForeColor = presenceOnline ? GreenDark : Muted;
        }

        // ============================ 好友面板 ============================

        void BuildFriendsPanel()
        {
            friendsPanel = new Panel { Location = new Point(0, 0), Size = new Size(906, 610), BackColor = Paper, AutoScroll = true };

            myCodeCard = new RoundPanel { Location = new Point(14, 14), Size = new Size(878, 78), Radius = 14, Fill = Forest, Border = Color.Empty, Outer = Paper, BackColor = Forest };
            myCodeCard.Controls.Add(Lbl("我的好友码", 8.5F, Color.FromArgb(170, 238, 244, 239), false, 18, 10));
            myCodeLabel = new Label { AutoSize = true, Location = new Point(16, 28), ForeColor = Lime, Font = new Font("Consolas", 24F, FontStyle.Bold), BackColor = Color.Transparent, Text = "------" };
            myCodeCard.Controls.Add(myCodeLabel);
            copyCodeBtn = new RoundButton { Text = "复制好友码", Width = 98, Height = 30, Radius = 8, Font = new Font("Microsoft YaHei UI", 8.5F), Fill = UiTheme.Stat, HoverFill = Color.FromArgb(0x3a, 0x5c, 0x4d), PressFill = UiTheme.Stat, TextColor = Color.White, Outline = Color.FromArgb(0x3f, 0x5f, 0x50), BackColor = Forest, Location = new Point(762, 24) };
            copyCodeBtn.Click += (s, e) => { if (me != null) CopyText(me.friend_code, "已复制好友码"); };
            myCodeCard.Controls.Add(copyCodeBtn);

            var addCard = CardBox(14, 100, 878, 106);
            addCard.Controls.Add(Lbl("添加好友", 10.5F, Ink, true, 16, 12));
            addCard.Controls.Add(Lbl("输入对方的好友码（6 位）或注册邮箱，发送好友申请。", 8.5F, Muted, false, 16, 34));
            addFriendInput = Inp(16, 58, 330, 36, false, false, Card);
            addFriendBtn = Btn("发送申请", true, 96, 36, true); addFriendBtn.Location = new Point(354, 58);
            addFriendBtn.Click += async (s, e) => await DoAddFriendAsync();
            addFriendInput.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; addFriendBtn.PerformClick(); } };
            addCard.Controls.Add(addFriendInput); addCard.Controls.Add(addFriendBtn);
            friendsPanel.Controls.Add(myCodeCard); friendsPanel.Controls.Add(addCard);

            friendsFlow = new FlowLayoutPanel { Location = new Point(14, 218), Size = new Size(878, 380), FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Paper, Padding = new Padding(0) };
            friendsPanel.Controls.Add(friendsFlow);
        }

        RoundPanel RowBase(int w, int h)
        {
            return new RoundPanel { Width = w, Height = h, Radius = 10, Fill = Card, Border = UiTheme.Line, Outer = Paper, BackColor = Card, Margin = new Padding(0, 0, 0, 6) };
        }

        void RenderFriends()
        {
            if (friends == null) friends = new FriendsDto();
            var inc = friends.incoming ?? new List<FriendRequestDto>();
            var outg = friends.outgoing ?? new List<FriendRequestDto>();
            var fl = friends.friends ?? new List<FriendDto>();
            friendsFlow.SuspendLayout();
            ClearFlow(friendsFlow);
            int w = 840;
            if (me != null) myCodeLabel.Text = me.friend_code;
            if (inc.Count > 0)
            {
                friendsFlow.Controls.Add(new Label { Text = "收到的好友申请", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Margin = new Padding(4, 2, 0, 4) });
                foreach (var r in inc)
                {
                    var row = RowBase(w, 54);
                    row.Controls.Add(Lbl(r.user != null ? r.user.nickname : "?", 10F, Ink, true, 14, 8));
                    row.Controls.Add(Lbl((r.user != null ? r.user.email : "") + " · 好友码 " + (r.user != null ? r.user.friend_code : ""), 8.5F, Muted, false, 14, 30));
                    var accept = Btn("接受", true, 64, 30, true); accept.Location = new Point(w - 164, 12);
                    var reject = Btn("拒绝", false, 64, 30, true); reject.Location = new Point(w - 92, 12);
                    long rid = r.request_id;
                    accept.Click += async (s, e) => await RespondFriend(rid, true);
                    reject.Click += async (s, e) => await RespondFriend(rid, false);
                    row.Controls.Add(accept); row.Controls.Add(reject);
                    friendsFlow.Controls.Add(row);
                }
            }
            if (outg.Count > 0)
            {
                friendsFlow.Controls.Add(new Label { Text = "我发出的申请（等待对方同意）", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Margin = new Padding(4, 8, 0, 4) });
                foreach (var r in outg)
                {
                    var row = RowBase(w, 50);
                    row.Controls.Add(Lbl((r.user != null ? r.user.nickname : "?") + "  ·  " + (r.user != null ? r.user.email : "") + "  ·  好友码 " + (r.user != null ? r.user.friend_code : ""), 9.5F, Ink, false, 14, 15));
                    friendsFlow.Controls.Add(row);
                }
            }
            friendsFlow.Controls.Add(new Label { Text = "我的好友（" + fl.Count + "）", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Margin = new Padding(4, 8, 0, 4) });
            if (fl.Count == 0)
            {
                friendsFlow.Controls.Add(new Label { Text = "还没有好友。把你的好友码发给朋友，或者在上面输入对方的好友码添加。", AutoSize = true, ForeColor = UiTheme.Faint, Font = new Font("Microsoft YaHei UI", 9.5F), Margin = new Padding(8, 10, 0, 0) });
            }
            foreach (var f in fl)
            {
                var row = RowBase(w, 54);
                var dot = new Dot { Location = new Point(14, 22), DotColor = f.online ? UiTheme.OnlineDot : UiTheme.PillOff };
                row.Controls.Add(dot);
                row.Controls.Add(Lbl(f.nickname, 10F, Ink, true, 34, 8));
                row.Controls.Add(Lbl(f.email + " · 好友码 " + f.friend_code, 8.5F, Muted, false, 34, 30));
                row.Controls.Add(Lbl(f.online ? "在线" : "离线", 8.5F, f.online ? GreenDark : Muted, false, w - 200, 19));
                var del = Btn("删除", false, 56, 30, true); del.Location = new Point(w - 84, 12);
                long fid = f.id; string fname = f.nickname;
                del.Click += async (s, e) =>
                {
                    if (MessageBox.Show("确定删除好友「" + fname + "」吗？", "岚桥联机", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    try { await api.DeleteAsync<OkResp>("/api/friends/" + fid); Toast("已删除好友"); await SafeRefreshFriends(); }
                    catch (Exception ex) { Toast(ex.Message); }
                };
                row.Controls.Add(del);
                friendsFlow.Controls.Add(row);
            }
            friendsFlow.ResumeLayout();
        }

        async Task SafeRefreshFriends()
        {
            if (token == null) return;
            try
            {
                var next = await api.GetAsync<FriendsDto>("/api/friends");
                friends = next ?? new FriendsDto();
                Ui(RenderFriends);
            }
            catch (ApiException ex) { if (ex.Status == 401) Ui(DoLogout); }
            catch { }
        }

        async Task RespondFriend(long rid, bool accept)
        {
            try
            {
                await api.PostAsync<OkResp>("/api/friends/respond", new Dictionary<string, object> { { "request_id", rid }, { "accept", accept } });
                Toast(accept ? "已添加好友" : "已拒绝");
                await SafeRefreshFriends();
            }
            catch (Exception ex) { Toast(ex.Message); }
        }

        async Task DoAddFriendAsync()
        {
            var code = addFriendInput.Text.Trim();
            if (code == "") { Toast("请输入好友码或邮箱"); return; }
            try
            {
                var d = await api.PostAsync<Dictionary<string, object>>("/api/friends/request", new { code });
                addFriendInput.Text = "";
                bool auto = d != null && d.ContainsKey("auto_accepted") && Convert.ToBoolean(d["auto_accepted"]);
                Toast(auto ? "对方也向你发过申请，已直接成为好友" : "好友申请已发送");
                await SafeRefreshFriends();
            }
            catch (Exception ex) { Toast(ex.Message); }
        }

        // ============================ 房间面板 ============================

        void BuildRoomPanel()
        {
            roomPanel = new Panel { Location = new Point(0, 0), Size = new Size(906, 610), BackColor = Paper, AutoScroll = true, Visible = false };

            noRoomBox = new Panel { Location = new Point(0, 0), Size = new Size(906, 360), BackColor = Paper };
            var cCard = CardBox(14, 14, 430, 300);
            cCard.Controls.Add(Lbl("创建房间", 11F, Ink, true, 18, 16));
            cCard.Controls.Add(new Label { Text = "你当房主。创建后把 6 位房间码发给朋友。", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Location = new Point(18, 44) });
            cCard.Controls.Add(Lbl("房间名", 9F, Muted, false, 18, 82));
            roomName = Inp(16, 104, 398, 36, false, false, Card); cCard.Controls.Add(roomName);
            cCard.Controls.Add(Lbl("人数上限", 9F, Muted, false, 18, 148));
            roomMax = new ComboBox { Location = new Point(18, 170), Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Microsoft YaHei UI", 10F), FlatStyle = FlatStyle.Flat };
            roomMax.Items.AddRange(new object[] { "4 人", "6 人", "8 人", "16 人" });
            roomMax.SelectedIndex = 2;
            cCard.Controls.Add(roomMax);
            createRoomBtn = Btn("创建房间", true, 398, 42); createRoomBtn.Location = new Point(16, 232);
            createRoomBtn.Click += async (s, e) => await DoCreateRoomAsync();
            cCard.Controls.Add(createRoomBtn);

            var jCard = CardBox(468, 14, 420, 300);
            jCard.Controls.Add(Lbl("加入房间", 11F, Ink, true, 18, 16));
            jCard.Controls.Add(new Label { Text = "输入房主给你的 6 位房间码，加入后即可连上房主的《我的世界》。", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Location = new Point(18, 44) });
            jCard.Controls.Add(Lbl("房间码", 9F, Muted, false, 18, 82));
            joinCode = Inp(16, 104, 250, 36, false, true, Card); joinCode.Box.CharacterCasing = CharacterCasing.Upper; joinCode.Box.MaxLength = 6;
            jCard.Controls.Add(joinCode);
            joinRoomBtn = Btn("加入房间", true, 398, 42); joinRoomBtn.Location = new Point(16, 156);
            joinRoomBtn.Click += async (s, e) => await DoJoinRoomAsync();
            joinCode.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; joinRoomBtn.PerformClick(); } };
            jCard.Controls.Add(joinRoomBtn);
            jCard.Controls.Add(new Label { Text = "没有房间？让朋友先创建一个，把房间码发给你。", AutoSize = true, ForeColor = UiTheme.Faint, Font = new Font("Microsoft YaHei UI", 8.5F), Location = new Point(18, 224) });
            noRoomBox.Controls.Add(cCard); noRoomBox.Controls.Add(jCard);
            roomPanel.Controls.Add(noRoomBox);

            inRoomBox = new Panel { Location = new Point(0, 0), Size = new Size(906, 640), BackColor = Paper, Visible = false };
            roomHead = CardBox(14, 14, 878, 110);
            roomHead.Controls.Add(Lbl("房间码（发给朋友）", 8.5F, Muted, false, 18, 12));
            roomCodeLabel = new Label { AutoSize = true, Location = new Point(16, 28), ForeColor = GreenDark, Font = new Font("Consolas", 28F, FontStyle.Bold), BackColor = Color.Transparent, Text = "------" };
            roomHead.Controls.Add(roomCodeLabel);
            roomMetaLabel = Lbl("", 9F, Muted, false, 18, 82);
            roomHead.Controls.Add(roomMetaLabel);
            copyRoomCodeBtn = Btn("复制房间码", false, 92, 30, true);
            leaveRoomBtn = Btn("离开房间", false, 92, 30, true);
            closeRoomBtn = Btn("解散房间", false, 92, 30, true);
            copyRoomCodeBtn.Anchor = leaveRoomBtn.Anchor = closeRoomBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            copyRoomCodeBtn.Location = new Point(578, 40); leaveRoomBtn.Location = new Point(676, 40); closeRoomBtn.Location = new Point(774, 40);
            copyRoomCodeBtn.Click += (s, e) => { if (room != null) CopyText(room.code, "已复制房间码"); };
            leaveRoomBtn.Click += async (s, e) => await DoLeaveRoomAsync();
            closeRoomBtn.Click += async (s, e) => await DoCloseRoomAsync();
            roomHead.Controls.Add(copyRoomCodeBtn); roomHead.Controls.Add(leaveRoomBtn); roomHead.Controls.Add(closeRoomBtn);
            inRoomBox.Controls.Add(roomHead);

            relayCard = CardBox(14, 138, 440, 360);
            relayTitle = Lbl("联机中转", 11F, Ink, true, 18, 16);
            relayCard.Controls.Add(relayTitle);
            relayDesc = new Label { AutoSize = false, Location = new Point(18, 46), Size = new Size(406, 66), ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), BackColor = Color.Transparent };
            relayCard.Controls.Add(relayDesc);

            hostBox = new Panel { Location = new Point(0, 0), Size = new Size(440, 360), BackColor = Card };
            hostBox.Controls.Add(Lbl("Minecraft 端口", 9F, Muted, false, 18, 116));
            hostPort = Inp(16, 138, 130, 36, false, false, Card); hostPort.Text = "25565";
            hostBox.Controls.Add(hostPort);
            hostStartBtn = Btn("开启中转", true, 100, 36); hostStartBtn.Location = new Point(156, 137);
            hostStartBtn.Click += async (s, e) => await DoHostStartAsync();
            hostStopBtn = Btn("停止", false, 72, 36); hostStopBtn.Location = new Point(266, 137); hostStopBtn.Visible = false;
            hostStopBtn.Click += (s, e) => { relay.Stop(); relayState = "stopped"; relayMode = "host"; RenderRelay(); };
            hostBox.Controls.Add(hostStartBtn); hostBox.Controls.Add(hostStopBtn);
            hostStatus = new Label { AutoSize = false, Location = new Point(18, 184), Size = new Size(406, 70), ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 9.5F), BackColor = Color.Transparent };
            hostBox.Controls.Add(hostStatus);
            relayCard.Controls.Add(hostBox);

            memberBox = new Panel { Location = new Point(0, 0), Size = new Size(440, 360), BackColor = Card, Visible = false };
            memberBox.Controls.Add(Lbl("本地端口（默认 25565，被占用会自动换）", 9F, Muted, false, 18, 116));
            memberPort = Inp(16, 138, 130, 36, false, false, Card); memberPort.Text = "25565";
            memberBox.Controls.Add(memberPort);
            memberStartBtn = Btn("连接房间", true, 100, 36); memberStartBtn.Location = new Point(156, 137);
            memberStartBtn.Click += async (s, e) => await DoMemberStartAsync();
            memberStopBtn = Btn("断开", false, 72, 36); memberStopBtn.Location = new Point(266, 137); memberStopBtn.Visible = false;
            memberStopBtn.Click += (s, e) => { relay.Stop(); relayState = "stopped"; relayMode = "member"; RenderRelay(); };
            memberBox.Controls.Add(memberStartBtn); memberBox.Controls.Add(memberStopBtn);

            connectBox = new RoundPanel { Location = new Point(16, 184), Size = new Size(408, 92), Radius = 11, Fill = SoftGreen, Border = Color.FromArgb(0xbf, 0xd8, 0xc8), Outer = Card, BackColor = SoftGreen, Visible = false };
            connectBox.Controls.Add(Lbl("在 Minecraft 里「多人游戏 → 直接连接」这个地址：", 8.5F, Muted, false, 14, 10));
            connectAddr = new Label { AutoSize = true, Location = new Point(14, 32), ForeColor = Ink, Font = new Font("Consolas", 18F, FontStyle.Bold), BackColor = Color.Transparent, Text = "127.0.0.1:25565" };
            connectBox.Controls.Add(connectAddr);
            copyAddrBtn = Btn("复制地址", false, 84, 30, true, SoftGreen); copyAddrBtn.Location = new Point(310, 34);
            copyAddrBtn.Click += (s, e) => { if (relayPort > 0) CopyText("127.0.0.1:" + relayPort, "已复制地址"); };
            connectBox.Controls.Add(copyAddrBtn);
            memberBox.Controls.Add(connectBox);
            memberStatus = new Label { AutoSize = false, Location = new Point(18, 284), Size = new Size(406, 70), ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 9.5F), BackColor = Color.Transparent };
            memberBox.Controls.Add(memberStatus);
            relayCard.Controls.Add(memberBox);
            inRoomBox.Controls.Add(relayCard);

            membersCard = CardBox(468, 138, 424, 360);
            memberCountLabel = Lbl("房间成员", 11F, Ink, true, 16, 16);
            membersCard.Controls.Add(memberCountLabel);
            membersFlow = new FlowLayoutPanel { Location = new Point(14, 48), Size = new Size(396, 300), FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
            membersCard.Controls.Add(membersFlow);
            inRoomBox.Controls.Add(membersCard);
            roomPanel.Controls.Add(inRoomBox);
        }

        void RenderRoom()
        {
            if (room == null)
            {
                noRoomBox.Visible = true; inRoomBox.Visible = false;
                return;
            }
            noRoomBox.Visible = false; inRoomBox.Visible = true;
            roomCodeLabel.Text = room.code;
            roomMetaLabel.Text = "「" + room.name + "」· " + (room.members != null ? room.members.Count : 0) + "/" + room.max_players + " 人 · 游戏：Minecraft Java 版";
            bool isHost = me != null && room.host_id == me.id;
            closeRoomBtn.Visible = isHost;

            hostBox.Visible = isHost; memberBox.Visible = !isHost;
            relayTitle.Text = isHost ? "联机中转（房主）" : "联机中转（成员）";
            relayDesc.Text = isHost
                ? "先在游戏里：单人游戏 → 对局域网开放（聊天栏会显示“本地游戏已在端口 xxxxx 上开启”），或启动一个专用服务器（默认 25565）。下面填这个端口，再点“开启中转”。"
                : "点击“连接房间”，客户端会在本机开一个入口；然后在 Minecraft 里用 多人游戏 → 直接连接 填下面的地址即可。";
            RenderRelay();

            var ms = room.members ?? new List<MemberDto>();
            memberCountLabel.Text = "房间成员（" + ms.Count + "）";
            membersFlow.SuspendLayout();
            ClearFlow(membersFlow);
            foreach (var m in ms)
            {
                var row = new RoundPanel { Width = 368, Height = 52, Radius = 10, Fill = Card, Border = UiTheme.Line, Outer = Card, BackColor = Card, Margin = new Padding(0, 0, 0, 6) };
                row.Controls.Add(new Dot { Location = new Point(12, 21), DotColor = m.online ? UiTheme.OnlineDot : UiTheme.PillOff });
                row.Controls.Add(Lbl((m.nickname ?? m.email) + (m.is_host ? "（房主）" : ""), 9.5F, Ink, true, 30, 8));
                row.Controls.Add(Lbl(m.email + " · " + (m.online ? "在线" : "离线"), 8F, Muted, false, 30, 29));
                if (isHost && !m.is_host)
                {
                    var kick = Btn("移出", false, 50, 28, true); kick.Location = new Point(306, 12);
                    long uid = m.id; string nm = m.nickname ?? m.email;
                    kick.Click += async (s, e) =>
                    {
                        if (MessageBox.Show("把「" + nm + "」移出房间？", "岚桥联机", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                        try { await api.PostAsync<OkResp>("/api/rooms/kick", new { code = room.code, user_id = uid }); Toast("已移出"); await SafeRefreshRoom(); }
                        catch (Exception ex) { Toast(ex.Message); }
                    };
                    row.Controls.Add(kick);
                }
                membersFlow.Controls.Add(row);
            }
            membersFlow.ResumeLayout();
        }

        void RenderRelay()
        {
            if (room == null) return;
            bool isHost = me != null && room.host_id == me.id;
            string text; Color col = Muted;
            switch (relayState)
            {
                case "online":
                    text = isHost ? "中转已开启，等待好友连接…" : "已连接房间中转，可以把上面的地址填进 Minecraft 了";
                    col = GreenDark; break;
                case "host_ready": text = "已连接房间中转（房主中转在线）"; col = GreenDark; break;
                case "host_gone": text = "房主的中转还没开（或已断线），等房主点“开启中转”…"; col = Danger; break;
                case "connecting": text = "正在连接中转服务器…"; break;
                case "ended": text = "房间已结束：" + (relayReason ?? ""); col = Danger; break;
                case "error": text = relayReason ?? "中继出错"; col = Danger; break;
                default: text = ""; break;
            }
            if (isHost)
            {
                hostStatus.Text = text; hostStatus.ForeColor = col;
                bool on = relayState == "online" || relayState == "connecting";
                hostStartBtn.Visible = !on; hostStopBtn.Visible = on; hostPort.Box.Enabled = !on;
            }
            else
            {
                memberStatus.Text = text; memberStatus.ForeColor = col;
                bool started = relayState == "online" || relayState == "host_ready" || relayState == "host_gone" || relayState == "connecting";
                memberStartBtn.Visible = !started; memberStopBtn.Visible = started; memberPort.Box.Enabled = !started;
                bool showAddr = relayPort > 0 && relayState != "host_gone";
                connectBox.Visible = showAddr;
                if (relayPort > 0) connectAddr.Text = "127.0.0.1:" + relayPort;
            }
        }

        public void EmitRelay(string state, string mode, int port = 0, string reason = null)
        {
            Ui(() =>
            {
                relayState = state; relayMode = mode;
                if (port > 0) relayPort = port;
                relayReason = reason ?? "";
                RenderRelay();
                if (state == "ended") { Toast("房间已结束：" + (reason ?? "")); _ = SafeRefreshRoom(); }
                if (state == "stopped" && reason == "connection_closed") Toast("中转连接已断开");
            });
        }

        async Task SafeRefreshRoom()
        {
            if (token == null) return;
            try
            {
                var r = await api.GetAsync<RoomResp>("/api/rooms/mine");
                bool wasIn = room != null;
                room = r.room;
                if (room == null && wasIn) { relay.Stop(); relayState = "stopped"; relayPort = 0; }
                Ui(RenderRoom);
            }
            catch (ApiException ex) { if (ex.Status == 401) Ui(DoLogout); }
            catch { }
        }

        async Task DoCreateRoomAsync()
        {
            try
            {
                int max = 8;
                if (roomMax.SelectedIndex == 0) max = 4; else if (roomMax.SelectedIndex == 1) max = 6; else if (roomMax.SelectedIndex == 3) max = 16;
                var r = await api.PostAsync<RoomResp>("/api/rooms", new { name = roomName.Text.Trim(), max_players = max });
                room = r.room; relayState = "stopped"; relayPort = 0;
                RenderRoom();
                Toast("房间已创建：" + (room != null ? room.code : ""));
            }
            catch (Exception ex) { Toast(ex.Message); }
        }

        async Task DoJoinRoomAsync()
        {
            var code = joinCode.Text.Trim().ToUpperInvariant();
            if (code == "") { Toast("请输入房间码"); return; }
            try
            {
                var r = await api.PostAsync<RoomResp>("/api/rooms/join", new { code });
                room = r.room; relayState = "stopped"; relayPort = 0; joinCode.Text = "";
                RenderRoom();
                Toast("已加入房间");
            }
            catch (Exception ex) { Toast(ex.Message); }
        }

        async Task DoLeaveRoomAsync()
        {
            if (room == null) return;
            if (MessageBox.Show("确定离开房间吗？", "岚桥联机", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                await api.PostAsync<OkResp>("/api/rooms/leave", new { code = room.code });
                relay.Stop(); relayState = "stopped"; relayPort = 0; room = null;
                RenderRoom(); Toast("已离开房间");
            }
            catch (Exception ex) { Toast(ex.Message); }
        }

        async Task DoCloseRoomAsync()
        {
            if (room == null) return;
            if (MessageBox.Show("解散房间？房内所有成员都会被断开。", "岚桥联机", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                await api.PostAsync<OkResp>("/api/rooms/close", new { code = room.code });
                relay.Stop(); relayState = "stopped"; relayPort = 0; room = null;
                RenderRoom(); Toast("房间已解散");
            }
            catch (Exception ex) { Toast(ex.Message); }
        }

        async Task DoHostStartAsync()
        {
            if (room == null) return;
            int port;
            if (!int.TryParse(hostPort.Text.Trim(), out port) || port < 1 || port > 65535) { Toast("请输入正确的 Minecraft 端口（1–65535）"); return; }
            hostPortValue = port; SaveSettings();
            relayState = "connecting"; relayMode = "host"; RenderRelay();
            await relay.StartHostAsync(token, room.code, port);
        }

        async Task DoMemberStartAsync()
        {
            if (room == null) return;
            int port;
            if (!int.TryParse(memberPort.Text.Trim(), out port) || port < 1 || port > 65535) port = 25565;
            memberPortValue = port; SaveSettings();
            relayState = "connecting"; relayMode = "member"; relayPort = 0; RenderRelay();
            await relay.StartMemberAsync(token, room.code, port);
        }

        // ============================ 认证动作 ============================

        async Task DoLoginAsync()
        {
            var email = loginEmail.Text.Trim(); var pass = loginPass.Text;
            SetAuthMsg("");
            if (email == "" || pass == "") { SetAuthMsg("请填写邮箱和密码"); return; }
            loginBtn.Enabled = false; loginBtn.Text = "登录中…";
            try
            {
                var r = await api.PostAsync<AuthResp>("/api/auth/login", new { email = email, password = pass });
                token = r.token; api.Token = token; loginPass.Text = "";
                SaveSettings();
                await StartSessionAsync();
            }
            catch (Exception ex) { SetAuthMsg(ex.Message); }
            finally { loginBtn.Enabled = true; loginBtn.Text = "登录"; }
        }

        async Task DoRegisterAsync()
        {
            var email = regEmail.Text.Trim(); var nick = regNick.Text.Trim();
            var pass = regPass.Text; var pass2 = regPass2.Text; var code = regCode.Text.Trim();
            SetAuthMsg("");
            if (pass != pass2) { SetAuthMsg("两次输入的密码不一致"); return; }
            if (pass.Length < 8) { SetAuthMsg("密码长度至少 8 位"); return; }
            registerBtn.Enabled = false; registerBtn.Text = "注册中…";
            try
            {
                var r = await api.PostAsync<AuthResp>("/api/auth/register", new { email = email, password = pass, nickname = nick, code = code });
                token = r.token; api.Token = token; regPass.Text = ""; regPass2.Text = ""; regCode.Text = "";
                SaveSettings();
                await StartSessionAsync();
            }
            catch (Exception ex) { SetAuthMsg(ex.Message); }
            finally { registerBtn.Enabled = true; registerBtn.Text = "注册并登录"; }
        }

        async Task DoSendCodeAsync()
        {
            var email = regEmail.Text.Trim();
            if (email == "") { SetAuthMsg("先填写邮箱，再点发送验证码"); return; }
            sendCodeBtn.Enabled = false; sendCodeBtn.Text = "发送中…";
            try
            {
                await api.PostAsync<OkResp>("/api/auth/send-code", new { email = email });
                SetAuthMsg("验证码已发送到邮箱，请查收（10 分钟内有效）", true);
            }
            catch (Exception ex) { SetAuthMsg(ex.Message); }
            finally { sendCodeBtn.Enabled = true; sendCodeBtn.Text = "发送验证码"; }
        }

        async Task TryResumeAsync()
        {
            try { await StartSessionAsync(); }
            catch { DoLogout(); }
        }

        async Task StartSessionAsync()
        {
            api.Token = token;
            MeResp mr;
            try { mr = await api.GetAsync<MeResp>("/api/me"); }
            catch (ApiException ex) { if (ex.Status == 401) { DoLogout(); return; } throw; }
            me = mr.user; smtpEnabled = mr.smtp;
            authView.Visible = false; mainView.Visible = true; mainView.BringToFront();
            RenderMe(); RenderPresence();
            updateBanner.Visible = false;
            presence.Start(token);
            pollTimer.Start();
            RenderRoom();
            await SafeRefreshFriends();
            await SafeRefreshRoom();
            _ = CheckUpdateAsync();
        }

        // ============================ 通知 / 更新 / 帮助 ============================

        void OnPresenceMessage(Dictionary<string, object> d)
        {
            if (d == null || !d.ContainsKey("t")) return;
            var t = Convert.ToString(d["t"]);
            Ui(() =>
            {
                if (token == null) return;
                if (t == "friend_request" || t == "friend_accepted" || t == "friend_presence") { _ = SafeRefreshFriends(); }
                else if (t == "room_updated" || t == "room_closed" || t == "kicked") { _ = SafeRefreshRoom(); }
                else if (t == "update")
                {
                    try
                    {
                        if (d.ContainsKey("update") && d["update"] != null)
                        {
                            var u = json.ConvertToType<UpdateDto>(d["update"]);
                            HandleUpdate(u);
                        }
                    }
                    catch { }
                }
            });
        }

        static int CompareVersion(string a, string b)
        {
            var pa = (a ?? "").TrimStart('v', 'V').Split('.');
            var pb = (b ?? "").TrimStart('v', 'V').Split('.');
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                int x = 0, y = 0;
                if (i < pa.Length) int.TryParse(pa[i], out x);
                if (i < pb.Length) int.TryParse(pb[i], out y);
                if (x != y) return x > y ? 1 : -1;
            }
            return 0;
        }

        void HandleUpdate(UpdateDto u)
        {
            if (u == null) return;
            if (CompareVersion(u.version, Program.Version) <= 0) return;
            pendingUpdate = u;
            bannerText.Text = "发现新版本 " + u.version + "，建议更新后获得更稳定的联机体验。";
            updateBanner.Visible = true;
            ShowUpdateDialog();
        }

        async Task CheckUpdateAsync()
        {
            try
            {
                var r = await api.GetAsync<UpdateResp>("/api/client/update/latest");
                if (r != null && r.update != null) { Ui(() => HandleUpdate(r.update)); }
            }
            catch { }
        }

        async void ShowUpdateDialog()
        {
            var u = pendingUpdate;
            if (u == null) return;
            var msg = "发现新版本 " + u.version + "\n\n" + (string.IsNullOrEmpty(u.notes) ? "（本次更新没有写说明）" : u.notes) + "\n\n是否立即下载并安装？";
            if (MessageBox.Show(msg, "岚桥联机 · 更新", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;
            Toast("正在下载更新，请稍候…");
            var r = await updater.ApplyAsync(u.url, u.sha256, u.version);
            if (r.ContainsKey("ok") && Convert.ToBoolean(r["ok"]))
            {
                if (r.ContainsKey("applied") && Convert.ToBoolean(r["applied"]))
                {
                    Toast("下载完成，正在安装并重启客户端…");
                    await Task.Delay(900);
                    try { Application.Exit(); } catch { }
                }
                else Toast("已下载：" + Convert.ToString(r.ContainsKey("file") ? r["file"] : ""));
            }
            else
            {
                var err = r.ContainsKey("error") ? Convert.ToString(r["error"]) : "未知错误";
                MessageBox.Show("更新失败：" + err, "岚桥联机", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void ShowHelp()
        {
            MessageBox.Show(
                "怎么和朋友联机《我的世界》？\n\n" +
                "1. 房主打开 Minecraft（Java 版）→ 进入世界 → 按 Esc → 对局域网开放 → 聊天栏会提示“本地游戏已在端口 xxxxx 上开启”。\n" +
                "2. 房主在本客户端 → 联机房间 → 创建房间 → 在“Minecraft 端口”填刚才那个端口 → 点“开启中转”，把 6 位房间码发给朋友。\n" +
                "3. 好友登录客户端 → 联机房间 → 输入房间码 → 加入房间 → 点“连接房间”→ 复制显示的 127.0.0.1:端口。\n" +
                "4. 好友在 Minecraft → 多人游戏 → 直接连接 → 粘贴地址 → 加入服务器。开始玩！\n\n" +
                "如果房主开的是专用服务器（server.properties 的 server-port，默认 25565），第 1 步跳过，端口填 25565 即可。\n\n" +
                "注意：好友只需要输入 6 位「房间码」（不是 IP）；加入房间后点“连接房间”，客户端会自动给出 127.0.0.1:端口 的地址。",
                "岚桥联机 · 怎么联机？", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }


        // ============================ 服务器选择 ============================

        string ServerLabelText()
        {
            return "服务器：" + ServerConfig.Base.Replace("https://", "").Replace("http://", "");
        }

        void PositionServerBar()
        {
            if (serverLabel == null || serverBtn == null) return;
            int total = serverLabel.Width + 12 + serverBtn.Width;
            int left = Math.Max(4, (authRight.ClientSize.Width - total) / 2);
            int top = Math.Min(Math.Max(0, authRight.ClientSize.Height - 32), card.Bottom + 12);
            serverLabel.Left = left;
            serverLabel.Top = top + 6;
            serverBtn.Left = left + serverLabel.Width + 12;
            serverBtn.Top = top;
        }

        /// <summary>「切换服务器」：输入地址 → 自动检测 /api/health（600ms 防抖）→ 保存并切换（需重新登录）。</summary>
        void ShowServerDialog()
        {
            var dlg = new Form
            {
                Text = "选择服务器", Width = 580, Height = 300, StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                ShowInTaskbar = false, BackColor = Paper, Font = new Font("Microsoft YaHei UI", 9.5F)
            };
            try { dlg.Icon = Icon; } catch { }
            dlg.Controls.Add(Lbl("服务器地址（例如 https://play.example.com，可省略 https://）", 9.5F, Ink, false, 22, 16));
            var input = Inp(22, 46, 530, 38, false, false, Paper);
            input.Text = ServerConfig.Base;
            dlg.Controls.Add(input);
            var status = new Label { AutoSize = false, Location = new Point(22, 96), Size = new Size(530, 48), ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 9F), BackColor = Color.Transparent, Text = "正在检测…" };
            dlg.Controls.Add(status);
            var detectBtn = Btn("检测", false, 80, 32); detectBtn.Location = new Point(22, 152);
            var saveBtn = Btn("保存并使用", true, 112, 32); saveBtn.Location = new Point(110, 152); saveBtn.Enabled = false;
            var cancelBtn = Btn("取消", false, 70, 32); cancelBtn.Location = new Point(230, 152);
            var resetBtn = Btn("恢复默认", false, 92, 32); resetBtn.Location = new Point(460, 152);
            dlg.Controls.Add(detectBtn); dlg.Controls.Add(saveBtn); dlg.Controls.Add(cancelBtn); dlg.Controls.Add(resetBtn);
            dlg.Controls.Add(new Label { AutoSize = false, Location = new Point(22, 202), Size = new Size(530, 44), ForeColor = UiTheme.Faint, Font = new Font("Microsoft YaHei UI", 8.5F), BackColor = Color.Transparent, Text = "检测会访问 地址/api/health 确认是否为岚桥联机服务端；保存后当前登录会退出，需要用该服务器上的账号重新登录。默认服务器：" + ServerConfig.DefaultBase });

            int seq = 0; string lastOk = null;
            var debounce = new System.Windows.Forms.Timer { Interval = 650 };
            Func<Task> doDetect = async () =>
            {
                int my = ++seq;
                var n = ServerConfig.Normalize(input.Text);
                if (n == null) { status.ForeColor = Danger; status.Text = "地址格式不正确，例如 https://play.example.com"; saveBtn.Enabled = false; lastOk = null; return; }
                status.ForeColor = Muted; status.Text = "正在检测 " + n + " …"; saveBtn.Enabled = false; lastOk = null;
                try
                {
                    var txt = await probeHttp.GetStringAsync(n + "/api/health");
                    if (my != seq) return;
                    if (txt.Contains("lanqiao-play"))
                    {
                        string extra = "";
                        try
                        {
                            var t2 = await probeHttp.GetStringAsync(n + "/api/client/update/latest");
                            var d = json.Deserialize<Dictionary<string, object>>(t2);
                            if (d != null && d.ContainsKey("update") && d["update"] != null) { var u = json.ConvertToType<UpdateDto>(d["update"]); extra = " · 最新客户端 " + u.version; }
                        }
                        catch { }
                        if (my != seq) return;
                        lastOk = n;
                        status.ForeColor = GreenDark;
                        status.Text = "✔ 连接正常：岚桥联机服务端" + extra + "\n" + n;
                        saveBtn.Enabled = true;
                    }
                    else
                    {
                        status.ForeColor = Danger; status.Text = "✘ 这个地址不是岚桥联机服务端（/api/health 响应异常）"; saveBtn.Enabled = false;
                    }
                }
                catch (Exception ex)
                {
                    if (my != seq) return;
                    status.ForeColor = Danger; status.Text = "✘ 无法连接：" + ex.Message; saveBtn.Enabled = false;
                }
            };
            input.Box.TextChanged += (s, e) => { debounce.Stop(); debounce.Start(); };
            debounce.Tick += async (s, e) => { debounce.Stop(); await doDetect(); };
            detectBtn.Click += async (s, e) => { debounce.Stop(); await doDetect(); };
            input.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; debounce.Stop(); detectBtn.PerformClick(); } };
            saveBtn.Click += (s, e) =>
            {
                if (lastOk == null) return;
                debounce.Stop();
                ServerConfig.Save(lastOk);
                serverLabel.Text = ServerLabelText();
                PositionServerBar();
                dlg.Close();
                DoLogout();
                ShowAuthTab(true);
                SetAuthMsg("已切换到 " + ServerConfig.Base + "，请重新登录", true);
            };
            resetBtn.Click += (s, e) => { input.Text = ServerConfig.DefaultBase; };
            cancelBtn.Click += (s, e) => { debounce.Stop(); dlg.Close(); };
            dlg.FormClosing += (s, e) => { debounce.Stop(); seq++; };
            dlg.Shown += async (s, e) => { await doDetect(); };
            dlg.ShowDialog(this);
        }

        // ============================ 设置 / 剪贴板 ============================

        void LoadSettings()
        {
            try
            {
                var p = SettingsPath();
                if (File.Exists(p))
                {
                    var d = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(p));
                    if (d != null)
                    {
                        if (d.ContainsKey("token") && d["token"] != null) token = Convert.ToString(d["token"]);
                        if (d.ContainsKey("hostPort")) int.TryParse(Convert.ToString(d["hostPort"]), out hostPortValue);
                        if (d.ContainsKey("memberPort")) int.TryParse(Convert.ToString(d["memberPort"]), out memberPortValue);
                    }
                }
            }
            catch { }
            if (hostPortValue < 1 || hostPortValue > 65535) hostPortValue = 25565;
            if (memberPortValue < 1 || memberPortValue > 65535) memberPortValue = 25565;
            hostPort.Text = hostPortValue.ToString();
            memberPort.Text = memberPortValue.ToString();
            api.Token = token;
        }

        void SaveSettings()
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "lanqiao-play-client");
                Directory.CreateDirectory(dir);
                var d = new Dictionary<string, object> { { "token", token ?? "" }, { "hostPort", hostPortValue }, { "memberPort", memberPortValue } };
                File.WriteAllText(Path.Combine(dir, "settings.json"), json.Serialize(d));
            }
            catch { }
        }

        static string SettingsPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "lanqiao-play-client", "settings.json");
        }

        void CopyText(string text, string okMsg)
        {
            try { Clipboard.SetText(text ?? ""); Toast(okMsg ?? "已复制"); }
            catch { Toast("复制失败，请手动选择复制"); }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    /// <summary>岚桥联机 · 原生 WinForms 客户端（无 WebView2/Electron，常驻内存约 20–40 MB）。</summary>
    public class MainForm : Form
    {
        // ---- 品牌色 ----
        static readonly Color Forest = Color.FromArgb(0x0f, 0x21, 0x1b);
        static readonly Color Green = Color.FromArgb(0x1f, 0x6f, 0x54);
        static readonly Color GreenDark = Color.FromArgb(0x17, 0x54, 0x3f);
        static readonly Color Lime = Color.FromArgb(0xc6, 0xf1, 0x6d);
        static readonly Color Paper = Color.FromArgb(0xf3, 0xf1, 0xea);
        static readonly Color Card = Color.FromArgb(0xfb, 0xfa, 0xf6);
        static readonly Color Ink = Color.FromArgb(0x14, 0x23, 0x1d);
        static readonly Color Muted = Color.FromArgb(0x65, 0x73, 0x6b);
        static readonly Color LineColor = Color.FromArgb(0xd9, 0xd7, 0xcd);
        static readonly Color Danger = Color.FromArgb(0xc0, 0x39, 0x2b);
        static readonly Color SoftGreen = Color.FromArgb(0xe8, 0xf0, 0xea);

        static readonly string[] VersionParts = Program.Version.Split('.');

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
        bool booted;

        // ---- 控件：认证 ----
        Panel authView, authRight, card, loginPanel, regPanel;
        TextBox loginEmail, loginPass, regEmail, regNick, regPass, regPass2, regCode;
        Button tabLoginBtn, tabRegBtn, loginBtn, registerBtn, sendCodeBtn;
        Label authMsg;

        // ---- 控件：主界面 ----
        Panel mainView, topBar, leftPanel, contentHost, updateBanner;
        Label toastLabel;
        Label presenceLabel, meLabel, versionLabel, bannerText;
        Button logoutBtn, helpBtn, navFriends, navRoom, bannerBtn, bannerDismiss;

        // ---- 控件：好友 ----
        Panel friendsPanel, myCodeCard;
        Label myCodeLabel, friendsTitle;
        TextBox addFriendInput;
        Button addFriendBtn, copyCodeBtn;
        FlowLayoutPanel friendsFlow;

        // ---- 控件：房间 ----
        Panel roomPanel, noRoomBox, inRoomBox, roomHead, relayCard, membersCard;
        TextBox roomName, joinCode, hostPort, memberPort;
        ComboBox roomMax;
        Button createRoomBtn, joinRoomBtn, copyRoomCodeBtn, leaveRoomBtn, closeRoomBtn;
        Label roomCodeLabel, roomMetaLabel, relayTitle, relayDesc, hostStatus, memberStatus, connectAddr, memberCountLabel;
        Panel hostBox, memberBox, connectBox;
        Button hostStartBtn, hostStopBtn, memberStartBtn, memberStopBtn, copyAddrBtn;
        FlowLayoutPanel membersFlow;

        public MainForm()
        {
            relay = new RelayBridge(this);
            Text = "岚桥联机";
            Width = 1100; Height = 680; MinimumSize = new Size(960, 600);
            StartPosition = FormStartPosition.Manual;
            BackColor = Paper;
            Font = new Font("Microsoft YaHei UI", 9F);
            try { Icon = new Icon(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "icon.ico")); } catch { }
            DoubleBuffered = true;

            BuildAuth();
            BuildMain();
            authView.Dock = DockStyle.Fill;
            mainView.Dock = DockStyle.Fill;
            Controls.Add(authView);
            Controls.Add(mainView);
            mainView.Visible = false;

            presence.OnMessage = OnPresenceMessage;
            presence.OnState = (s) => Ui(() => { presenceOnline = s == "online"; RenderPresence(); });

            pollTimer.Tick += async (s, e) => { if (token != null) { await SafeRefreshFriends(); await SafeRefreshRoom(); } };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); toastLabel.Visible = false; };

            LoadSettings();
            Shown += async (s, e) => { FitToScreen(); booted = true; if (!string.IsNullOrEmpty(token)) await TryResumeAsync(); else ShowAuth(); };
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
            Ui(() =>
            {
                toastLabel.Text = msg;
                toastLabel.Visible = true;
                toastLabel.BringToFront();
                toastTimer.Stop();
                toastTimer.Start();
            });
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

        static Button MakeBtn(string text, bool primary = false, int w = 110, int h = 32, bool small = false)
        {
            var b = new Button
            {
                Text = text, Width = w, Height = h, FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", small ? 9F : 9.5F, primary ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand, TabStop = true
            };
            b.FlatAppearance.BorderSize = primary ? 0 : 1;
            b.FlatAppearance.BorderColor = LineColor;
            if (primary) { b.BackColor = Green; b.ForeColor = Color.White; b.FlatAppearance.MouseOverBackColor = GreenDark; }
            else { b.BackColor = Color.White; b.ForeColor = Ink; b.FlatAppearance.MouseOverBackColor = SoftGreen; }
            return b;
        }

        static TextBox MakeBox(TextBox tb, int x, int y, int w, bool password = false, bool mono = false)
        {
            tb.Location = new Point(x, y); tb.Width = w; tb.Height = 30;
            tb.BorderStyle = BorderStyle.FixedSingle; tb.Font = new Font(mono ? "Consolas" : "Microsoft YaHei UI", 10.5F);
            tb.BackColor = Color.White; tb.ForeColor = Ink;
            if (password) tb.UseSystemPasswordChar = true;
            return tb;
        }

        static Panel CardPanel(int x, int y, int w, int h)
        {
            var p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = Card };
            p.Paint += (s, e) =>
            {
                using (var pen = new Pen(LineColor)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
            };
            return p;
        }

        // ============================ 认证界面 ============================

        void BuildAuth()
        {
            authView = new Panel { BackColor = Paper };
            var hero = new Panel { Location = new Point(0, 0), Size = new Size(420, 800), BackColor = Forest };
            hero.Controls.Add(new Label { Text = "岚", Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold), ForeColor = Forest, BackColor = Lime, Size = new Size(42, 42), TextAlign = ContentAlignment.MiddleCenter, Location = new Point(52, 52) });
            hero.Controls.Add(Lbl("岚桥联机  LANQIAO PLAY", 12.5F, Color.White, true, 104, 60));
            hero.Controls.Add(new Label { Text = "和朋友，\n像在同一个局域网。", AutoSize = true, ForeColor = Color.White, Font = new Font("Microsoft YaHei UI", 24F, FontStyle.Bold), Location = new Point(52, 170) });
            var lead = new Label
            {
                Text = "装上客户端、注册账号，加好友或输入 6 位房间码，\n就能加入朋友的《我的世界》世界。房间流量由岚桥\n服务端中转，双方都不需要公网 IP。",
                AutoSize = true, ForeColor = Color.FromArgb(200, 238, 244, 239),
                Font = new Font("Microsoft YaHei UI", 10.5F), Location = new Point(52, 310)
            };
            hero.Controls.Add(lead);
            hero.Controls.Add(new Label
            {
                Text = "●  Minecraft Java 版 · 对局域网开放 / 专用服都能连\n●  房间码 + 好友，不用折腾端口映射\n●  服务端中转，家宽 NAT 也能连通",
                AutoSize = true, ForeColor = Color.FromArgb(225, 238, 244, 239),
                Font = new Font("Microsoft YaHei UI", 10F), Location = new Point(52, 420)
            });
            hero.Controls.Add(new Label { Text = "v" + Program.Version + " · 岚桥联机 · 原生轻量客户端", AutoSize = true, ForeColor = Color.FromArgb(120, 238, 244, 239), Font = new Font("Microsoft YaHei UI", 8.5F), Location = new Point(52, 720) });
            authView.Controls.Add(hero);

            authRight = new Panel { BackColor = Paper, Location = new Point(420, 0), Size = new Size(680, 800) };
            authView.Controls.Add(authRight);
            card = new Panel { Size = new Size(400, 470), BackColor = Card };
            card.Paint += (s, e) => { using (var pen = new Pen(LineColor)) e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1); };
            authRight.Controls.Add(card);
            Action layoutAuth = () =>
            {
                int w = Math.Max(560, authView.ClientSize.Width);
                int h = Math.Max(300, authView.ClientSize.Height);
                int heroW = Math.Min(420, Math.Max(0, w - 460));
                hero.SetBounds(0, 0, heroW, h);
                hero.Visible = heroW > 100;
                authRight.SetBounds(heroW, 0, w - heroW, h);
                CenterAuthCard?.Invoke();
            };
            authView.Resize += (s, e) => layoutAuth();
            CenterAuthCard = () =>
            {
                card.Left = Math.Max(0, (authRight.ClientSize.Width - card.Width) / 2);
                card.Top = Math.Max(0, (authRight.ClientSize.Height - card.Height) / 2);
            };

            tabLoginBtn = MakeBtn("登录", false, 120, 34);
            tabRegBtn = MakeBtn("注册", false, 120, 34);
            tabLoginBtn.Location = new Point(18, 16); tabRegBtn.Location = new Point(136, 16);
            tabLoginBtn.Click += (s, e) => ShowAuthTab(true);
            tabRegBtn.Click += (s, e) => ShowAuthTab(false);
            card.Controls.Add(tabLoginBtn); card.Controls.Add(tabRegBtn);

            // 登录
            loginPanel = new Panel { Location = new Point(18, 64), Size = new Size(364, 320), BackColor = Card };
            loginPanel.Controls.Add(Lbl("邮箱", 9F, Muted, false, 0, 0));
            loginEmail = MakeBox(new TextBox(), 0, 22, 360);
            loginPanel.Controls.Add(loginEmail);
            loginPanel.Controls.Add(Lbl("密码", 9F, Muted, false, 0, 68));
            loginPass = MakeBox(new TextBox(), 0, 90, 360, true);
            loginPanel.Controls.Add(loginPass);
            loginBtn = MakeBtn("登录", true, 360, 42);
            loginBtn.Location = new Point(0, 140); loginBtn.Click += async (s, e) => await DoLoginAsync();
            loginPanel.Controls.Add(loginBtn);
            loginPass.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; loginBtn.PerformClick(); } };
            card.Controls.Add(loginPanel);

            // 注册
            regPanel = new Panel { Location = new Point(18, 64), Size = new Size(364, 400), BackColor = Card, Visible = false };
            regPanel.Controls.Add(Lbl("邮箱 *", 9F, Muted, false, 0, 0));
            regEmail = MakeBox(new TextBox(), 0, 21, 360); regPanel.Controls.Add(regEmail);
            regPanel.Controls.Add(Lbl("昵称（可留空）", 9F, Muted, false, 0, 57));
            regNick = MakeBox(new TextBox(), 0, 78, 360); regPanel.Controls.Add(regNick);
            regPanel.Controls.Add(Lbl("密码 *（至少 8 位）", 9F, Muted, false, 0, 114));
            regPass = MakeBox(new TextBox(), 0, 135, 360, true); regPanel.Controls.Add(regPass);
            regPanel.Controls.Add(Lbl("确认密码 *", 9F, Muted, false, 0, 171));
            regPass2 = MakeBox(new TextBox(), 0, 192, 360, true); regPanel.Controls.Add(regPass2);
            regPanel.Controls.Add(Lbl("邮箱验证码（已开启邮箱验证，点“发送验证码”查收）", 9F, Muted, false, 0, 228));
            regCode = MakeBox(new TextBox(), 0, 249, 190); regPanel.Controls.Add(regCode);
            sendCodeBtn = MakeBtn("发送验证码", false, 160, 30, true);
            sendCodeBtn.Location = new Point(200, 249); sendCodeBtn.Click += async (s, e) => await DoSendCodeAsync();
            regPanel.Controls.Add(sendCodeBtn);
            registerBtn = MakeBtn("注册并登录", true, 360, 42);
            registerBtn.Location = new Point(0, 292); registerBtn.Click += async (s, e) => await DoRegisterAsync();
            regPanel.Controls.Add(registerBtn);
            card.Controls.Add(regPanel);

            authMsg = new Label { AutoSize = false, Location = new Point(18, 424), Size = new Size(364, 38), ForeColor = Danger, Font = new Font("Microsoft YaHei UI", 9F), BackColor = Color.Transparent };
            card.Controls.Add(authMsg);
            ShowAuthTab(true);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int GetDpiForWindow(IntPtr hwnd);

        void FitToScreen()
        {
            // DPI 虚拟化下 Screen.WorkingArea 与窗口坐标的换算不可靠：直接贴左上角、尺寸取保守值（1100×680）。
            var wa = Screen.FromControl(this).WorkingArea;
            Width = Math.Min(1100, Math.Max(900, wa.Width));
            Height = Math.Min(680, Math.Max(600, wa.Height));
            Left = 12;
            Top = 12;
        }

        Action CenterAuthCard;

        void ShowAuthTab(bool login)
        {
            loginPanel.Visible = login; regPanel.Visible = !login;
            tabLoginBtn.BackColor = login ? Color.White : Color.FromArgb(0xec, 0xea, 0xe2);
            tabLoginBtn.ForeColor = login ? Ink : Muted;
            tabRegBtn.BackColor = !login ? Color.White : Color.FromArgb(0xec, 0xea, 0xe2);
            tabRegBtn.ForeColor = !login ? Ink : Muted;
            authMsg.Text = "";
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
            CenterAuthCard?.Invoke();
        }

        void DoLogout()
        {
            token = null;
            api.Token = null;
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

            // 顶栏
            topBar.Paint += (s, e) => { using (var pen = new Pen(LineColor)) e.Graphics.DrawLine(pen, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1); };
            topBar.Controls.Add(new Label { Text = "岚", Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold), ForeColor = Forest, BackColor = Lime, Size = new Size(30, 30), TextAlign = ContentAlignment.MiddleCenter, Location = new Point(20, 13) });
            topBar.Controls.Add(Lbl("岚桥联机", 12.5F, Ink, true, 58, 16));

            var topRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Card, Padding = new Padding(0, 13, 16, 0) };
            logoutBtn = MakeBtn("退出", false, 62, 30, true); logoutBtn.Click += (s, e) => DoLogout();
            helpBtn = MakeBtn("怎么联机？", false, 92, 30, true); helpBtn.Click += (s, e) => ShowHelp();
            meLabel = Lbl("", 9.5F, Ink, true); meLabel.AutoSize = true; meLabel.Margin = new Padding(0, 6, 12, 0);
            presenceLabel = Lbl("● 连接中…", 9F, Muted); presenceLabel.AutoSize = true; presenceLabel.Margin = new Padding(0, 6, 12, 0);
            topRight.Controls.Add(logoutBtn); topRight.Controls.Add(helpBtn); topRight.Controls.Add(meLabel); topRight.Controls.Add(presenceLabel);
            topBar.Controls.Add(topRight);

            // 左侧导航
            navFriends = MakeBtn("好友", false, 150, 40); navFriends.Location = new Point(10, 18);
            navRoom = MakeBtn("联机房间", false, 150, 40); navRoom.Location = new Point(10, 64);
            navFriends.FlatAppearance.BorderSize = 0; navRoom.FlatAppearance.BorderSize = 0;
            navFriends.BackColor = Forest; navRoom.BackColor = Forest;
            navFriends.ForeColor = Color.FromArgb(190, 238, 244, 239); navRoom.ForeColor = Color.FromArgb(190, 238, 244, 239);
            navFriends.TextAlign = ContentAlignment.MiddleLeft; navRoom.TextAlign = ContentAlignment.MiddleLeft;
            navFriends.Padding = new Padding(10, 0, 0, 0); navRoom.Padding = new Padding(10, 0, 0, 0);
            navFriends.Click += (s, e) => SwitchTab(0);
            navRoom.Click += (s, e) => SwitchTab(1);
            leftPanel.Controls.Add(navFriends); leftPanel.Controls.Add(navRoom);
            versionLabel = Lbl("v" + Program.Version, 8F, Color.FromArgb(120, 238, 244, 239), false, 16, 580);
            leftPanel.Controls.Add(versionLabel);
            var helpLink = new LinkLabel { Text = "怎么联机？", AutoSize = true, Location = new Point(16, 600), LinkColor = Color.FromArgb(160, 198, 241, 109), ActiveLinkColor = Lime, Font = new Font("Microsoft YaHei UI", 8.5F), BackColor = Color.Transparent };
            helpLink.LinkClicked += (s, e) => ShowHelp();
            leftPanel.Controls.Add(helpLink);
            leftPanel.Resize += (s, e) =>
            {
                versionLabel.Left = 16; helpLink.Left = 16;
                versionLabel.Top = Math.Max(120, leftPanel.ClientSize.Height - 46);
                helpLink.Top = Math.Max(140, leftPanel.ClientSize.Height - 26);
            };

            // 更新横幅
            bannerText = Lbl("发现新版本", 9.5F, Ink, false, 16, 9);
            bannerBtn = MakeBtn("查看并更新", true, 96, 26, true); bannerDismiss = MakeBtn("稍后", false, 56, 26, true);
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
            navFriends.BackColor = idx == 0 ? Color.FromArgb(0x2b, 0x4a, 0x3d) : Forest;
            navRoom.BackColor = idx == 1 ? Color.FromArgb(0x2b, 0x4a, 0x3d) : Forest;
            navFriends.ForeColor = idx == 0 ? Lime : Color.FromArgb(190, 238, 244, 239);
            navRoom.ForeColor = idx == 1 ? Lime : Color.FromArgb(190, 238, 244, 239);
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
            myCodeCard = new Panel { Location = new Point(14, 14), Size = new Size(878, 76), BackColor = Forest };
            myCodeCard.Controls.Add(Lbl("我的好友码", 8.5F, Color.FromArgb(170, 238, 244, 239), false, 16, 10));
            myCodeLabel = new Label { AutoSize = true, Location = new Point(16, 28), ForeColor = Lime, Font = new Font("Consolas", 24F, FontStyle.Bold), BackColor = Color.Transparent, Text = "------" };
            myCodeCard.Controls.Add(myCodeLabel);
            copyCodeBtn = MakeBtn("复制好友码", false, 96, 28, true); copyCodeBtn.Location = new Point(766, 24); copyCodeBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            copyCodeBtn.BackColor = Color.FromArgb(0x2b, 0x4a, 0x3d); copyCodeBtn.ForeColor = Color.White; copyCodeBtn.FlatAppearance.BorderColor = Color.FromArgb(0x3f, 0x5f, 0x50);
            copyCodeBtn.Click += (s, e) => { if (me != null) CopyText(me.friend_code, "已复制好友码"); };
            myCodeCard.Controls.Add(copyCodeBtn);

            var addCard = CardPanel(14, 100, 878, 96);
            addCard.Controls.Add(Lbl("添加好友", 10.5F, Ink, true, 14, 10));
            addCard.Controls.Add(Lbl("输入对方的好友码（6 位）或注册邮箱，发送好友申请。", 8.5F, Muted, false, 14, 32));
            addFriendInput = MakeBox(new TextBox(), 14, 54, 330);
            addFriendBtn = MakeBtn("发送申请", true, 96, 30, true); addFriendBtn.Location = new Point(352, 54);
            addFriendBtn.Click += async (s, e) => await DoAddFriendAsync();
            addFriendInput.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; addFriendBtn.PerformClick(); } };
            addCard.Controls.Add(addFriendInput); addCard.Controls.Add(addFriendBtn);
            friendsPanel.Controls.Add(myCodeCard); friendsPanel.Controls.Add(addCard);

            friendsFlow = new FlowLayoutPanel { Location = new Point(14, 206), Size = new Size(878, 380), FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Paper, Padding = new Padding(0) };
            friendsPanel.Controls.Add(friendsFlow);
        }

        Panel RowBase(int w, int h)
        {
            var row = new Panel { Width = w, Height = h, BackColor = Card, Margin = new Padding(0, 0, 0, 6) };
            row.Paint += (s, e) => { using (var pen = new Pen(LineColor)) e.Graphics.DrawRectangle(pen, 0, 0, row.Width - 1, row.Height - 1); };
            return row;
        }

        void RenderFriends()
        {
            if (friends == null) friends = new FriendsDto();
            var inc = friends.incoming ?? new List<FriendRequestDto>();
            var outg = friends.outgoing ?? new List<FriendRequestDto>();
            var fl = friends.friends ?? new List<FriendDto>();
            friendsFlow.SuspendLayout();
            friendsFlow.Controls.Clear();
            int w = 840;
            if (me != null) myCodeLabel.Text = me.friend_code;
            if (inc.Count > 0)
            {
                friendsFlow.Controls.Add(new Label { Text = "收到的好友申请", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Margin = new Padding(2, 2, 0, 4) });
                foreach (var r in inc)
                {
                    var row = RowBase(w, 54);
                    row.Controls.Add(Lbl(r.user != null ? r.user.nickname : "?", 10F, Ink, true, 12, 8));
                    row.Controls.Add(Lbl((r.user != null ? r.user.email : "") + " · 好友码 " + (r.user != null ? r.user.friend_code : ""), 8.5F, Muted, false, 12, 30));
                    var accept = MakeBtn("接受", true, 64, 28, true); accept.Location = new Point(w - 160, 13);
                    var reject = MakeBtn("拒绝", false, 64, 28, true); reject.Location = new Point(w - 88, 13);
                    long rid = r.request_id;
                    accept.Click += async (s, e) => await RespondFriend(rid, true);
                    reject.Click += async (s, e) => await RespondFriend(rid, false);
                    row.Controls.Add(accept); row.Controls.Add(reject);
                    friendsFlow.Controls.Add(row);
                }
            }
            if (outg.Count > 0)
            {
                friendsFlow.Controls.Add(new Label { Text = "我发出的申请（等待对方同意）", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Margin = new Padding(2, 8, 0, 4) });
                foreach (var r in outg)
                {
                    var row = RowBase(w, 50);
                    row.Controls.Add(Lbl((r.user != null ? r.user.nickname : "?") + "  ·  " + (r.user != null ? r.user.email : "") + "  ·  好友码 " + (r.user != null ? r.user.friend_code : ""), 9.5F, Ink, false, 12, 15));
                    friendsFlow.Controls.Add(row);
                }
            }
            friendsFlow.Controls.Add(new Label { Text = "我的好友（" + fl.Count + "）", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Margin = new Padding(2, 8, 0, 4) });
            if (fl.Count == 0)
            {
                friendsFlow.Controls.Add(new Label { Text = "还没有好友。把你的好友码发给朋友，或者在上面输入对方的好友码添加。", AutoSize = true, ForeColor = Color.FromArgb(0x89, 0x93, 0x8c), Font = new Font("Microsoft YaHei UI", 9.5F), Margin = new Padding(6, 10, 0, 0) });
            }
            foreach (var f in fl)
            {
                var row = RowBase(w, 54);
                var dot = new Label { Text = "●", AutoSize = true, ForeColor = f.online ? Color.FromArgb(0x2e, 0x9e, 0x6e) : Color.FromArgb(0xb7, 0xc0, 0xb9), Font = new Font("Microsoft YaHei UI", 11F), Location = new Point(10, 17), BackColor = Color.Transparent };
                row.Controls.Add(dot);
                row.Controls.Add(Lbl(f.nickname, 10F, Ink, true, 34, 8));
                row.Controls.Add(Lbl(f.email + " · 好友码 " + f.friend_code, 8.5F, Muted, false, 34, 30));
                row.Controls.Add(Lbl(f.online ? "在线" : "离线", 8.5F, f.online ? GreenDark : Muted, false, w - 196, 19));
                var del = MakeBtn("删除", false, 56, 28, true); del.Location = new Point(w - 80, 13);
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
                friends = await api.GetAsync<FriendsDto>("/api/friends");
                Ui(RenderFriends);
            }
            catch (ApiException ex) { if (ex.Status == 401) Ui(DoLogout); }
            catch { }
        }

        async Task RespondFriend(long rid, bool accept)
        {
            try
            {
                var body = new Dictionary<string, object> { { "request_id", rid }, { "accept", accept } };
                await api.PostAsync<OkResp>("/api/friends/respond", body);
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
            var cCard = CardPanel(14, 14, 430, 300);
            cCard.Controls.Add(Lbl("创建房间", 11F, Ink, true, 16, 14));
            cCard.Controls.Add(new Label { Text = "你当房主。创建后把 6 位房间码发给朋友。", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Location = new Point(16, 42) });
            cCard.Controls.Add(Lbl("房间名", 9F, Muted, false, 16, 78));
            roomName = MakeBox(new TextBox(), 16, 100, 396); cCard.Controls.Add(roomName);
            cCard.Controls.Add(Lbl("人数上限", 9F, Muted, false, 16, 142));
            roomMax = new ComboBox { Location = new Point(16, 164), Width = 120, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Microsoft YaHei UI", 10F) };
            roomMax.Items.AddRange(new object[] { "4 人", "6 人", "8 人", "16 人" });
            roomMax.SelectedIndex = 2;
            cCard.Controls.Add(roomMax);
            createRoomBtn = MakeBtn("创建房间", true, 396, 40); createRoomBtn.Location = new Point(16, 232);
            createRoomBtn.Click += async (s, e) => await DoCreateRoomAsync();
            cCard.Controls.Add(createRoomBtn);

            var jCard = CardPanel(468, 14, 420, 300);
            jCard.Controls.Add(Lbl("加入房间", 11F, Ink, true, 16, 14));
            jCard.Controls.Add(new Label { Text = "输入房主给你的 6 位房间码，加入后即可连上房主的《我的世界》。", AutoSize = true, ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), Location = new Point(16, 42) });
            jCard.Controls.Add(Lbl("房间码", 9F, Muted, false, 16, 78));
            joinCode = MakeBox(new TextBox(), 16, 100, 250, false, true); joinCode.CharacterCasing = CharacterCasing.Upper; joinCode.MaxLength = 6;
            jCard.Controls.Add(joinCode);
            joinRoomBtn = MakeBtn("加入房间", true, 396, 40); joinRoomBtn.Location = new Point(16, 150);
            joinRoomBtn.Click += async (s, e) => await DoJoinRoomAsync();
            joinCode.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; joinRoomBtn.PerformClick(); } };
            jCard.Controls.Add(joinRoomBtn);
            jCard.Controls.Add(new Label { Text = "没有房间？让朋友先创建一个，把房间码发给你。", AutoSize = true, ForeColor = Color.FromArgb(0x89, 0x93, 0x8c), Font = new Font("Microsoft YaHei UI", 8.5F), Location = new Point(16, 220) });
            noRoomBox.Controls.Add(cCard); noRoomBox.Controls.Add(jCard);
            roomPanel.Controls.Add(noRoomBox);

            inRoomBox = new Panel { Location = new Point(0, 0), Size = new Size(906, 640), BackColor = Paper, Visible = false };
            roomHead = CardPanel(14, 14, 878, 110);
            roomHead.Controls.Add(Lbl("房间码（发给朋友）", 8.5F, Muted, false, 16, 10));
            roomCodeLabel = new Label { AutoSize = true, Location = new Point(14, 26), ForeColor = GreenDark, Font = new Font("Consolas", 28F, FontStyle.Bold), BackColor = Color.Transparent, Text = "------" };
            roomHead.Controls.Add(roomCodeLabel);
            roomMetaLabel = Lbl("", 9F, Muted, false, 16, 80);
            roomHead.Controls.Add(roomMetaLabel);
            copyRoomCodeBtn = MakeBtn("复制房间码", false, 92, 30, true);
            leaveRoomBtn = MakeBtn("离开房间", false, 92, 30, true);
            closeRoomBtn = MakeBtn("解散房间", false, 92, 30, true);
            copyRoomCodeBtn.Anchor = leaveRoomBtn.Anchor = closeRoomBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            copyRoomCodeBtn.Location = new Point(578, 40); leaveRoomBtn.Location = new Point(676, 40); closeRoomBtn.Location = new Point(774, 40);
            copyRoomCodeBtn.Click += (s, e) => { if (room != null) CopyText(room.code, "已复制房间码"); };
            leaveRoomBtn.Click += async (s, e) => await DoLeaveRoomAsync();
            closeRoomBtn.Click += async (s, e) => await DoCloseRoomAsync();
            roomHead.Controls.Add(copyRoomCodeBtn); roomHead.Controls.Add(leaveRoomBtn); roomHead.Controls.Add(closeRoomBtn);
            inRoomBox.Controls.Add(roomHead);

            relayCard = CardPanel(14, 138, 440, 360);
            relayTitle = Lbl("联机中转", 11F, Ink, true, 16, 14);
            relayCard.Controls.Add(relayTitle);
            relayDesc = new Label { AutoSize = false, Location = new Point(16, 44), Size = new Size(408, 66), ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 8.5F), BackColor = Color.Transparent };
            relayCard.Controls.Add(relayDesc);

            hostBox = new Panel { Location = new Point(0, 0), Size = new Size(440, 360), BackColor = Color.Transparent };
            hostBox.Controls.Add(Lbl("Minecraft 端口", 9F, Muted, false, 16, 112));
            hostPort = MakeBox(new TextBox(), 16, 134, 130); hostPort.Text = "25565";
            hostBox.Controls.Add(hostPort);
            hostStartBtn = MakeBtn("开启中转", true, 100, 32); hostStartBtn.Location = new Point(158, 133);
            hostStartBtn.Click += async (s, e) => await DoHostStartAsync();
            hostStopBtn = MakeBtn("停止", false, 70, 32); hostStopBtn.Location = new Point(266, 133); hostStopBtn.Visible = false;
            hostStopBtn.Click += (s, e) => { relay.Stop(); relayState = "stopped"; relayMode = "host"; RenderRelay(); };
            hostBox.Controls.Add(hostStartBtn); hostBox.Controls.Add(hostStopBtn);
            hostStatus = new Label { AutoSize = false, Location = new Point(16, 178), Size = new Size(408, 70), ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 9.5F), BackColor = Color.Transparent };
            hostBox.Controls.Add(hostStatus);
            relayCard.Controls.Add(hostBox);

            memberBox = new Panel { Location = new Point(0, 0), Size = new Size(440, 360), BackColor = Color.Transparent, Visible = false };
            memberBox.Controls.Add(Lbl("本地端口（默认 25565，被占用会自动换）", 9F, Muted, false, 16, 112));
            memberPort = MakeBox(new TextBox(), 16, 134, 130); memberPort.Text = "25565";
            memberBox.Controls.Add(memberPort);
            memberStartBtn = MakeBtn("连接房间", true, 100, 32); memberStartBtn.Location = new Point(158, 133);
            memberStartBtn.Click += async (s, e) => await DoMemberStartAsync();
            memberStopBtn = MakeBtn("断开", false, 70, 32); memberStopBtn.Location = new Point(266, 133); memberStopBtn.Visible = false;
            memberStopBtn.Click += (s, e) => { relay.Stop(); relayState = "stopped"; relayMode = "member"; RenderRelay(); };
            memberBox.Controls.Add(memberStartBtn); memberBox.Controls.Add(memberStopBtn);

            connectBox = new Panel { Location = new Point(16, 180), Size = new Size(408, 86), BackColor = SoftGreen, Visible = false };
            connectBox.Controls.Add(Lbl("在 Minecraft 里「多人游戏 → 直接连接」这个地址：", 8.5F, Muted, false, 10, 8));
            connectAddr = new Label { AutoSize = true, Location = new Point(10, 28), ForeColor = Ink, Font = new Font("Consolas", 18F, FontStyle.Bold), BackColor = Color.Transparent, Text = "127.0.0.1:25565" };
            connectBox.Controls.Add(connectAddr);
            copyAddrBtn = MakeBtn("复制地址", false, 80, 26, true); copyAddrBtn.Location = new Point(318, 30);
            copyAddrBtn.Click += (s, e) => { if (relayPort > 0) CopyText("127.0.0.1:" + relayPort, "已复制地址"); };
            connectBox.Controls.Add(copyAddrBtn);
            memberBox.Controls.Add(connectBox);
            memberStatus = new Label { AutoSize = false, Location = new Point(16, 274), Size = new Size(408, 70), ForeColor = Muted, Font = new Font("Microsoft YaHei UI", 9.5F), BackColor = Color.Transparent };
            memberBox.Controls.Add(memberStatus);
            relayCard.Controls.Add(memberBox);
            inRoomBox.Controls.Add(relayCard);

            membersCard = CardPanel(468, 138, 424, 360);
            memberCountLabel = Lbl("房间成员", 11F, Ink, true, 14, 14);
            membersCard.Controls.Add(memberCountLabel);
            membersFlow = new FlowLayoutPanel { Location = new Point(12, 46), Size = new Size(398, 300), FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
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

            // relay boxes
            hostBox.Visible = isHost; memberBox.Visible = !isHost;
            relayTitle.Text = isHost ? "联机中转（房主）" : "联机中转（成员）";
            relayDesc.Text = isHost
                ? "先在游戏里：单人游戏 → 对局域网开放（聊天栏会显示“本地游戏已在端口 xxxxx 上开启”），或启动一个专用服务器（默认 25565）。下面填这个端口，再点“开启中转”。"
                : "点击“连接房间”，客户端会在本机开一个入口；然后在 Minecraft 里用 多人游戏 → 直接连接 填下面的地址即可。";
            RenderRelay();

            // members
            var ms = room.members ?? new List<MemberDto>();
            memberCountLabel.Text = "房间成员（" + ms.Count + "）";
            membersFlow.SuspendLayout();
            membersFlow.Controls.Clear();
            foreach (var m in ms)
            {
                var row = new Panel { Width = 368, Height = 52, BackColor = Card, Margin = new Padding(0, 0, 0, 6) };
                row.Paint += (s, e) => { using (var pen = new Pen(LineColor)) e.Graphics.DrawRectangle(pen, 0, 0, row.Width - 1, row.Height - 1); };
                row.Controls.Add(new Label { Text = "●", AutoSize = true, ForeColor = m.online ? Color.FromArgb(0x2e, 0x9e, 0x6e) : Color.FromArgb(0xb7, 0xc0, 0xb9), Font = new Font("Microsoft YaHei UI", 10F), Location = new Point(8, 17), BackColor = Color.Transparent });
                row.Controls.Add(Lbl((m.nickname ?? m.email) + (m.is_host ? "（房主）" : ""), 9.5F, Ink, true, 28, 8));
                row.Controls.Add(Lbl(m.email + " · " + (m.online ? "在线" : "离线"), 8F, Muted, false, 28, 29));
                if (isHost && !m.is_host)
                {
                    var kick = MakeBtn("移出", false, 50, 26, true); kick.Location = new Point(306, 13);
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
                hostStartBtn.Visible = !on; hostStopBtn.Visible = on; hostPort.Enabled = !on;
            }
            else
            {
                memberStatus.Text = text; memberStatus.ForeColor = col;
                bool started = relayState == "online" || relayState == "host_ready" || relayState == "host_gone" || relayState == "connecting";
                memberStartBtn.Visible = !started; memberStopBtn.Visible = started; memberPort.Enabled = !started;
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
                "如果房主开的是专用服务器（server.properties 的 server-port，默认 25565），第 1 步跳过，端口填 25565 即可。",
                "岚桥联机 · 怎么联机？", MessageBoxButtons.OK, MessageBoxIcon.Information);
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

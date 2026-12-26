using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    static class Program
    {
    public const string Version = "0.6.5";

        [STAThread]
        static void Main(string[] args)
        {
            ServerConfig.Init(args);
            try { System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12 | System.Net.SecurityProtocolType.Tls11; System.Net.ServicePointManager.Expect100Continue = false; } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length >= 2 && args[0] == "--logo")
            {
                try
                {
                    using (var bmp = new System.Drawing.Bitmap(512, 512, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                    {
                        g.Clear(System.Drawing.Color.Transparent);
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                        Hb.DrawLogo(g, new System.Drawing.RectangleF(40, 56, 432, 432));
                        bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch (Exception ex) { try { File.WriteAllText(args[1] + ".err.txt", ex.ToString()); } catch { } }
                return;
            }
            if (args.Length >= 2 && args[0] == "--dialog")
            {
                try
                {
                    using (var d = new HbInputDialog("编辑个人资料", new[] { "昵称（≤20 字）", "简介（≤100 字）" }, new[] { "junyu", "喜欢摸鱼听歌的岚桥用户～" }))
                    {
                        d.StartPosition = FormStartPosition.Manual; d.Location = new System.Drawing.Point(-3000, -3000);
                        d.Show(); Application.DoEvents();
                        var t0 = DateTime.Now; while ((DateTime.Now - t0).TotalMilliseconds < 500) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
                        using (var bmp = new System.Drawing.Bitmap(d.Width, d.Height))
                        {
                            d.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, d.Width, d.Height));
                            bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                        }
                        d.Close();
                    }
                }
                catch (Exception ex) { try { File.WriteAllText(args[1] + ".err.txt", ex.ToString()); } catch { } }
                return;
            }
            if (args.Length >= 2 && args[0] == "--demo")
            {
                // 自检截图专用：离线运行，不读取/覆盖本机真实登录态，也不请求线上服务器，保证画面由下方演示数据决定。
                string demoPrevBase = ServerConfig.Base, demoPrevSource = ServerConfig.Source; string demoBackupToken = AutoLogin.LoadToken(); AutoLogin.ClearToken();
                ServerConfig.Base = "http://127.0.0.1:9"; ServerConfig.Source = "自检离线";
                try
                {
                    using (var f = new HandbookForm())
                    {
                        f.StartPosition = FormStartPosition.Manual; f.Location = new System.Drawing.Point(-3000, -3000);
                        f.user = new UserDto { id = 1, email = "junyu@example.com", nickname = "junyu", friend_code = "LQ-8K2M" };
                        f.tunData = new TunList { tunnels = new List<Tun> {
                            new Tun { id = "1", name = "书房 NAS", node = "主节点", rules = new List<TunRule> { new TunRule { type = "http", domain = "nas.example.com" }, new TunRule { type = "http", domain = "mc.example.com" }, new TunRule { type = "tcp", remote_port = 25566 } } },
                            new Tun { id = "2", name = "宿舍台式机", node = "主节点", rules = new List<TunRule> { new TunRule { type = "http", domain = "mygame.example.com" } } } } };
                        f.traffic = new TrafficDto { today_in = 1331439861, today_out = 4080218931, online = 1, rules_total = 3 };
                        f.ShowMain();
                        if (args.Length >= 3) f.page = args[2];
                        if (args.Length >= 4)
                        {
                            var wh = args[3].Split('x');
                            f.ClientSize = new System.Drawing.Size(int.Parse(wh[0]), int.Parse(wh[1]));
                        }
                        f.Show(); Application.DoEvents();
                        var t0 = DateTime.Now; while ((DateTime.Now - t0).TotalMilliseconds < 700) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                        // Shown 事件里的自动登录在离线状态下会切回登录页，这里重新回到演示主界面并保持演示数据。
                        f.ShowMain();
                        f.ApplyDemoFixtures();
                        // 可选：第 5 个参数传 empty 时渲染「还没有隧道」空状态（用于检查空态手账照片墙）
                        if (args.Length >= 5 && string.Equals(args[4], "empty", StringComparison.OrdinalIgnoreCase))
                        {
                            f.tunData = new TunList { tunnels = new List<Tun>() };
                            f.traffic = new TrafficDto { today_in = 0, today_out = 0, online = 0, rules_total = 0, cur_conns = 0 };
                        }
                        // 演示截图里用示例地址展示，不再发起任何线上请求。
                        ServerConfig.Base = "https://play.example.com"; ServerConfig.Source = "自检演示";
                        if (args.Length >= 3) { f.page = args[2]; f.Invalidate(); }
                        Application.DoEvents();
                        var t1 = DateTime.Now; while ((DateTime.Now - t1).TotalMilliseconds < 7000) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                        using (var bmp = new System.Drawing.Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                        {
                            f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                            bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                        }
                        f.Close();
                    }
                }
                catch (Exception ex) { try { File.WriteAllText(args[1] + ".err.txt", ex.ToString()); } catch { } }
                finally { ServerConfig.Base = demoPrevBase; ServerConfig.Source = demoPrevSource; if (demoBackupToken != "") AutoLogin.SaveToken(demoBackupToken); }
                return;
            }
            if (args.Length >= 3 && args[0] == "--bilitest")
            {
                // 开发自检：离屏打开内置 B 站播放器，验证 MediaPlayer 能取流并播放 >2 秒；结果写入 args[1]
                string report = args[1]; string bvid = args[2];
                try
                {
                    string tk = Environment.GetEnvironmentVariable("LQ_TEST_TOKEN") ?? "";
                    if (tk == "") { System.IO.File.WriteAllText(report, "ERR no LQ_TEST_TOKEN"); return; }
                    var cli = new ApiClient { Token = tk };
                    using (var f = new BiliPlayerForm(cli, bvid, ""))
                    {
                        f.StartPosition = FormStartPosition.Manual; f.Location = new System.Drawing.Point(-3000, -3000);
                        f.Show(); Application.DoEvents();
                        var t0 = DateTime.Now; double maxPos = 0; string lastState = "";
                        while ((DateTime.Now - t0).TotalSeconds < 22)
                        {
                            Application.DoEvents(); System.Threading.Thread.Sleep(100);
                            lastState = f.DebugState; if (f.DebugPosition > maxPos) maxPos = f.DebugPosition;
                            if (lastState.StartsWith("error:")) break;
                            if (lastState == "playing" && maxPos > 2.5) break;
                        }
                        System.IO.File.WriteAllText(report, "state=" + lastState + " pos=" + maxPos.ToString("0.00") + " total=" + f.DebugTotal.ToString("0") + " title=" + f.DebugTitle + " elapsed=" + (DateTime.Now - t0).TotalSeconds.ToString("0.0"));
                        f.Close();
                    }
                }
                catch (Exception ex) { try { System.IO.File.WriteAllText(report, "ERR " + ex); } catch { } }
                return;
            }
            if (args.Length >= 2 && args[0] == "--render")
            {
                string backup = AutoLogin.LoadToken(); AutoLogin.ClearToken();
                try
                {
                    using (var f = new HandbookForm())
                    {
                        f.StartPosition = FormStartPosition.Manual; f.Location = new System.Drawing.Point(-2000, -2000);
                        f.Show(); Application.DoEvents();
                        if (args.Length >= 3 && args[2] == "max") { f.WindowState = FormWindowState.Maximized; Application.DoEvents(); }
                        var t0 = DateTime.Now; while ((DateTime.Now - t0).TotalMilliseconds < 1400) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                        using (var bmp = new System.Drawing.Bitmap(f.ClientSize.Width, f.ClientSize.Height))
                        {
                            f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.ClientSize.Width, f.ClientSize.Height));
                            bmp.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                        }
                        f.Close();
                    }
                }
                catch (Exception ex) { try { File.WriteAllText(args[1] + ".err.txt", ex.ToString()); } catch { } }
                finally { if (backup != "") AutoLogin.SaveToken(backup); }
                return;
            }

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s2, e2) => { try { System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "lanqiao-play-client", "crash.log"), DateTime.Now.ToString("s") + " " + e2.Exception + "\r\n"); } catch { } MessageBox.Show("出了点小问题：" + e2.Exception.Message + "\n（详情已写入 crash.log）", "岚桥 LANQIAO"); };
            Application.Run(new HandbookForm());
        }
    }

    /// <summary>
    /// 服务端地址配置。默认 https://play.example.com（或编译时 DefaultBase）。
    /// 优先级：命令行 --server &lt;url&gt; &gt; 环境变量 LQ_PLAY_SERVER &gt; 客户端里「切换服务器」保存的地址(%LOCALAPPDATA%\lanqiao-play-client\server.txt)
    ///        &gt; exe 同目录 server.txt &gt; 内置默认。
    /// </summary>
    public static class ServerConfig
    {
        public const string DefaultBase = "https://play.example.com";
        public static string Base = DefaultBase;
        public static string Source = "内置默认";

        public static string WsBase { get { return Base.Replace("https://", "wss://").Replace("http://", "ws://"); } }

        static string LocalFile()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "lanqiao-play-client", "server.txt");
        }

        static string FirstLine(string file)
        {
            try
            {
                if (!File.Exists(file)) return null;
                foreach (var line in File.ReadAllLines(file))
                {
                    var t = line.Trim();
                    if (t != "" && !t.StartsWith("#")) return t;
                }
            }
            catch { }
            return null;
        }

        /// <summary>把用户输入的地址规范成 https://host（可省略协议）；不合法返回 null。</summary>
        public static string Normalize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            var v = raw.Trim().TrimEnd('/');
            if (v == "") return null;
            if (!v.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !v.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                v = "https://" + v;
            Uri u;
            if (!Uri.TryCreate(v, UriKind.Absolute, out u)) return null;
            if (u.Scheme != "http" && u.Scheme != "https") return null;
            if (string.IsNullOrEmpty(u.Host)) return null;
            return v;
        }

        public static void Init(string[] args)
        {
            string v = null;
            try
            {
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        if ((args[i] == "--server" || args[i] == "-s") && i + 1 < args.Length) { v = args[i + 1]; Source = "启动参数"; break; }
                        if (args[i].StartsWith("--server=")) { v = args[i].Substring("--server=".Length); Source = "启动参数"; break; }
                    }
                }
                if (string.IsNullOrEmpty(v)) { v = Environment.GetEnvironmentVariable("LQ_PLAY_SERVER"); if (!string.IsNullOrEmpty(v)) Source = "环境变量"; }
                if (string.IsNullOrEmpty(v)) { v = FirstLine(LocalFile()); if (!string.IsNullOrEmpty(v)) Source = "客户端设置"; }
                if (string.IsNullOrEmpty(v)) { v = FirstLine(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "server.txt")); if (!string.IsNullOrEmpty(v)) Source = "server.txt"; }
            }
            catch { }
            var n = Normalize(v);
            if (n != null) Base = n;
        }

        /// <summary>保存用户在客户端里选择的服务器；传 null/"" 恢复默认。</summary>
        public static void Save(string url)
        {
            try
            {
                var f = LocalFile();
                if (string.IsNullOrEmpty(url))
                {
                    if (File.Exists(f)) File.Delete(f);
                    Base = DefaultBase; Source = "内置默认";
                    return;
                }
                var n = Normalize(url);
                if (n == null) return;
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, n + "\n");
                Base = n; Source = "客户端设置";
            }
            catch { }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LanqiaoPlay
{
    static class Program
    {
        public const string Version = "0.1.1";
        public const string BaseUrl = "https://play.fmjj.top";

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    /// <summary>主窗口：WebView2 承载界面（renderer/index.html），原生桥接负责房间中转/自更新。</summary>
    public class MainForm : Form
    {
        private WebView2 webView;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private RelayBridge relay;
        private Updater updater;
        private bool closing;

        public MainForm()
        {
            Text = "岚桥联机";
            Width = 1120;
            Height = 800;
            MinimumSize = new Size(900, 620);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(0x0f, 0x21, 0x1b);
            try { Icon = new Icon(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "icon.ico")); } catch { }
            webView = new WebView2 { Dock = DockStyle.Fill };
            Controls.Add(webView);
            Load += async (s, e) => await InitAsync();
            FormClosing += (s, e) => { try { relay?.Stop(); } catch { } };
        }

        private async Task InitAsync()
        {
            var userData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "lanqiao-play-client", "webview");
            Directory.CreateDirectory(userData);
            CoreWebView2Environment env;
            try
            {
                env = await CoreWebView2Environment.CreateAsync(null, userData);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法初始化 WebView2 运行时：\n" + ex.Message + "\n\n请安装 Microsoft Edge WebView2 Runtime（Windows 11 / 新版 Windows 10 已自带）。", "岚桥联机", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Close();
                return;
            }
            await webView.EnsureCoreWebView2Async(env);
            var core = webView.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.WebMessageReceived += OnWebMessage;
            var appDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            core.SetVirtualHostNameToFolderMapping("lqapp.local", appDir, CoreWebView2HostResourceAccessKind.Allow);
            relay = new RelayBridge(this);
            updater = new Updater();
            core.Navigate("https://lqapp.local/renderer/index.html?v=" + Program.Version);
        }

        public void EmitEvent(Dictionary<string, object> evt)
        {
            try
            {
                Post(json.Serialize(new Dictionary<string, object> { { "type", "event" }, { "evt", evt } }));
            }
            catch { }
        }

        public void EmitRelay(string state, string mode, int port = 0, string reason = null)
        {
            var evt = new Dictionary<string, object> { { "type", "relay" }, { "state", state }, { "mode", mode } };
            if (port > 0) evt["port"] = port;
            if (!string.IsNullOrEmpty(reason)) evt["reason"] = reason;
            EmitEvent(evt);
        }

        private void Post(string s)
        {
            if (closing || IsDisposed || webView == null || webView.CoreWebView2 == null) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(() => Post(s))); } catch { }
                return;
            }
            try { webView.CoreWebView2.PostWebMessageAsJson(s); } catch { }
        }

        private void Reply(object id, bool ok, Dictionary<string, object> result = null, string error = null)
        {
            var d = new Dictionary<string, object> { { "type", "reply" }, { "id", id }, { "ok", ok } };
            if (result != null) d["result"] = result;
            if (error != null) d["error"] = error;
            Post(json.Serialize(d));
        }

        private static string Str(Dictionary<string, object> d, string k)
        {
            object v;
            return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : "";
        }

        private static int Int(Dictionary<string, object> d, string k, int def)
        {
            object v;
            if (d != null && d.TryGetValue(k, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return def;
        }

        private async void OnWebMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            Dictionary<string, object> msg;
            try { msg = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson); }
            catch { return; }
            if (msg == null || !msg.ContainsKey("method")) return;
            var method = Convert.ToString(msg["method"]);
            object id = msg.ContainsKey("id") ? msg["id"] : null;
            var args = new Dictionary<string, object>();
            try { if (msg.ContainsKey("args") && msg["args"] is Dictionary<string, object>) args = (Dictionary<string, object>)msg["args"]; } catch { }
            try
            {
                switch (method)
                {
                    case "hostStart":
                        Reply(id, true, new Dictionary<string, object> { { "ok", true } });
                        _ = relay.StartHostAsync(Str(args, "token"), Str(args, "room"), Int(args, "port", 25565));
                        break;
                    case "memberStart":
                        Reply(id, true, new Dictionary<string, object> { { "ok", true } });
                        _ = relay.StartMemberAsync(Str(args, "token"), Str(args, "room"), Int(args, "port", 25565));
                        break;
                    case "roomStop":
                        relay.Stop();
                        Reply(id, true, new Dictionary<string, object> { { "ok", true } });
                        break;
                    case "checkUpdate":
                        {
                            var r = await updater.CheckAsync();
                            Reply(id, true, r);
                            break;
                        }
                    case "applyUpdate":
                        {
                            var r = await updater.ApplyAsync(Str(args, "url"), Str(args, "sha256"), Str(args, "version"));
                            Reply(id, true, r);
                            if (r.ContainsKey("applied") && Convert.ToBoolean(r["applied"]))
                            {
                                await Task.Delay(800);
                                closing = true;
                                try { BeginInvoke(new Action(() => Application.Exit())); } catch { }
                            }
                            break;
                        }
                    case "openUrl":
                        {
                            var url = Str(args, "url");
                            if (url.StartsWith("http://") || url.StartsWith("https://"))
                            {
                                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
                            }
                            Reply(id, true, new Dictionary<string, object> { { "ok", true } });
                            break;
                        }
                    case "message":
                        {
                            MessageBox.Show(Str(args, "message"), string.IsNullOrEmpty(Str(args, "title")) ? "岚桥联机" : Str(args, "title"));
                            Reply(id, true, new Dictionary<string, object> { { "response", 0 } });
                            break;
                        }
                    default:
                        Reply(id, false, null, "unknown method " + method);
                        break;
                }
            }
            catch (Exception ex)
            {
                Reply(id, false, null, ex.Message);
            }
        }
    }
}

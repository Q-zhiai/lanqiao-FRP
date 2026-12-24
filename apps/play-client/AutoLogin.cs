using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace LanqiaoPlay
{
    /// <summary>客户端 ↔ 网页 自动登录：lanqiao:// 深链解析、协议注册、授权码兑换、本地登录态保存。</summary>
    public static class AutoLogin
    {
        public const string Scheme = "lanqiao";
        private static string Dir
        {
            get
            {
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "lanqiao-play-client");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }
        private static string TokenFile { get { return Path.Combine(Dir, "auth.txt"); } }

        /// <summary>注册 lanqiao:// 协议到当前用户（HKCU，无需管理员）。</summary>
        public static void RegisterProtocol()
        {
            try
            {
                var exe = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\lanqiao"))
                {
                    k.SetValue("", "URL:Lanqiao Play 自动登录");
                    k.SetValue("URL Protocol", "");
                    using (var c = k.CreateSubKey(@"shell\open\command")) c.SetValue("", "\"" + exe + "\" \"%1\"");
                }
            }
            catch { }
        }

        /// <summary>解析 lanqiao://auth?code=xxx&server=https://play.example.com。</summary>
        public static bool TryParse(string uri, out string code, out string server)
        {
            code = null; server = null;
            try
            {
                if (string.IsNullOrWhiteSpace(uri)) return false;
                uri = uri.Trim().Trim('"');
                if (!uri.StartsWith(Scheme + "://", StringComparison.OrdinalIgnoreCase)) return false;
                var rest = uri.Substring((Scheme + "://").Length);
                var qi = rest.IndexOf('?');
                var head = qi >= 0 ? rest.Substring(0, qi).Trim('/') : rest.Trim('/');
                if (head != "" && !head.Equals("auth", StringComparison.OrdinalIgnoreCase)) return false;
                if (qi < 0) return false;
                foreach (var kv in rest.Substring(qi + 1).Split('&'))
                {
                    var p = kv.Split(new[] { '=' }, 2);
                    if (p.Length != 2) continue;
                    var k = Uri.UnescapeDataString(p[0]).ToLowerInvariant();
                    var v = Uri.UnescapeDataString(p[1].Replace('+', ' '));
                    if (k == "code") code = v;
                    else if (k == "server") server = v;
                }
                return !string.IsNullOrEmpty(code);
            }
            catch { return false; }
        }

        /// <summary>用一次性授权码换会话（POST /api/auth/exchange）。</summary>
        public static async Task<AuthResp> ExchangeAsync(ApiClient api, string code, string server = null)
        {
            var n = ServerConfig.Normalize(server);
            if (n != null && n != ServerConfig.Base) ServerConfig.Save(n);
            return await api.PostAsync<AuthResp>("/api/auth/exchange", new { code = code });
        }

        /// <summary>客户端已登录时申请一次性码（POST /api/auth/one-time-code）。</summary>
        public static async Task<string> CreateCodeAsync(ApiClient api)
        {
            var s = await api.PostAsync<string>("/api/auth/one-time-code", new { });
            try
            {
                var d = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<System.Collections.Generic.Dictionary<string, object>>(s);
                return d.ContainsKey("code") ? Convert.ToString(d["code"]) : null;
            }
            catch { return null; }
        }

        public static void SaveToken(string token) { try { File.WriteAllText(TokenFile, token ?? ""); } catch { } }
        public static string LoadToken() { try { return File.Exists(TokenFile) ? File.ReadAllText(TokenFile).Trim() : ""; } catch { return ""; } }
        public static void ClearToken() { try { if (File.Exists(TokenFile)) File.Delete(TokenFile); } catch { } }
    }

    /// <summary>单实例：第二次启动（例如点 lanqiao:// 深链）把参数转发给已运行的本程序。</summary>
    public static class SingleInstance
    {
        private static string PipeName { get { return "LanqiaoPlayClient_" + Environment.UserName; } }
        private static Mutex mutex;

        /// <summary>成为主实例返回 true；若已有实例则转发参数并返回 false（调用方应退出）。</summary>
        public static bool TryBecomePrimary(string[] args, Action<string[]> onArgs)
        {
            bool created;
            mutex = new Mutex(true, "Local\\LanqiaoPlayClient_" + Environment.UserName, out created);
            if (!created)
            {
                TrySend(args);
                return false;
            }
            try
            {
                var t = new Thread(() => { Listen(onArgs); }) { IsBackground = true };
                t.Start();
            }
            catch { }
            return true;
        }

        private static void TrySend(string[] args)
        {
            try
            {
                using (var cli = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    cli.Connect(1500);
                    var sw = new StreamWriter(cli, Encoding.UTF8) { AutoFlush = true };
                    sw.WriteLine(string.Join("\n", args ?? new string[0]));
                }
            }
            catch { }
        }

        private static void Listen(Action<string[]> onArgs)
        {
            while (true)
            {
                try
                {
                    using (var srv = new NamedPipeServerStream(PipeName, PipeDirection.In, 1))
                    {
                        srv.WaitForConnection();
                        var sr = new StreamReader(srv, Encoding.UTF8);
                        var text = sr.ReadLine() ?? "";
                        var arr = text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        if (onArgs != null && arr.Length > 0)
                        {
                            var form = System.Windows.Forms.Application.OpenForms.Count > 0 ? System.Windows.Forms.Application.OpenForms[0] : null;
                            if (form != null && form.IsHandleCreated) form.BeginInvoke(onArgs, new object[] { arr });
                        }
                    }
                }
                catch { Thread.Sleep(200); }
            }
        }
    }
}

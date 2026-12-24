using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace LanqiaoPlay
{
    /// <summary>
    /// 内置 frpc 引擎：软件自带/自动下载 frpc.exe，写入配置并拉起/停止进程，收集日志。
    /// 玩家不需要自己去下载 frp 文件，也不用手动跑命令行。
    /// </summary>
    public class FrpEngine : IDisposable
    {
        public const string FrpVersion = "0.72.1";
        public bool Running { get { return proc != null && !proc.HasExited; } }
        public string LastError { get; private set; }
        public string ConfigPath { get; private set; }
        public event Action<string> Log;
        public event Action<bool> StateChanged;

        private Process proc;
        private readonly object sync = new object();

        public static string DataDir
        {
            get
            {
                var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "lanqiao-play-client");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        public static string CachedFrpcPath { get { return Path.Combine(DataDir, "frpc", "frpc.exe"); } }

        /// <summary>查找随包自带的 frpc.exe（exe 同目录 / frpc 子目录 / tools 子目录）。</summary>
        public static string FindBundledFrpc()
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            foreach (var rel in new[] { "frpc.exe", @"frpc\frpc.exe", @"tools\frpc.exe", @"assets\frpc.exe" })
            {
                try { var p = Path.Combine(baseDir, rel); if (File.Exists(p)) return p; } catch { }
            }
            return null;
        }

        /// <summary>确保 frpc.exe 就绪：随包自带 → 本地缓存 → 自动下载 frp 官方发布包并解压。</summary>
        public async Task<string> EnsureFrpcAsync(Action<string> progress = null)
        {
            var bundled = FindBundledFrpc();
            if (bundled != null) return bundled;
            if (File.Exists(CachedFrpcPath)) return CachedFrpcPath;
            var dir = Path.Combine(DataDir, "frpc");
            Directory.CreateDirectory(dir);
            var zip = Path.Combine(dir, "frp.zip");
            var urlList = new[]
            {
                "https://github.com/fatedier/frp/releases/download/v" + FrpVersion + "/frp_" + FrpVersion + "_windows_amd64.zip",
                "https://ghproxy.net/https://github.com/fatedier/frp/releases/download/v" + FrpVersion + "/frp_" + FrpVersion + "_windows_amd64.zip",
                "https://gh.ddlc.top/https://github.com/fatedier/frp/releases/download/v" + FrpVersion + "/frp_" + FrpVersion + "_windows_amd64.zip"
            };
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) })
            {
                Exception last = null;
                foreach (var url in urlList)
                {
                    try
                    {
                        if (progress != null) progress("正在获取内置 frpc 引擎…");
                        using (var resp = await http.GetAsync(url))
                        {
                            if (!resp.IsSuccessStatusCode) { last = new Exception("HTTP " + (int)resp.StatusCode); continue; }
                            var bytes = await resp.Content.ReadAsByteArrayAsync();
                            if (bytes.Length < 100000) { last = new Exception("下载内容过小"); continue; }
                            File.WriteAllBytes(zip, bytes);
                            break;
                        }
                    }
                    catch (Exception ex) { last = ex; }
                }
                if (!File.Exists(zip)) throw new Exception("下载 frpc 失败，请检查网络后重试（" + (last != null ? last.Message : "无响应") + "）");
            }
            try
            {
                using (var arc = ZipFile.OpenRead(zip))
                {
                    ZipArchiveEntry found = null;
                    foreach (var e in arc.Entries)
                    {
                        if (e.Name.Equals("frpc.exe", StringComparison.OrdinalIgnoreCase)) { found = e; break; }
                    }
                    if (found == null) throw new Exception("压缩包里没有 frpc.exe");
                    found.ExtractToFile(CachedFrpcPath, true);
                }
            }
            catch (Exception ex) { throw new Exception("解压 frpc 失败（" + ex.Message + "）"); }
            try { File.Delete(zip); } catch { }
            if (!File.Exists(CachedFrpcPath)) throw new Exception("frpc.exe 未就绪");
            return CachedFrpcPath;
        }

        /// <summary>写入 frpc 配置文本并启动。configText 由服务端生成（/api/user/tunnels/{id}/config）。</summary>
        public void Start(string configText, string exePath)
        {
            lock (sync)
            {
                Stop(false);
                if (string.IsNullOrWhiteSpace(configText)) throw new Exception("没有可用的 frpc 配置");
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) throw new Exception("frpc.exe 不存在，请先点击「重试准备引擎」");
                ConfigPath = Path.Combine(DataDir, "tunnel.toml");
                // 统一成 UTF-8 无 BOM + LF
                File.WriteAllText(ConfigPath, configText.Replace("\r\n", "\n"), new UTF8Encoding(false));
                LastError = null;
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = "-c \"" + ConfigPath + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    WorkingDirectory = Path.GetDirectoryName(exePath)
                };
                proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                proc.OutputDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) Push(e.Data); };
                proc.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) Push("[err] " + e.Data); };
                proc.Exited += (s, e) => { var code = -1; try { code = proc.ExitCode; } catch { } if (code != 0) LastError = "frpc 进程已退出（code " + code + "）"; Raise(false); };
                proc.Start();
                proc.BeginOutputReadLine();
                proc.BeginErrorReadLine();
                Raise(true);
            }
        }

        public void Stop(bool notify = true)
        {
            lock (sync)
            {
                if (proc != null)
                {
                    try { if (!proc.HasExited) { proc.Kill(); proc.WaitForExit(1500); } } catch { }
                    try { proc.Dispose(); } catch { }
                    proc = null;
                }
                if (notify) Raise(false);
            }
        }

        private void Push(string line)
        {
            var h = Log; if (h != null) { try { h(line); } catch { } }
        }

        private void Raise(bool running)
        {
            var h = StateChanged; if (h != null) { try { h(running); } catch { } }
        }

        public void Dispose() { Stop(); }
    }
}

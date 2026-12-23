using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    /// <summary>客户端自更新：检查最新版本 → 下载 → SHA256 校验 → 解压 → 生成替换脚本并重启。</summary>
    public class Updater
    {
        private static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public async Task<Dictionary<string, object>> CheckAsync()
        {
            try
            {
                var txt = await http.GetStringAsync(ServerConfig.Base + "/api/client/update/latest");
                var d = json.Deserialize<Dictionary<string, object>>(txt);
                object upd = null;
                if (d != null && d.ContainsKey("update")) upd = d["update"];
                return new Dictionary<string, object> { { "ok", true }, { "update", upd }, { "current", Program.Version } };
            }
            catch (Exception ex)
            {
                return new Dictionary<string, object> { { "ok", false }, { "error", ex.Message } };
            }
        }

        public async Task<Dictionary<string, object>> ApplyAsync(string url, string sha256, string version)
        {
            try
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "lanqiao-play-client", "updates");
                Directory.CreateDirectory(dir);
                var name = Path.GetFileName(new Uri(url).LocalPath);
                if (string.IsNullOrEmpty(name)) name = "update.zip";
                var file = Path.Combine(dir, name);
                var bytes = await http.GetByteArrayAsync(url);
                File.WriteAllBytes(file, bytes);
                if (!string.IsNullOrEmpty(sha256))
                {
                    using (var s = SHA256.Create())
                    {
                        var h = BitConverter.ToString(s.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                        if (h != sha256.ToLowerInvariant()) throw new Exception("文件校验失败（SHA256 不匹配）");
                    }
                }
                if (file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    var extract = Path.Combine(dir, "extract-" + (string.IsNullOrEmpty(version) ? "new" : version));
                    if (Directory.Exists(extract)) Directory.Delete(extract, true);
                    Directory.CreateDirectory(extract);
                    ZipFile.ExtractToDirectory(file, extract);
                    var exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                    var exeName = Path.GetFileName(Application.ExecutablePath);
                    var bat = Path.Combine(dir, "apply-update.bat");
                    var text = "@echo off\r\ntimeout /t 2 /nobreak >nul\r\nrobocopy \"" + extract + "\" \"" + exeDir + "\" /MIR /NFL /NDL /NJH /NJS /NP >nul\r\nstart \"\" \"" + Path.Combine(exeDir, exeName) + "\"\r\ndel \"%~f0\"\r\n";
                    File.WriteAllText(bat, text, Encoding.Default);
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" /min \"" + bat + "\"") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
                    return new Dictionary<string, object> { { "ok", true }, { "applied", true }, { "file", file } };
                }
                if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    // 单文件 exe 更新：退出后用 bat 覆盖正在运行的旧 exe 并重启
                    var exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                    var exePath = Application.ExecutablePath;
                    var bat = Path.Combine(dir, "apply-update.bat");
                    var text = "@echo off\r\ntimeout /t 2 /nobreak >nul\r\ncopy /Y \"" + file + "\" \"" + exePath + "\" >nul\r\nstart \"\" \"" + exePath + "\"\r\ndel \"%~f0\"\r\n";
                    File.WriteAllText(bat, text, Encoding.Default);
                    Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" /min \"" + bat + "\"") { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden });
                    return new Dictionary<string, object> { { "ok", true }, { "applied", true }, { "file", file } };
                }
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                return new Dictionary<string, object> { { "ok", true }, { "applied", false }, { "file", file } };
            }
            catch (Exception ex)
            {
                return new Dictionary<string, object> { { "ok", false }, { "error", ex.Message } };
            }
        }
    }
}

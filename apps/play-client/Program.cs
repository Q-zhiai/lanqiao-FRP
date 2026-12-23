using System;
using System.IO;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    static class Program
    {
        public const string Version = "0.1.5";

        [STAThread]
        static void Main(string[] args)
        {
            ServerConfig.Init(args);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.Run(new MainForm());
        }
    }

    /// <summary>
    /// 服务端地址配置。默认 https://play.fmjj.top。
    /// 覆盖优先级：命令行 --server &lt;url&gt;  &gt;  环境变量 LQ_PLAY_SERVER  &gt;  exe 同目录 server.txt（第一行 URL）  &gt;  内置默认。
    /// 换成自己的服务器 / 自己的域名时，把 server.txt 放在 exe 旁边写自己的地址即可，无需重新编译。
    /// </summary>
    public static class ServerConfig
    {
        public const string DefaultBase = "https://play.fmjj.top";
        public static string Base = DefaultBase;
        public static string Source = "内置默认";
        public static string WsBase { get { return Base.Replace("https://", "wss://").Replace("http://", "ws://"); } }

        public static void Init(string[] args)
        {
            string v = null;
            try
            {
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        if ((args[i] == "--server" || args[i] == "-s") && i + 1 < args.Length) { v = args[i + 1]; break; }
                        if (args[i].StartsWith("--server=")) { v = args[i].Substring("--server=".Length); break; }
                    }
                }
                if (string.IsNullOrEmpty(v)) v = Environment.GetEnvironmentVariable("LQ_PLAY_SERVER");
                if (string.IsNullOrEmpty(v))
                {
                    var f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "server.txt");
                    if (File.Exists(f))
                    {
                        foreach (var line in File.ReadAllLines(f))
                        {
                            var t = line.Trim();
                            if (t != "" && !t.StartsWith("#")) { v = t; break; }
                        }
                    }
                }
            }
            catch { }
            if (!string.IsNullOrEmpty(v))
            {
                v = v.Trim().TrimEnd('/');
                if (v.StartsWith("http://") || v.StartsWith("https://")) { Base = v; Source = "自定义"; }
            }
        }
    }
}

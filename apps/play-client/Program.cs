using System;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    static class Program
    {
        public const string Version = "0.1.2";
        public const string BaseUrl = "https://play.fmjj.top";

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.Run(new MainForm());
        }
    }
}

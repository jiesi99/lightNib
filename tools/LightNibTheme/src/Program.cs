using System;
using System.Windows.Forms;

namespace LightNibTheme
{
    internal static class Program
    {
        public static readonly string Version = "v" + typeof(Program).Assembly.GetName().Version.ToString(3);

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}

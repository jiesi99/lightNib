using System;
using System.Reflection;
using System.Windows.Forms;

namespace LightNib
{
    internal static class Program
    {
        public static string Version
        {
            get
            {
                // 顯示 csproj 裡寫的版號原文（例如 1.0.00），組件版號會把 00 變成 0
                var asm = Assembly.GetExecutingAssembly();
                var info = (AssemblyInformationalVersionAttribute)Attribute.GetCustomAttribute(asm, typeof(AssemblyInformationalVersionAttribute));
                if (info != null && !string.IsNullOrWhiteSpace(info.InformationalVersion))
                    return "v" + info.InformationalVersion.Split('+')[0];
                var v = asm.GetName().Version;
                return "v" + v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            try
            {
                var st = AppSettings.Load();
                try { L.Init(string.IsNullOrWhiteSpace(st.Language) ? L.DetectSystem() : st.Language); } catch { }
                ThemeManager.Init(st.Theme);
                HelperData.EnsureBuiltIns();
            }
            catch { }
            DarkTheme.EnableAppDarkMode();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => ShowError(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => ShowError(e.ExceptionObject as Exception);

            // 命令列的相對路徑先轉成完整路徑（交給另一個程式時，它的目前資料夾不同）
            var files = new System.Collections.Generic.List<string>();
            foreach (var a in args)
            {
                try { files.Add(System.IO.Path.GetFullPath(a)); } catch { }
            }

            if (!SingleInstance.TryBecomePrimary())
            {
                if (SingleInstance.SendToPrimary(files.ToArray())) return;
                // 送不過去（例如前一個程式卡住）就照常開一個新的
            }
            Application.Run(new MainForm(files.ToArray()));
        }

        static void ShowError(Exception ex)
        {
            // 附上錯誤位置，方便回報（只取前幾行）
            string detail = "";
            if (ex != null)
            {
                var lines = ex.ToString().Split('\n');
                detail = "\n\n" + string.Join("\n", lines, 0, Math.Min(8, lines.Length)).Trim();
            }
            MessageBox.Show(L.T("Err.Unexpected") + "\n\n" + (ex?.Message ?? L.T("Err.Unknown")) + detail + "\n\n" + L.T("Err.CopyHint"), "LightNib",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

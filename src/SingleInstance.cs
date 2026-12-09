using System;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace LightNib
{
    /// <summary>
    /// 只執行一個程式：第二次啟動時把要開的檔案交給已在執行的那個，然後自己結束。
    /// 以程式所在資料夾區分，所以不同資料夾的 LightNib 各自獨立（便攜版彼此不干擾）。
    /// </summary>
    internal static class SingleInstance
    {
        static Mutex mutex;
        static bool isPrimary;
        static readonly string Id = MakeId();
        static string PipeName => "LightNib_" + Id;

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

        static string MakeId()
        {
            using (var sha = SHA1.Create())
            {
                var h = sha.ComputeHash(Encoding.UTF8.GetBytes(AppSettings.AppDir.ToLowerInvariant()));
                return BitConverter.ToString(h, 0, 8).Replace("-", "");
            }
        }

        /// <summary>回傳 true 表示本程式是第一個（應該繼續執行）。</summary>
        public static bool TryBecomePrimary()
        {
            mutex = new Mutex(true, "Local\\LightNib_" + Id, out bool created);
            isPrimary = created;
            return created;
        }

        /// <summary>重新啟動前放掉「第一個程式」的標記，讓新開的程式能接手。</summary>
        public static void Release()
        {
            try { if (isPrimary) mutex?.ReleaseMutex(); mutex?.Dispose(); } catch { }
            mutex = null;
            isPrimary = false;
        }

        /// <summary>把檔案清單送給已在執行的程式。成功回傳 true。</summary>
        public static bool SendToPrimary(string[] files)
        {
            try
            {
                AllowSetForegroundWindow(-1); // ASFW_ANY：讓已在執行的視窗可以跳到最前面
                using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out))
                {
                    client.Connect(3000);
                    var data = Encoding.UTF8.GetBytes(string.Join("\n", files));
                    client.Write(data, 0, data.Length);
                    client.Flush();
                }
                return true;
            }
            catch { return false; }
        }

        /// <summary>在背景等待其他程式送來的檔案；收到時呼叫 onFiles（在背景執行緒）。</summary>
        public static void StartServer(Action<string[]> onFiles)
        {
            if (!isPrimary) return;   // 不是第一個程式就不接收，避免兩個搶同一個管線
            var t = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        using (var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1))
                        {
                            server.WaitForConnection();
                            using (var ms = new MemoryStream())
                            {
                                server.CopyTo(ms);
                                var text = Encoding.UTF8.GetString(ms.ToArray());
                                var files = text.Length == 0 ? new string[0] : text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
                                onFiles(files);
                            }
                        }
                    }
                    catch { Thread.Sleep(1000); }
                }
            })
            { IsBackground = true, Name = "LightNib pipe" };
            t.Start();
        }
    }
}

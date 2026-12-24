using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LightNib
{
    /// <summary>
    /// 主視窗與所有自製彈窗的底層：暗色標題列，並且等內容都畫好才出現。
    /// Windows 會先顯示空的視窗，再一個一個畫裡面的控制項，看起來就像沒渲染完成。
    /// 所以剛建立時先請 DWM 把視窗藏起來（cloak，系統照常排版、繪製），第一次畫完才顯示。
    /// </summary>
    internal class SmoothForm : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr hwnd, IntPtr rect, IntPtr region, uint flags);
        const int DWMWA_CLOAK = 13, WM_ENABLE = 0x000A;
        const uint RDW_ALLCHILDREN = 0x0080, RDW_UPDATENOW = 0x0100;
        bool cloaked, revealed;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
            if (!revealed) cloaked = SetCloak(true);   // 已經顯示過的視窗重建 Handle 時不再隱藏
        }

        protected override void OnShown(EventArgs e)
        {
            try { base.OnShown(e); }
            finally
            {
                if (cloaked && !IsDisposed)
                {
                    PaintAll();
                    // 排在佇列後面：Shown 期間延後執行的排版也做完再顯示
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed) return;
                        if (cloaked) { PaintAll(); try { DwmFlush(); } catch { } Reveal(); }
                        OnRevealed();
                    }));
                }
                else
                {
                    revealed = true;
                    if (!IsDisposed) OnRevealed();
                }
            }
        }

        /// <summary>視窗已經顯示在畫面上。比較花時間、可以晚一點做的事放這裡，不會拖慢視窗出現。</summary>
        protected virtual void OnRevealed() { }

        protected override void WndProc(ref Message m)
        {
            // 還藏著時就要跳出訊息視窗（例如啟動時檔案打不開）：訊息視窗會跟著擁有者一起被藏住，所以先顯示
            if (m.Msg == WM_ENABLE && m.WParam == IntPtr.Zero && cloaked) Reveal();
            base.WndProc(ref m);
        }

        void PaintAll() => RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, RDW_UPDATENOW | RDW_ALLCHILDREN);

        void Reveal()
        {
            revealed = true;
            cloaked = false;
            SetCloak(false);
        }

        bool SetCloak(bool on)
        {
            int v = on ? 1 : 0;
            try { return DwmSetWindowAttribute(Handle, DWMWA_CLOAK, ref v, 4) == 0 && on; } catch { return false; }
        }
    }
}

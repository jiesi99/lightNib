using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ScintillaNET;

namespace LightNib
{
    /// <summary>Scintilla 編輯區，多一個「畫面完全畫完」的事件（自繪游標、搜尋標記要在這之後畫，才不會被蓋掉）。</summary>
    internal sealed class PlainEditor : Scintilla
    {
        const int WM_PAINT = 0x000F;
        const int SCI_TEXTHEIGHT = 2279;

        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetUpdateRect(IntPtr hwnd, out RECT rect, bool erase);
        [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] state);
        [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);

        const int WM_LBUTTONDOWN = 0x0201, MK_CONTROL = 0x0008;
        const int VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LCONTROL = 0xA2, VK_LMENU = 0xA4, VK_RMENU = 0xA5;

        const int WM_REFLECT_NOTIFY = 0x2000 + 0x004E, SCN_STYLENEEDED = 2000;
        readonly CjkWrap cjkWrap;

        public PlainEditor() { cjkWrap = new CjkWrap(this); }

        public event Action AfterPaint;

        /// <summary>這次 WM_PAINT 實際重畫的範圍。疊加半透明顏色時只畫在這裡，避免沒重畫的地方越疊越深。</summary>
        public Rectangle LastPaintRect { get; private set; }

        protected override void WndProc(ref Message m)
        {
            // 通知的開頭是 NMHDR（hwnd、id、code），接著是 position；直接用位元組位置，不經過字元位置換算
            if (m.Msg == WM_REFLECT_NOTIFY && Marshal.ReadInt32(m.LParam, 2 * IntPtr.Size) == SCN_STYLENEEDED)
            {
                cjkWrap?.StyleTo((long)Marshal.ReadIntPtr(m.LParam, 3 * IntPtr.Size));
                return;
            }
            if (m.Msg == WM_LBUTTONDOWN && MultipleSelection && ModifierKeys == Keys.Alt)
            {
                AltClick(ref m);
                return;
            }
            if (m.Msg == WM_PAINT)
            {
                LastPaintRect = GetUpdateRect(Handle, out var r, false)
                    ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty;
            }
            base.WndProc(ref m);
            if (m.Msg == WM_PAINT) AfterPaint?.Invoke();
        }

        /// <summary>
        /// Alt＋點選／拖曳＝加入一個新的選取（仿 VS Code）。
        /// Scintilla 在 Windows 上把 Alt＋拖曳固定當成矩形選取、Ctrl＋點選才是加入選取，
        /// 所以按下的那一刻暫時讓它以為按的是 Ctrl。
        /// </summary>
        void AltClick(ref Message m)
        {
            var saved = new byte[256];
            if (!GetKeyboardState(saved)) { base.WndProc(ref m); return; }
            var fake = (byte[])saved.Clone();
            fake[VK_MENU] &= 0x7F; fake[VK_LMENU] &= 0x7F; fake[VK_RMENU] &= 0x7F;
            fake[VK_CONTROL] |= 0x80; fake[VK_LCONTROL] |= 0x80;
            SetKeyboardState(fake);
            m.WParam = (IntPtr)((long)m.WParam | MK_CONTROL);
            try { base.WndProc(ref m); }
            finally { SetKeyboardState(saved); }
            AltMask.Send();   // 放開 Alt 時不要跳到選單列
        }

        /// <summary>
        /// 在畫面上疊半透明標記（搜尋結果、相同字串）。只畫看得到的部分，而且只畫在這次重畫的範圍內。
        /// starts 要由小到大排序。
        /// </summary>
        public void DrawRanges(List<int> starts, List<int> ends, Color color)
        {
            if (starts.Count == 0 || !IsHandleCreated) return;
            var clip = LastPaintRect;
            int margin = MarginsWidth;
            clip = Rectangle.Intersect(clip, new Rectangle(margin, 0, Math.Max(0, ClientSize.Width - margin), ClientSize.Height));
            if (clip.IsEmpty) return;
            try
            {
                int lineCount = Lines.Count;
                int firstVis = FirstVisibleLine;
                int firstDoc = (int)DirectMessage(SCI_DOCLINEFROMVISIBLE, (IntPtr)firstVis, IntPtr.Zero);
                int lastDoc = (int)DirectMessage(SCI_DOCLINEFROMVISIBLE, (IntPtr)(firstVis + LinesOnScreen + 1), IntPtr.Zero);
                firstDoc = Math.Max(0, Math.Min(firstDoc, lineCount - 1));
                lastDoc = Math.Max(0, Math.Min(lastDoc, lineCount - 1));
                int startPos = Lines[firstDoc].Position;
                int endPos = Lines[lastDoc].EndPosition;

                int i = starts.BinarySearch(startPos);
                if (i < 0) i = ~i;
                if (i > 0 && ends[i - 1] > startPos) i--;

                using (var g = CreateGraphics())
                using (var b = new SolidBrush(color))
                {
                    g.SetClip(clip);
                    for (; i < starts.Count && starts[i] <= endPos; i++)
                    {
                        var a = TextBoxAt(starts[i], 0);
                        var z = TextBoxAt(ends[i], 0);
                        if (a.Y == z.Y)
                            g.FillRectangle(b, a.X, a.Y, Math.Max(2, z.X - a.X), a.Height);
                        else
                        {   // 自動換行時跨到下一列：分兩段畫
                            g.FillRectangle(b, a.X, a.Y, Math.Max(2, ClientSize.Width - a.X), a.Height);
                            g.FillRectangle(b, margin, z.Y, Math.Max(2, z.X - margin), z.Height);
                        }
                    }
                }
            }
            catch { }
        }

        const int SCI_DOCLINEFROMVISIBLE = 2221;

        /// <summary>某位置的文字方塊（高度＝字高，不含行距），游標與搜尋標記共用。</summary>
        public Rectangle TextBoxAt(int pos, int width)
        {
            int x = PointXFromPosition(pos);
            int y = PointYFromPosition(pos);
            int line = LineFromPosition(pos);
            int lineHeight = (int)DirectMessage(SCI_TEXTHEIGHT, (IntPtr)line, IntPtr.Zero);
            int textHeight = Math.Max(4, lineHeight - ExtraAscent - ExtraDescent);
            return new Rectangle(x, y + ExtraAscent, width, textHeight);
        }

        public int MarginsWidth
        {
            get { int w = 0; for (int i = 0; i < Margins.Count; i++) w += Margins[i].Width; return w; }
        }
    }
}

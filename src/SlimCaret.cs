using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ScintillaNET;

namespace LightNib
{
    /// <summary>
    /// 自己畫的游標：高度只跟字級一樣，不包含行距。
    /// Scintilla 內建游標會佔滿整個行高（含行距），所以把它設為隱藏，改在每次重畫後補畫一條細線。
    /// 只在編輯區有焦點時閃爍；沒有焦點時計時器停止，不耗 CPU。
    /// </summary>
    internal sealed class SlimCaret : IDisposable
    {
        readonly PlainEditor editor;
        readonly Timer blink = new Timer();
        bool on = true;
        List<Rectangle> last = new List<Rectangle>();
        const int MaxCarets = 1000;   // 多重選取時最多畫這麼多個游標

        public Color Color = DarkTheme.Caret;
        public int Width = 2;

        public SlimCaret(PlainEditor editor)
        {
            this.editor = editor;
            editor.CaretStyle = CaretStyle.Invisible;
            int sys = SystemInformation.CaretBlinkTime;
            blink.Interval = sys >= 400 && sys <= 1200 ? sys : 530;
            blink.Tick += (s, e) => { on = !on; InvalidateCaret(); };

            editor.AfterPaint += Draw;   // WM_PAINT 完全結束後再畫，DirectWrite 才不會蓋掉
            editor.UpdateUI += (s, e) => Restart();
            editor.GotFocus += (s, e) => Restart();
            editor.LostFocus += (s, e) => { blink.Stop(); on = false; InvalidateCaret(); };
        }

        /// <summary>移動或打字後游標立刻顯示，重新開始閃爍。</summary>
        public void Restart()
        {
            if (!editor.Focused) return;
            on = true;
            blink.Stop();
            blink.Start();
            InvalidateCaret();
        }

        /// <summary>所有游標的位置（多重選取時每個選取都有一個游標）。</summary>
        List<Rectangle> Compute()
        {
            var list = new List<Rectangle>();
            int n = editor.Selections.Count;
            if (n <= 1) list.Add(editor.TextBoxAt(editor.CurrentPosition, Width));
            else
            {
                int h = editor.ClientSize.Height;
                for (int i = 0; i < n && list.Count < MaxCarets; i++)
                {
                    var r = editor.TextBoxAt(editor.Selections[i].Caret, Width);
                    if (r.Bottom >= 0 && r.Y <= h) list.Add(r);
                }
            }
            return list;
        }

        void InvalidateCaret()
        {
            if (!editor.IsHandleCreated) return;
            foreach (var r in last) editor.Invalidate(Inflate(r));
            foreach (var r in Compute()) editor.Invalidate(Inflate(r));
        }

        static Rectangle Inflate(Rectangle r) => new Rectangle(r.X - 1, r.Y, r.Width + 2, r.Height);

        void Draw()
        {
            if (!editor.IsHandleCreated) return;
            if (!on || !editor.Focused) { last.Clear(); return; }
            var all = Compute();
            // 捲到行號區後面時不畫
            int marginWidth = editor.MarginsWidth;
            all.RemoveAll(r => r.X < marginWidth || r.Bottom < 0 || r.Y > editor.ClientSize.Height);
            if (all.Count == 0) { last.Clear(); return; }
            try
            {
                using (var g = editor.CreateGraphics())
                using (var b = new SolidBrush(Color))
                    foreach (var r in all) g.FillRectangle(b, r);
            }
            catch { return; }
            last = all;
        }

        public void Dispose() => blink.Dispose();
    }
}

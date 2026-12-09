using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace LightNibTheme
{
    /// <summary>
    /// 縮小版 LightNib 的即時預覽：標題列、選單列、側邊欄、搜尋列、編輯區、狀態列。
    /// 點預覽中的某個地方，會告訴主視窗那裡用的是哪個顏色。
    /// </summary>
    internal sealed class PreviewPanel : Control
    {
        const int W = 760, H = 500;   // 設計尺寸，實際依控制項大小等比縮放

        ThemeFile theme;
        readonly List<(RectangleF Rect, string Key)> hits = new List<(RectangleF, string)>();
        float scale = 1, offX, offY;
        string highlightKey;

        public event Action<string> KeyClicked;

        public PreviewPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        public ThemeFile Theme { get => theme; set { theme = value; Invalidate(); } }

        /// <summary>暫時用外框標出某個顏色用在哪裡（滑鼠移到左側清單時）。</summary>
        public string HighlightKey { get => highlightKey; set { if (highlightKey != value) { highlightKey = value; Invalidate(); } } }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var p = new PointF((e.X - offX) / scale, (e.Y - offY) / scale);
            // 後畫的在上層，從後面找
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].Rect.Contains(p)) { KeyClicked?.Invoke(hits[i].Key); return; }
        }

        Color C(string key) => theme.Get(key);

        void Fill(Graphics g, string key, RectangleF r)
        {
            using (var b = new SolidBrush(C(key))) g.FillRectangle(b, r);
            hits.Add((r, key));
        }

        void Str(Graphics g, string s, Font f, string key, float x, float y, RectangleF? hit = null)
        {
            using (var b = new SolidBrush(C(key))) g.DrawString(s, f, b, x, y, StringFormat.GenericTypographic);
            var size = g.MeasureString(s, f, PointF.Empty, StringFormat.GenericTypographic);
            hits.Add((hit ?? new RectangleF(x - 2, y - 2, size.Width + 4, size.Height + 4), key));
        }

        void Line(Graphics g, string key, float x1, float y1, float x2, float y2)
        {
            using (var p = new Pen(C(key))) g.DrawLine(p, x1, y1, x2, y2);
            hits.Add((RectangleF.FromLTRB(Math.Min(x1, x2) - 2, Math.Min(y1, y2) - 2, Math.Max(x1, x2) + 2, Math.Max(y1, y2) + 2), key));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            hits.Clear();
            if (theme == null) return;

            scale = Math.Min((Width - 24f) / W, (Height - 24f) / H);
            if (scale <= 0.05f) return;
            offX = (Width - W * scale) / 2; offY = (Height - H * scale) / 2;

            // 視窗陰影
            using (var sh = new SolidBrush(Color.FromArgb(60, 0, 0, 0)))
                g.FillRectangle(sh, offX + 4, offY + 6, W * scale, H * scale);

            var state = g.Save();
            g.TranslateTransform(offX, offY);
            g.ScaleTransform(scale, scale);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.SetClip(new RectangleF(0, 0, W, H));

            using (var ui = new Font("Microsoft JhengHei UI", 9f, GraphicsUnit.Point))
            using (var uiSmall = new Font("Microsoft JhengHei UI", 8f, GraphicsUnit.Point))
            using (var uiBold = new Font("Microsoft JhengHei UI", 9f, FontStyle.Bold, GraphicsUnit.Point))
            using (var mono = new Font("Consolas", 8.5f, GraphicsUnit.Point))
            using (var edit = new Font("Microsoft JhengHei", 10f, GraphicsUnit.Point))
            using (var icon = new Font("Segoe UI Symbol", 9f, GraphicsUnit.Point))
                PaintWindow(g, ui, uiSmall, uiBold, mono, edit, icon);

            // 滑鼠移到左側清單時：標出這個顏色用在哪些地方
            if (highlightKey != null)
            {
                using (var pen = new Pen(Color.FromArgb(230, 255, 64, 160), 2f / scale) { DashStyle = DashStyle.Dash })
                    foreach (var h in hits)
                        if (string.Equals(h.Key, highlightKey, StringComparison.OrdinalIgnoreCase))
                            g.DrawRectangle(pen, h.Rect.X, h.Rect.Y, h.Rect.Width, h.Rect.Height);
            }
            g.Restore(state);
        }

        void PaintWindow(Graphics g, Font ui, Font uiSmall, Font uiBold, Font mono, Font edit, Font icon)
        {
            float y = 0;
            // ── 標題列 ──
            Fill(g, "TitleBar", new RectangleF(0, 0, W, 30));
            Str(g, "LightNib  -  " + UI.T("筆記.txt", "notes.txt"), ui, "TitleBarText", 12, 8);
            Str(g, "—    ☐    ✕", ui, "TitleBarText", W - 92, 8);
            y = 30;

            // ── 選單列 ──
            Fill(g, "Panel", new RectangleF(0, y, W, 26));
            float mx = 8;
            string[] menus = UI.Zh ? new[] { "檔案(F)", "編輯(E)", "檢視(V)", "設置(S)" } : new[] { "File", "Edit", "View", "Settings" };
            for (int i = 0; i < menus.Length; i++)
            {
                float w = g.MeasureString(menus[i], ui, PointF.Empty, StringFormat.GenericTypographic).Width + 16;
                if (i == 1) Fill(g, "Hover", new RectangleF(mx, y + 2, w, 22));
                Str(g, menus[i], ui, "Text", mx + 8, y + 6);
                mx += w + 2;
            }
            Str(g, UI.T("☆ 書籤", "☆ Bookmark"), ui, "Text", W - 230, y + 6);
            Str(g, UI.T("搜尋", "Find"), ui, "ActiveText", W - 160, y + 6);
            Str(g, UI.T("取代", "Replace"), ui, "ActiveText", W - 112, y + 6);
            Str(g, UI.T("關閉", "Close"), ui, "ActiveText", W - 52, y + 6);
            y += 26;
            Line(g, "Border", 0, y, W, y);

            float statusH = 24, bodyTop = y + 1, bodyBottom = H - statusH;

            // ── 側邊欄 ──
            float sw = 220;
            Fill(g, "SidebarBack", new RectangleF(0, bodyTop, sw, bodyBottom - bodyTop));
            // 頁籤
            string[] tabs = { "▤", "▣", "◷", "★" };
            for (int i = 0; i < tabs.Length; i++)
            {
                float tx = 14 + i * 50;
                Str(g, tabs[i], icon, i == 0 ? "Text" : "DimText", tx + 10, bodyTop + 8);
                if (i == 0) Fill(g, "Accent", new RectangleF(tx, bodyTop + 30, 34, 2));
            }
            Str(g, UI.T("已開啟", "Open"), uiBold, "TitleText", 14, bodyTop + 44);
            Str(g, "+", ui, "DimText", sw - 24, bodyTop + 44);

            float cy = bodyTop + 68;
            // 目前檔案
            Card(g, "ItemActive", 8, cy, sw - 16, 40);
            Str(g, UI.T("筆記.txt", "notes.txt"), ui, "ActiveText", 22, cy + 6);
            Str(g, "D:\\Docs", uiSmall, "DimText", 22, cy + 23);
            cy += 46;
            // 滑鼠移過
            Card(g, "ItemHover", 8, cy, sw - 16, 40);
            Str(g, "● " + UI.T("待辦清單.txt", "todo.txt"), ui, "Text", 22, cy + 6);
            Str(g, "D:\\Docs\\Work", uiSmall, "DimText", 22, cy + 23);
            Str(g, "✕", ui, "CloseHover", sw - 30, cy + 12);
            // 拖曳把手（目前檔案顏色加亮）
            using (var hb = new SolidBrush(Palette.Mix(C("ItemHover"), Palette.IsDark(C("ItemHover")) ? Color.White : Color.Black, 0.16)))
                g.FillRectangle(hb, 11, cy + 10, 4, 20);
            cy += 46;
            Str(g, "2026-12-04-01.txt", ui, "Text", 22, cy + 6);
            Str(g, "D:\\LightNib\\User_Files", uiSmall, "DimText", 22, cy + 23);
            cy += 50;
            Line(g, "Border", 14, cy, sw - 14, cy);
            cy += 10;
            Str(g, UI.T("最近", "Recent"), uiBold, "TitleText", 14, cy);
            cy += 24;
            Str(g, UI.T("待辦清單.txt", "todo.txt"), ui, "OpenText", 22, cy);
            cy += 22;
            Str(g, UI.T("會議記錄.txt", "minutes.txt"), ui, "Text", 22, cy);
            cy += 22;
            Str(g, "▸ " + UI.T("文件", "Documents"), ui, "FolderText", 22, cy);
            Str(g, "★", icon, "FolderText", sw - 32, cy);

            Line(g, "Border", sw, bodyTop, sw, bodyBottom);

            // ── 搜尋列 ──
            float ex = sw + 1, ew = W - ex;
            Fill(g, "Panel", new RectangleF(ex, bodyTop, ew, 36));
            var box1 = new RectangleF(ex + 10, bodyTop + 6, 190, 24);
            Fill(g, "InputBack", box1);
            using (var pen = new Pen(C("Accent"))) g.DrawRectangle(pen, box1.X, box1.Y, box1.Width, box1.Height);
            hits.Add((new RectangleF(box1.X - 2, box1.Y - 2, box1.Width + 4, 3), "Accent"));
            Str(g, "LightNib", ui, "Text", box1.X + 8, box1.Y + 5);
            Str(g, "2/5", uiSmall, "DimText", box1.Right - 30, box1.Y + 6);
            var tog = new RectangleF(box1.Right + 8, box1.Y, 28, 24);
            Fill(g, "ToggleOn", tog);
            Str(g, "Aa", ui, "ToggleOnText", tog.X + 6, tog.Y + 5);
            var box2 = new RectangleF(tog.Right + 14, box1.Y, 150, 24);
            Fill(g, "FindNoMatch", box2);
            Str(g, "xyz", ui, "Text", box2.X + 8, box2.Y + 5);
            Str(g, "0/0", uiSmall, "DimText", box2.Right - 30, box2.Y + 6);
            Line(g, "Border", ex, bodyTop + 36, W, bodyTop + 36);

            // ── 編輯區 ──
            float et = bodyTop + 37;
            Fill(g, "Back", new RectangleF(ex, et, ew, bodyBottom - et));
            string[] lines = UI.Zh
                ? new[] { "LightNib 輕筆", "", "輕巧、好用的純文字編輯器。", "選取的文字會有底色，", "游標所在的這一行也有淡淡的底色。", "", "搜尋 LightNib 時，", "找到的地方會標上半透明的顏色。" }
                : new[] { "LightNib", "", "A light, friendly plain-text editor.", "Selected text gets a background,", "and the caret line is tinted too.", "", "When you search for LightNib,", "every match gets a soft highlight." };
            float lh = 24, ly = et + 10, gutter = ex + 40;
            int current = 4;
            for (int i = 0; i < lines.Length; i++)
            {
                float rowY = ly + i * lh;
                if (i == current) Fill(g, "CurrentLine", new RectangleF(gutter, rowY - 3, W - gutter, lh));
                Str(g, (i + 1).ToString().PadLeft(2), mono, "LineNumber", ex + 10, rowY + 2);
                if (lines[i].Length == 0) continue;
                float tx = gutter + 8;
                // 選取（第 4 行的一段）
                if (i == 3)
                {
                    string pre = UI.Zh ? "選取的" : "Selected ";
                    string sel = UI.Zh ? "文字" : "text";
                    float pw = g.MeasureString(pre, edit, PointF.Empty, StringFormat.GenericTypographic).Width;
                    float sw2 = g.MeasureString(sel, edit, PointF.Empty, StringFormat.GenericTypographic).Width;
                    Fill(g, "Selection", new RectangleF(tx + pw, rowY - 2, sw2, lh - 2));
                }
                // 搜尋標記：LightNib 出現的地方
                int at = lines[i].IndexOf("LightNib", StringComparison.Ordinal);
                if (at >= 0)
                {
                    float pw = g.MeasureString(lines[i].Substring(0, at), edit, PointF.Empty, StringFormat.GenericTypographic).Width;
                    float mw = g.MeasureString("LightNib", edit, PointF.Empty, StringFormat.GenericTypographic).Width;
                    var mr = new RectangleF(tx + pw, rowY - 2, mw, lh - 2);
                    using (var b = new SolidBrush(Color.FromArgb(90, C("FindMark")))) g.FillRectangle(b, mr);
                    hits.Add((mr, "FindMark"));
                }
                Str(g, lines[i], edit, "EditorText", tx, rowY);
                if (i == current)
                {
                    float cw = g.MeasureString(lines[i].Substring(0, Math.Min(5, lines[i].Length)), edit, PointF.Empty, StringFormat.GenericTypographic).Width;
                    Fill(g, "Caret", new RectangleF(tx + cw, rowY - 1, 2, lh - 4));
                }
            }

            // ── 狀態列 ──
            Line(g, "Border", 0, bodyBottom, W, bodyBottom);
            Fill(g, "Panel", new RectangleF(0, bodyBottom + 1, W, statusH - 1));
            Str(g, UI.T("第 5 行，第 6 字", "Ln 5, Col 6"), uiSmall, "Text", 10, bodyBottom + 6);
            Str(g, "UTF-8", uiSmall, "Text", W - 170, bodyBottom + 6);
            Str(g, "CRLF", uiSmall, "Text", W - 110, bodyBottom + 6);
            Str(g, "v0.3.5", uiSmall, "DimText", W - 56, bodyBottom + 6);
        }

        void Card(Graphics g, string key, float x, float y, float w, float h)
        {
            var r = new RectangleF(x, y, w, h);
            using (var path = Round(r, 6))
            using (var b = new SolidBrush(C(key))) g.FillPath(b, path);
            hits.Add((r, key));
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}

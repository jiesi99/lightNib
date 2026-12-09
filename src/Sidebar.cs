using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LightNib
{
    /// <summary>左側邊欄：「已開啟」「資料夾」「最近」「書籤」四個頁籤。</summary>
    internal sealed class Sidebar : Panel
    {
        public enum Tab { Open, Folder, Recent, Bookmarks }

        readonly Label[] tabLabels = new Label[4];
        readonly DarkList list;
        readonly FolderView folderView;
        Tab current = Tab.Open;

        List<EditorDoc> docs = new List<EditorDoc>();
        EditorDoc activeDoc;
        Func<EditorDoc, bool> isDirty = d => d.Dirty;
        List<string> recent = new List<string>();
        List<string> bookmarks = new List<string>();

        public event Action<Tab> TabChanged;
        public event Action<EditorDoc> DocClicked;
        /// <summary>按下清單項目右側的 ✕，或用滑鼠中鍵點項目。</summary>
        public event Action<EditorDoc> DocCloseRequested;
        public event Action<string> RecentRemoveRequested;
        /// <summary>在「已開啟」或「書籤」用左側把手拖曳排序：（頁籤, 原位置, 新位置）。</summary>
        public event Action<Tab, int, int> ItemMoved;
        /// <summary>在「最近」或「書籤」單擊一個檔案，或在「資料夾」雙擊一個檔案。</summary>
        public event Action<string> PathClicked;
        /// <summary>按下右上角的「+」。</summary>
        public event Action NewFileRequested;

        internal static readonly Font IconFontSmall = IconFont(11f);
        internal static readonly Font TitleFont = MakeFont("Microsoft JhengHei UI", 9.5f, FontStyle.Bold);
        internal static readonly Font PathFont = MakeFont("Microsoft JhengHei UI", 8.5f, FontStyle.Regular);

        public Sidebar()
        {
            BackColor = DarkTheme.SidebarBack;
            Padding = new Padding(0);

            // 最上方：程式名稱 + 「+」建立新檔
            var top = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = DarkTheme.SidebarBack };
            var title = new Label
            {
                Text = "LightNib", AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = DarkTheme.TitleText, Font = MakeFont("Georgia", 11f, FontStyle.Bold), Padding = new Padding(12, 2, 0, 0),
            };
            var plus = new Label
            {
                Text = "+", Dock = DockStyle.Right, Width = 40, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = DarkTheme.DimText, Font = MakeFont("Segoe UI", 16f, FontStyle.Regular), Cursor = Cursors.Hand,
            };
            new ToolTip().SetToolTip(plus, L.T("Side.NewTip"));
            plus.MouseEnter += (s, e) => plus.ForeColor = DarkTheme.TitleText;
            plus.MouseLeave += (s, e) => plus.ForeColor = DarkTheme.DimText;
            plus.Click += (s, e) => NewFileRequested?.Invoke();
            top.Controls.Add(title);
            top.Controls.Add(plus);

            var header = new TabStrip
            {
                Dock = DockStyle.Top, Height = 32, ColumnCount = 4, RowCount = 1,
                BackColor = DarkTheme.SidebarBack, Margin = new Padding(0), Padding = new Padding(8, 0, 8, 4),
                Owner = this,
            };
            // 頁籤用 Windows 內建圖示字型（Win11：Segoe Fluent Icons；Win10：Segoe MDL2 Assets）
            string[] names = { L.T("Side.Open"), L.T("Side.Folder"), L.T("Side.Recent"), L.T("Side.Bookmarks") };
            string[] glyphs = { "\uE8A5", "\uE8B7", "\uE81C", "\uE734" };   // 文件、資料夾、歷程記錄、星號
            var iconFont = IconFont(12f);
            var tabTip = new ToolTip();
            for (int i = 0; i < 4; i++)
            {
                header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
                tabLabels[i] = MakeTab(iconFont != null ? glyphs[i] : names[i], (Tab)i);
                if (iconFont != null) tabLabels[i].Font = iconFont;
                tabTip.SetToolTip(tabLabels[i], names[i]);
                header.Controls.Add(tabLabels[i], i, 0);
            }

            list = new DarkList(this) { Dock = DockStyle.Fill };
            list.MouseUp += OnListMouseUp;

            folderView = new FolderView { Dock = DockStyle.Fill, Visible = false };
            folderView.FileActivated += p => PathClicked?.Invoke(p);

            Controls.Add(list);
            Controls.Add(folderView);
            Controls.Add(header);
            Controls.Add(top);
            UpdateTabLook();
        }

        static Font MakeFont(string name, float size, FontStyle style)
        {
            try { return new Font(name, size, style); } catch { return new Font(SystemFonts.MessageBoxFont.FontFamily, size, style); }
        }

        /// <summary>頁籤列：在作用中的圖示下方畫一條短的強調線。</summary>
        sealed class TabStrip : TableLayoutPanel
        {
            public Sidebar Owner;
            public TabStrip() { DoubleBuffered = true; }
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (Owner == null) return;
                var l = Owner.tabLabels[(int)Owner.current];
                if (l == null) return;
                int w = Math.Min(22, l.Width - 8);
                using (var b = new SolidBrush(DarkTheme.ActiveText))
                    e.Graphics.FillRectangle(b, l.Left + (l.Width - w) / 2, Height - 3, w, 2);
            }
        }

        public Tab CurrentTab
        {
            get => current;
            set
            {
                if (current == value) return;
                current = value;
                UpdateTabLook();
                list.Visible = current != Tab.Folder;
                folderView.Visible = current == Tab.Folder;
                if (current == Tab.Folder) folderView.EnsureRoot(ActiveFolder);
                else Rebuild();
            }
        }

        public ContextMenuStrip ListContextMenu
        {
            get => list.ContextMenuStrip;
            set => list.ContextMenuStrip = value;
        }

        /// <summary>右鍵選單開啟時，滑鼠下的項目（EditorDoc 或路徑字串）。</summary>
        public object ItemUnderMouse { get; private set; }

        /// <summary>沒有開著的檔案（例如未命名）時，資料夾頁籤顯示的資料夾。</summary>
        public string FallbackFolder { get; set; }

        string ActiveFolder => activeDoc?.Path != null ? Path.GetDirectoryName(activeDoc.Path) : FallbackFolder;

        public void SetDocs(List<EditorDoc> d, EditorDoc active, Func<EditorDoc, bool> dirty)
        {
            docs = d; activeDoc = active; isDirty = dirty;
            if (current == Tab.Open) Rebuild();
            else if (current == Tab.Folder) folderView.EnsureRoot(ActiveFolder);
            else list.Invalidate();
        }

        public void SetRecent(List<string> r)
        {
            recent = r;
            if (current == Tab.Recent) Rebuild();
        }

        public void SetBookmarks(List<string> b)
        {
            bookmarks = b;
            if (current == Tab.Bookmarks) Rebuild();
            else list.Invalidate();   // 已開啟清單的星號也要更新
        }

        /// <summary>只重畫（例如修改狀態改變），不重建清單。</summary>
        public void RefreshItems() => list.Invalidate();

        public void RefreshFolder() => folderView.Reload();

        /// <summary>有新檔案出現在資料夾樹最上層時重新整理。</summary>
        public void NotifyFileCreated(string path) => folderView.NotifyFileCreated(path);

        void Rebuild()
        {
            // 清單內容和順序沒變（例如只是存檔、修改狀態改變）：只重畫，不清掉重建，避免閃爍
            var want = new List<object>();
            if (current == Tab.Open) want.AddRange(docs);
            else if (current == Tab.Recent) want.AddRange(recent);
            else if (current == Tab.Bookmarks) want.AddRange(bookmarks);
            if (want.Count == list.Items.Count)
            {
                bool same = true;
                for (int i = 0; i < want.Count && same; i++) same = Equals(want[i], list.Items[i]);
                if (same) { list.Invalidate(); return; }
            }
            list.BeginUpdate();
            list.Items.Clear();
            if (current == Tab.Open) foreach (var d in docs) list.Items.Add(d);
            else if (current == Tab.Recent) foreach (var r in recent) list.Items.Add(r);
            else if (current == Tab.Bookmarks) foreach (var b in bookmarks) list.Items.Add(b);
            list.EndUpdate();
        }

        static Font IconFont(float size)
        {
            foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            {
                try
                {
                    var f = new Font(name, size);
                    if (string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase)) return f;
                    f.Dispose();
                }
                catch { }
            }
            return null;   // 沒有圖示字型就顯示文字
        }

        Label MakeTab(string text, Tab tab)
        {
            var l = new Label
            {
                Text = text, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                Margin = new Padding(0), Cursor = Cursors.Hand, AutoEllipsis = true,
            };
            l.Click += (s, e) => { CurrentTab = tab; TabChanged?.Invoke(tab); };
            return l;
        }

        void UpdateTabLook()
        {
            for (int i = 0; i < 4; i++)
            {
                bool on = (Tab)i == current;
                tabLabels[i].BackColor = DarkTheme.SidebarBack;
                tabLabels[i].ForeColor = on ? DarkTheme.ActiveText : DarkTheme.DimText;
            }
            tabLabels[0]?.Parent?.Invalidate();
        }

        void OnListMouseUp(object sender, MouseEventArgs e)
        {
            if (list.ConsumeDrag()) return;   // 剛拖曳完，不當成點擊
            int i = list.IndexFromPoint(e.Location);
            object item = i >= 0 && i < list.Items.Count && list.GetItemRectangle(i).Contains(e.Location) ? list.Items[i] : null;
            ItemUnderMouse = item;
            if (item == null) return;
            if (e.Button == MouseButtons.Left)
            {
                if (list.Closable(item) && list.CloseRect(i).Contains(e.Location)) RequestClose(item);
                else if (item is EditorDoc d) DocClicked?.Invoke(d);
                else if (item is string p) PathClicked?.Invoke(p);
            }
            else if (e.Button == MouseButtons.Middle && list.Closable(item)) RequestClose(item);
        }

        /// <summary>已開啟清單：關閉檔案；最近清單：從清單移除（不刪除檔案）。</summary>
        void RequestClose(object item)
        {
            if (item is EditorDoc d) DocCloseRequested?.Invoke(d);
            else if (item is string p && current == Tab.Recent) RecentRemoveRequested?.Invoke(p);
        }

        /// <summary>只有「已開啟」和「書籤」可以拖曳排序。</summary>
        bool CanReorder => current == Tab.Open || current == Tab.Bookmarks;

        void MoveItem(int from, int to) => ItemMoved?.Invoke(current, from, to);

        // ───────────── 自繪清單 ─────────────

        sealed class DarkList : ListBox
        {
            readonly Sidebar owner;
            int hover = -1;
            bool hoverClose;
            readonly ToolTip tip = new ToolTip { InitialDelay = 600 };
            int tipIndex = -1;

            // 拖曳排序：按住左側把手上下拖
            bool hoverHandle;
            int dragFrom = -1;        // 按下把手的項目
            int dragTo = -1;          // 拖曳中的項目目前排在第幾個（放開後的位置）
            bool dragged;             // 這次放開是拖曳結束，不要當成點擊

            public DarkList(Sidebar owner)
            {
                this.owner = owner;
                DrawMode = DrawMode.OwnerDrawFixed;
                BorderStyle = BorderStyle.None;
                BackColor = DarkTheme.SidebarBack;
                ForeColor = DarkTheme.Text;
                IntegralHeight = false;
                SelectionMode = SelectionMode.None;
                ItemHeight = TitleFont.Height + PathFont.Height + 20;
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            }

            protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); DarkTheme.ApplyControl(this); }

            // 重畫時不先把整個清單塗成底色（那一下就是「閃一下」）：
            // 項目自己會畫滿整列，只需要補畫最後一個項目以下的空白。
            protected override void WndProc(ref Message m)
            {
                const int WM_ERASEBKGND = 0x0014;
                if (m.Msg == WM_ERASEBKGND)
                {
                    using (var g = Graphics.FromHdc(m.WParam))
                    using (var b = new SolidBrush(BackColor))
                    {
                        int used = Math.Max(0, (Items.Count - TopIndex) * ItemHeight);
                        if (used < ClientSize.Height) g.FillRectangle(b, 0, used, ClientSize.Width, ClientSize.Height - used);
                    }
                    m.Result = (IntPtr)1;
                    return;
                }
                base.WndProc(ref m);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && hover >= 0 && owner.CanReorder && HandleHitRect(hover).Contains(e.Location))
                {
                    dragFrom = hover; dragTo = hover;
                    tip.Hide(this); tip.Active = false;   // 拖曳中不顯示提示
                    Capture = true;
                    return;   // 不交給 ListBox，避免它自己處理點選
                }
                base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (dragFrom >= 0)
                {
                    int from = dragFrom, to = dragTo;
                    dragFrom = -1; dragTo = -1;
                    tip.Active = true; tipIndex = int.MinValue;
                    Capture = false;
                    Cursor = Cursors.Default;
                    dragged = true;
                    Invalidate();
                    if (to >= 0 && to != from) owner.MoveItem(from, to);
                }
                base.OnMouseUp(e);
            }

            /// <summary>Sidebar 的 MouseUp 用：剛才是不是拖曳（是的話只回報一次）。</summary>
            public bool ConsumeDrag() { bool d = dragged; dragged = false; return d; }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                if (dragFrom >= 0) { DragTo(e.Y); return; }
                base.OnMouseMove(e);
                int i = IndexFromPoint(e.Location);
                if (i >= Items.Count || (i >= 0 && !GetItemRectangle(i).Contains(e.Location))) i = -1;
                bool onClose = i >= 0 && Closable(Items[i]) && CloseRect(i).Contains(e.Location);
                bool onHandle = i >= 0 && owner.CanReorder && HandleHitRect(i).Contains(e.Location);
                Cursor = onHandle ? Cursors.SizeNS : Cursors.Default;
                if (i != hover || onClose != hoverClose || onHandle != hoverHandle)
                {
                    int old = hover;
                    hover = i; hoverClose = onClose; hoverHandle = onHandle;
                    InvalidateItem(old);
                    InvalidateItem(i);
                }
                // 提示：把手上顯示操作說明，其他地方顯示完整路徑（-2 代表「把手」）
                int tipKey = onHandle ? -2 - i : i;
                if (tipKey != tipIndex)
                {
                    tipIndex = tipKey;
                    string text = i < 0 ? null : onHandle ? L.T("Side.DragTip")
                        : Items[i] is EditorDoc d ? d.Path ?? L.T("Side.UntitledTip") : Items[i] as string;
                    tip.SetToolTip(this, text);
                }
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (dragFrom >= 0) return;
                Cursor = Cursors.Default;
                if (hover != -1) { int old = hover; hover = -1; hoverClose = false; hoverHandle = false; InvalidateItem(old); }
            }

            void DragTo(int y)
            {
                // 拖到上下邊緣時自動捲動
                if (y < 0 && TopIndex > 0) TopIndex--;
                else if (y > ClientSize.Height && TopIndex < Items.Count - 1) TopIndex++;
                // 游標在哪一列，拖曳中的項目就排到那一列，其他項目即時讓位
                int row = y < 0 ? -1 : y / ItemHeight;
                int to = Math.Max(0, Math.Min(Items.Count - 1, TopIndex + row));
                if (to != dragTo) { dragTo = to; Invalidate(); }
            }

            /// <summary>拖曳中：畫面上第 k 列要顯示原本的第幾個項目。</summary>
            int SourceIndex(int k)
            {
                if (dragFrom < 0 || dragTo < 0) return k;
                if (k == dragTo) return dragFrom;
                if (dragFrom < dragTo && k >= dragFrom && k < dragTo) return k + 1;
                if (dragFrom > dragTo && k > dragTo && k <= dragFrom) return k - 1;
                return k;
            }

            /// <summary>左側把手（畫的位置）。</summary>
            Rectangle HandleRect(int index)
            {
                var b = GetItemRectangle(index);
                var card = new Rectangle(b.X + 6, b.Y + 2, b.Width - 12, b.Height - 4);
                int h = Math.Min(40, card.Height - 4);
                return new Rectangle(card.X + 3, card.Y + (card.Height - h) / 2, 8, h);
            }

            /// <summary>左側把手（滑鼠可以按的範圍，比畫的寬一點）。</summary>
            Rectangle HandleHitRect(int index)
            {
                var h = HandleRect(index);
                return new Rectangle(h.X - 3, h.Y - 4, h.Width + 8, h.Height + 8);
            }

            /// <summary>把手顏色：用卡片底色調亮一點（淺色主題則調暗），不另外佔一個主題顏色。</summary>
            static Color HandleColor(Color card, bool strong)
            {
                float k = strong ? 0.30f : 0.16f;
                Color to = DarkTheme.IsDark ? Color.White : Color.Black;
                return Color.FromArgb(
                    (int)(card.R + (to.R - card.R) * k),
                    (int)(card.G + (to.G - card.G) * k),
                    (int)(card.B + (to.B - card.B) * k));
            }

            void InvalidateItem(int index)
            {
                if (index >= 0 && index < Items.Count) Invalidate(GetItemRectangle(index));
            }


            /// <summary>這個項目右側要不要有 ✕：已開啟的檔案（關閉）、最近清單（從清單移除）。</summary>
            public bool Closable(object item) => item is EditorDoc || (item is string && owner.current == Tab.Recent);

            /// <summary>清單項目右側的 ✕ 按鈕位置。</summary>
            public Rectangle CloseRect(int index)
            {
                var b = GetItemRectangle(index);
                int size = Font.Height + 6;
                return new Rectangle(b.Right - size - 12, b.Y + (b.Height - size) / 2, size, size);
            }

            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= Items.Count) { using (var bb = new SolidBrush(BackColor)) e.Graphics.FillRectangle(bb, e.Bounds); return; }
                int src = SourceIndex(e.Index);   // 拖曳中依預覽順序畫
                var item = Items[src];
                string name, folder; bool active = false, dirty = false, missing = false, isOpen = false, starred = false;
                if (item is EditorDoc d)
                {
                    name = d.DisplayName; folder = d.Path == null ? L.T("Side.Unsaved") : d.Folder;
                    active = d == owner.activeDoc; dirty = owner.isDirty(d);
                    starred = d.Path != null && owner.bookmarks.Exists(b => d.SamePath(b));
                }
                else
                {
                    var p = (string)item;
                    name = Path.GetFileName(p); folder = Path.GetDirectoryName(p);
                    active = owner.activeDoc != null && owner.activeDoc.SamePath(p);
                    missing = !File.Exists(p);
                    isOpen = owner.docs.Exists(x => x.SamePath(p));
                }

                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, e.Bounds);

                // 圓角卡片：作用中與滑鼠停留時才有底色
                var card = new Rectangle(e.Bounds.X + 6, e.Bounds.Y + 2, e.Bounds.Width - 12, e.Bounds.Height - 4);
                bool hot = dragFrom >= 0 ? src == dragFrom : e.Index == hover;
                Color? cardColor = active ? DarkTheme.ItemActive : hot ? DarkTheme.ItemHover : (Color?)null;
                if (cardColor.HasValue)
                    using (var path = RoundRect(card, 7))
                    using (var b = new SolidBrush(cardColor.Value)) g.FillPath(b, path);

                // 左側圖示
                int iconW = 26;
                var iconRect = new Rectangle(card.X + 8, card.Y, iconW, card.Height);
                // 已開啟清單：有加書籤的檔案用星號
                string glyph = item is EditorDoc ? (starred ? "\uE735" : "\uE8A5") : owner.current == Tab.Bookmarks ? "\uE734" : "\uE81C";
                if (IconFontSmall != null)
                    TextRenderer.DrawText(g, glyph, IconFontSmall, iconRect, active ? DarkTheme.ActiveText : starred ? DarkTheme.FolderText : isOpen ? DarkTheme.OpenText : DarkTheme.DimText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                bool showClose = Closable(item) && e.Index == hover && dragFrom < 0;
                int rightReserve = showClose ? Font.Height + 22 : 10;
                int textX = iconRect.Right + 6;
                int textW = card.Right - textX - rightReserve;
                int top = card.Y + (card.Height - TitleFont.Height - PathFont.Height - 2) / 2;
                var r1 = new Rectangle(textX, top, textW, TitleFont.Height);
                var r2 = new Rectangle(textX, r1.Bottom + 2, textW, PathFont.Height);
                var flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.Left;
                // 最近／書籤：目前檔案藍色、其他已開啟的檔案綠色
                var titleColor = missing ? DarkTheme.DimText : active ? DarkTheme.ActiveText : isOpen ? DarkTheme.OpenText : DarkTheme.TitleText;
                TextRenderer.DrawText(g, (dirty ? "● " : "") + name + (missing ? L.T("Side.Missing") : ""), TitleFont, r1, titleColor, flags | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, folder, PathFont, r2, DarkTheme.DimText, flags | TextFormatFlags.PathEllipsis);

                // 拖曳把手：滑鼠停留或正在拖的項目
                bool showHandle = owner.CanReorder && cardColor.HasValue && (dragFrom >= 0 ? src == dragFrom : e.Index == hover);
                if (showHandle)
                    using (var path = RoundRect(HandleRect(e.Index), 3))
                    using (var b = new SolidBrush(HandleColor(cardColor.Value, hoverHandle || dragFrom >= 0))) g.FillPath(b, path);

                if (showClose)
                {
                    var cr = CloseRect(e.Index);
                    if (hoverClose) using (var path = RoundRect(cr, 4)) using (var b = new SolidBrush(DarkTheme.Border)) g.FillPath(b, path);
                    TextRenderer.DrawText(g, "✕", Font, cr, hoverClose ? DarkTheme.CloseHover : DarkTheme.DimText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }

            static System.Drawing.Drawing2D.GraphicsPath RoundRect(Rectangle r, int radius)
            {
                int d = radius * 2;
                var p = new System.Drawing.Drawing2D.GraphicsPath();
                p.AddArc(r.X, r.Y, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                return p;
            }
        }

        // ───────────── 資料夾樹 ─────────────

        /// <summary>以某個資料夾為最上層的樹狀檔案清單。展開時才讀子資料夾，雙擊檔案開啟。</summary>
        sealed class FolderView : Panel
        {
            readonly Label pathLabel;
            readonly Label upButton;
            readonly DarkTree tree;
            string root;
            const string Dummy = "__dummy__";

            public event Action<string> FileActivated;

            public FolderView()
            {
                BackColor = DarkTheme.SidebarBack;
                Padding = new Padding(0, 10, 0, 0);   // 和「已開啟」清單一樣，跟上方圖示列保持距離
                var bar = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = DarkTheme.SidebarBack };
                upButton = new Label
                {
                    Text = "↑", Dock = DockStyle.Right, Width = 26, TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = DarkTheme.Text, Cursor = Cursors.Hand,
                };
                new ToolTip().SetToolTip(upButton, L.T("Side.Up"));
                upButton.Click += (s, e) => GoUp();
                upButton.MouseEnter += (s, e) => upButton.BackColor = DarkTheme.Hover;
                upButton.MouseLeave += (s, e) => upButton.BackColor = DarkTheme.SidebarBack;
                pathLabel = new Label
                {
                    Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = DarkTheme.DimText,
                    AutoEllipsis = true, Padding = new Padding(6, 0, 0, 0),
                };
                bar.Controls.Add(pathLabel);
                bar.Controls.Add(upButton);

                tree = new DarkTree { Dock = DockStyle.Fill };
                tree.BeforeExpand += (s, e) => FillChildren(e.Node);
                tree.NodeMouseDoubleClick += (s, e) =>
                {
                    if (e.Button == MouseButtons.Left && e.Node.Tag is FileInfo fi) FileActivated?.Invoke(fi.FullName);
                };
                tree.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter && tree.SelectedNode?.Tag is FileInfo fi) { FileActivated?.Invoke(fi.FullName); e.Handled = e.SuppressKeyPress = true; }
                    else if (e.KeyCode == Keys.F5) { Reload(); e.Handled = true; }
                };
                var menu = new ContextMenuStrip();
                menu.Items.Add(new ToolStripMenuItem(L.T("Side.Refresh"), null, (s, e) => Reload()) { ShortcutKeyDisplayString = "F5", ShowShortcutKeys = true });
                menu.Items.Add(L.T("Side.OpenInExplorer"), null, (s, e) =>
                {
                    if (root != null && Directory.Exists(root)) System.Diagnostics.Process.Start("explorer.exe", "\"" + root + "\"");
                });
                DarkTheme.Apply(menu);
                tree.ContextMenuStrip = menu;

                Controls.Add(tree);
                Controls.Add(bar);
            }

            /// <summary>目前檔案的資料夾不在樹裡面時，換成以它為最上層。</summary>
            public void EnsureRoot(string folder)
            {
                if (string.IsNullOrEmpty(folder)) return;
                if (root != null && IsUnder(folder, root)) return;
                SetRoot(folder);
            }

            public void Reload() { if (root != null) SetRoot(root); }

            public void NotifyFileCreated(string path)
            {
                if (root == null || path == null) return;
                var dir = Path.GetDirectoryName(path)?.TrimEnd('\\');
                if (string.Equals(dir, root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) Reload();
            }

            void GoUp()
            {
                if (root == null) return;
                var parent = Directory.GetParent(root);
                if (parent != null) SetRoot(parent.FullName);
            }

            void SetRoot(string folder)
            {
                root = folder.TrimEnd('\\', '/');
                if (root.Length == 2 && root[1] == ':') root += "\\";
                pathLabel.Text = root;
                new ToolTip().SetToolTip(pathLabel, root);
                tree.BeginUpdate();
                tree.Nodes.Clear();
                FillChildren(tree.Nodes, new DirectoryInfo(root));
                tree.EndUpdate();
            }

            void FillChildren(TreeNode node)
            {
                if (node.Nodes.Count == 1 && node.Nodes[0].Name == Dummy && node.Tag is DirectoryInfo di)
                {
                    tree.BeginUpdate();
                    node.Nodes.Clear();
                    FillChildren(node.Nodes, di);
                    tree.EndUpdate();
                }
            }

            static void FillChildren(TreeNodeCollection nodes, DirectoryInfo dir)
            {
                try
                {
                    foreach (var sub in dir.GetDirectories().Where(IsShown).OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase))
                    {
                        var n = new TreeNode(sub.Name) { Tag = sub, ForeColor = DarkTheme.FolderText };
                        n.Nodes.Add(new TreeNode { Name = Dummy });   // 展開時才真正讀取
                        nodes.Add(n);
                    }
                    foreach (var f in dir.GetFiles().Where(IsShown).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase))
                        nodes.Add(new TreeNode(f.Name) { Tag = f, ToolTipText = f.FullName });
                }
                catch (Exception ex)
                {
                    nodes.Add(new TreeNode(L.F("Side.CannotRead", ex.Message)) { ForeColor = DarkTheme.DimText });
                }
            }

            static bool IsShown(FileSystemInfo f) => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0;

            static bool IsUnder(string folder, string parent)
            {
                folder = folder.TrimEnd('\\') + "\\";
                parent = parent.TrimEnd('\\') + "\\";
                return folder.StartsWith(parent, StringComparison.OrdinalIgnoreCase);
            }
        }

        sealed class DarkTree : TreeView
        {
            public DarkTree()
            {
                BorderStyle = BorderStyle.None;
                BackColor = DarkTheme.SidebarBack;
                ForeColor = DarkTheme.Text;
                LineColor = DarkTheme.Border;
                ShowLines = false;
                HideSelection = false;
                FullRowSelect = true;
                ShowNodeToolTips = true;
                ItemHeight = Font.Height + 8;
                Indent = 16;
                DrawMode = TreeViewDrawMode.OwnerDrawAll;   // 整列自己畫：選取框、展開箭頭、文字都對齊
            }

            [System.Runtime.InteropServices.DllImport("user32.dll")]
            static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                DarkTheme.ApplyControl(this);
                SendMessage(Handle, 0x112C /* TVM_SETEXTENDEDSTYLE */, (IntPtr)0x0004, (IntPtr)0x0004);   // 雙緩衝，避免閃爍
            }

            protected override void OnDrawNode(DrawTreeNodeEventArgs e)
            {
                if (e.Bounds.Height <= 0 || e.Node == null) return;
                var g = e.Graphics;
                bool sel = (e.State & TreeNodeStates.Selected) != 0;
                var row = new Rectangle(0, e.Bounds.Y, ClientSize.Width, e.Bounds.Height);
                using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, row);
                if (sel)
                {
                    var card = new Rectangle(4, row.Y + 1, row.Width - 8, row.Height - 2);
                    using (var b = new SolidBrush(DarkTheme.ItemActive)) g.FillRectangle(b, card);
                }

                var text = e.Node.Bounds;
                // 展開箭頭（在文字左邊一格）
                if (e.Node.Nodes.Count > 0)
                {
                    var chev = new Rectangle(text.X - Indent - 2, row.Y, Indent, row.Height);
                    var f = IconFontTiny;
                    if (f != null)
                        TextRenderer.DrawText(g, e.Node.IsExpanded ? "\uE70D" : "\uE76C", f, chev, DarkTheme.DimText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                    else
                        TextRenderer.DrawText(g, e.Node.IsExpanded ? "v" : ">", Font, chev, DarkTheme.DimText,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }

                var color = sel ? DarkTheme.ActiveText : e.Node.ForeColor.IsEmpty ? ForeColor : e.Node.ForeColor;
                var tr = new Rectangle(text.X, row.Y, Math.Max(10, row.Right - text.X - 6), row.Height);
                TextRenderer.DrawText(g, e.Node.Text, Font, tr, color,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            }

            static readonly Font IconFontTiny = IconFont(7.5f);
        }
    }
}

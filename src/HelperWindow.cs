using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using ScintillaNET;

namespace LightNib
{
    /// <summary>
    /// 小幫手視窗（符號盒、Emoji 盒、詞語盒共用）。
    /// 不搶焦點：點選內容區時視窗不會被啟用，游標一直留在編輯區，可以連續插入、直接繼續打字。
    /// 視窗可以拖到主程式外面；同時間只有一個（由 MainForm 管理）。
    /// </summary>
    internal sealed class HelperWindow : Form
    {
        public HelperKind Kind { get; }

        readonly Action<string> insert;
        readonly Action<string> saveState;
        readonly Func<Keys, bool> hotkey;
        readonly List<HelperPage> pages;
        readonly HelperTabs tabs;
        readonly HelperGrid grid;
        readonly Label info;
        int page;
        bool loaded;

        const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3, HTCLIENT = 1;
        const int GridHeight = 300;   // 項目區的預設高度（分頁列幾列都一樣）

        public HelperWindow(HelperKind kind, string state, string fontName, Action<string> insert, Action<string> saveState, Func<Keys, bool> hotkey)
        {
            Kind = kind;
            this.insert = insert;
            this.saveState = saveState;
            this.hotkey = hotkey;
            pages = HelperData.Load(kind);

            Text = Title(kind);
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            KeyPreview = true;
            BackColor = DarkTheme.Panel;
            ForeColor = DarkTheme.Text;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(240, 200);

            var face = SystemFonts.MessageBoxFont.FontFamily.Name;
            tabs = new HelperTabs { Dock = DockStyle.Top, Font = new Font(face, 9.5f) };
            tabs.SetPages(pages.Select(p => p.Name));
            tabs.Selected += i => ShowPage(i);
            tabs.RightClicked += OnTabRightClick;

            grid = new HelperGrid(kind, kind == HelperKind.Emoji ? "Segoe UI Emoji" : fontName) { Dock = DockStyle.Fill };
            grid.ItemClicked += i => Insert(i);
            grid.ItemRightClicked += OnItemRightClick;
            grid.HoverChanged += OnHover;

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 32, BackColor = DarkTheme.Panel, Padding = new Padding(8, 0, 6, 0) };
            info = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = DarkTheme.DimText,
                Font = new Font(face, 9f), AutoEllipsis = true, UseMnemonic = false,
            };
            bottom.Controls.Add(info);
            if (kind == HelperKind.Phrases)
            {
                // 讓一般使用者看得到怎麼新增；修改、刪除在右鍵選單
                var buttons = new FlowLayoutPanel
                {
                    Dock = DockStyle.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
                    FlowDirection = FlowDirection.LeftToRight, BackColor = DarkTheme.Panel, Padding = new Padding(0, 4, 0, 0),
                };
                buttons.Controls.Add(new HelperButton(L.T("Helper.AddPage"), new Font(face, 9f), (s, e) => AddPage()));
                buttons.Controls.Add(new HelperButton(L.T("Helper.AddPhrase"), new Font(face, 9f), (s, e) => AddPhrase()));
                bottom.Controls.Add(buttons);
            }
            ResetInfo();

            var line = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = DarkTheme.Border };
            Controls.Add(grid);
            Controls.Add(line);
            Controls.Add(tabs);
            Controls.Add(bottom);

            // 預設大小：分頁列每列 7 個（中文）；項目區高度固定
            int width = Math.Min(640, Math.Max(360, tabs.PreferredRowWidth + 24));
            ClientSize = new Size(width, tabs.MeasureHeight(width) + 1 + GridHeight + bottom.Height);

            // 分頁列變成幾列，視窗就跟著加高或減少，項目區的高度不變
            tabs.RowsHeightChanged += delta => { if (loaded && WindowState == FormWindowState.Normal) Height += delta; };

            RestoreState(state);
            Load += (s, e) => { loaded = true; ShowPage(page); };
        }

        public static string Title(HelperKind k)
            => L.T(k == HelperKind.Symbols ? "Helper.Symbols" : k == HelperKind.Emoji ? "Helper.Emoji" : "Helper.Phrases");

        // ───────────── 不搶焦點 ─────────────

        protected override bool ShowWithoutActivation => true;

        protected override void WndProc(ref Message m)
        {
            // 點內容區（分頁、項目、按鈕）不啟用視窗；點標題列、邊框照常（才能拖曳、調整大小）
            if (m.Msg == WM_MOUSEACTIVATE && ((int)(long)m.LParam & 0xFFFF) == HTCLIENT)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        const int DWMWA_CLOAK = 13;
        bool cloaked;

        void Cloak(bool on)
        {
            int v = on ? 1 : 0;
            try { cloaked = DwmSetWindowAttribute(Handle, DWMWA_CLOAK, ref v, 4) == 0 && on; } catch { cloaked = false; }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
            // 剛顯示時子控制項還沒畫好，會先露出一片白底；先把視窗藏起來（DWM cloak），內容都畫好了才顯示
            Cloak(true);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!cloaked) return;
            Update();
            foreach (Control c in Controls) c.Update();
            BeginInvoke((Action)(() => { if (!IsDisposed) Cloak(false); }));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            if (hotkey != null && hotkey(keyData)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            saveState?.Invoke(SaveState());
            base.OnFormClosed(e);
        }

        // ───────────── 位置、大小、分頁 ─────────────

        void RestoreState(string state)
        {
            var b = (state ?? "").Split(',');
            Rectangle r = Rectangle.Empty;
            if (b.Length >= 4 && int.TryParse(b[0], out var x) && int.TryParse(b[1], out var y)
                && int.TryParse(b[2], out var w) && int.TryParse(b[3], out var h) && w >= 200 && h >= 150)
                r = new Rectangle(x, y, w, h);
            if (b.Length >= 5 && int.TryParse(b[4], out var p)) page = Math.Max(0, Math.Min(p, pages.Count - 1));

            // 畫面上看不到（例如換了螢幕）就不用記住的位置
            if (r != Rectangle.Empty && Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(r.X, r.Y, r.Width, 40))))
                Bounds = r;
            else
            {
                var owner = Form.ActiveForm ?? Application.OpenForms.Cast<Form>().FirstOrDefault();
                var a = owner != null ? owner.Bounds : Screen.PrimaryScreen.WorkingArea;
                Location = new Point(Math.Max(a.Left, a.Right - Width - 40), a.Top + 110);
            }
        }

        string SaveState()
        {
            var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            return string.Join(",", r.X, r.Y, r.Width, r.Height, page);
        }

        void ShowPage(int i)
        {
            if (pages.Count == 0) { grid.SetItems(new List<string>()); tabs.SelectedIndex = -1; return; }
            page = Math.Max(0, Math.Min(i, pages.Count - 1));
            tabs.SelectedIndex = page;
            grid.SetItems(pages[page].Items);
        }

        // ───────────── 插入 ─────────────

        void Insert(int index)
        {
            if (page < 0 || page >= pages.Count || index < 0 || index >= pages[page].Items.Count) return;
            insert?.Invoke(pages[page].Items[index]);
        }

        void OnHover(int index)
        {
            if (page < 0 || page >= pages.Count || index < 0 || index >= pages[page].Items.Count) { ResetInfo(); return; }
            string item = pages[page].Items[index];
            if (Kind == HelperKind.Phrases)
            {
                info.Text = item.Replace("\r", "").Replace("\n", " ↵ ");
                info.ForeColor = DarkTheme.Text;
                return;
            }
            // 符號、Emoji：顯示項目和它的 Unicode 編碼
            var codes = new StringBuilder();
            for (int i = 0; i < item.Length; i++)
            {
                int cp = char.ConvertToUtf32(item, i);
                if (char.IsHighSurrogate(item[i])) i++;
                if (cp == 0xFE0F || cp == 0x200D) continue;   // 變體選擇符、零寬連接符不顯示
                if (codes.Length > 0) codes.Append(' ');
                codes.Append("U+").Append(cp.ToString("X4", CultureInfo.InvariantCulture));
            }
            info.Text = item + "    " + codes;
            info.ForeColor = DarkTheme.Text;
        }

        void ResetInfo()
        {
            info.ForeColor = DarkTheme.DimText;
            info.Text = Kind == HelperKind.Phrases ? L.T("Helper.PhraseHint") : L.T("Helper.Hint");
        }

        // ───────────── 右鍵選單 ─────────────

        void OnItemRightClick(int index)
        {
            var menu = new ContextMenuStrip();
            bool hasItem = page >= 0 && page < pages.Count && index >= 0 && index < pages[page].Items.Count;
            if (hasItem)
            {
                int i = index;
                menu.Items.Add(new ToolStripMenuItem(L.T("Helper.Insert"), null, (s, e) => Insert(i)));
                menu.Items.Add(new ToolStripMenuItem(L.T("Menu.Copy"), null, (s, e) =>
                {
                    try { Clipboard.SetText(pages[page].Items[i]); } catch { }
                }));
            }
            if (Kind == HelperKind.Phrases)
            {
                if (hasItem)
                {
                    int i = index;
                    var items = pages[page].Items;
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add(new ToolStripMenuItem(L.T("Helper.EditPhrase"), null, (s, e) => EditPhrase(i)));
                    menu.Items.Add(new ToolStripMenuItem(L.T("Helper.DeletePhrase"), null, (s, e) => DeletePhrase(i)));
                    menu.Items.Add(new ToolStripMenuItem(L.T("Helper.MoveUp"), null, (s, e) => MovePhrase(i, -1)) { Enabled = i > 0 });
                    menu.Items.Add(new ToolStripMenuItem(L.T("Helper.MoveDown"), null, (s, e) => MovePhrase(i, 1)) { Enabled = i < items.Count - 1 });
                    menu.Items.Add(new ToolStripSeparator());
                }
                menu.Items.Add(new ToolStripMenuItem(L.T("Helper.AddPhrase"), null, (s, e) => AddPhrase()));
            }
            if (menu.Items.Count == 0) { menu.Dispose(); return; }
            ShowMenu(menu);
        }

        void OnTabRightClick(int index)
        {
            if (Kind != HelperKind.Phrases) return;
            var menu = new ContextMenuStrip();
            if (index >= 0)
            {
                int i = index;
                menu.Items.Add(new ToolStripMenuItem(L.T("Helper.RenamePage"), null, (s, e) => RenamePage(i)));
                menu.Items.Add(new ToolStripMenuItem(L.T("Helper.DeletePage"), null, (s, e) => DeletePage(i)) { Enabled = pages.Count > 1 });
                menu.Items.Add(new ToolStripMenuItem(L.T("Helper.MoveLeft"), null, (s, e) => MovePage(i, -1)) { Enabled = i > 0 });
                menu.Items.Add(new ToolStripMenuItem(L.T("Helper.MoveRight"), null, (s, e) => MovePage(i, 1)) { Enabled = i < pages.Count - 1 });
                menu.Items.Add(new ToolStripSeparator());
            }
            menu.Items.Add(new ToolStripMenuItem(L.T("Helper.AddPage"), null, (s, e) => AddPage()));
            ShowMenu(menu);
        }

        void ShowMenu(ContextMenuStrip menu)
        {
            DarkTheme.Apply(menu);
            menu.Closed += (s, e) => BeginInvoke((Action)(() => menu.Dispose()));
            menu.Show(Cursor.Position);
        }

        // ───────────── 詞語盒的編輯 ─────────────

        void AddPhrase()
        {
            if (pages.Count == 0) return;
            string text = InputDialog.Ask(this, L.T("Helper.AddPhraseTitle"), L.T("Helper.PhraseLabel"), "", true);
            if (string.IsNullOrEmpty(text)) return;
            pages[page].Items.Add(text);
            SaveAndRefresh();
        }

        void EditPhrase(int i)
        {
            string text = InputDialog.Ask(this, L.T("Helper.EditPhraseTitle"), L.T("Helper.PhraseLabel"), pages[page].Items[i], true);
            if (string.IsNullOrEmpty(text)) return;
            pages[page].Items[i] = text;
            SaveAndRefresh();
        }

        void DeletePhrase(int i)
        {
            pages[page].Items.RemoveAt(i);
            SaveAndRefresh();
        }

        void MovePhrase(int i, int delta)
        {
            var items = pages[page].Items;
            int j = i + delta;
            if (j < 0 || j >= items.Count) return;
            (items[i], items[j]) = (items[j], items[i]);
            SaveAndRefresh();
        }

        void AddPage()
        {
            string name = InputDialog.Ask(this, L.T("Helper.AddPageTitle"), L.T("Helper.PageName"), L.F("Helper.NewPageName", pages.Count + 1), false);
            if (string.IsNullOrWhiteSpace(name)) return;
            pages.Add(new HelperPage { Name = name.Trim() });
            page = pages.Count - 1;
            SaveAndRefresh();
        }

        void RenamePage(int i)
        {
            string name = InputDialog.Ask(this, L.T("Helper.RenamePage"), L.T("Helper.PageName"), pages[i].Name, false);
            if (string.IsNullOrWhiteSpace(name)) return;
            pages[i].Name = name.Trim();
            SaveAndRefresh();
        }

        void DeletePage(int i)
        {
            if (pages.Count <= 1) return;
            if (pages[i].Items.Count > 0)
            {
                var r = MessageBox.Show(this, L.F("Helper.ConfirmDeletePage", pages[i].Name, pages[i].Items.Count), Text,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (r != DialogResult.OK) return;
            }
            pages.RemoveAt(i);
            if (page >= pages.Count) page = pages.Count - 1;
            SaveAndRefresh();
        }

        void MovePage(int i, int delta)
        {
            int j = i + delta;
            if (j < 0 || j >= pages.Count) return;
            (pages[i], pages[j]) = (pages[j], pages[i]);
            if (page == i) page = j; else if (page == j) page = i;
            SaveAndRefresh();
        }

        void SaveAndRefresh()
        {
            if (!HelperData.SavePhrases(pages))
                MessageBox.Show(this, L.F("Helper.SaveFailed", HelperData.PathOf(HelperKind.Phrases)), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            tabs.SetPages(pages.Select(p => p.Name));
            int keep = grid.FirstVisibleLine;
            ShowPage(page);
            grid.FirstVisibleLine = keep;
        }
    }

    /// <summary>有邊框的小按鈕（詞語盒下方的「新增詞語」「新增分頁」）。不會取得焦點。</summary>
    internal sealed class HelperButton : Control
    {
        bool hover;

        public HelperButton(string text, Font font, EventHandler onClick)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            Text = text;
            Font = font;
            Cursor = Cursors.Hand;
            var sz = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPrefix);
            Size = new Size(sz.Width + 16, 24);
            Margin = new Padding(4, 0, 0, 0);
            Click += onClick;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(hover ? DarkTheme.Hover : DarkTheme.Panel);
            using (var pen = new Pen(hover ? DarkTheme.Accent : DarkTheme.Border))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, DarkTheme.ActiveText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>小幫手上方的分頁列：每列最多 7 個，放不下時自動換行。點選、右鍵都不會搶焦點。</summary>
    internal sealed class HelperTabs : Control
    {
        public const int MaxPerRow = 7;
        const int PadX = 12, RowH = 30, TopPad = 3, Gap = 2;

        readonly List<string> names = new List<string>();
        readonly List<Rectangle> rects = new List<Rectangle>();
        int hover = -1, selected = -1;

        public event Action<int> Selected;
        public event Action<int> RightClicked;
        /// <summary>分頁列的高度改變了（參數是改變量），視窗用來保持項目區高度不變。</summary>
        public event Action<int> RowsHeightChanged;

        public HelperTabs()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = DarkTheme.Panel;
            Height = RowH + TopPad + 2;
        }

        public int SelectedIndex
        {
            get => selected;
            set { selected = value; Invalidate(); }
        }

        public void SetPages(IEnumerable<string> list)
        {
            names.Clear();
            names.AddRange(list);
            Relayout();
        }

        int TabWidth(string n) => TextRenderer.MeasureText(n, Font, Size.Empty, TextFormatFlags.NoPrefix).Width + PadX * 2;

        /// <summary>每列放 7 個時，最寬那一列需要的寬度（用來決定視窗的預設寬度）。</summary>
        public int PreferredRowWidth
        {
            get
            {
                int best = 0;
                for (int i = 0; i < names.Count; i += MaxPerRow)
                {
                    int w = 8;
                    for (int j = i; j < Math.Min(names.Count, i + MaxPerRow); j++) w += TabWidth(names[j]) + Gap;
                    best = Math.Max(best, w);
                }
                return best;
            }
        }

        /// <summary>在指定寬度下，分頁列需要的高度。</summary>
        public int MeasureHeight(int width) => DoLayout(width, null);

        int DoLayout(int width, List<Rectangle> output)
        {
            int x = 4, y = TopPad, inRow = 0, w = Math.Max(60, width - 4);
            foreach (var n in names)
            {
                int tw = TabWidth(n);
                if (inRow > 0 && (inRow >= MaxPerRow || x + tw > w)) { x = 4; y += RowH; inRow = 0; }
                output?.Add(new Rectangle(x, y, tw, RowH));
                x += tw + Gap;
                inRow++;
            }
            return y + RowH + 2;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            Relayout();
        }

        void Relayout()
        {
            rects.Clear();
            int h = DoLayout(ClientSize.Width, rects);
            if (Height != h)
            {
                int delta = h - Height;
                Height = h;
                RowsHeightChanged?.Invoke(delta);
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            for (int i = 0; i < rects.Count; i++)
            {
                var r = rects[i];
                bool sel = i == selected;
                if (sel || i == hover)
                    using (var b = new SolidBrush(sel ? DarkTheme.ItemActive : DarkTheme.Hover)) g.FillRectangle(b, r.X, r.Y + 2, r.Width, r.Height - 4);
                TextRenderer.DrawText(g, names[i], Font, r, sel ? DarkTheme.TitleText : DarkTheme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                if (sel) using (var b = new SolidBrush(DarkTheme.Accent)) g.FillRectangle(b, r.X + 4, r.Bottom - 4, r.Width - 8, 2);
            }
        }

        int HitTest(Point p) => rects.FindIndex(r => r.Contains(p));

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != -1) { hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int h = HitTest(e.Location);
            if (e.Button == MouseButtons.Left && h >= 0) Selected?.Invoke(h);
            else if (e.Button == MouseButtons.Right)
            {
                if (h >= 0) Selected?.Invoke(h);
                RightClicked?.Invoke(h);
            }
        }
    }

    /// <summary>
    /// 小幫手的項目區：用唯讀的 Scintilla 顯示（DirectWrite，所以 emoji 是彩色的，與編輯區一致）。
    /// 符號、Emoji 排成格子（每格寬度相同，用 Tab 對齊）；詞語一行一個。
    /// 滑鼠判斷全部用 Scintilla 原生的「位元組位置」與實際畫面座標計算，不經過字元換算，
    /// 所以 emoji（兩個 UTF-16 字元、組合序列）和一般符號都準確。
    /// 滑鼠按鍵自己處理：不會選取文字、不會取得焦點。
    /// </summary>
    internal sealed class HelperGrid : Scintilla
    {
        const int WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203;
        const int WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205, WM_RBUTTONDBLCLK = 0x0206;
        const int WM_MBUTTONDOWN = 0x0207, WM_MBUTTONUP = 0x0208;
        const int WM_SETCURSOR = 0x0020, WM_MOUSEWHEEL = 0x020A, WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;

        const int SCI_GOTOPOS = 2025, SCI_POSITIONFROMPOINT = 2022, SCI_LINEFROMPOSITION = 2166, SCI_POSITIONFROMLINE = 2167;
        const int SCI_POINTXFROMPOSITION = 2164, SCI_POINTYFROMPOSITION = 2165, SCI_TEXTHEIGHT = 2279, SCI_GETLINECOUNT = 2154;
        const int SCI_SETINDICATORCURRENT = 2500, SCI_INDICATORFILLRANGE = 2504, SCI_INDICATORCLEARRANGE = 2505, SCI_GETLENGTH = 2006;
        const int SCI_SETXOFFSET = 2397, SCI_SETFIRSTVISIBLELINE = 2613, SCI_SETTABWIDTH = 2036, SCI_TEXTWIDTH = 2276;
        const int SCI_SETSCROLLWIDTH = 2274, SCI_GETLINEENDPOSITION = 2136;
        const int HoverIndicator = 8;
        const int SCI_STARTSTYLING = 2032, SCI_SETSTYLING = 2033;
        const int PadStyle = 1;   // 置中用的空白用很小的字，一個只有約 1 像素寬，可以補得很準

        readonly HelperKind kind;
        List<string> items = new List<string>();
        // 每個項目在文件中的位元組位置（Scintilla 原生單位）；end 含後面的 Tab，反白時剛好是一整格
        readonly List<int> starts = new List<int>();
        readonly List<int> ends = new List<int>();
        readonly List<int> lineOf = new List<int>();
        int hover = -1, columns = -1, keepFirst;
        double lastCell;

        public event Action<int> ItemClicked;
        public event Action<int> ItemRightClicked;
        public event Action<int> HoverChanged;

        public HelperGrid(HelperKind kind, string fontName)
        {
            this.kind = kind;
            Technology = Technology.DirectWrite;
            BorderStyle = ScintillaNET.BorderStyle.None;
            StyleResetDefault();
            var st = Styles[Style.Default];
            st.Font = string.IsNullOrWhiteSpace(fontName) ? "Microsoft JhengHei" : fontName;
            st.SizeF = kind == HelperKind.Emoji ? 17f : kind == HelperKind.Symbols ? 15f : 11f;
            st.BackColor = DarkTheme.Back;
            st.ForeColor = DarkTheme.EditorText;
            StyleClearAll();
            Styles[PadStyle].SizeF = 2f;
            for (int i = 0; i < Margins.Count; i++) Margins[i].Width = 0;
            Margins[1].Type = MarginType.Color;
            Margins[1].BackColor = DarkTheme.Back;
            Margins[1].Width = 6;
            CaretStyle = CaretStyle.Invisible;
            HScrollBar = false;
            ScrollWidthTracking = false;
            ViewWhitespace = WhitespaceMode.Invisible;
            UsePopup(false);
            WrapMode = kind == HelperKind.Phrases ? WrapMode.Word : WrapMode.None;
            ExtraAscent = kind == HelperKind.Phrases ? 4 : 3;
            ExtraDescent = kind == HelperKind.Phrases ? 4 : 3;
            var ind = Indicators[HoverIndicator];
            ind.Style = IndicatorStyle.FullBox;
            ind.ForeColor = DarkTheme.Accent;
            ind.Alpha = 70;
            ind.OutlineAlpha = 150;
            ind.Under = true;
            ReadOnly = true;
            HandleCreated += (s, e) => DarkTheme.ApplyControl(this);
        }

        IntPtr Msg(int msg, long w = 0, long l = 0) => DirectMessage(msg, new IntPtr(w), new IntPtr(l));

        /// <summary>量文字寬度（像素）。用原生訊息、UTF-8 位元組，避免字元換算的問題。</summary>
        int Measure(string text, int style = Style.Default)
        {
            var bytes = Encoding.UTF8.GetBytes(text + "\0");
            var h = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { return (int)DirectMessage(SCI_TEXTWIDTH, new IntPtr(style), h.AddrOfPinnedObject()); }
            finally { h.Free(); }
        }

        void SetDocText(string text)
        {
            ReadOnly = false;
            Text = text;
            ReadOnly = true;
        }

        /// <summary>
        /// 每個項目實際畫出來的寬度。符號、Emoji 常由後備字型畫出，用字型量的寬度不準，
        /// 所以先把項目一行一個放進文件，讀 Scintilla 排好的實際位置。
        /// </summary>
        int[] RenderedWidths()
        {
            var w = new int[items.Count];
            if (!IsHandleCreated)
            {
                for (int i = 0; i < items.Count; i++) w[i] = Measure(items[i]);
                return w;
            }
            var sb = new StringBuilder();
            var pos = new int[items.Count + 1];
            int bytes = 0;
            for (int i = 0; i < items.Count; i++)
            {
                pos[i] = bytes;
                sb.Append(items[i]).Append('\n');
                bytes += Encoding.UTF8.GetByteCount(items[i]) + 1;
            }
            SetDocText(sb.ToString());
            for (int i = 0; i < items.Count; i++)
            {
                int a = (int)Msg(SCI_POINTXFROMPOSITION, 0, pos[i]);
                int b = (int)Msg(SCI_POINTXFROMPOSITION, 0, pos[i] + Encoding.UTF8.GetByteCount(items[i]));
                w[i] = Math.Max(1, b - a);
            }
            return w;
        }

        public void SetItems(List<string> list)
        {
            items = list ?? new List<string>();
            columns = -1;
            Relayout(true);
        }

        bool inRelayout, relayoutPending;

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (kind == HelperKind.Phrases) return;
            // 換內容時捲軸出現／消失也會觸發 Resize；這時正在設定文字，不能再改文件（Scintilla 會忽略，畫面變成空白），
            // 所以等目前的排版做完再重排一次
            if (inRelayout)
            {
                if (!relayoutPending && IsHandleCreated)
                {
                    relayoutPending = true;
                    BeginInvoke((Action)(() => { relayoutPending = false; Relayout(false); }));
                }
                return;
            }
            Relayout(false);
        }

        /// <summary>依視窗寬度重新排版。force = 內容換了；否則只有欄數改變時才重排。</summary>
        void Relayout(bool force)
        {
            if (!IsHandleCreated && !force) return;
            if (inRelayout) return;
            inRelayout = true;
            try { DoRelayout(force); }
            finally { inRelayout = false; }
        }

        void DoRelayout(bool force)
        {
            var sb = new StringBuilder();
            var newStarts = new List<int>();
            var newEnds = new List<int>();
            var newLines = new List<int>();
            var pads = new List<KeyValuePair<int, int>>();   // （位元組位置, 長度）：要套用小字樣式的置中空白
            int bytes = 0, line = 0;
            void Add(string s) { sb.Append(s); bytes += Encoding.UTF8.GetByteCount(s); }

            if (kind == HelperKind.Phrases)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    newStarts.Add(bytes);
                    Add(items[i].Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", " ↵ "));
                    newEnds.Add(bytes);
                    newLines.Add(i);
                    if (i < items.Count - 1) Add("\n");
                }
            }
            else
            {
                // 每格寬度：這一頁最寬的項目再加一點留白（上限是字寬的 3 倍，避免少數特別寬的字把格子撐大）。
                // 格寬取空白寬度的整數倍，Tab 才會剛好對齊；空白寬度可能有小數，量 100 個再平均。
                double space = Math.Max(1, Measure(new string(' ', 100)) / 100.0);
                int em = Math.Max(8, Measure("W"));
                int widest = em;
                double fine = Math.Max(0.2, Measure(new string(' ', 200), PadStyle) / 200.0);
                int avail = ClientSize.Width - 10 - SystemInformation.VerticalScrollBarWidth;
                // 只是視窗大小改變：格寬不變，欄數也沒變就不用重排
                if (!force && columns > 0 && lastCell > 0 && Math.Max(1, (int)(avail / lastCell)) == columns) return;
                int first0 = FirstVisibleLine;
                var widths = RenderedWidths();
                for (int i = 0; i < items.Count; i++) { widths[i] = Math.Min(em * 3, widths[i]); widest = Math.Max(widest, widths[i]); }
                int want = widest + Math.Max(12, widest / 2);
                int tab = Math.Max(1, Math.Min(250, (int)Math.Ceiling(want / space)));
                double cell = tab * space;
                int cols = Math.Max(1, (int)(avail / cell));
                columns = cols;
                lastCell = cell;
                keepFirst = first0;
                Msg(SCI_SETTABWIDTH, tab);
                for (int i = 0; i < items.Count; i++)
                {
                    newStarts.Add(bytes);
                    // 前面補空白讓項目在格子中間：反白框、可點的範圍都是整格，項目在正中央
                    int pad = (int)Math.Round((cell - widths[i]) / 2 / fine);
                    while (pad > 0 && pad * fine + widths[i] > cell - 3) pad--;
                    if (pad > 0) { pads.Add(new KeyValuePair<int, int>(bytes, pad)); Add(new string(' ', pad)); }
                    Add(items[i]);
                    Add("\t");
                    newEnds.Add(bytes);
                    newLines.Add(line);
                    if ((i + 1) % cols == 0 && i < items.Count - 1) { Add("\n"); line++; }
                }
            }
            starts.Clear(); starts.AddRange(newStarts);
            ends.Clear(); ends.AddRange(newEnds);
            lineOf.Clear(); lineOf.AddRange(newLines);
            int first = kind == HelperKind.Phrases ? FirstVisibleLine : keepFirst;
            SetDocText(sb.ToString());
            foreach (var pd in pads)
            {
                Msg(SCI_STARTSTYLING, pd.Key);
                Msg(SCI_SETSTYLING, pd.Value, PadStyle);
            }
            EmptyUndoBuffer();
            Msg(SCI_GOTOPOS, 0);
            Msg(SCI_SETXOFFSET, 0);
            Msg(SCI_SETSCROLLWIDTH, 1);
            Msg(SCI_SETFIRSTVISIBLELINE, force ? 0 : first);
            hover = -1;
            HoverChanged?.Invoke(-1);
        }

        /// <summary>滑鼠位置對應的項目：先找出在哪一行（含上下範圍檢查），再用每個項目實際畫出的 X 座標找出在哪一格。</summary>
        int ItemAt(Point p)
        {
            if (items.Count == 0 || p.X < 0 || p.Y < 0 || p.X >= ClientSize.Width || p.Y >= ClientSize.Height) return -1;
            int pos = (int)Msg(SCI_POSITIONFROMPOINT, p.X, p.Y);
            int line = (int)Msg(SCI_LINEFROMPOSITION, pos);
            if (line < 0 || line >= (int)Msg(SCI_GETLINECOUNT)) return -1;
            int lineStart = (int)Msg(SCI_POSITIONFROMLINE, line);
            int lineEnd = (int)Msg(SCI_GETLINEENDPOSITION, line);
            int top = (int)Msg(SCI_POINTYFROMPOSITION, 0, lineStart);
            // 自動換行時一個項目可能佔好幾列畫面，底部用這一行最後一個位置的 Y 再加一列高
            int bottom = (int)Msg(SCI_POINTYFROMPOSITION, 0, lineEnd) + (int)Msg(SCI_TEXTHEIGHT, line);
            if (p.Y < top || p.Y >= bottom) return -1;

            if (kind == HelperKind.Phrases) return line < items.Count ? line : -1;

            for (int i = 0; i < starts.Count; i++)
            {
                if (lineOf[i] != line) continue;
                int x0 = (int)Msg(SCI_POINTXFROMPOSITION, 0, starts[i]);
                int x1 = (int)Msg(SCI_POINTXFROMPOSITION, 0, ends[i]);   // 下一個 Tab 停駐點＝這一格的右邊界
                if (p.X >= x0 && p.X < x1) return i;
            }
            return -1;
        }

        void SetHover(int i)
        {
            if (i == hover) return;
            Msg(SCI_SETINDICATORCURRENT, HoverIndicator);
            Msg(SCI_INDICATORCLEARRANGE, 0, (int)Msg(SCI_GETLENGTH));
            hover = i;
            if (i >= 0 && i < starts.Count) Msg(SCI_INDICATORFILLRANGE, starts[i], Math.Max(1, ends[i] - starts[i]));
            HoverChanged?.Invoke(i);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetHover(ItemAt(e.Location));
            // Scintilla 處理滑鼠移動時會自己把游標設回箭頭，這裡再改成手指
            Cursor.Current = hover >= 0 ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            SetHover(-1);
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_MOUSEACTIVATE:
                    m.Result = (IntPtr)MA_NOACTIVATE;
                    return;
                case WM_LBUTTONDOWN:
                case WM_LBUTTONDBLCLK:
                {
                    int i = ItemAt(PointFromLParam(m.LParam));
                    SetHover(i);
                    if (i >= 0) ItemClicked?.Invoke(i);
                    return;
                }
                case WM_RBUTTONUP:
                {
                    int i = ItemAt(PointFromLParam(m.LParam));
                    SetHover(i);
                    ItemRightClicked?.Invoke(i);
                    return;
                }
                case WM_LBUTTONUP:
                case WM_RBUTTONDOWN:
                case WM_RBUTTONDBLCLK:
                case WM_MBUTTONDOWN:
                case WM_MBUTTONUP:
                    return;
                case WM_SETCURSOR:
                    if (((int)(long)m.LParam & 0xFFFF) == 1)   // HTCLIENT：內容區自己決定游標；捲軸照常
                    {
                        bool onItem = ItemAt(PointToClient(Cursor.Position)) >= 0;
                        Cursor.Current = onItem ? Cursors.Hand : Cursors.Default;
                        m.Result = (IntPtr)1;
                        return;
                    }
                    break;
                case 0x0200:   // WM_MOUSEMOVE：先讓 Scintilla 處理，再把游標改成手指（它會設回箭頭）
                    base.WndProc(ref m);
                    if (hover >= 0) Cursor.Current = Cursors.Hand;
                    return;
                case WM_MOUSEWHEEL:
                    if ((((int)(long)m.WParam) & 0x0008) != 0) return;   // Ctrl＋滾輪不縮放
                    break;
            }
            base.WndProc(ref m);
        }

        static Point PointFromLParam(IntPtr lp)
        {
            int v = (int)(long)lp;
            return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using ScintillaNET;

namespace LightNib
{
    /// <summary>
    /// 小幫手視窗（符號盤、表情盤、詞語盤共用）。
    /// 不搶焦點：點選內容區時視窗不會被啟用，游標一直留在編輯區，可以連續插入、直接繼續打字。
    /// 視窗可以拖到主程式外面；同時間只有一個（由 MainForm 管理）。
    /// </summary>
    internal sealed class HelperWindow : Form
    {
        public HelperKind Kind { get; }

        readonly Action<string> insert;
        readonly Action<string> saveState;
        readonly Action<Keys> hotkey;
        readonly List<HelperPage> pages;
        readonly HelperTabs tabs;
        readonly HelperGrid grid;
        readonly Label info;
        int page;

        const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3, HTCLIENT = 1;

        public HelperWindow(HelperKind kind, string state, string fontName, Action<string> insert, Action<string> saveState, Action<Keys> hotkey)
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
            MinimumSize = new Size(220, 180);
            Size = new Size(kind == HelperKind.Phrases ? 340 : 380, 340);

            var face = SystemFonts.MessageBoxFont.FontFamily.Name;
            tabs = new HelperTabs { Dock = DockStyle.Top, Font = new Font(face, 9f) };
            tabs.SetPages(pages.Select(p => p.Name));
            tabs.Selected += i => ShowPage(i);
            tabs.RightClicked += OnTabRightClick;

            grid = new HelperGrid(kind, kind == HelperKind.Emoji ? "Segoe UI Emoji" : fontName) { Dock = DockStyle.Fill };
            grid.ItemClicked += i => Insert(i);
            grid.ItemRightClicked += OnItemRightClick;
            grid.HoverChanged += OnHover;

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 28, BackColor = DarkTheme.Panel, Padding = new Padding(8, 0, 4, 0) };
            info = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = DarkTheme.DimText,
                Font = new Font(face, 9f), AutoEllipsis = true, UseMnemonic = false,
            };
            bottom.Controls.Add(info);
            if (kind == HelperKind.Phrases)
            {
                // 讓一般使用者看得到怎麼新增；修改、刪除在右鍵選單
                bottom.Controls.Add(LinkButton(L.T("Helper.AddPage"), (s, e) => AddPage()));
                bottom.Controls.Add(LinkButton(L.T("Helper.AddPhrase"), (s, e) => AddPhrase()));
            }
            ResetInfo();

            var line = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = DarkTheme.Border };
            Controls.Add(grid);
            Controls.Add(line);
            Controls.Add(tabs);
            Controls.Add(bottom);

            RestoreState(state);
            Load += (s, e) => ShowPage(page);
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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.D1) || keyData == (Keys.Control | Keys.Shift | Keys.D2) || keyData == (Keys.Control | Keys.Shift | Keys.D3))
            {
                hotkey?.Invoke(keyData);
                return true;
            }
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
            // 符號、表情：顯示項目和它的 Unicode 編碼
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

        // ───────────── 詞語盤的編輯 ─────────────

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
            string name = InputDialog.Ask(this, L.T("Helper.AddPage"), L.T("Helper.PageName"), L.F("Helper.NewPageName", pages.Count + 1), false);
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

        Label LinkButton(string text, EventHandler onClick)
        {
            var b = new Label
            {
                Text = text, Dock = DockStyle.Right, AutoSize = true, Padding = new Padding(6, 7, 6, 0),
                ForeColor = DarkTheme.ActiveText, Cursor = Cursors.Hand, Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 9f),
            };
            b.MouseEnter += (s, e) => b.BackColor = DarkTheme.Hover;
            b.MouseLeave += (s, e) => b.BackColor = Color.Transparent;
            b.Click += onClick;
            return b;
        }
    }

    /// <summary>小幫手上方的分頁列：分頁多的時候自動換行。點選、右鍵都不會搶焦點。</summary>
    internal sealed class HelperTabs : Control
    {
        readonly List<string> names = new List<string>();
        readonly List<Rectangle> rects = new List<Rectangle>();
        int hover = -1, selected = -1;

        public event Action<int> Selected;
        public event Action<int> RightClicked;

        public HelperTabs()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = DarkTheme.Panel;
            Height = 30;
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
            const int padX = 10, rowH = 28, top = 2;
            int x = 4, y = top, w = Math.Max(60, ClientSize.Width - 4);
            foreach (var n in names)
            {
                int tw = TextRenderer.MeasureText(n, Font, Size.Empty, TextFormatFlags.NoPrefix).Width + padX * 2;
                if (x > 4 && x + tw > w) { x = 4; y += rowH; }
                rects.Add(new Rectangle(x, y, tw, rowH));
                x += tw + 2;
            }
            int h = (rects.Count == 0 ? rowH : rects[rects.Count - 1].Bottom) + 2;
            if (Height != h) Height = h;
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
    /// 符號、表情排成格子（每格寬度相同，用 Tab 對齊）；詞語一行一個。
    /// 滑鼠按鍵自己處理：不會選取文字、不會取得焦點。
    /// </summary>
    internal sealed class HelperGrid : Scintilla
    {
        const int WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203;
        const int WM_RBUTTONDOWN = 0x0204, WM_RBUTTONUP = 0x0205, WM_RBUTTONDBLCLK = 0x0206;
        const int WM_MBUTTONDOWN = 0x0207, WM_MBUTTONUP = 0x0208;
        const int WM_SETCURSOR = 0x0020, WM_MOUSEWHEEL = 0x020A, WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;
        const int HoverIndicator = 8;

        readonly HelperKind kind;
        List<string> items = new List<string>();
        readonly List<int> starts = new List<int>();
        readonly List<int> ends = new List<int>();
        int hover = -1, columns = -1;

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
            for (int i = 0; i < Margins.Count; i++) Margins[i].Width = 0;
            Margins[1].Type = MarginType.Color;
            Margins[1].BackColor = DarkTheme.Back;
            Margins[1].Width = 6;
            CaretStyle = CaretStyle.Invisible;
            HScrollBar = false;
            ScrollWidthTracking = false;
            ViewWhitespace = WhitespaceMode.Invisible;
            UsePopup(false);
            if (kind == HelperKind.Phrases)
            {
                WrapMode = WrapMode.Word;
                ExtraAscent = 4;
                ExtraDescent = 4;
            }
            else
            {
                WrapMode = WrapMode.None;
                ExtraAscent = 3;
                ExtraDescent = 3;
            }
            var ind = Indicators[HoverIndicator];
            ind.Style = IndicatorStyle.FullBox;
            ind.ForeColor = DarkTheme.Accent;
            ind.Alpha = 70;
            ind.OutlineAlpha = 150;
            ind.Under = true;
            ReadOnly = true;
            HandleCreated += (s, e) => DarkTheme.ApplyControl(this);
        }

        public void SetItems(List<string> list)
        {
            items = list ?? new List<string>();
            columns = -1;
            hover = -1;
            Relayout(true);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (kind != HelperKind.Phrases) Relayout(false);
        }

        /// <summary>依視窗寬度重新排版。force = 內容換了；否則只有欄數改變時才重排。</summary>
        void Relayout(bool force)
        {
            if (!IsHandleCreated && !force) return;
            var sb = new StringBuilder();
            starts.Clear();
            ends.Clear();
            if (kind == HelperKind.Phrases)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    starts.Add(sb.Length);
                    sb.Append(items[i].Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", " ↵ "));
                    ends.Add(sb.Length);
                    if (i < items.Count - 1) sb.Append('\n');
                }
            }
            else
            {
                // 每格寬度：這一頁最寬的項目再加一點留白；格寬取空白寬度的整數倍，Tab 才會剛好對齊
                // 空白寬度可能有小數（DirectWrite），量 100 個再平均，避免欄數算多了最後一欄被切掉
                double space = Math.Max(1, TextWidth(Style.Default, new string(' ', 100)) / 100.0);
                int widest = TextWidth(Style.Default, "W");
                foreach (var it in items) widest = Math.Max(widest, TextWidth(Style.Default, it));
                int want = widest + Math.Max(10, widest / 2);
                int tab = Math.Max(1, (int)Math.Ceiling(want / space));
                double cell = tab * space;
                int avail = ClientSize.Width - 8 - SystemInformation.VerticalScrollBarWidth;
                int cols = Math.Max(1, (int)(avail / cell));
                if (!force && cols == columns) return;
                columns = cols;
                TabWidth = tab;
                for (int i = 0; i < items.Count; i++)
                {
                    starts.Add(sb.Length);
                    sb.Append(items[i]);
                    sb.Append('\t');
                    ends.Add(sb.Length);
                    if ((i + 1) % cols == 0 && i < items.Count - 1) sb.Append('\n');
                }
            }
            int first = FirstVisibleLine;
            ReadOnly = false;
            Text = sb.ToString();
            ReadOnly = true;
            EmptyUndoBuffer();
            FirstVisibleLine = force ? 0 : first;
            hover = -1;
        }

        int ItemAt(Point p)
        {
            int pos = CharPositionFromPointClose(p.X, p.Y);
            if (pos < 0) return -1;
            for (int i = 0; i < starts.Count; i++)
                if (pos >= starts[i] && pos < Math.Max(ends[i], starts[i] + 1)) return i;
            return -1;
        }

        void SetHover(int i)
        {
            if (i == hover) return;
            IndicatorCurrent = HoverIndicator;
            IndicatorClearRange(0, TextLength);
            hover = i;
            if (i >= 0 && i < starts.Count) IndicatorFillRange(starts[i], Math.Max(1, ends[i] - starts[i]));
            HoverChanged?.Invoke(i);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            SetHover(ItemAt(e.Location));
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
                    if (i >= 0) ItemClicked?.Invoke(i);
                    return;
                }
                case WM_RBUTTONUP:
                    ItemRightClicked?.Invoke(ItemAt(PointFromLParam(m.LParam)));
                    return;
                case WM_LBUTTONUP:
                case WM_RBUTTONDOWN:
                case WM_RBUTTONDBLCLK:
                case WM_MBUTTONDOWN:
                case WM_MBUTTONUP:
                    return;
                case WM_SETCURSOR:
                    if (hover >= 0) { Cursor.Current = Cursors.Hand; m.Result = (IntPtr)1; return; }
                    Cursor.Current = Cursors.Default; m.Result = (IntPtr)1;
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

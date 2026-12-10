using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using ScintillaNET;

namespace LightNib
{
    internal sealed class MainForm : Form
    {
        const string AppName = "LightNib";

        AppSettings settings;
        readonly Session session;
        readonly PlainEditor editor;
        readonly Sidebar sidebar;
        readonly Splitter splitter;
        readonly MenuStrip menu;
        readonly StatusStrip status;
        readonly ToolStripStatusLabel stPos, stEncoding, stEol, stVersion;
        readonly FindBar findBar;
        SlimCaret caret;
        OccurrenceMarker occurrences;
        AutoPair autoPair;
        ToolStripMenuItem miWrap, miSidebar, tbBookmark;

        // 開啟中的檔案：docs 是側邊欄的順序，mru 是最近使用順序（Ctrl+Tab 用）
        readonly List<EditorDoc> docs = new List<EditorDoc>();
        readonly List<EditorDoc> mru = new List<EditorDoc>();
        EditorDoc active;
        bool switching;
        int lineNumberDigits;

        // 定時備份與外部修改偵測
        readonly Backup backup = new Backup();
        readonly Timer backupTimer = new Timer();
        readonly Timer diskTimer = new Timer { Interval = 2000 };
        bool checkingDisk;

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

        public MainForm(string[] filesToOpen)
        {
            settings = AppSettings.Load();
            session = Session.Load();

            Text = AppName;
            BackColor = DarkTheme.Back;
            ForeColor = DarkTheme.Text;
            AllowDrop = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(1100, 720);
            MinimumSize = new Size(500, 300);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            RestoreWindowBounds();

            // ── 編輯區 ──
            editor = new PlainEditor
            {
                Dock = DockStyle.Fill,
                BorderStyle = ScintillaNET.BorderStyle.None,
                Technology = Technology.DirectWrite,
                ScrollWidthTracking = true,
                ScrollWidth = 1,
            };
            editor.UsePopup(false);
            editor.ContextMenuStrip = BuildEditorContextMenu();
            editor.SavePointReached += (s, e) => OnModifiedChanged();
            editor.SavePointLeft += (s, e) => OnModifiedChanged();
            editor.UpdateUI += (s, e) => UpdateCaretStatus();
            editor.TextChanged += (s, e) => { UpdateLineNumberWidth(false); if (!switching && active != null) active.BackupStale = true; };
            DarkTheme.ApplyControl(editor);   // 暗色捲軸（編輯區的視窗在建立時就已產生）
            editor.HandleCreated += (s, e) => DarkTheme.ApplyControl(editor);
            editor.DoubleClick += (s, e) => OnEditorDoubleClick(e);
            caret = new SlimCaret(editor);   // 游標高度跟字級一致，不含行距
            editor.ClearCmdKey(Keys.Control | Keys.Tab);
            editor.ClearCmdKey(Keys.Control | Keys.Shift | Keys.Tab);

            // 多重選取：Alt＋點選／拖曳加入選取，打字、貼上同步到每個選取
            editor.MultipleSelection = true;
            editor.AdditionalSelectionTyping = true;
            editor.MultiPaste = MultiPaste.Each;
            editor.AdditionalCaretsBlink = true;
            occurrences = new OccurrenceMarker(editor);   // 選取後按住 Ctrl 標示相同字串
            autoPair = new AutoPair(editor);              // 自動成對字元（設定在 ApplyEditorSettings 套用）
            editor.CharAdded += (s, e) =>
            {
                if (settings.AutoIndent && (e.Char == '\n' || (e.Char == '\r' && editor.EolMode == Eol.Cr)))
                    LineOps.AutoIndent(editor);
            };

            // ── 側邊欄 ──
            sidebar = new Sidebar
            {
                Dock = DockStyle.Left,
                Width = settings.SidebarWidth,
                Visible = settings.SidebarVisible,
                CurrentTab = TabFromName(settings.SidebarTab),
                FallbackFolder = settings.ResolvedDefaultFolder,
            };
            sidebar.DocClicked += d => ActivateDoc(d);
            sidebar.DocCloseRequested += d => CloseDoc(d);
            sidebar.RecentRemoveRequested += RemoveFromRecent;
            sidebar.ItemMoved += OnSidebarItemMoved;
            sidebar.NewFileRequested += () => NewFile();
            sidebar.PathClicked += p => OpenPath(p, true, false);
            sidebar.TabChanged += t => { settings.SidebarTab = t.ToString().ToLowerInvariant(); };
            sidebar.ListContextMenu = BuildSidebarContextMenu();
            sidebar.SetRecent(session.Recent);
            sidebar.SetBookmarks(session.Bookmarks);

            // ── 搜尋列（在編輯區上方）──
            findBar = new FindBar(editor) { Dock = DockStyle.Top };
            var editorHost = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.Back };
            editorHost.Controls.Add(editor);
            editorHost.Controls.Add(findBar);

            splitter = new Splitter { Dock = DockStyle.Left, Width = 4, BackColor = DarkTheme.SidebarBack, MinSize = 120, Visible = settings.SidebarVisible };
            splitter.SplitterMoved += (s, e) => settings.SidebarWidth = sidebar.Width;

            // ── 狀態列 ──
            status = new StatusStrip { SizingGrip = true };
            stPos = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            stEncoding = new ToolStripStatusLabel();
            stEol = new ToolStripStatusLabel();
            stVersion = new ToolStripStatusLabel { Text = Program.Version };
            status.Items.AddRange(new ToolStripItem[] { stPos, stEncoding, stEol, stVersion });
            DarkTheme.Apply(status);
            stVersion.ForeColor = DarkTheme.DimText;

            // ── 最上方選單 ──
            menu = BuildMenu();
            DarkTheme.Apply(menu);
            // 右上角的搜尋、取代、關閉用淺藍色（書籤另有自己的顏色）
            foreach (ToolStripItem it in menu.Items)
                if (it.Alignment == ToolStripItemAlignment.Right && it != tbBookmark) it.ForeColor = DarkTheme.ActiveText;
            MainMenuStrip = menu;

            // 加入順序決定停靠順序：選單、狀態列、側邊欄、分隔線、編輯區
            Controls.Add(editorHost);
            Controls.Add(splitter);
            Controls.Add(sidebar);
            Controls.Add(status);
            Controls.Add(menu);

            ApplyEditorSettings();

            Shown += (s, e) =>
            {
                DarkTheme.ApplyControl(editor);
                RestoreSession(filesToOpen);
                StartBackups();
                diskTimer.Tick += (s2, e2) => { if (ContainsFocus) CheckActiveOnDisk(); };
                diskTimer.Start();
                SingleInstance.StartServer(files => BeginInvoke((Action)(() => OnFilesFromOtherInstance(files))));
                editor.Focus();
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
        }

        // ───────────────────────── 介面建構 ─────────────────────────

        /// <summary>從「最近」清單移除（不會刪除檔案）。</summary>
        void RemoveFromRecent(string path)
        {
            session.Recent.RemoveAll(r => string.Equals(r, path, StringComparison.OrdinalIgnoreCase));
            sidebar.SetRecent(session.Recent);
            session.Save();
        }

        MenuStrip BuildMenu()
        {
            var m = new MenuStrip { Padding = new Padding(4, 2, 0, 2) };

            var file = new ToolStripMenuItem(L.T("Menu.File"));
            file.DropDownItems.Add(Item(L.T("Menu.New"), Keys.Control | Keys.N, (s, e) => NewFile()));
            file.DropDownItems.Add(Item(L.T("Menu.Open"), Keys.Control | Keys.O, (s, e) => OpenWithDialog()));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(Item(L.T("Menu.Save"), Keys.Control | Keys.S, (s, e) => Save()));
            file.DropDownItems.Add(Item(L.T("Menu.SaveAs"), Keys.Control | Keys.Shift | Keys.S, (s, e) => SaveAs()));
            file.DropDownItems.Add(Item(L.T("Menu.SaveAll"), Keys.Control | Keys.Alt | Keys.S, (s, e) => SaveAll()));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(Item(L.T("Menu.Close"), Keys.Control | Keys.W, (s, e) => CloseDoc(active)));
            file.DropDownItems.Add(Item(L.T("Menu.Rename"), Keys.F2, (s, e) => RenameDoc(active)));
            file.DropDownItems.Add(Item(L.T("Menu.ToggleBookmark"), Keys.Control | Keys.F2, (s, e) => ToggleBookmark()));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(Item(L.T("Menu.Reveal"), Keys.None, (s, e) => RevealInExplorer(active?.Path)));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(Item(L.T("Menu.Exit"), Keys.Alt | Keys.F4, (s, e) => Close()));

            var edit = new ToolStripMenuItem(L.T("Menu.Edit"));
            edit.DropDownItems.Add(Item(L.T("Menu.Undo"), "Ctrl+Z", (s, e) => editor.Undo()));
            edit.DropDownItems.Add(Item(L.T("Menu.Redo"), "Ctrl+Y", (s, e) => editor.Redo()));
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(Item(L.T("Menu.Cut"), "Ctrl+X", (s, e) => editor.Cut()));
            edit.DropDownItems.Add(Item(L.T("Menu.Copy"), "Ctrl+C", (s, e) => editor.Copy()));
            edit.DropDownItems.Add(Item(L.T("Menu.Paste"), "Ctrl+V", (s, e) => editor.Paste()));
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(Item(L.T("Menu.SelectAll"), "Ctrl+A", (s, e) => editor.SelectAll()));
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(Item(L.T("Menu.CopyLineUp"), "Shift+Alt+↑", (s, e) => LineOps.Duplicate(editor, false)));
            edit.DropDownItems.Add(Item(L.T("Menu.CopyLineDown"), "Shift+Alt+↓", (s, e) => LineOps.Duplicate(editor, true)));
            edit.DropDownItems.Add(Item(L.T("Menu.MoveLineUp"), "Alt+↑", (s, e) => LineOps.Move(editor, false)));
            edit.DropDownItems.Add(Item(L.T("Menu.MoveLineDown"), "Alt+↓", (s, e) => LineOps.Move(editor, true)));
            edit.DropDownItems.Add(new ToolStripSeparator());
            edit.DropDownItems.Add(Item(L.T("Menu.Find"), Keys.Control | Keys.F, (s, e) => findBar.Open(false)));
            edit.DropDownItems.Add(Item(L.T("Menu.FindNext"), Keys.F3, (s, e) => findBar.FindNext(true)));
            edit.DropDownItems.Add(Item(L.T("Menu.FindPrev"), Keys.Shift | Keys.F3, (s, e) => findBar.FindNext(false)));
            edit.DropDownItems.Add(Item(L.T("Menu.Replace"), Keys.Control | Keys.H, (s, e) => findBar.Open(true)));

            var view = new ToolStripMenuItem(L.T("Menu.View"));
            miSidebar = Item(L.T("Menu.Sidebar"), Keys.Control | Keys.B, (s, e) => ToggleSidebar());
            miSidebar.Checked = settings.SidebarVisible;
            view.DropDownItems.Add(miSidebar);
            view.DropDownItems.Add(Item(L.T("Menu.SwitchPrev"), "Ctrl+Tab", (s, e) => SwitchToPrevious()));
            view.DropDownItems.Add(new ToolStripSeparator());
            miWrap = Item(L.T("Menu.WordWrap"), Keys.Alt | Keys.Z, (s, e) =>
            {
                settings.WordWrap = !settings.WordWrap;
                ApplyEditorSettings();
                settings.Save();
            });
            view.DropDownItems.Add(miWrap);
            view.DropDownItems.Add(new ToolStripSeparator());
            view.DropDownItems.Add(Item(L.T("Menu.ZoomIn"), L.T("Menu.ZoomWheel"), (s, e) => editor.ZoomIn()));
            view.DropDownItems.Add(Item(L.T("Menu.ZoomOut"), L.T("Menu.ZoomWheel"), (s, e) => editor.ZoomOut()));
            view.DropDownItems.Add(Item(L.T("Menu.ZoomReset"), Keys.Control | Keys.D0, (s, e) => editor.Zoom = 0));

            // 小幫手：符號盒、Emoji 盒、詞語盒（同時間只開一個，再按一次同一熱鍵關閉）
            var helpers = new ToolStripMenuItem(L.T("Menu.Helpers"));
            helpers.DropDownItems.Add(Item(HelperWindow.Title(HelperKind.Symbols), Keys.Alt | Keys.D1, (s, e) => ToggleHelper(HelperKind.Symbols)));
            helpers.DropDownItems.Add(Item(HelperWindow.Title(HelperKind.Emoji), Keys.Alt | Keys.D2, (s, e) => ToggleHelper(HelperKind.Emoji)));
            helpers.DropDownItems.Add(Item(HelperWindow.Title(HelperKind.Phrases), Keys.Alt | Keys.D3, (s, e) => ToggleHelper(HelperKind.Phrases)));
            helpers.DropDownItems.Add(new ToolStripSeparator());
            helpers.DropDownItems.Add(Item(L.T("Menu.OpenHelpersFolder"), Keys.None, (s, e) =>
            {
                try { Directory.CreateDirectory(HelperData.Dir); } catch { }
                OpenFolder(HelperData.Dir);
            }));
            helpers.DropDownOpening += (s, e) =>
            {
                for (int i = 0; i < 3; i++)
                    if (helpers.DropDownItems[i] is ToolStripMenuItem mi) mi.Checked = helper != null && !helper.IsDisposed && (int)helper.Kind == i;
            };

            var set = new ToolStripMenuItem(L.T("Menu.Settings"));
            set.DropDownItems.Add(Item(L.T("Menu.Preferences"), Keys.Control | Keys.Oemcomma, (s, e) => ShowSettings()));
            set.DropDownItems.Add(Item(L.T("Menu.Advanced"), Keys.None, (s, e) => ShowAdvanced()));
            set.DropDownItems.Add(Item(L.T("Menu.EditSettingsFile"), Keys.None, (s, e) => OpenSettingsFile()));
            set.DropDownItems.Add(Item(L.T("Menu.OpenDefaultFolder"), Keys.None, (s, e) => OpenFolder(settings.ResolvedDefaultFolder)));
            set.DropDownItems.Add(new ToolStripSeparator());

            // 主題、語言：每次打開子選單時重新列出資料夾裡的檔案（使用者可能剛加了新的）
            var theme = new ToolStripMenuItem(L.T("Menu.Theme"));
            theme.DropDownItems.Add(new ToolStripMenuItem("…"));
            theme.DropDownOpening += (s, e) => RebuildThemeMenu(theme);
            set.DropDownItems.Add(theme);
            var lang = new ToolStripMenuItem(L.T("Menu.Language"));
            lang.DropDownItems.Add(new ToolStripMenuItem("…"));
            lang.DropDownOpening += (s, e) => RebuildLanguageMenu(lang);
            set.DropDownItems.Add(lang);
            set.DropDownItems.Add(new ToolStripSeparator());
            set.DropDownItems.Add(Item(L.T("Menu.Help"), Keys.F1, (s, e) => { using (var h = new HelpDialog()) h.ShowDialog(this); }));
            set.DropDownItems.Add(Item(L.T("Menu.About"), Keys.None, (s, e) => { using (var a = new AboutDialog()) a.ShowDialog(this); }));

            m.Items.AddRange(new ToolStripItem[] { file, edit, view, helpers, set });

            // 右側工具列：搜尋、取代、書籤（靠右的項目，先加的在最右邊）
            m.Items.Add(ToolButton(L.T("Toolbar.Close"), L.T("Toolbar.CloseTip"), (s, e) => CloseDoc(active)));
            tbBookmark = ToolButton(L.T("Toolbar.Bookmark"), L.T("Toolbar.BookmarkTip"), (s, e) => ToggleBookmark());
            m.Items.Add(tbBookmark);
            m.Items.Add(ToolButton(L.T("Toolbar.Replace"), L.T("Toolbar.ReplaceTip"), (s, e) => findBar.Open(true)));
            m.Items.Add(ToolButton(L.T("Toolbar.Find"), L.T("Toolbar.FindTip"), (s, e) => findBar.Open(false)));
            return m;
        }

        ContextMenuStrip BuildEditorContextMenu()
        {
            var c = new ContextMenuStrip();
            c.Items.Add(Item(L.T("Menu.Undo"), "Ctrl+Z", (s, e) => editor.Undo()));
            c.Items.Add(Item(L.T("Menu.Redo"), "Ctrl+Y", (s, e) => editor.Redo()));
            c.Items.Add(new ToolStripSeparator());
            c.Items.Add(Item(L.T("Menu.Cut"), "Ctrl+X", (s, e) => editor.Cut()));
            c.Items.Add(Item(L.T("Menu.Copy"), "Ctrl+C", (s, e) => editor.Copy()));
            c.Items.Add(Item(L.T("Menu.Paste"), "Ctrl+V", (s, e) => editor.Paste()));
            c.Items.Add(new ToolStripSeparator());
            c.Items.Add(Item(L.T("Menu.SelectAll"), "Ctrl+A", (s, e) => editor.SelectAll()));
            c.Opening += (s, e) =>
            {
                bool sel = editor.SelectionStart != editor.SelectionEnd;
                c.Items[0].Enabled = editor.CanUndo;
                c.Items[1].Enabled = editor.CanRedo;
                c.Items[3].Enabled = sel;
                c.Items[4].Enabled = sel;
                c.Items[5].Enabled = editor.CanPaste;
            };
            DarkTheme.Apply(c);
            return c;
        }

        ContextMenuStrip BuildSidebarContextMenu()
        {
            var c = new ContextMenuStrip();
            c.Opening += (s, e) =>
            {
                c.Items.Clear();
                var item = sidebar.ItemUnderMouse;
                if (item is EditorDoc d)
                {
                    c.Items.Add(new ToolStripMenuItem(L.T("Ctx.Close"), null, (x, y) => CloseDoc(d)) { ShortcutKeyDisplayString = L.T("Ctx.MiddleClick"), ShowShortcutKeys = true });
                    c.Items.Add(new ToolStripMenuItem(L.T("Ctx.CloseOthers"), null, (x, y) => CloseOthers(d)) { Enabled = docs.Count > 1 });
                    c.Items.Add(new ToolStripSeparator());
                    c.Items.Add(new ToolStripMenuItem(L.T("Menu.Rename"), null, (x, y) => RenameDoc(d)) { Enabled = d.Path != null });
                    c.Items.Add(new ToolStripSeparator());
                    c.Items.Add(new ToolStripMenuItem(L.T("Menu.Reveal"), null, (x, y) => RevealInExplorer(d.Path)) { Enabled = d.Path != null });
                }
                else if (item is string p && sidebar.CurrentTab == Sidebar.Tab.Bookmarks)
                {
                    c.Items.Add(new ToolStripMenuItem(L.T("Ctx.Open"), null, (x, y) => OpenPath(p, true, false)));
                    c.Items.Add(new ToolStripMenuItem(L.T("Ctx.RemoveBookmark"), null, (x, y) =>
                    {
                        session.Bookmarks.RemoveAll(r => string.Equals(r, p, StringComparison.OrdinalIgnoreCase));
                        AfterBookmarksChanged();
                    }));
                    c.Items.Add(new ToolStripSeparator());
                    c.Items.Add(new ToolStripMenuItem(L.T("Menu.Reveal"), null, (x, y) => RevealInExplorer(p)));
                }
                else if (item is string rp)
                {
                    c.Items.Add(new ToolStripMenuItem(L.T("Ctx.Open"), null, (x, y) => OpenPath(rp, true, false)));
                    c.Items.Add(new ToolStripMenuItem(L.T("Ctx.RemoveFromList"), null, (x, y) => RemoveFromRecent(rp)));
                    c.Items.Add(new ToolStripSeparator());
                    c.Items.Add(new ToolStripMenuItem(L.T("Menu.Reveal"), null, (x, y) => RevealInExplorer(rp)));
                }
                else { e.Cancel = true; return; }
                DarkTheme.Apply(c);
            };
            DarkTheme.Apply(c);
            return c;
        }

        static ToolStripMenuItem ToolButton(string text, string tip, EventHandler onClick)
            => new ToolStripMenuItem(text, null, onClick) { Alignment = ToolStripItemAlignment.Right, ToolTipText = tip, AutoToolTip = false };

        static Sidebar.Tab TabFromName(string name)
        {
            switch (name)
            {
                case "folder": return Sidebar.Tab.Folder;
                case "recent": return Sidebar.Tab.Recent;
                case "bookmarks": return Sidebar.Tab.Bookmarks;
                default: return Sidebar.Tab.Open;
            }
        }

        static ToolStripMenuItem Item(string text, Keys keys, EventHandler onClick)
        {
            var it = new ToolStripMenuItem(text, null, onClick);
            if (keys != Keys.None) { it.ShortcutKeys = keys; it.ShowShortcutKeys = true; }
            if (keys == (Keys.Control | Keys.D0)) it.ShortcutKeyDisplayString = "Ctrl+0";
            if (keys == (Keys.Control | Keys.Oemcomma)) it.ShortcutKeyDisplayString = "Ctrl+,";
            if (keys == (Keys.Alt | Keys.D1)) it.ShortcutKeyDisplayString = "Alt+1";
            if (keys == (Keys.Alt | Keys.D2)) it.ShortcutKeyDisplayString = "Alt+2";
            if (keys == (Keys.Alt | Keys.D3)) it.ShortcutKeyDisplayString = "Alt+3";
            return it;
        }

        /// <summary>只顯示快捷鍵文字，按鍵本身交給 Scintilla 或 ProcessCmdKey 處理。</summary>
        static ToolStripMenuItem Item(string text, string shortcutText, EventHandler onClick)
            => new ToolStripMenuItem(text, null, onClick) { ShortcutKeyDisplayString = shortcutText, ShowShortcutKeys = true };

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // 小幫手不會取得焦點，所以在編輯區按 Esc 也能關閉它（搜尋列、多重選取時 Esc 照原本的用途）
            if (keyData == Keys.Escape && helper != null && !helper.IsDisposed && editor.Focused && editor.Selections.Count <= 1)
            {
                helper.Close();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Tab) || keyData == (Keys.Control | Keys.Shift | Keys.Tab))
            {
                SwitchToPrevious();
                return true;
            }
            // 仿 VS Code：Shift+Alt+↑/↓ 複製本行、Alt+↑/↓ 移動本行
            if (editor.Focused)
            {
                switch (keyData)
                {
                    case Keys.Alt | Keys.Up: LineOps.Move(editor, false); AltMask.Send(); return true;
                    case Keys.Alt | Keys.Down: LineOps.Move(editor, true); AltMask.Send(); return true;
                    case Keys.Alt | Keys.Shift | Keys.Up: LineOps.Duplicate(editor, false); AltMask.Send(); return true;
                    case Keys.Alt | Keys.Shift | Keys.Down: LineOps.Duplicate(editor, true); AltMask.Send(); return true;
                    case Keys.Escape:
                        if (editor.Selections.Count > 1)
                        {   // 結束多重選取，只留主要游標
                            editor.SetEmptySelection(editor.CurrentPosition);
                            return true;
                        }
                        break;
                }
            }
            if (keyData == Keys.Escape && findBar.Visible)
            {
                findBar.Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void ToggleSidebar()
        {
            settings.SidebarVisible = !settings.SidebarVisible;
            sidebar.Visible = splitter.Visible = settings.SidebarVisible;
            miSidebar.Checked = settings.SidebarVisible;
            editor.Focus();
        }

        // ───────────────────────── 外觀設定 ─────────────────────────

        void ApplyEditorSettings()
        {
            TextFile.MaxSizeMB = settings.MaxFileSizeMB;
            backupTimer.Interval = Math.Max(1, settings.BackupMinutes) * 60 * 1000;
            backupTimer.Enabled = settings.BackupMinutes > 0 && backupStarted;
            var bg = DarkTheme.Back;
            editor.StyleResetDefault();
            var d = editor.Styles[Style.Default];
            d.Font = settings.FontName;
            d.SizeF = settings.FontSize;
            d.ForeColor = settings.TextColor ?? DarkTheme.EditorText;
            d.BackColor = bg;
            editor.StyleClearAll();

            var ln = editor.Styles[Style.LineNumber];
            ln.ForeColor = DarkTheme.LineNumber;
            ln.BackColor = DarkTheme.Back;
            ln.Font = "Consolas";
            ln.SizeF = Math.Max(8f, settings.FontSize - 2f);

            // 行距：上下平均分配
            editor.ExtraAscent = settings.LineSpacing / 2;
            editor.ExtraDescent = settings.LineSpacing - settings.LineSpacing / 2;

            editor.CaretForeColor = DarkTheme.Caret;
            editor.CaretWidth = 2;
            editor.CaretLineBackColor = DarkTheme.CurrentLine;
            editor.SelectionBackColor = DarkTheme.Selection;
            editor.SelectionInactiveBackColor = DarkTheme.Hover;
            editor.SelectionAdditionalBackColor = DarkTheme.Selection;
            editor.SelectionInactiveAdditionalBackColor = DarkTheme.Hover;
            editor.AdditionalCaretForeColor = DarkTheme.Caret;
            editor.WhitespaceTextColor = DarkTheme.Border;

            editor.WrapMode = settings.WordWrap ? WrapMode.Word : WrapMode.None;
            editor.WrapVisualFlags = WrapVisualFlags.None;
            editor.HScrollBar = !settings.WordWrap;
            if (miWrap != null) miWrap.Checked = settings.WordWrap;

            // 邊界：0 = 行號，其餘關閉；1 = 行號與文字之間留一點空白
            for (int i = 0; i < editor.Margins.Count; i++) editor.Margins[i].Width = 0;
            editor.Margins[0].Type = MarginType.Number;
            editor.Margins[1].Type = MarginType.Color;
            editor.Margins[1].BackColor = DarkTheme.Back;
            editor.Margins[1].Width = 10;
            UpdateLineNumberWidth(true);
            autoPair?.Configure(settings.AutoPair, settings.AutoPairChars);
        }

        void ShowSettings()
        {
            using (var dlg = new SettingsDialog(settings, preview => { settings = preview; ApplyEditorSettings(); }))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                settings = dlg.Result;
                ApplyEditorSettings();
                sidebar.FallbackFolder = settings.ResolvedDefaultFolder;
                settings.Save();
            }
        }

        // ───────────── 小幫手 ─────────────

        HelperWindow helper;

        /// <summary>開啟小幫手；同一個已經開著就關閉，開著別的就換成這個。</summary>
        void ToggleHelper(HelperKind kind)
        {
            if (helper != null && !helper.IsDisposed)
            {
                var old = helper.Kind;
                helper.Close();
                helper = null;
                if (old == kind) { ActivateEditor(); return; }
            }
            string state = kind == HelperKind.Symbols ? settings.HelperSymbols : kind == HelperKind.Emoji ? settings.HelperEmoji : settings.HelperPhrases;
            helper = new HelperWindow(kind, state, settings.FontName, InsertFromHelper, st =>
            {
                if (kind == HelperKind.Symbols) settings.HelperSymbols = st;
                else if (kind == HelperKind.Emoji) settings.HelperEmoji = st;
                else settings.HelperPhrases = st;
            }, keys =>
            {
                // 小幫手是作用中視窗時，熱鍵由它轉過來
                HelperKind? k = keys == (Keys.Alt | Keys.D1) ? HelperKind.Symbols : keys == (Keys.Alt | Keys.D2) ? HelperKind.Emoji
                              : keys == (Keys.Alt | Keys.D3) ? HelperKind.Phrases : (HelperKind?)null;
                if (k == null) return false;
                BeginInvoke((Action)(() => ToggleHelper(k.Value)));
                return true;
            });
            helper.FormClosed += (s, e) =>
            {
                if (s == helper) helper = null;
                // 關掉小幫手後把它用過的記憶體還給系統（Scintilla、Emoji 字型的快取）
                BeginInvoke((Action)TrimMemory);
            };
            helper.Show(this);
            // 排版時產生的暫存資料，顯示完一會兒再釋放（不拖慢開啟）
            var t = new Timer { Interval = 1500 };
            t.Tick += (s, e) => { t.Dispose(); TrimMemory(); };
            t.Start();
        }

        /// <summary>小幫手點選的項目插入到游標位置（有選取文字就取代）。換行轉成這個檔案的換行格式。</summary>
        void InsertFromHelper(string text)
        {
            if (string.IsNullOrEmpty(text) || active == null || editor.ReadOnly) return;
            string eol = editor.EolMode == Eol.CrLf ? "\r\n" : editor.EolMode == Eol.Cr ? "\r" : "\n";
            text = text.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", eol);
            if (IsBracketPair(text))
            {
                // 成對括號：游標放在中間；有選取文字時把它括起來
                int start = editor.SelectionStart, end = editor.SelectionEnd;
                string sel = editor.SelectedText;
                editor.ReplaceSelection(text[0] + sel + text[1]);
                if (sel.Length > 0) editor.SetSelection(start + 1 + sel.Length, start + 1);
                else editor.SetEmptySelection(start + 1);
            }
            else editor.ReplaceSelection(text);
            editor.ScrollCaret();
            ActivateEditor();
        }

        const string BracketPairs = "「」『』【】〔〕〈〉《》（）［］｛｝〖〗〘〙“”‘’«»‹›⟨⟩⌈⌉⌊⌋()[]{}<>";

        static bool IsBracketPair(string t)
        {
            if (t.Length != 2) return false;
            for (int i = 0; i + 1 < BracketPairs.Length; i += 2)
                if (BracketPairs[i] == t[0] && BracketPairs[i + 1] == t[1]) return true;
            return false;
        }

        /// <summary>焦點交回編輯區（使用者可能點過小幫手的標題列，讓它變成作用中的視窗）。</summary>
        void ActivateEditor()
        {
            if (Form.ActiveForm != this) Activate();
            if (!editor.Focused && !findBar.ContainsFocus) editor.Focus();
        }

        void ShowAdvanced()
        {
            using (var dlg = new AdvancedDialog(settings))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    settings = dlg.Result;
                    ApplyEditorSettings();
                    settings.Save();
                }
                // 語系檔、主題檔按下按鈕時就已經寫好了，按取消也一樣要重新啟動才會套用
                if (dlg.FilesUpdated)
                {
                    var r = MessageBox.Show(this, L.T("Msg.RestartUpdated"), AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r == DialogResult.Yes) RestartApp();
                }
            }
        }

        void RebuildThemeMenu(ToolStripMenuItem menuItem)
        {
            menuItem.DropDownItems.Clear();
            foreach (var t in ThemeManager.List())
            {
                string id = t.Id;
                var it = new ToolStripMenuItem(t.Name, null, (s, e) => ChooseTheme(id))
                {
                    Checked = id.Equals(settings.Theme, StringComparison.OrdinalIgnoreCase),
                };
                menuItem.DropDownItems.Add(it);
            }
            menuItem.DropDownItems.Add(new ToolStripSeparator());
            menuItem.DropDownItems.Add(new ToolStripMenuItem(L.T("Menu.OpenThemesFolder"), null, (s, e) =>
            {
                try { Directory.CreateDirectory(ThemeManager.Dir); } catch { }
                OpenFolder(ThemeManager.Dir);
            }));
            DarkTheme.Apply(menuItem.DropDown);
        }

        void RebuildLanguageMenu(ToolStripMenuItem menuItem)
        {
            menuItem.DropDownItems.Clear();
            foreach (var t in L.List())
            {
                string code = t.Code;
                var it = new ToolStripMenuItem(t.Name, null, (s, e) => ChooseLanguage(code))
                {
                    Checked = code.Equals(L.CurrentCode, StringComparison.OrdinalIgnoreCase),
                };
                menuItem.DropDownItems.Add(it);
            }
            menuItem.DropDownItems.Add(new ToolStripSeparator());
            menuItem.DropDownItems.Add(new ToolStripMenuItem(L.T("Menu.OpenLangFolder"), null, (s, e) =>
            {
                try { Directory.CreateDirectory(L.Dir); } catch { }
                OpenFolder(L.Dir);
            }));
            DarkTheme.Apply(menuItem.DropDown);
        }

        /// <summary>換介面語言：存進設定檔，詢問是否重新啟動（介面文字在啟動時載入）。</summary>
        void ChooseLanguage(string code)
        {
            if (code.Equals(L.CurrentCode, StringComparison.OrdinalIgnoreCase) && code.Equals(settings.Language, StringComparison.OrdinalIgnoreCase)) return;
            settings.Language = code;
            settings.Save();
            if (code.Equals(L.CurrentCode, StringComparison.OrdinalIgnoreCase)) return;
            var r = MessageBox.Show(this, L.T("Msg.RestartLanguage"), AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r == DialogResult.Yes) RestartApp();
        }

        /// <summary>換主題：文字顏色同時改回「跟隨主題」，然後詢問是否重新啟動。</summary>
        void ChooseTheme(string id)
        {
            if (id.Equals(settings.Theme, StringComparison.OrdinalIgnoreCase)) return;
            settings.Theme = id;
            settings.TextColor = null;
            settings.Save();
            ApplyEditorSettings();
            AskRestartForTheme();
        }

        void AskRestartForTheme()
        {
            if (!settings.Theme.Equals(ThemeManager.CurrentId, StringComparison.OrdinalIgnoreCase))
            {
                var r = MessageBox.Show(this, L.T("Msg.RestartTheme"),
                    AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r == DialogResult.Yes) RestartApp();
            }
        }

        bool restartAfterClose;

        /// <summary>關閉後重新開啟程式（未存檔的檔案照常詢問；使用者取消就不重啟）。</summary>
        void RestartApp()
        {
            restartAfterClose = true;
            Close();
            if (!IsDisposed && Visible) restartAfterClose = false;   // 使用者在詢問存檔時按了取消
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (!restartAfterClose) return;
            try
            {
                SingleInstance.Release();
                System.Diagnostics.Process.Start(Application.ExecutablePath);
            }
            catch { }
        }

        /// <summary>雙擊選詞：依設定的停止字元決定範圍（取代 Scintilla 預設的選詞方式）。</summary>
        void OnEditorDoubleClick(DoubleClickEventArgs e)
        {
            if (e.Line < 0 || e.Line >= editor.Lines.Count) return;
            var line = editor.Lines[e.Line];
            string text = line.Text;
            int rel = e.Position - line.Position;
            if (WordSelector.TryGetRange(text, rel, settings.WordStopChars, settings.WordSplitCjkLatin, out int s, out int en))
                {
                int a = line.Position + s, c = line.Position + en;
                if (editor.Selections.Count > 1)
                {   // Alt＋雙擊加入一個詞：只改這次點的選取，其他選取保留
                    var sel = editor.Selections[editor.MainSelection];
                    sel.Anchor = a;
                    sel.Caret = c;
                }
                else editor.SetSelection(c, a);
            }
        }

        void UpdateLineNumberWidth(bool force)
        {
            int digits = Math.Max(3, editor.Lines.Count.ToString().Length);
            if (!force && digits == lineNumberDigits) return;
            lineNumberDigits = digits;
            editor.Margins[0].Width = editor.TextWidth(Style.LineNumber, new string('9', digits + 1)) + 4;
        }

        void RestoreWindowBounds()
        {
            var b = settings.WindowBounds;
            if (b.Width > 200 && Array.Exists(Screen.AllScreens, sc => sc.WorkingArea.IntersectsWith(b)))
                Bounds = b;
            else
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
            }
            if (settings.WindowMaximized) WindowState = FormWindowState.Maximized;
        }

        // ───────────────────────── 文件管理 ─────────────────────────

        bool IsDirty(EditorDoc d) => d == active ? editor.Modified : d.Dirty;

        /// <summary>切換到某個文件；還沒載入的會在這時候讀檔。回傳 false 代表讀檔失敗（文件已從清單移除）。</summary>
        bool ActivateDoc(EditorDoc d)
        {
            if (d == null) return false;
            if (d == active) { editor.Focus(); return true; }

            string text = null;
            if (!d.Loaded)
            {
                d.StampDisk();
                try { text = TextFile.Read(d.Path, out d.Format); }
                catch (Exception ex)
                {
                    Error((ex is NotTextFileException || ex is FileTooLargeException ? "" : L.T("Err.CannotOpen") + "\n") + d.Path + "\n\n" + ex.Message);
                    RemoveDoc(d);
                    return false;
                }
            }

            switching = true;
            try
            {
                if (active != null)
                {
                    active.Caret = editor.CurrentPosition;
                    active.Anchor = editor.AnchorPosition;
                    active.FirstVisibleLine = editor.FirstVisibleLine;
                    active.Dirty = editor.Modified;
                    // 離開前把還沒存檔的內容寫進備份，之後就拿不到這份文字了
                    if (active.BackupStale && editor.Modified && BackupOn) { BackupActive(active); active.BackupStale = false; }
                }

                if (!d.Loaded)
                {
                    d.Handle = editor.CreateDocument();    // 參考計數 1 由我們持有，關閉文件時釋放
                    editor.Document = d.Handle;
                    editor.Text = text;
                    editor.EolMode = d.Format.LineEnding == LineEnding.LF ? Eol.Lf : d.Format.LineEnding == LineEnding.CR ? Eol.Cr : Eol.CrLf;
                    editor.EmptyUndoBuffer();
                    editor.SetSavePoint();
                    d.Loaded = true;
                    d.Dirty = false;
                    int c = Math.Min(d.Caret, editor.TextLength);
                    d.Caret = d.Anchor = c;
                }
                else
                {
                    editor.Document = d.Handle;
                }

                active = d;
                editor.SetSelection(Math.Min(d.Caret, editor.TextLength), Math.Min(d.Anchor, editor.TextLength));
                editor.FirstVisibleLine = d.FirstVisibleLine;
            }
            finally { switching = false; }

            mru.Remove(d);
            mru.Insert(0, d);
            UpdateLineNumberWidth(true);
            UpdateTitle();
            UpdateFormatStatus();
            UpdateCaretStatus();
            sidebar.SetDocs(docs, active, IsDirty);
            sidebar.SetRecent(session.Recent);
            findBar.OnDocumentChanged();
            UpdateBookmarkButton();
            editor.Focus();
            if (IsHandleCreated) BeginInvoke((Action)CheckActiveOnDisk);
            return true;
        }

        void OnModifiedChanged()
        {
            if (switching || active == null) return;
            active.Dirty = editor.Modified;
            // 檔案開始被編輯：backup 裡還沒有這個檔案就先複製一份原檔
            if (editor.Modified && BackupOn && backupStarted) backup.EnsureCopy(active);
            UpdateTitle();
            sidebar.RefreshItems();
        }

        void SwitchToPrevious()
        {
            if (mru.Count > 1) ActivateDoc(mru[1]);
        }

        /// <summary>新增一個空白「未命名」文件（沒有任何檔案開著時使用）。</summary>
        EditorDoc AddUntitled()
        {
            var d = new EditorDoc { Path = null, Loaded = false };
            AddLoadedEmpty(d, docs.Count);
            return d;
        }

        /// <summary>建立一個內容為空、已載入的文件並切換過去。</summary>
        void AddLoadedEmpty(EditorDoc d, int index)
        {
            switching = true;
            try
            {
                if (active != null)
                {
                    active.Caret = editor.CurrentPosition;
                    active.Anchor = editor.AnchorPosition;
                    active.FirstVisibleLine = editor.FirstVisibleLine;
                    active.Dirty = editor.Modified;
                }
                d.Handle = editor.CreateDocument();
                editor.Document = d.Handle;
                editor.EolMode = Eol.CrLf;
                editor.SetSavePoint();
                d.Loaded = true;
                if (d.Path != null) d.StampDisk();
                docs.Insert(Math.Max(0, Math.Min(index, docs.Count)), d);
                active = d;
            }
            finally { switching = false; }
            mru.Remove(d);
            mru.Insert(0, d);
            UpdateLineNumberWidth(true);
            UpdateTitle();
            UpdateFormatStatus();
            UpdateCaretStatus();
            sidebar.SetDocs(docs, active, IsDirty);
            findBar.OnDocumentChanged();
            UpdateBookmarkButton();
        }

        // ───────────────────────── 重新命名 ─────────────────────────

        /// <summary>直接改磁碟上的檔名，並同步更新書籤、最近編輯與工作階段。</summary>
        void RenameDoc(EditorDoc d)
        {
            if (d == null) return;
            if (d.Path == null) { Error(L.T("Err.NotSavedYet")); return; }
            string oldPath = d.Path;
            string newName;
            using (var dlg = new RenameDialog(Path.GetFileName(oldPath)))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                newName = dlg.NewName;
            }
            string newPath = Path.Combine(Path.GetDirectoryName(oldPath), newName);
            if (string.Equals(newPath, oldPath, StringComparison.Ordinal)) return;
            bool caseOnly = string.Equals(newPath, oldPath, StringComparison.OrdinalIgnoreCase);
            if (!caseOnly && (File.Exists(newPath) || Directory.Exists(newPath)))
            {
                Error(L.F("Err.NameExists", newName));
                return;
            }
            try
            {
                if (File.Exists(oldPath))
                {
                    if (caseOnly)
                    {
                        // 只改大小寫時 Windows 需要先換成暫時的名字
                        string tmp = oldPath + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".tmp";
                        File.Move(oldPath, tmp);
                        File.Move(tmp, newPath);
                    }
                    else File.Move(oldPath, newPath);
                }
            }
            catch (Exception ex)
            {
                Error(L.T("Err.CannotRename") + "\n" + oldPath + "\n\n" + ex.Message);
                return;
            }

            d.Path = newPath;
            ReplacePath(session.Recent, oldPath, newPath);
            ReplacePath(session.Bookmarks, oldPath, newPath);
            sidebar.SetDocs(docs, active, IsDirty);
            sidebar.SetRecent(session.Recent);
            sidebar.SetBookmarks(session.Bookmarks);
            sidebar.NotifyFileCreated(newPath);
            UpdateTitle();
            UpdateBookmarkButton();
            SaveSession();
            if (d.Loaded) d.StampDisk();
            d.BackupStale = true;
            SyncBackups();
        }

        static void ReplacePath(List<string> list, string oldPath, string newPath)
        {
            for (int i = 0; i < list.Count; i++)
                if (string.Equals(list[i], oldPath, StringComparison.OrdinalIgnoreCase)) list[i] = newPath;
        }

        // ───────────────────────── 書籤 ─────────────────────────

        void ToggleBookmark()
        {
            if (active?.Path == null) { Error(L.T("Err.SaveBeforeBookmark")); return; }
            session.ToggleBookmark(active.Path);
            AfterBookmarksChanged();
        }

        /// <summary>側邊欄拖曳排序：已開啟清單改 docs 的順序，書籤清單改書籤順序，然後存檔。</summary>
        void OnSidebarItemMoved(Sidebar.Tab tab, int from, int to)
        {
            if (tab == Sidebar.Tab.Open)
            {
                if (from < 0 || from >= docs.Count || to < 0 || to >= docs.Count) return;
                var d = docs[from];
                docs.RemoveAt(from);
                docs.Insert(to, d);
                sidebar.SetDocs(docs, active, IsDirty);
                SaveSession();
            }
            else if (tab == Sidebar.Tab.Bookmarks)
            {
                var list = session.Bookmarks;
                if (from < 0 || from >= list.Count || to < 0 || to >= list.Count) return;
                var p = list[from];
                list.RemoveAt(from);
                list.Insert(to, p);
                AfterBookmarksChanged();
            }
        }

        void AfterBookmarksChanged()
        {
            sidebar.SetBookmarks(session.Bookmarks);
            UpdateBookmarkButton();
            session.Save();
        }

        void UpdateBookmarkButton()
        {
            if (tbBookmark == null) return;
            bool on = session.IsBookmarked(active?.Path);
            tbBookmark.Text = on ? L.T("Toolbar.Bookmarked") : L.T("Toolbar.Bookmark");
            tbBookmark.ForeColor = on ? DarkTheme.FolderText : DarkTheme.Text;
        }

        /// <summary>目前唯一的文件是沒動過的「未命名」時，開新檔案就直接取代它。</summary>
        EditorDoc ReplaceablePristine()
            => docs.Count == 1 && active != null && active.Path == null && !editor.Modified && editor.TextLength == 0 ? active : null;

        void RemoveDoc(EditorDoc d)
        {
            int idx = docs.IndexOf(d);
            if (idx < 0) return;
            if (d == active)
            {
                // 先切換到上一個使用的文件，沒有的話開一個未命名
                var next = mru.FirstOrDefault(x => x != d);
                if (next != null) { if (!ActivateDoc(next)) { RemoveDoc(d); return; } }
                else { active = null; AddUntitled(); }
            }
            docs.Remove(d);
            mru.Remove(d);
            if (d.Loaded && d.Handle != Document.Empty) editor.ReleaseDocument(d.Handle);
            d.Handle = Document.Empty;
            d.Loaded = false;
            sidebar.SetDocs(docs, active, IsDirty);
        }

        bool CloseDoc(EditorDoc d)
        {
            if (d == null) return false;
            if (IsDirty(d))
            {
                ActivateDoc(d);
                if (!AskSave(d)) return false;
            }
            if (d.CreatedByNewFile && d.Path != null) DeleteIfEmpty(d.Path);
            // 關閉唯一一個未命名空白文件沒有意義
            if (docs.Count == 1 && d.Path == null && !IsDirty(d)) return true;
            RemoveDoc(d);
            SaveSession();
            TrimMemory();
            return true;
        }

        void CloseOthers(EditorDoc keep)
        {
            foreach (var d in docs.ToList())
                if (d != keep && !CloseDoc(d)) return;
            ActivateDoc(keep);
        }

        /// <summary>有未存檔修改時詢問。回傳 false 代表使用者取消。</summary>
        bool AskSave(EditorDoc d)
        {
            var r = MessageBox.Show(this, L.F("Msg.AskSave", d.DisplayName), AppName,
                MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.Yes) return Save();
            return true;
        }

        // ───────────────────────── 檔案動作 ─────────────────────────

        /// <summary>建立新檔：直接在預設資料夾建立「年-月-日-流水號.txt」並開啟。</summary>
        void NewFile()
        {
            string folder = settings.ResolvedDefaultFolder;
            try
            {
                Directory.CreateDirectory(folder);
                string path = NextNewFileName(folder);
                using (File.Create(path)) { }
                var pristine = ReplaceablePristine();
                var d = new EditorDoc { Path = path, CreatedByNewFile = true };
                AddLoadedEmpty(d, 0);   // 新檔一律放在「已開啟」清單最上方
                if (pristine != null) RemoveDoc(pristine);
                sidebar.NotifyFileCreated(path);
                SaveSession();

            }
            catch (Exception ex)
            {
                Error(L.T("Err.CannotCreateNew") + "\n" + folder + "\n\n" + ex.Message);
            }
        }

        static string NextNewFileName(string folder)
        {
            string prefix = DateTime.Now.ToString("yyyy-MM-dd") + "-";
            for (int n = 1; n < 1000; n++)
            {
                string p = Path.Combine(folder, prefix + n.ToString(n < 100 ? "00" : "000") + ".txt");
                if (!File.Exists(p)) return p;
            }
            throw new IOException(L.T("Err.SerialExhausted"));
        }

        void OpenWithDialog()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = L.T("Dlg.OpenTitle"),
                Filter = L.T("Dlg.Filter"),
                FilterIndex = 2,
                Multiselect = true,
                InitialDirectory = active?.Path != null ? Path.GetDirectoryName(active.Path) : settings.ResolvedDefaultFolder,
            })
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    foreach (var f in dlg.FileNames) OpenPath(f, true, false);
            }
        }

        /// <summary>開啟檔案（放在清單最上方）；已經開著的就切換過去。atTop = 已開著的也移到最上方（從檔案總管開啟時）。</summary>
        bool OpenPath(string path, bool showErrors, bool atTop)
        {
            try { path = Path.GetFullPath(path); } catch { }
            var existing = docs.FirstOrDefault(x => x.SamePath(path));
            if (existing != null)
            {
                if (atTop && docs.IndexOf(existing) != 0) { docs.Remove(existing); docs.Insert(0, existing); }
                return ActivateDoc(existing);
            }

            if (!File.Exists(path))
            {
                if (showErrors) Error(L.T("Err.FileNotFound") + "\n" + path);
                return false;
            }

            var pristine = ReplaceablePristine();
            var d = new EditorDoc { Path = path };
            docs.Insert(0, d);   // 新開的檔案一律放在「已開啟」清單最上方
            if (!ActivateDoc(d)) return false;   // 讀檔失敗時 ActivateDoc 已顯示訊息並移除
            if (pristine != null) RemoveDoc(pristine);
            SaveSession();
            return true;
        }

        bool Save()
        {
            if (active == null) return false;
            if (active.Path == null)
            {
                // 尚未命名的文件：比照「建立新檔」直接存到預設資料夾，不跳對話框
                try
                {
                    Directory.CreateDirectory(settings.ResolvedDefaultFolder);
                    return SaveTo(NextNewFileName(settings.ResolvedDefaultFolder));
                }
                catch (Exception ex) { Error(L.T("Err.CannotSaveDefault") + "\n" + ex.Message); return SaveAs(); }
            }
            return SaveTo(active.Path);
        }

        bool SaveAs()
        {
            if (active == null) return false;
            using (var dlg = new SaveFileDialog
            {
                Title = L.T("Dlg.SaveAsTitle"),
                Filter = L.T("Dlg.Filter"),
                FileName = active.Path != null ? Path.GetFileName(active.Path) : "",
                InitialDirectory = active.Path != null ? Path.GetDirectoryName(active.Path) : settings.ResolvedDefaultFolder,
                OverwritePrompt = true,
            })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                string target = Path.GetFullPath(dlg.FileName);
                var other = docs.FirstOrDefault(x => x != active && x.SamePath(target));
                if (other != null) { Error(L.F("Err.OpenElsewhere", other.DisplayName)); return false; }

                string old = active.Path;
                bool oldWasNew = active.CreatedByNewFile;
                if (!SaveTo(target)) return false;
                // 另存後，原本的空白新檔不再需要
                if (oldWasNew && old != null && !string.Equals(old, target, StringComparison.OrdinalIgnoreCase))
                    DeleteIfEmpty(old);
                return true;
            }
        }

        bool SaveTo(string path)
        {
            try
            {
                TextFile.Write(path, editor.Text, active.Format);
            }
            catch (Exception ex)
            {
                Error(L.T("Err.SaveFailed") + "\n" + path + "\n\n" + ex.Message);
                return false;
            }
            bool isSettings = string.Equals(Path.GetFullPath(path), AppSettings.FilePath, StringComparison.OrdinalIgnoreCase);
            bool isSession = string.Equals(Path.GetFullPath(path), Session.FilePath, StringComparison.OrdinalIgnoreCase);
            bool isNewOnDisk = !string.Equals(active.Path, path, StringComparison.OrdinalIgnoreCase);
            active.Path = path;
            active.CreatedByNewFile = active.CreatedByNewFile && editor.TextLength == 0;
            active.StampDisk();
            editor.SetSavePoint();
            active.Dirty = false;
            if (isSettings)
            {
                // 設定檔存檔後立即套用
                settings = AppSettings.Load();
                ApplyEditorSettings();
                sidebar.FallbackFolder = settings.ResolvedDefaultFolder;
            }
            if (!isSettings && !isSession && editor.TextLength > 0)
            {
                session.TouchRecent(path);
                sidebar.SetRecent(session.Recent);
            }
            UpdateTitle();
            sidebar.SetDocs(docs, active, IsDirty);
            UpdateBookmarkButton();
            if (isNewOnDisk) sidebar.NotifyFileCreated(path);
            SaveSession();
            return true;
        }

        /// <summary>全部儲存：逐一切換到有修改的文件存檔，最後回到原本的文件。</summary>
        void SaveAll()
        {
            var original = active;
            var mruBackup = mru.ToList();
            foreach (var d in docs.ToList())
            {
                if (!IsDirty(d)) continue;
                if (!ActivateDoc(d)) continue;
                if (!Save()) break;
            }
            if (docs.Contains(original)) ActivateDoc(original);
            mru.Clear();
            mru.AddRange(mruBackup.Where(docs.Contains));
            foreach (var d in docs) if (!mru.Contains(d)) mru.Add(d);
        }

        static void DeleteIfEmpty(string path)
        {
            try
            {
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length == 0) fi.Delete();
            }
            catch { }
        }

        void OpenSettingsFile()
        {
            if (!File.Exists(AppSettings.FilePath)) settings.Save();
            if (!File.Exists(AppSettings.FilePath)) { Error(L.T("Err.CannotCreateSettings") + "\n" + AppSettings.FilePath); return; }
            OpenPath(AppSettings.FilePath, true, false);
        }

        void RevealInExplorer(string path)
        {
            if (path != null && File.Exists(path))
                Process.Start("explorer.exe", "/select,\"" + path + "\"");
            else OpenFolder(path != null ? Path.GetDirectoryName(path) : settings.ResolvedDefaultFolder);
        }

        void OpenFolder(string folder)
        {
            try { Directory.CreateDirectory(folder); Process.Start("explorer.exe", "\"" + folder + "\""); }
            catch (Exception ex) { Error(ex.Message); }
        }

        // ───────────────────────── 工作階段 ─────────────────────────

        void RestoreSession(string[] filesFromCommandLine)
        {
            // 從 v0.0.2 升級：舊設定只有 LastFile
            if (!File.Exists(Session.FilePath) && !string.IsNullOrEmpty(settings.LastFile))
                session.Open.Add(new Session.OpenEntry { Path = settings.LastFile });

            foreach (var e in session.Open)
            {
                if (!File.Exists(e.Path) || docs.Any(x => x.SamePath(e.Path))) continue;
                docs.Add(new EditorDoc { Path = e.Path, Caret = e.Caret, Anchor = e.Caret, FirstVisibleLine = e.FirstVisibleLine });
            }
            // MRU 先照清單順序，作用中的排最前面
            mru.AddRange(docs);

            bool opened = false;
            if (filesFromCommandLine != null && filesFromCommandLine.Length > 0)
            {
                // 從檔案總管開啟的檔案排在第 1 個
                for (int i = filesFromCommandLine.Length - 1; i >= 0; i--)
                    opened |= OpenPath(filesFromCommandLine[i], true, true);
            }
            if (!opened && docs.Count > 0)
            {
                int idx = Math.Max(0, Math.Min(session.Active, docs.Count - 1));
                var first = docs[idx];
                while (first != null && !ActivateDoc(first)) first = docs.FirstOrDefault(x => !x.Loaded);
            }
            if (active == null) AddUntitled();
            sidebar.SetDocs(docs, active, IsDirty);
            SaveSession();
        }

        void SaveSession(bool closing = false)
        {
            if (active != null)
            {
                active.Caret = editor.CurrentPosition;
                active.FirstVisibleLine = editor.FirstVisibleLine;
            }
            session.Open.Clear();
            session.Active = 0;
            foreach (var d in docs)
            {
                if (d.Path == null) continue;
                if (closing && d.CreatedByNewFile && !File.Exists(d.Path)) continue;
                if (d == active) session.Active = session.Open.Count;
                session.Open.Add(new Session.OpenEntry { Path = d.Path, Caret = d.Caret, FirstVisibleLine = d.FirstVisibleLine });
            }
            session.Save();
        }

        void OnFilesFromOtherInstance(string[] files)
        {
            for (int i = files.Length - 1; i >= 0; i--) OpenPath(files[i], true, true);
            if (WindowState == FormWindowState.Minimized) WindowState = settings.WindowMaximized ? FormWindowState.Maximized : FormWindowState.Normal;
            Activate();
            SetForegroundWindow(Handle);
        }

        // ───────────────────────── 狀態顯示 ─────────────────────────

        void UpdateTitle()
        {
            if (active == null) { Text = AppName; return; }
            Text = AppName + "  -  " + (editor.Modified ? "● " : "") + active.DisplayName;
        }

        void UpdateFormatStatus()
        {
            if (active == null) return;
            stEncoding.Text = active.Format.EncodingName;
            stEol.Text = active.Format.LineEndingName;
        }

        void UpdateCaretStatus()
        {
            int pos = editor.CurrentPosition;
            int line = editor.LineFromPosition(pos);
            int col = pos - editor.Lines[line].Position;
            int sel = Math.Abs(editor.SelectionEnd - editor.SelectionStart);
            stPos.Text = L.F("Status.Position", line + 1, col + 1) + (sel > 0 ? L.F("Status.Selected", sel) : "")
                       + (docs.Count > 1 ? L.F("Status.OpenCount", docs.Count) : "");
        }

        // ───────────────────────── 備份與外部修改 ─────────────────────────

        bool backupStarted;
        bool BackupOn => settings.BackupMinutes > 0;

        /// <summary>啟動後：上次留下的備份移到 history，然後開始定時備份。</summary>
        void StartBackups()
        {
            backupStarted = true;
            backupTimer.Tick += (s, e) => SyncBackups();
            Backup.MoveAllToHistory();
            ApplyEditorSettings();
            TrimMemory();
        }

        /// <summary>把作用中文件的內容寫進備份：一段一段向編輯器拿文字，不複製整份。</summary>
        void BackupActive(EditorDoc d) => backup.SyncText(d, editor.TextLength, (start, len) => editor.GetTextRange(start, len));

        /// <summary>
        /// 回收用不到的記憶體並還給 Windows。.NET 平常不會主動歸還，工作管理員的數字就會停在高點。
        /// 只在備份、關閉檔案這類偶爾發生的時機呼叫。
        /// </summary>
        static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }

        /// <summary>
        /// 備份時間點：還沒存檔、而且上次備份後又有變動的檔案，把目前內容寫進備份。
        /// 其他文件的未存檔內容在切換離開時就已經寫入，這裡只需要處理作用中的文件。
        /// </summary>
        void SyncBackups()
        {
            if (!BackupOn || !backupStarted || active?.Path == null) return;
            if (editor.Modified && active.BackupStale)
            {
                backup.EnsureCopy(active);
                BackupActive(active);
                active.BackupStale = false;
                TrimMemory();
            }
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (IsHandleCreated) BeginInvoke((Action)CheckActiveOnDisk);
        }

        /// <summary>作用中的檔案被其他程式改過時，詢問要不要重新載入。</summary>
        void CheckActiveOnDisk()
        {
            if (checkingDisk || active == null || !active.ChangedOnDisk()) return;
            checkingDisk = true;
            try
            {
                var d = active;
                string msg = L.F("Msg.FileChanged", d.DisplayName) + (editor.Modified ? "\n\n" + L.T("Msg.FileChangedDirty") : "");
                var r = MessageBox.Show(this, msg, AppName, MessageBoxButtons.YesNo,
                    editor.Modified ? MessageBoxIcon.Warning : MessageBoxIcon.Question);
                if (d != active) return;
                if (r == DialogResult.Yes) ReloadActive();
                else d.StampDisk();   // 不重新載入：直到下次再被改之前都不再詢問
            }
            finally { checkingDisk = false; }
        }

        /// <summary>從磁碟重新讀入作用中的檔案，盡量保留游標和捲動位置。</summary>
        void ReloadActive()
        {
            var d = active;
            string text;
            FileFormat fmt;
            d.StampDisk();
            try { text = TextFile.Read(d.Path, out fmt); }
            catch (Exception ex)
            {
                Error((ex is NotTextFileException || ex is FileTooLargeException ? "" : L.T("Err.CannotOpen") + "\n") + d.Path + "\n\n" + ex.Message);
                return;
            }
            int caretPos = editor.CurrentPosition, first = editor.FirstVisibleLine;
            switching = true;
            try
            {
                d.Format = fmt;
                editor.Text = text;
                editor.EolMode = fmt.LineEnding == LineEnding.LF ? Eol.Lf : fmt.LineEnding == LineEnding.CR ? Eol.Cr : Eol.CrLf;
                editor.EmptyUndoBuffer();
                editor.SetSavePoint();
                int c = Math.Min(caretPos, editor.TextLength);
                editor.SetSelection(c, c);
                editor.FirstVisibleLine = first;
            }
            finally { switching = false; }
            d.Dirty = false;
            d.BackupStale = true;
            UpdateLineNumberWidth(true);
            UpdateTitle();
            UpdateFormatStatus();
            UpdateCaretStatus();
            sidebar.RefreshItems();
            findBar.OnDocumentChanged();
        }

        void Error(string msg) => MessageBox.Show(this, msg, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);

        // ───────────────────────── 視窗事件 ─────────────────────────

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
                foreach (var f in files) if (File.Exists(f)) OpenPath(f, true, false);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 逐一詢問有修改的檔案
            foreach (var d in docs.ToList())
            {
                if (!IsDirty(d)) continue;
                ActivateDoc(d);
                if (!AskSave(d)) { e.Cancel = true; return; }
            }
            // 由「建立新檔」產生、仍是空的檔案刪掉，下次也不用還原
            foreach (var d in docs)
                if (d.CreatedByNewFile && d.Path != null) DeleteIfEmpty(d.Path);

            SaveSession(closing: true);
            // history 裡超過 30 天的檔案刪掉
            Backup.PurgeHistory();
            backupTimer.Stop();
            diskTimer.Stop();
            if (helper != null && !helper.IsDisposed) helper.Close();   // 記下小幫手的位置
            settings.WindowMaximized = WindowState == FormWindowState.Maximized;
            settings.WindowBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            settings.SidebarWidth = sidebar.Width;
            settings.LastFile = "";
            settings.Save();
            base.OnFormClosing(e);
        }
    }
}

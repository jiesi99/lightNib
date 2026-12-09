using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LightNibTheme
{
    /// <summary>
    /// LightNibTheme 主視窗：左邊是自動配色和顏色清單，右邊是即時預覽。
    /// 主題檔就是 LightNib 旁 Themes 資料夾裡的 .ini，這個工具只讀寫那些檔案，不需要 LightNib 在執行。
    /// </summary>
    internal sealed class MainForm : Form
    {
        // 工具本身的介面配色（固定深色，不受正在編輯的主題影響）
        static readonly Color UiBack = Color.FromArgb(0x1F, 0x1F, 0x22), UiPanel = Color.FromArgb(0x27, 0x27, 0x2B),
            UiInput = Color.FromArgb(0x33, 0x33, 0x38), UiBorder = Color.FromArgb(0x44, 0x44, 0x4A), UiText = Color.FromArgb(0xDD, 0xDD, 0xE0),
            UiDim = Color.FromArgb(0x92, 0x92, 0x9A), UiAccent = Color.FromArgb(0x4E, 0x9C, 0xE6), UiHover = Color.FromArgb(0x3A, 0x3A, 0x40);

        readonly string themesDir;
        ThemeFile theme, saved;      // saved = 上次存檔／載入的狀態，用來判斷有沒有修改、還原
        bool loading;

        readonly ComboBox themeBox;
        readonly TextBox nameBox;
        readonly Panel listPanel;
        readonly PreviewPanel preview;
        readonly Label status;
        readonly Button genBack, genAccent;
        readonly Dictionary<string, Row> rows = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
        readonly Timer flashTimer = new Timer { Interval = 900 };

        sealed class Row
        {
            public ColorKey Key;
            public Panel Panel;
            public Button Swatch;
            public TextBox Hex;
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public MainForm()
        {
            Text = "LightNibTheme";
            Font = new Font("Microsoft JhengHei UI", 9.5f);
            BackColor = UiBack;
            ForeColor = UiText;
            Size = new Size(1240, 780);
            MinimumSize = new Size(900, 560);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            themesDir = FindThemesDir();

            // ── 上方工具列 ──
            var top = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = UiPanel, Padding = new Padding(12, 10, 12, 10) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, BackColor = UiPanel };
            flow.Controls.Add(Caption(UI.T("主題", "Theme")));
            themeBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210, FlatStyle = FlatStyle.Flat, BackColor = UiInput, ForeColor = UiText, Margin = new Padding(4, 3, 16, 0) };
            themeBox.SelectedIndexChanged += (s, e) => OnThemePicked();
            flow.Controls.Add(themeBox);
            flow.Controls.Add(Caption(UI.T("名稱", "Name")));
            nameBox = new TextBox { Width = 180, BackColor = UiInput, ForeColor = UiText, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(4, 3, 16, 0) };
            nameBox.TextChanged += (s, e) => { if (!loading && theme != null) { theme.Name = nameBox.Text.Trim(); UpdateDirty(); } };
            flow.Controls.Add(nameBox);
            flow.Controls.Add(ToolButton(UI.T("新主題", "New"), (s, e) => NewTheme()));
            flow.Controls.Add(ToolButton(UI.T("儲存", "Save"), (s, e) => Save()));
            flow.Controls.Add(ToolButton(UI.T("另存新主題", "Save as…"), (s, e) => SaveAs()));
            flow.Controls.Add(ToolButton(UI.T("還原", "Revert"), (s, e) => Revert()));
            flow.Controls.Add(ToolButton(UI.T("開啟主題資料夾", "Open folder"), (s, e) => OpenFolder()));
            top.Controls.Add(flow);

            // ── 狀態列 ──
            status = new Label { Dock = DockStyle.Bottom, Height = 26, BackColor = UiPanel, ForeColor = UiDim, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0) };

            // ── 左側：自動配色＋顏色清單 ──
            listPanel = new Panel { Dock = DockStyle.Left, Width = 470, AutoScroll = true, BackColor = UiBack, Padding = new Padding(12, 8, 8, 12) };
            var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = UiBack, Location = new Point(12, 8) };

            // 自動配色
            stack.Controls.Add(Header(UI.T("自動配色", "Auto palette")));
            stack.Controls.Add(Hint(UI.T("選一個背景色和一個強調色，其他顏色自動推算；之後可以在下面逐一微調。背景的明暗決定是深色還是淺色主題。",
                                         "Pick a background and an accent; the rest is worked out for you. Fine-tune below. The background decides dark or light.")));
            var gen = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = UiBack, Margin = new Padding(0, 4, 0, 6) };
            genBack = SwatchButton();
            genAccent = SwatchButton();
            genBack.Click += (s, e) => { var c = Pick(genBack.BackColor); if (c != Color.Empty) genBack.BackColor = c; };
            genAccent.Click += (s, e) => { var c = Pick(genAccent.BackColor); if (c != Color.Empty) genAccent.BackColor = c; };
            gen.Controls.Add(Caption(UI.T("背景", "Background")));
            gen.Controls.Add(genBack);
            gen.Controls.Add(Caption(UI.T("強調色", "Accent")));
            gen.Controls.Add(genAccent);
            var genBtn = ToolButton(UI.T("產生整套配色", "Generate"), (s, e) => GeneratePalette());
            genBtn.Margin = new Padding(14, 0, 0, 0);
            gen.Controls.Add(genBtn);
            stack.Controls.Add(gen);

            // 顏色清單（分組）
            var groups = new[]
            {
                (ThemeFile.GEditor, UI.T("編輯區", "Editor")),
                (ThemeFile.GSidebar, UI.T("側邊欄", "Sidebar")),
                (ThemeFile.GPanel, UI.T("選單、搜尋列、對話框", "Menus, find bar, dialogs")),
                (ThemeFile.GTitle, UI.T("視窗標題列", "Window title bar")),
            };
            foreach (var (g, title) in groups)
            {
                stack.Controls.Add(Header(title));
                foreach (var k in ThemeFile.Keys.Where(x => x.Group == g)) stack.Controls.Add(MakeRow(k));
            }
            stack.Controls.Add(Hint(UI.T("提示：點右邊預覽的任何地方，會跳到那裡用的顏色；滑鼠移到左邊的顏色，預覽會用虛線框出它用在哪裡。",
                                         "Tip: click anywhere in the preview to jump to its color. Hover a color on the left to see where it is used.")));
            listPanel.Controls.Add(stack);

            var split = new Panel { Dock = DockStyle.Left, Width = 1, BackColor = UiBorder };

            // ── 右側：預覽 ──
            preview = new PreviewPanel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(0x2B, 0x2B, 0x30) };
            preview.KeyClicked += JumpTo;

            Controls.Add(preview);
            Controls.Add(split);
            Controls.Add(listPanel);
            Controls.Add(status);
            Controls.Add(top);

            flashTimer.Tick += (s, e) => { flashTimer.Stop(); foreach (var r in rows.Values) r.Panel.BackColor = UiBack; };

            ReloadThemeList(null);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int on = 1; if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4); } catch { }
        }

        // ───────────── 主題資料夾 ─────────────

        /// <summary>LightNibTheme.exe 放在 LightNib.exe 旁邊時，主題在同一層的 Themes 資料夾。</summary>
        static string FindThemesDir()
        {
            string app = AppDomain.CurrentDomain.BaseDirectory;
            string dir = Path.Combine(app, "Themes");
            if (Directory.Exists(dir)) return dir;
            var r = MessageBox.Show(UI.T("找不到 LightNib 的 Themes 資料夾。\n建議把 LightNibTheme.exe 放在 LightNib.exe 旁邊。\n\n要手動選擇 Themes 資料夾嗎？\n（選「否」會在這個程式旁邊建立一個 Themes 資料夾）",
                                         "LightNib's Themes folder was not found.\nPut LightNibTheme.exe next to LightNib.exe.\n\nChoose the Themes folder yourself?\n(\"No\" creates a Themes folder next to this program.)"),
                "LightNibTheme", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (r == DialogResult.Yes)
                using (var dlg = new FolderBrowserDialog { Description = UI.T("選擇 LightNib 的 Themes 資料夾", "Choose LightNib's Themes folder") })
                    if (dlg.ShowDialog() == DialogResult.OK) return dlg.SelectedPath;
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        sealed class ThemeItem
        {
            public string Path, Name;
            public override string ToString() => Name + "  (" + System.IO.Path.GetFileNameWithoutExtension(Path) + ")";
        }

        void ReloadThemeList(string select)
        {
            var items = new List<ThemeItem>();
            try
            {
                foreach (var f in Directory.GetFiles(themesDir, "*.ini"))
                {
                    string name = Path.GetFileNameWithoutExtension(f);
                    try { name = ThemeFile.Load(f).Name; } catch { }
                    items.Add(new ThemeItem { Path = f, Name = name });
                }
            }
            catch { }
            items.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));

            loading = true;
            themeBox.Items.Clear();
            foreach (var it in items) themeBox.Items.Add(it);
            loading = false;

            int idx = items.FindIndex(x => select != null && string.Equals(x.Path, select, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) idx = items.FindIndex(x => Path.GetFileNameWithoutExtension(x.Path).Equals("Dark", StringComparison.OrdinalIgnoreCase));
            if (idx < 0 && items.Count > 0) idx = 0;
            if (idx >= 0) { loading = true; themeBox.SelectedIndex = idx; loading = false; LoadTheme(items[idx].Path); }
            else SetTheme(ThemeFile.CreateDefault("MyTheme"), null);
        }

        void OnThemePicked()
        {
            if (loading || !(themeBox.SelectedItem is ThemeItem it)) return;
            if (theme != null && string.Equals(theme.Path, it.Path, StringComparison.OrdinalIgnoreCase)) return;
            if (!ConfirmDiscard())
            {
                // 取消：選單回到原本的主題
                loading = true;
                themeBox.SelectedItem = themeBox.Items.Cast<ThemeItem>().FirstOrDefault(x => string.Equals(x.Path, theme?.Path, StringComparison.OrdinalIgnoreCase));
                loading = false;
                return;
            }
            LoadTheme(it.Path);
        }

        void LoadTheme(string path)
        {
            try { SetTheme(ThemeFile.Load(path), null); }
            catch (Exception ex) { Error(UI.T("無法讀取主題檔：", "Cannot read the theme file:") + "\n" + path + "\n\n" + ex.Message); }
        }

        /// <summary>換成另一個主題。baseline = 判斷修改用的狀態（null = 跟目前內容一樣，也就是沒有修改）。</summary>
        void SetTheme(ThemeFile t, ThemeFile baseline)
        {
            theme = t;
            saved = baseline ?? t.Clone();
            loading = true;
            nameBox.Text = t.Name;
            loading = false;
            genBack.BackColor = t.Get("Back");
            genAccent.BackColor = t.Get("Accent");
            RefreshRows();
            preview.Theme = theme;
            UpdateDirty();
        }

        bool Dirty => theme != null && !theme.SameColors(saved);

        void UpdateDirty()
        {
            Text = "LightNibTheme " + Program.Version + "  -  " + (Dirty ? "● " : "") + (theme?.Name ?? "");
            status.Text = theme?.Path != null ? theme.Path : UI.T("新主題（還沒存檔）", "New theme (not saved yet)");
            preview.Invalidate();
        }

        /// <summary>有未存檔的修改時詢問。回傳 false = 使用者取消。</summary>
        bool ConfirmDiscard()
        {
            if (!Dirty) return true;
            var r = MessageBox.Show(this, UI.T("「" + theme.Name + "」有修改還沒存檔，要儲存嗎？", "\"" + theme.Name + "\" has unsaved changes. Save them?"),
                "LightNibTheme", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.Yes) return Save();
            return true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!ConfirmDiscard()) { e.Cancel = true; return; }
            base.OnFormClosing(e);
        }

        // ───────────── 指令 ─────────────

        void NewTheme()
        {
            if (!ConfirmDiscard()) return;
            var name = Ask(UI.T("新主題的名稱：", "Name of the new theme:"), UI.T("我的主題", "My theme"));
            if (name == null) return;
            // 以目前的顏色為起點，之後可以用「自動配色」換掉
            var t = theme != null ? theme.Clone() : ThemeFile.CreateDefault(name);
            t.Name = name;
            t.Path = null;
            loading = true; themeBox.SelectedIndex = -1; loading = false;
            SetTheme(t, new ThemeFile { Name = "\0" });   // 新主題一開始就算「有修改」
        }

        bool Save()
        {
            if (theme == null) return false;
            if (theme.Path == null) return SaveAs();
            return WriteTo(theme.Path);
        }

        bool SaveAs()
        {
            if (theme == null) return false;
            var name = Ask(UI.T("主題名稱：", "Theme name:"), theme.Name);
            if (name == null) return false;
            string path = Path.Combine(themesDir, ThemeFile.SafeFileName(name) + ".ini");
            if (File.Exists(path) && !string.Equals(path, theme.Path, StringComparison.OrdinalIgnoreCase))
            {
                var r = MessageBox.Show(this, UI.T("已經有「" + Path.GetFileName(path) + "」，要覆蓋嗎？", "\"" + Path.GetFileName(path) + "\" already exists. Replace it?"),
                    "LightNibTheme", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) return false;
            }
            theme.Name = name;
            loading = true; nameBox.Text = name; loading = false;
            return WriteTo(path);
        }

        bool WriteTo(string path)
        {
            if (string.IsNullOrWhiteSpace(theme.Name)) theme.Name = Path.GetFileNameWithoutExtension(path);
            try { theme.Save(path); }
            catch (Exception ex) { Error(UI.T("存檔失敗：", "Save failed:") + "\n" + path + "\n\n" + ex.Message); return false; }
            saved = theme.Clone();
            ReloadThemeList(path);
            status.Text = UI.T("已儲存。到 LightNib 的「設置 → 主題」選擇它，重新啟動後套用。", "Saved. Choose it in LightNib under Settings → Theme; it applies after a restart.");
            return true;
        }

        void Revert()
        {
            if (theme == null) return;
            if (theme.Path != null && File.Exists(theme.Path)) LoadTheme(theme.Path);
            else if (saved != null && saved.Name != "\0") SetTheme(saved.Clone(), null);
        }

        void OpenFolder()
        {
            try { Process.Start("explorer.exe", "\"" + themesDir + "\""); } catch (Exception ex) { Error(ex.Message); }
        }

        void GeneratePalette()
        {
            if (theme == null) return;
            var r = MessageBox.Show(this, UI.T("自動配色會換掉目前所有的顏色。\n（存檔前都可以按「還原」回到原本的樣子）\n\n要繼續嗎？",
                                               "This replaces every color in the theme.\n(Use Revert to go back before saving.)\n\nContinue?"),
                "LightNibTheme", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK) return;
            Palette.Generate(theme, genBack.BackColor, genAccent.BackColor);
            RefreshRows();
            UpdateDirty();
        }

        // ───────────── 顏色清單 ─────────────

        Control MakeRow(ColorKey k)
        {
            var p = new Panel { Width = 430, Height = 32, BackColor = UiBack, Margin = new Padding(0, 1, 0, 1) };
            var sw = SwatchButton();
            sw.Location = new Point(4, 4);
            var lbl = new Label { Text = k.Label, Location = new Point(48, 0), Size = new Size(286, 32), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, ForeColor = UiText };
            var hex = new TextBox { Location = new Point(340, 5), Width = 84, BackColor = UiInput, ForeColor = UiText, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 10f) };
            var tip = new ToolTip();
            tip.SetToolTip(lbl, k.Label + "  [" + k.Key + "]");
            p.Controls.Add(sw); p.Controls.Add(lbl); p.Controls.Add(hex);

            var row = new Row { Key = k, Panel = p, Swatch = sw, Hex = hex };
            rows[k.Key] = row;

            sw.Click += (s, e) =>
            {
                var c = Pick(theme.Get(k.Key));
                if (c != Color.Empty) SetColor(k.Key, c);
            };
            hex.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitHex(row); } };
            hex.Leave += (s, e) => CommitHex(row);
            hex.TextChanged += (s, e) =>
            {
                // 打完 6 碼就即時預覽
                if (loading) return;
                var c = ThemeFile.Parse(hex.Text);
                if (c != Color.Empty && theme.Colors[k.Key].ToArgb() != c.ToArgb()) { theme.Colors[k.Key] = c; sw.BackColor = c; sw.Text = ""; UpdateDirty(); }
            };
            foreach (Control c in new Control[] { p, lbl, sw, hex })
            {
                c.MouseEnter += (s, e) => preview.HighlightKey = k.Key;
                c.MouseLeave += (s, e) => { if (!p.ClientRectangle.Contains(p.PointToClient(Cursor.Position))) preview.HighlightKey = null; };
            }
            return p;
        }

        void CommitHex(Row row)
        {
            var text = row.Hex.Text.Trim();
            if (text.Length == 0 && row.Key.Optional) { SetColor(row.Key.Key, Color.Empty); return; }
            var c = ThemeFile.Parse(text);
            if (c != Color.Empty) SetColor(row.Key.Key, c);
            else ShowRow(row);   // 格式不對：還原成目前的值
        }

        void SetColor(string key, Color c)
        {
            theme.Colors[key] = c;
            if (rows.TryGetValue(key, out var r)) ShowRow(r);
            if (key.Equals("Back", StringComparison.OrdinalIgnoreCase)) genBack.BackColor = theme.Get("Back");
            if (key.Equals("Accent", StringComparison.OrdinalIgnoreCase)) genAccent.BackColor = theme.Get("Accent");
            UpdateDirty();
        }

        void RefreshRows()
        {
            foreach (var r in rows.Values) ShowRow(r);
        }

        void ShowRow(Row r)
        {
            var c = theme.Colors[r.Key.Key];
            loading = true;
            r.Hex.Text = ThemeFile.Hex(c);
            loading = false;
            if (c == Color.Empty) { r.Swatch.BackColor = UiPanel; r.Swatch.Text = UI.T("系統", "Sys"); }
            else { r.Swatch.BackColor = c; r.Swatch.Text = ""; }
        }

        /// <summary>點預覽：捲到那個顏色，閃一下底色，游標放進色碼框。</summary>
        void JumpTo(string key)
        {
            if (!rows.TryGetValue(key, out var r)) return;
            foreach (var x in rows.Values) x.Panel.BackColor = UiBack;
            listPanel.ScrollControlIntoView(r.Panel);
            r.Panel.BackColor = UiHover;
            r.Hex.Focus();
            r.Hex.SelectAll();
            flashTimer.Stop();
            flashTimer.Start();
            status.Text = r.Key.Label + "  [" + r.Key.Key + "]";
        }

        // ───────────── 小元件 ─────────────

        Color Pick(Color current)
        {
            using (var dlg = new ColorDialog { FullOpen = true, AnyColor = true, Color = current == Color.Empty ? Color.Gray : current })
                return dlg.ShowDialog(this) == DialogResult.OK ? Color.FromArgb(255, dlg.Color.R, dlg.Color.G, dlg.Color.B) : Color.Empty;
        }

        Button SwatchButton()
        {
            var b = new Button { Size = new Size(36, 24), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, ForeColor = UiDim, Font = new Font("Microsoft JhengHei UI", 7.5f), Margin = new Padding(4, 2, 4, 0) };
            b.FlatAppearance.BorderColor = UiBorder;
            return b;
        }

        Button ToolButton(string text, EventHandler onClick)
        {
            var b = new Button { Text = text, AutoSize = true, Height = 28, FlatStyle = FlatStyle.Flat, BackColor = UiInput, ForeColor = UiText, Cursor = Cursors.Hand, Margin = new Padding(0, 1, 8, 0), Padding = new Padding(6, 0, 6, 0) };
            b.FlatAppearance.BorderColor = UiBorder;
            b.FlatAppearance.MouseOverBackColor = UiHover;
            b.Click += onClick;
            return b;
        }

        static Label Caption(string text) => new Label { Text = text, AutoSize = true, ForeColor = UiDim, Margin = new Padding(0, 7, 4, 0) };

        static Label Header(string text) => new Label
        {
            Text = text, AutoSize = true, ForeColor = Color.FromArgb(0xF0, 0xF0, 0xF2), Font = new Font("Microsoft JhengHei UI", 10.5f, FontStyle.Bold),
            Margin = new Padding(0, 14, 0, 4),
        };

        static Label Hint(string text) => new Label { Text = text, AutoSize = true, MaximumSize = new Size(430, 0), ForeColor = UiDim, Margin = new Padding(0, 2, 0, 2) };

        void Error(string msg) => MessageBox.Show(this, msg, "LightNibTheme", MessageBoxButtons.OK, MessageBoxIcon.Warning);

        /// <summary>簡單的輸入框。回傳 null = 取消。</summary>
        string Ask(string prompt, string value)
        {
            using (var f = new Form
            {
                Text = "LightNibTheme", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(380, 130), BackColor = UiPanel, ForeColor = UiText, Font = Font,
            })
            {
                var lbl = new Label { Text = prompt, Location = new Point(16, 14), AutoSize = true };
                var box = new TextBox { Text = value, Location = new Point(16, 40), Width = 348, BackColor = UiInput, ForeColor = UiText, BorderStyle = BorderStyle.FixedSingle };
                var ok = ToolButton(UI.T("確定", "OK"), (s, e) => { });
                ok.DialogResult = DialogResult.OK; ok.AutoSize = false; ok.Size = new Size(84, 30); ok.Location = new Point(188, 86);
                var cancel = ToolButton(UI.T("取消", "Cancel"), (s, e) => { });
                cancel.DialogResult = DialogResult.Cancel; cancel.AutoSize = false; cancel.Size = new Size(84, 30); cancel.Location = new Point(280, 86);
                f.Controls.AddRange(new Control[] { lbl, box, ok, cancel });
                f.AcceptButton = ok; f.CancelButton = cancel;
                f.Shown += (s, e) => { box.Focus(); box.SelectAll(); };
                if (f.ShowDialog(this) != DialogResult.OK) return null;
                var v = box.Text.Trim();
                return v.Length > 0 ? v : null;
            }
        }
    }
}

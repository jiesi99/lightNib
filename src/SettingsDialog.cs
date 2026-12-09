using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace LightNib
{
    /// <summary>偏好設定視窗。改動會立即預覽（呼叫 preview），按「取消」則還原。</summary>
    internal sealed class SettingsDialog : Form
    {
        readonly AppSettings original;
        readonly AppSettings working;
        readonly Action<AppSettings> preview;

        readonly ComboBox fontBox;
        readonly NumericUpDown sizeBox, spacingBox;
        readonly Button colorButton;
        readonly TextBox folderBox;
        readonly CheckBox wrapBox;
        bool loading = true;

        public AppSettings Result => working;

        public SettingsDialog(AppSettings current, Action<AppSettings> preview)
        {
            original = current;
            working = current.Clone();
            this.preview = preview;

            Text = L.T("Pref.Title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = DarkTheme.Panel;
            ForeColor = DarkTheme.Text;
            AutoScaleMode = AutoScaleMode.Font;
            Font = UiFont(10f);   // 和側邊欄檔名差不多大
            Padding = new Padding(12);

            var grid = new TableLayoutPanel
            {
                Location = new Point(16, 16), ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = DarkTheme.Panel,
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));   // 自動寬度：外語的勾選文字可能比較長
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            // 字型
            fontBox = new ComboBox
            {
                Width = 350, DropDownStyle = ComboBoxStyle.DropDown, FlatStyle = FlatStyle.Flat,
                BackColor = DarkTheme.InputBack, ForeColor = DarkTheme.Text,
                AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems,
            };
            using (var fonts = new InstalledFontCollection())
                fontBox.Items.AddRange(fonts.Families.Select(f => f.Name).Where(n => !n.StartsWith("@")).Cast<object>().ToArray());
            fontBox.Text = working.FontName;
            fontBox.TextChanged += (s, e) => { if (fontBox.Text.Trim().Length > 0) { working.FontName = fontBox.Text.Trim(); Preview(); } };
            AddRow(grid, L.T("Pref.Font"), fontBox);

            sizeBox = MakeNumber(6, 72, (decimal)working.FontSize, 0.5m, 1);
            sizeBox.ValueChanged += (s, e) => { working.FontSize = (float)sizeBox.Value; Preview(); };
            AddRow(grid, L.T("Pref.FontSize"), Boxed(sizeBox, 100));

            spacingBox = MakeNumber(0, 60, working.LineSpacing, 1, 0);
            spacingBox.ValueChanged += (s, e) => { working.LineSpacing = (int)spacingBox.Value; Preview(); };
            AddRow(grid, L.T("Pref.LineSpacing"), Boxed(spacingBox, 100));

            colorButton = new Button
            {
                Width = 130, Height = 30, FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
            };
            colorButton.FlatAppearance.BorderColor = DarkTheme.Border;
            colorButton.Click += (s, e) => PickColor();
            var resetColor = SmallButton(L.T("Pref.FollowTheme"), (s, e) => { working.TextColor = null; UpdateColorButton(); Preview(); });
            UpdateColorButton();
            AddRow(grid, L.T("Pref.TextColor"), Row(colorButton, resetColor));

            wrapBox = new CheckBox { Text = L.T("Pref.WordWrap"), Checked = working.WordWrap, AutoSize = true, FlatStyle = FlatStyle.Flat };
            wrapBox.CheckedChanged += (s, e) => { working.WordWrap = wrapBox.Checked; Preview(); };
            AddRow(grid, "", wrapBox);

            // 預設資料夾
            folderBox = new TextBox
            {
                Width = 350, Text = working.DefaultFolder, BorderStyle = System.Windows.Forms.BorderStyle.None,
                BackColor = DarkTheme.InputBack, ForeColor = DarkTheme.Text,
            };
            folderBox.TextChanged += (s, e) => working.DefaultFolder = folderBox.Text.Trim();
            AddRow(grid, L.T("Pref.DefaultFolder"), Boxed(folderBox, 350), SmallButton(L.T("Pref.Browse"), (s, e) => BrowseFolder()));
            AddRow(grid, "", Hint(L.T("Pref.DefaultFolderHint")));

            // 定時備份（分鐘）
            var backupBox = MakeNumber(0, 1440, working.BackupMinutes, 1, 0);
            backupBox.ValueChanged += (s, e) => working.BackupMinutes = (int)backupBox.Value;
            AddRow(grid, L.T("Pref.Backup"), Boxed(backupBox, 100));
            AddRow(grid, "", Hint(L.T("Pref.BackupHint")));

            // 按鈕
            var ok = DialogButton(L.T("Common.OK"), DialogResult.OK);
            var cancel = DialogButton(L.T("Common.Cancel"), DialogResult.Cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.Add(grid);
            Controls.Add(ok);
            Controls.Add(cancel);
            var gs = grid.PreferredSize;
            ClientSize = new Size(gs.Width + 32, gs.Height + 16 + 60);
            cancel.Location = new Point(ClientSize.Width - 16 - cancel.Width, ClientSize.Height - 16 - cancel.Height);
            ok.Location = new Point(cancel.Left - 8 - ok.Width, cancel.Top);
            loading = false;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (DialogResult != DialogResult.OK) preview(original);   // 取消：還原預覽
            base.OnFormClosed(e);
        }

        void Preview() { if (!loading) preview(working); }

        void PickColor()
        {
            using (var dlg = new ColorDialog { Color = working.TextColor ?? DarkTheme.EditorText, FullOpen = true, AnyColor = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                working.TextColor = dlg.Color;
                UpdateColorButton();
                Preview();
            }
        }

        void UpdateColorButton()
        {
            var c = working.TextColor ?? DarkTheme.EditorText;
            colorButton.BackColor = c;
            colorButton.ForeColor = c.GetBrightness() > 0.5f ? Color.Black : Color.White;
            colorButton.Text = working.TextColor == null ? L.T("Pref.FollowTheme") : "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
        }

        void BrowseFolder()
        {
            string current;
            try { current = working.ResolvedDefaultFolder; } catch { current = AppSettings.AppDir; }
            using (var dlg = new FolderBrowserDialog { Description = L.T("Pref.BrowseTitle"), SelectedPath = Directory.Exists(current) ? current : AppSettings.AppDir })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string p = dlg.SelectedPath;
                // 在主程式資料夾底下就存成相對路徑，整個資料夾搬走也能用
                string app = AppSettings.AppDir.TrimEnd('\\') + "\\";
                if (p.StartsWith(app, StringComparison.OrdinalIgnoreCase)) p = p.Substring(app.Length);
                folderBox.Text = p.Length == 0 ? "." : p;
            }
        }

        void OpenThemesFolder()
        {
            try
            {
                Directory.CreateDirectory(ThemeManager.Dir);
                System.Diagnostics.Process.Start("explorer.exe", "\"" + ThemeManager.Dir + "\"");
            }
            catch { }
        }

        sealed class ThemeItem
        {
            public readonly string Id, Name;
            public ThemeItem(string id, string name) { Id = id; Name = name; }
            public override string ToString() => Name;
        }

        // ───────────── 版面小工具 ─────────────

        internal static void AddRow(TableLayoutPanel grid, string label, Control main, Control extra = null)
        {
            int row = grid.RowCount++;
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            // 標籤填滿整格並垂直置中，和右邊的輸入框對齊
            grid.Controls.Add(new Label
            {
                Text = label, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = DarkTheme.Text, Margin = new Padding(0, 4, 16, 4), MinimumSize = new Size(0, 28),
            }, 0, row);
            main.Margin = new Padding(0, 5, 8, 5);
            main.Anchor = AnchorStyles.Left;
            grid.Controls.Add(main, 1, row);
            if (extra != null) { extra.Anchor = AnchorStyles.Left; extra.Margin = new Padding(0, 5, 0, 5); grid.Controls.Add(extra, 2, row); }
        }

        internal static Control Row(params Control[] items)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), BackColor = DarkTheme.Panel };
            foreach (var c in items) { c.Margin = new Padding(0, 0, 6, 0); p.Controls.Add(c); }
            return p;
        }

        internal static Font UiFont(float size)
        {
            try { return new Font("Microsoft JhengHei UI", size); } catch { return new Font(SystemFonts.MessageBoxFont.FontFamily, size); }
        }

        internal static Label Hint(string text) => new Label
        {
            Text = text, AutoSize = true, MaximumSize = new Size(360, 0), ForeColor = DarkTheme.DimText,
            Font = UiFont(9f),
        };

        internal static NumericUpDown MakeNumber(decimal min, decimal max, decimal value, decimal step, int decimals) => new NumericUpDown
        {
            Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)), Increment = step, DecimalPlaces = decimals,
            Width = 90, BackColor = DarkTheme.InputBack, ForeColor = DarkTheme.Text, BorderStyle = System.Windows.Forms.BorderStyle.None,
        };

        /// <summary>
        /// 把輸入框放進一個 30 像素高、有邊框的底板裡，並把輸入框垂直置中。
        /// （WinForms 的 TextBox 本身無法讓文字垂直置中，所以用外框模擬。）
        /// </summary>
        internal static Control Boxed(Control inner, int width)
        {
            var host = new Panel { Width = width, Height = 30, BackColor = DarkTheme.InputBack };
            host.Controls.Add(inner);
            host.Layout += (s, e) =>
            {
                bool isNumber = inner is NumericUpDown;
                int left = isNumber ? 4 : 8;
                inner.Width = host.Width - left - (isNumber ? 2 : 8);
                inner.Location = new Point(left, Math.Max(0, (host.Height - inner.Height) / 2));
            };
            host.Paint += (s, e) =>
            {
                using (var pen = new Pen(inner.ContainsFocus ? DarkTheme.Accent : DarkTheme.Border))
                    e.Graphics.DrawRectangle(pen, 0, 0, host.Width - 1, host.Height - 1);
            };
            inner.Enter += (s, e) => host.Invalidate();
            inner.Leave += (s, e) => host.Invalidate();
            host.Click += (s, e) => inner.Focus();
            return host;
        }

        internal static Button SmallButton(string text, EventHandler onClick)
        {
            var b = new Button
            {
                Text = text, AutoSize = true, Height = 30, FlatStyle = FlatStyle.Flat,
                BackColor = DarkTheme.Hover, ForeColor = DarkTheme.Text,
            };
            b.FlatAppearance.BorderColor = DarkTheme.Border;
            b.Click += onClick;
            return b;
        }

        internal static Button DialogButton(string text, DialogResult result)
        {
            var b = new Button
            {
                Text = text, DialogResult = result, Size = new Size(96, 34), FlatStyle = FlatStyle.Flat,
                BackColor = DarkTheme.Hover, ForeColor = DarkTheme.Text, Margin = new Padding(6, 0, 0, 0),
            };
            b.FlatAppearance.BorderColor = DarkTheme.Border;
            return b;
        }
    }
}

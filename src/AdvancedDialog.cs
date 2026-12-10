using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using static LightNib.SettingsDialog;

namespace LightNib
{
    /// <summary>
    /// 進階設定視窗：比較少用的選項放這裡，讓「偏好設定」對新手保持簡單。
    /// 設定一樣存在 settings.ini。更新語系檔／主題檔的按鈕按下就立即執行（會先提醒備份）。
    /// </summary>
    internal sealed class AdvancedDialog : Form
    {
        readonly AppSettings working;

        /// <summary>這次有更新語系檔或主題檔，關閉後要詢問是否重新啟動。</summary>
        public bool FilesUpdated { get; private set; }
        public AppSettings Result => working;

        public AdvancedDialog(AppSettings current)
        {
            working = current.Clone();

            Text = L.T("Adv.Title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = DarkTheme.Panel;
            ForeColor = DarkTheme.Text;
            AutoScaleMode = AutoScaleMode.Font;
            Font = UiFont(10f);
            Padding = new Padding(12);

            var grid = new TableLayoutPanel
            {
                Location = new Point(16, 16), ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = DarkTheme.Panel,
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            // 雙擊選詞（從偏好設定移過來）
            var stopCharsBox = new TextBox
            {
                Width = 350, Text = working.WordStopChars, BorderStyle = System.Windows.Forms.BorderStyle.None,
                BackColor = DarkTheme.InputBack, ForeColor = DarkTheme.Text,
            };
            stopCharsBox.TextChanged += (s, e) => working.WordStopChars = stopCharsBox.Text;
            AddRow(grid, L.T("Pref.StopChars"), Boxed(stopCharsBox, 350),
                SmallButton(L.T("Pref.Default"), (s, e) => stopCharsBox.Text = AppSettings.DefaultWordStopChars));
            var splitBox = new CheckBox { Text = L.T("Pref.SplitCjk"), Checked = working.WordSplitCjkLatin, AutoSize = true, FlatStyle = FlatStyle.Flat };
            splitBox.CheckedChanged += (s, e) => working.WordSplitCjkLatin = splitBox.Checked;
            AddRow(grid, "", splitBox);
            AddRow(grid, "", Hint(L.T("Pref.StopCharsHint")));

            // 輸入：自動縮排
            var indentBox = new CheckBox { Text = L.T("Adv.AutoIndent"), Checked = working.AutoIndent, AutoSize = true, FlatStyle = FlatStyle.Flat };
            indentBox.CheckedChanged += (s, e) => working.AutoIndent = indentBox.Checked;
            AddRow(grid, L.T("Adv.Typing"), indentBox);

            // 自動成對
            var pairOn = new CheckBox { Text = L.T("Adv.AutoPairOn"), Checked = working.AutoPair, AutoSize = true, FlatStyle = FlatStyle.Flat };
            var pairBox = new TextBox
            {
                Width = 350, Text = working.AutoPairChars, BorderStyle = System.Windows.Forms.BorderStyle.None,
                BackColor = DarkTheme.InputBack, ForeColor = DarkTheme.Text,
            };
            pairOn.CheckedChanged += (s, e) => working.AutoPair = pairOn.Checked;
            pairBox.TextChanged += (s, e) => working.AutoPairChars = pairBox.Text;
            AddRow(grid, L.T("Adv.AutoPair"), pairOn);
            AddRow(grid, "", Boxed(pairBox, 350),
                SmallButton(L.T("Pref.Default"), (s, e) => pairBox.Text = AppSettings.DefaultAutoPairChars));
            AddRow(grid, "", Hint(L.T("Adv.AutoPairHint")));

            // 更新預設檔案
            var langBtn = SmallButton(L.T("Adv.UpdateLang"), (s, e) => UpdateFiles("Lang.", L.Dir, "Msg.ConfirmUpdateLang", true));
            var themeBtn = SmallButton(L.T("Adv.UpdateTheme"), (s, e) => UpdateFiles("Themes.", ThemeManager.Dir, "Msg.ConfirmUpdateTheme", true));
            // 小幫手：符號盒、Emoji 盒分開更新；詞語盒是使用者自己的資料，不在 exe 裡，不會被覆蓋。下次開啟小幫手就套用，不用重新啟動
            var symBtn = SmallButton(L.T("Adv.UpdateSymbols"), (s, e) => UpdateFiles(HelperData.ResourcePrefix, HelperData.Dir, "Msg.ConfirmUpdateHelpers", false, HelperData.FileName(HelperKind.Symbols)));
            var emojiBtn = SmallButton(L.T("Adv.UpdateEmoji"), (s, e) => UpdateFiles(HelperData.ResourcePrefix, HelperData.Dir, "Msg.ConfirmUpdateHelpers", false, HelperData.FileName(HelperKind.Emoji)));
            AddRow(grid, L.T("Adv.UpdateFiles"), Row(langBtn, themeBtn));
            AddRow(grid, "", Row(symBtn, emojiBtn));
            AddRow(grid, "", Hint(L.T("Adv.UpdateHint")));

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
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
        }

        /// <summary>
        /// 用 exe 內建的檔案覆蓋資料夾裡同名的檔案（資源名稱「前綴＋檔名」）。
        /// 只覆蓋內建的那幾個，使用者自己新增的檔案不動。覆蓋前先列出檔名、提醒備份。
        /// </summary>
        void UpdateFiles(string prefix, string dir, string confirmKey, bool needsRestart, string onlyFile = null)
        {
            var asm = Assembly.GetExecutingAssembly();
            var names = asm.GetManifestResourceNames()
                .Where(r => r.StartsWith(prefix, StringComparison.Ordinal) && r.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
                .Where(r => onlyFile == null || string.Equals(r.Substring(prefix.Length), onlyFile, StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r, StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count == 0) return;
            string list = string.Join("\n", names.Select(r => "  " + r.Substring(prefix.Length)));
            var answer = MessageBox.Show(this, L.F(confirmKey, Program.Version, names.Count, list), Text,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.OK) return;

            int done = 0;
            var failed = new List<string>();
            try { Directory.CreateDirectory(dir); } catch { }
            foreach (var r in names)
            {
                string file = r.Substring(prefix.Length);
                try
                {
                    using (var src = asm.GetManifestResourceStream(r))
                    using (var dst = File.Create(Path.Combine(dir, file)))
                        src.CopyTo(dst);
                    done++;
                }
                catch { failed.Add(file); }
            }
            if (done > 0 && needsRestart) FilesUpdated = true;
            string msg = L.F("Msg.UpdateDone", done);
            if (failed.Count > 0) msg += "\n\n" + L.F("Msg.UpdateFailed", string.Join("\n", failed.Select(f => "  " + f)));
            MessageBox.Show(this, msg, Text, MessageBoxButtons.OK, failed.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
    }
}

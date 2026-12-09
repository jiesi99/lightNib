using System;
using System.Drawing;
using System.Windows.Forms;

namespace LightNib
{
    /// <summary>暗色的輸入小視窗（詞語盤新增／修改詞語、分頁命名用）。多行模式可以輸入換行。</summary>
    internal sealed class InputDialog : Form
    {
        readonly TextBox box;

        InputDialog(string title, string label, string initial, bool multiline)
        {
            Text = title;
            FormBorderStyle = multiline ? FormBorderStyle.Sizable : FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = DarkTheme.Panel;
            ForeColor = DarkTheme.Text;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = multiline ? new Size(420, 240) : new Size(380, 112);
            if (multiline) MinimumSize = new Size(320, 200);

            var lbl = new Label { Text = label, AutoSize = true, Location = new Point(12, 14) };
            box = new TextBox
            {
                Text = (initial ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"),
                Location = new Point(12, 38), Width = ClientSize.Width - 24,
                Multiline = multiline, AcceptsReturn = multiline, WordWrap = true,
                ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
                BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle, BackColor = DarkTheme.InputBack, ForeColor = DarkTheme.Text,
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | (multiline ? AnchorStyles.Bottom : 0),
            };
            if (multiline) box.Height = ClientSize.Height - 38 - 50;
            var ok = MakeButton(L.T("Common.OK"), DialogResult.OK, new Point(ClientSize.Width - 174, ClientSize.Height - 38));
            var cancel = MakeButton(L.T("Common.Cancel"), DialogResult.Cancel, new Point(ClientSize.Width - 90, ClientSize.Height - 38));
            ok.Anchor = cancel.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            // 多行時 Enter 是換行，用 Ctrl+Enter 確定
            if (!multiline) AcceptButton = ok;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { lbl, box, ok, cancel });
            Shown += (s, e) => { box.Focus(); box.SelectAll(); };
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Enter)) { DialogResult = DialogResult.OK; Close(); return true; }
            if (keyData == (Keys.Control | Keys.A) && box.Focused) { box.SelectAll(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
        }

        static Button MakeButton(string text, DialogResult result, Point location)
        {
            var b = new Button
            {
                Text = text, DialogResult = result, Location = location, Size = new Size(78, 28),
                FlatStyle = FlatStyle.Flat, BackColor = DarkTheme.InputBack, ForeColor = DarkTheme.Text, UseVisualStyleBackColor = false,
            };
            b.FlatAppearance.BorderColor = DarkTheme.Border;
            b.FlatAppearance.MouseOverBackColor = DarkTheme.Hover;
            return b;
        }

        /// <summary>顯示輸入視窗；按取消傳回 null。多行的換行一律轉成 \n。</summary>
        public static string Ask(IWin32Window owner, string title, string label, string initial, bool multiline)
        {
            using (var d = new InputDialog(title, label, initial, multiline))
            {
                if (d.ShowDialog(owner) != DialogResult.OK) return null;
                string t = d.box.Text.Replace("\r\n", "\n").Replace("\r", "\n");
                return multiline ? t.TrimEnd('\n') : t.Trim();
            }
        }
    }
}

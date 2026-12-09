using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace LightNib
{
    /// <summary>暗色的「重新命名」小視窗。開啟時只選取主檔名，不含副檔名。</summary>
    internal sealed class RenameDialog : Form
    {
        readonly TextBox box;

        public string NewName => box.Text.Trim();

        public RenameDialog(string currentName)
        {
            Text = L.T("Rename.Title");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = DarkTheme.Panel;
            ForeColor = DarkTheme.Text;
            AutoScaleMode = AutoScaleMode.Font;
            ClientSize = new Size(380, 112);

            var label = new Label { Text = L.T("Rename.Label"), AutoSize = true, Location = new Point(12, 14) };
            box = new TextBox
            {
                Text = currentName, Location = new Point(12, 38), Width = 356,
                BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle, BackColor = DarkTheme.InputBack, ForeColor = DarkTheme.Text,
            };
            var ok = MakeButton(L.T("Common.OK"), DialogResult.OK, new Point(206, 74));
            var cancel = MakeButton(L.T("Common.Cancel"), DialogResult.Cancel, new Point(290, 74));
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { label, box, ok, cancel });

            Shown += (s, e) =>
            {
                int dot = currentName.LastIndexOf('.');
                box.Focus();
                box.Select(0, dot > 0 ? dot : currentName.Length);
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (DialogResult == DialogResult.OK)
            {
                string n = NewName;
                if (n.Length == 0 || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || n.Trim('.').Length == 0)
                {
                    MessageBox.Show(this, L.T("Rename.Invalid"), L.T("Rename.Title"),
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    e.Cancel = true;
                    box.Focus();
                    return;
                }
            }
            base.OnFormClosing(e);
        }

        static Button MakeButton(string text, DialogResult result, Point at)
        {
            var b = new Button
            {
                Text = text, DialogResult = result, Location = at, Size = new Size(78, 28),
                FlatStyle = FlatStyle.Flat, BackColor = DarkTheme.Hover, ForeColor = DarkTheme.Text,
            };
            b.FlatAppearance.BorderColor = DarkTheme.Border;
            return b;
        }
    }
}

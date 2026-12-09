using System;
using System.Drawing;
using System.Windows.Forms;

namespace LightNib
{
    /// <summary>「設置 → 關於 LightNib」彈窗：圖示、版號、授權、GitHub 與 Ko-fi 贊助連結。</summary>
    internal sealed class AboutDialog : Form
    {
        public const string GitHubUrl = "https://github.com/jiesi99/lightNib";
        readonly Bitmap logo;

        public AboutDialog()
        {
            string face = HelpDialog.UiFace;
            Text = L.Plain("Menu.About");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            BackColor = DarkTheme.Back;
            ForeColor = DarkTheme.Text;
            ClientSize = new Size(460, 470);
            KeyPreview = true;

            logo = LoadLogo();
            var pic = new PictureBox
            {
                Image = logo, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(96, 96),
                Location = new Point((ClientSize.Width - 96) / 2, 24), BackColor = Color.Transparent,
            };
            Controls.Add(pic);

            int y = 132;
            y = AddLabel(L.T("Help.Title"), new Font(face, 16f, FontStyle.Bold), DarkTheme.TitleText, y) + 2;
            y = AddLabel(L.F("About.Version", Program.Version), new Font(face, 10f), DarkTheme.DimText, y) + 10;
            y = AddLabel(L.T("About.Desc"), new Font(face, 10f), DarkTheme.Text, y) + 14;
            y = AddLabel(L.T("About.License"), new Font(face, 9.5f), DarkTheme.DimText, y) + 4;

            var gh = new LinkLabel
            {
                Text = "GitHub: github.com/jiesi99/lightNib", AutoSize = false, TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font(face, 9.5f), Location = new Point(20, y), Size = new Size(ClientSize.Width - 40, 22),
                LinkColor = DarkTheme.ActiveText, ActiveLinkColor = DarkTheme.ActiveText, VisitedLinkColor = DarkTheme.ActiveText,
                LinkBehavior = LinkBehavior.HoverUnderline, BackColor = Color.Transparent,
            };
            gh.LinkClicked += (s, e) => OpenUrl(GitHubUrl);
            Controls.Add(gh);
            y += 30;
            AddLabel(L.T("About.SupportText"), new Font(face, 9.5f), DarkTheme.Text, y);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = DarkTheme.Panel, Padding = new Padding(20, 12, 20, 12) };
            var close = new Button
            {
                Text = L.T("Toolbar.Close"), Dock = DockStyle.Right, Width = 96, FlatStyle = FlatStyle.Flat,
                BackColor = DarkTheme.Panel, ForeColor = DarkTheme.Text, DialogResult = DialogResult.OK, Cursor = Cursors.Hand,
                Font = new Font(face, 10f),
            };
            close.FlatAppearance.BorderColor = DarkTheme.Border;
            close.FlatAppearance.MouseOverBackColor = DarkTheme.Hover;
            bottom.Controls.Add(close);
            bottom.Controls.Add(HelpDialog.MakeSupportButton(this, face));
            AcceptButton = close;
            CancelButton = close;
            Controls.Add(bottom);
            Shown += (s, e) => close.Focus();
        }

        int AddLabel(string text, Font font, Color color, int y)
        {
            int w = ClientSize.Width - 40;
            var size = TextRenderer.MeasureText(text, font, new Size(w, 0), TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
            var lbl = new Label
            {
                Text = text, Font = font, ForeColor = color, BackColor = Color.Transparent, AutoSize = false,
                TextAlign = ContentAlignment.TopCenter, Location = new Point(20, y), Size = new Size(w, size.Height + 2),
            };
            Controls.Add(lbl);
            return y + lbl.Height;
        }

        static Bitmap LoadLogo()
        {
            try
            {
                using (var st = typeof(AboutDialog).Assembly.GetManifestResourceStream("AppIcon.ico"))
                using (var ico = new Icon(st, new Size(256, 256)))
                    return ico.ToBitmap();
            }
            catch
            {
                try { using (var ico = Icon.ExtractAssociatedIcon(Application.ExecutablePath)) return ico.ToBitmap(); }
                catch { return null; }
            }
        }

        internal static void OpenUrl(string url)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch
            {
                try { Clipboard.SetText(url); } catch { }
                MessageBox.Show(L.F("Help.SupportFail", url), "LightNib", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) logo?.Dispose();
            base.Dispose(disposing);
        }
    }
}

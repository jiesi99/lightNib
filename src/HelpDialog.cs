using System;
using System.Drawing;
using System.Windows.Forms;

namespace LightNib
{
    /// <summary>「設置 → 使用說明」彈窗：給一般使用者看的操作說明，暗色、可捲動、可調整大小。</summary>
    internal sealed class HelpDialog : Form
    {
        readonly RichTextBox box;
        // 依介面語言挑適合的系統字型（繁中用正黑體，日文、韓文、簡中各用自己的字型）
        static readonly string uiFace = FontFor(L.CurrentCode);
        readonly Font bodyFont = new Font(uiFace, 10.5f);
        readonly Font headFont = new Font(uiFace, 13f, FontStyle.Bold);
        readonly Font titleFont = new Font(uiFace, 17f, FontStyle.Bold);
        readonly Font keyFont = new Font(uiFace, 10.5f, FontStyle.Bold);

        static string FontFor(string code)
        {
            switch ((code ?? "").ToLowerInvariant())
            {
                case "zh-cn": return "Microsoft YaHei UI";
                case "ja": return "Yu Gothic UI";
                case "ko": return "Malgun Gothic";
                case "zh-tw": return "Microsoft JhengHei UI";
                default: return code != null && code.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "Microsoft JhengHei UI" : "Segoe UI";
            }
        }

        public HelpDialog()
        {
            Text = L.Plain("Menu.Help");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            BackColor = DarkTheme.Back;
            ForeColor = DarkTheme.Text;
            ClientSize = new Size(720, 640);
            MinimumSize = new Size(480, 400);
            KeyPreview = true;

            box = new RichTextBox
            {
                Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = System.Windows.Forms.BorderStyle.None,
                BackColor = DarkTheme.Back, ForeColor = DarkTheme.Text, Font = bodyFont,
                DetectUrls = false, ShortcutsEnabled = true, Cursor = Cursors.Arrow, TabStop = false,
            };
            var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(28, 20, 12, 12), BackColor = DarkTheme.Back };
            host.Controls.Add(box);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = DarkTheme.Panel, Padding = new Padding(0, 12, 20, 12) };
            var close = new Button
            {
                Text = L.T("Toolbar.Close"), Dock = DockStyle.Right, Width = 96, FlatStyle = FlatStyle.Flat,
                BackColor = DarkTheme.Panel, ForeColor = DarkTheme.Text, DialogResult = DialogResult.OK, Cursor = Cursors.Hand,
                Font = new Font(uiFace, 10f),
            };
            close.FlatAppearance.BorderColor = DarkTheme.Border;
            close.FlatAppearance.MouseOverBackColor = DarkTheme.Hover;
            bottom.Controls.Add(close);

            // 贊助按鈕：放在左下角，只在使用說明裡出現，不主動跳出
            var support = new Button
            {
                Text = L.T("Help.SupportButton"), Dock = DockStyle.Left, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(10, 0, 10, 0),
                FlatStyle = FlatStyle.Flat, BackColor = DarkTheme.Panel, ForeColor = KofiColor,
                Cursor = Cursors.Hand, Font = new Font(uiFace, 10f, FontStyle.Bold), TabStop = true,
            };
            support.FlatAppearance.BorderColor = KofiColor;
            support.FlatAppearance.MouseOverBackColor = DarkTheme.Hover;
            support.Click += (s, e) => OpenSupportPage(this);
            new ToolTip().SetToolTip(support, L.T("Help.SupportTip"));
            bottom.Padding = new Padding(20, 12, 20, 12);
            bottom.Controls.Add(support);
            AcceptButton = close;
            CancelButton = close;

            Controls.Add(host);
            Controls.Add(bottom);

            Fill();
            box.SelectionStart = 0;
            box.ScrollToCaret();
            Shown += (s, e) => close.Focus();
            DarkTheme.ApplyControl(box);
        }

        public const string SupportUrl = "https://ko-fi.com/lightnib";
        static readonly Color KofiColor = Color.FromArgb(0xFF, 0x5E, 0x5B);

        /// <summary>用預設瀏覽器開啟 Ko-fi 贊助頁；打不開就顯示網址讓使用者自己複製。</summary>
        public static void OpenSupportPage(IWin32Window owner)
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SupportUrl) { UseShellExecute = true });
            }
            catch
            {
                try { Clipboard.SetText(SupportUrl); } catch { }
                MessageBox.Show(owner, L.F("Help.SupportFail", SupportUrl), "LightNib", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyTitleBar(Handle);
        }

        // ───────────── 內容 ─────────────

        void Fill()
        {
            Title(L.T("Help.Title") + " " + Program.Version);
            Para(L.T("Help.Intro"));

            Head(L.T("Help.H1"));
            Bullet(L.T("Help.Start1"));
            Bullet(L.T("Help.Start2"));
            Bullet(L.T("Help.Start3"));
            Bullet(L.T("Help.Start4"));

            Head(L.T("Help.H2"));
            Key("Ctrl+O", L.T("Help.Open"));
            Key("Ctrl+S", L.T("Help.Save"));
            Key("Ctrl+Shift+S", L.T("Help.SaveAs"));
            Key("Ctrl+Alt+S", L.T("Help.SaveAll"));
            Para(L.T("Help.CloseAsk"));

            Head(L.T("Help.H3"));
            Bullet(L.T("Help.Multi1"));
            Key("Ctrl+Tab", L.T("Help.CtrlTab"));
            Key("Ctrl+W", L.T("Help.CtrlW"));
            Key("F2", L.T("Help.F2"));
            Bullet(L.T("Help.Restore"));
            Bullet(L.T("Help.SingleInstance"));

            Head(L.T("Help.H4"));
            Key("Ctrl+B", L.T("Help.CtrlB"));
            Para(L.T("Help.TabsIntro"));
            Bullet(L.T("Help.TabOpen"));
            Bullet(L.T("Help.TabFolder"));
            Bullet(L.T("Help.TabRecent"));
            Bullet(L.T("Help.TabBookmarks"));
            Bullet(L.T("Help.DragSort"));

            Head(L.T("Help.H5"));
            Key("Ctrl+F2", L.T("Help.CtrlF2"));

            Head(L.T("Help.H6"));
            Key("Ctrl+F", L.T("Help.CtrlF"));
            Key("Ctrl+H", L.T("Help.CtrlH"));
            Key(L.T("Help.EnterKeys"), L.T("Help.EnterDesc"));
            Key(L.T("Help.AaKey"), L.T("Help.AaDesc"));
            Key("Esc", L.T("Help.Esc"));
            Para(L.T("Help.UndoAll"));

            Head(L.T("Help.H7"));
            Bullet(L.T("Help.Sel1"));
            Bullet(L.T("Help.Sel2"));
            Bullet(L.T("Help.Sel3"));
            Key("Alt+↑ / Alt+↓", L.T("Help.MoveLine"));
            Key("Shift+Alt+↑ / ↓", L.T("Help.CopyLine"));
            Key(L.T("Help.AltSelKey"), L.T("Help.AltSel"));
            Key(L.T("Help.CtrlHoldKey"), L.T("Help.CtrlHold"));
            Key("Enter", L.T("Help.AutoIndent"));

            Head(L.T("Help.H8"));
            Key("Ctrl+,", L.T("Help.Prefs"));
            Bullet(L.T("Help.Advanced"));
            Bullet(L.T("Help.UpdateFiles"));
            Key("Alt+Z", L.T("Help.AltZ"));
            Key(L.T("Menu.ZoomWheel"), L.T("Help.Zoom"));
            Para(L.T("Help.EditIni"));

            Head(L.T("Help.H9"));
            Para(L.T("Help.Theme1"));
            Bullet(L.T("Help.Theme2"));
            Bullet(L.T("Help.Theme3"));
            Bullet(L.T("Help.Theme4"));

            Head(L.T("Help.H10"));
            Para(L.T("Help.Lang1"));
            Bullet(L.T("Help.Lang2"));

            Head(L.T("Help.H11"));
            Para(L.T("Help.Encoding"));

            Head(L.T("Help.H12"));
            Para(L.T("Help.Backup1"));
            Bullet(L.T("Help.Backup2"));
            Bullet(L.T("Help.Backup3"));
            Bullet(L.T("Help.External"));
            Bullet(L.T("Help.MaxSize"));

            Head(L.T("Help.H13"));
            Key("Ctrl+N", L.Plain("Menu.New"));
            Key("Ctrl+O / Ctrl+S", L.T("Help.KOpenSave"));
            Key("Ctrl+W", L.Plain("Menu.Close"));
            Key("Ctrl+Tab", L.Plain("Menu.SwitchPrev"));
            Key("Ctrl+F / Ctrl+H", L.T("Help.KFindReplace"));
            Key("Ctrl+F2", L.Plain("Menu.ToggleBookmark"));
            Key("F2", L.Plain("Menu.Rename"));
            Key("Ctrl+B", L.Plain("Menu.Sidebar"));
            Key("Alt+Z", L.Plain("Menu.WordWrap"));
            Key("Alt+↑ / Alt+↓", L.Plain("Menu.MoveLineUp") + " / " + L.Plain("Menu.MoveLineDown"));
            Key("Shift+Alt+↑ / ↓", L.Plain("Menu.CopyLineUp") + " / " + L.Plain("Menu.CopyLineDown"));
            Key("Ctrl+Z / Ctrl+Y", L.T("Help.KUndoRedo"));
            Key("Ctrl+,", L.Plain("Menu.Preferences"));
            Key("F1", L.T("Help.KHelp"));

            Head(L.T("Help.H14"));
            Para(L.T("Help.Support1"));
            Para(L.T("Help.Support2"));
        }

        void Title(string s) => Append(s + "\n", titleFont, DarkTheme.TitleText, 0, 6);
        void Head(string s) => Append("\n" + s + "\n", headFont, DarkTheme.ActiveText, 0, 4);
        void Para(string s) => Append(s + "\n", bodyFont, DarkTheme.Text, 0, 4);
        void Bullet(string s) => Append("•  " + s + "\n", bodyFont, DarkTheme.Text, 14, 3, hanging: 16);

        void Key(string keys, string desc)
        {
            int start = box.TextLength;
            box.SelectionStart = start;
            box.SelectionIndent = 14;
            box.SelectionHangingIndent = 0;
            box.SelectionFont = keyFont;
            box.SelectionColor = DarkTheme.FolderText;
            box.AppendText(keys);
            box.SelectionFont = bodyFont;
            box.SelectionColor = DarkTheme.Text;
            box.AppendText((uiFace == "Segoe UI" ? "   " : "　") + desc + "\n");
        }

        void Append(string s, Font f, Color c, int indent, int spaceAfter, int hanging = 0)
        {
            box.SelectionStart = box.TextLength;
            box.SelectionIndent = indent;
            box.SelectionHangingIndent = hanging;
            box.SelectionFont = f;
            box.SelectionColor = c;
            box.AppendText(s);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { bodyFont.Dispose(); headFont.Dispose(); titleFont.Dispose(); keyFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}

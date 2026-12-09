using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ScintillaNET;

namespace LightNib
{
    /// <summary>
    /// 編輯區上方的搜尋／取代列（不跳視窗）。Ctrl+F 搜尋、Ctrl+H 取代，Enter 下一個、Shift+Enter 上一個、Esc 關閉。
    /// 所有符合的文字會標示出來，右側顯示「第幾個／共幾個」。
    /// </summary>
    internal sealed class FindBar : Panel
    {
        const int MaxHighlights = 10000;

        readonly PlainEditor editor;
        readonly TextBox findBox, replaceBox;
        readonly Control findHost, replaceHost;
        bool hoverCase;
        readonly Label countLabel;
        readonly CheckBox matchCase;
        readonly Panel replaceRow;
        readonly Timer refreshTimer = new Timer { Interval = 250 };
        readonly List<int> matches = new List<int>();
        readonly List<int> matchEnds = new List<int>();
        static Color MarkColor => Color.FromArgb(85, DarkTheme.FindMark);
        bool tooMany;

        public FindBar(PlainEditor editor)
        {
            this.editor = editor;
            BackColor = DarkTheme.Panel;
            Padding = new Padding(8, 4, 8, 4);
            Visible = false;

            // 搜尋標記自己畫：不加框，高度跟游標一樣只到字高（Scintilla 的標記會佔滿含行距的整行）
            editor.AfterPaint += DrawHighlights;

            // 第一列：搜尋
            var findRow = MakeRow();
            findBox = MakeTextBox(L.T("Find.Placeholder"));
            findHost = null;
            var prev = MakeButton("↑", L.T("Find.PrevTip"), (s, e) => FindNext(false));
            var next = MakeButton("↓", L.T("Find.NextTip"), (s, e) => FindNext(true));
            // 區分大小寫：按鈕式切換，開啟時藍底白字、關閉時暗灰字，一眼就看得出來
            matchCase = new CheckBox
            {
                Appearance = Appearance.Button, Text = "", Width = 34, Height = 28, FlatStyle = FlatStyle.Flat,
                Margin = new Padding(6, 2, 0, 2), TabStop = false,
                Cursor = Cursors.Hand, Font = new Font("Segoe UI", 10f, FontStyle.Regular),
            };
            matchCase.Paint += PaintMatchCase;
            matchCase.MouseEnter += (s, e) => { hoverCase = true; matchCase.Invalidate(); };
            matchCase.MouseLeave += (s, e) => { hoverCase = false; matchCase.Invalidate(); };
            new ToolTip().SetToolTip(matchCase, L.T("Find.MatchCase"));
            matchCase.CheckedChanged += (s, e) => { matchCase.Invalidate(); RefreshMatches(); };
            // 「第幾個／共幾個」放在搜尋框裡面的右側
            countLabel = new Label
            {
                AutoSize = false, Width = 92, ForeColor = DarkTheme.DimText, BackColor = DarkTheme.InputBack,
                TextAlign = ContentAlignment.MiddleRight, Cursor = Cursors.IBeam,
            };
            countLabel.Click += (s, e) => findBox.Focus();
            var close = MakeButton("✕", L.T("Find.CloseTip"), (s, e) => Close());
            findHost = Boxed(findBox, countLabel);
            findRow.Controls.AddRange(new Control[] { findHost, prev, next, matchCase });

            // 第二列：取代
            replaceRow = MakeRow();
            replaceBox = MakeTextBox(L.T("Find.ReplacePlaceholder"));
            replaceHost = Boxed(replaceBox, null);
            var replaceOne = MakeButton(L.T("Find.Replace"), L.T("Find.ReplaceTip"), (s, e) => ReplaceOne(), wide: true);
            var replaceAll = MakeButton(L.T("Find.ReplaceAll"), L.T("Find.ReplaceAllTip"), (s, e) => ReplaceAll(), wide: true);
            ((FlowLayoutPanel)replaceRow).Controls.AddRange(new Control[] { replaceHost, replaceOne, replaceAll });

            var closeHost = new Panel { Dock = DockStyle.Right, Width = 32, BackColor = BackColor, Padding = new Padding(4, 2, 0, 0) };
            close.Dock = DockStyle.Top;
            closeHost.Controls.Add(close);

            // 搜尋／取代靠右，緊貼關閉鈕
            var rows = new Panel { Dock = DockStyle.Right, Width = Math.Max(462, 306 + replaceOne.Width + replaceAll.Width + 4), BackColor = BackColor };
            rows.Controls.Add(replaceRow);
            rows.Controls.Add(findRow);

            Controls.Add(rows);
            Controls.Add(closeHost);

            findBox.TextChanged += (s, e) => RefreshMatches();
            findBox.KeyDown += OnBoxKeyDown;
            replaceBox.KeyDown += OnBoxKeyDown;

            refreshTimer.Tick += (s, e) => { refreshTimer.Stop(); if (Visible) RefreshMatches(); };
            editor.TextChanged += (s, e) =>
            {
                if (!Visible) return;
                if (matches.Count > 0) { matches.Clear(); matchEnds.Clear(); editor.Invalidate(); }   // 位置已變，先拿掉舊標記
                refreshTimer.Stop(); refreshTimer.Start();
            };
            editor.UpdateUI += (s, e) => { if (Visible && (e.Change & UpdateChange.Selection) != 0) UpdateCount(); };
        }

        public bool ReplaceMode => replaceRow.Visible;

        /// <summary>開啟搜尋列；有選取文字（單行）就拿來當搜尋字串。</summary>
        public void Open(bool replace)
        {
            string sel = editor.SelectedText;
            if (!string.IsNullOrEmpty(sel) && sel.IndexOf('\n') < 0 && sel.IndexOf('\r') < 0 && sel.Length < 200)
                findBox.Text = sel;
            replaceRow.Visible = replace;
            Height = replace ? 72 : 40;
            Visible = true;
            RefreshMatches();
            if (replace && findBox.TextLength > 0 && !string.IsNullOrEmpty(sel)) { replaceBox.Focus(); replaceBox.SelectAll(); }
            else { findBox.Focus(); findBox.SelectAll(); }
        }

        public void Close()
        {
            Visible = false;
            refreshTimer.Stop();
            ClearHighlights();
            editor.Focus();
        }

        /// <summary>切換到另一個檔案後重新標示。</summary>
        public void OnDocumentChanged()
        {
            if (Visible) RefreshMatches();
            else ClearHighlights();   // 標示存在各檔案裡，關閉搜尋列後切過來的檔案也要清掉
        }

        public void FindNext(bool forward)
        {
            string text = findBox.Text;
            if (text.Length == 0) { if (!Visible) Open(false); return; }
            editor.SearchFlags = matchCase.Checked ? SearchFlags.MatchCase : SearchFlags.None;

            int len = editor.TextLength;
            int pos = Search(text, forward ? editor.SelectionEnd : editor.SelectionStart, forward ? len : 0);
            if (pos < 0) pos = Search(text, forward ? 0 : len, forward ? len : 0);   // 從頭（或從尾）再找一次
            if (pos < 0) { System.Media.SystemSounds.Beep.Play(); UpdateCount(); return; }

            editor.SetSelection(editor.TargetEnd, editor.TargetStart);
            editor.ScrollRange(editor.TargetStart, editor.TargetEnd);
            UpdateCount();
        }

        int Search(string text, int start, int end)
        {
            editor.TargetStart = start;
            editor.TargetEnd = end;
            return editor.SearchInTarget(text);
        }

        void ReplaceOne()
        {
            string text = findBox.Text;
            if (text.Length == 0) return;
            if (SelectionIsMatch(text))
            {
                editor.ReplaceSelection(replaceBox.Text);
            }
            FindNext(true);
            RefreshMatches();
        }

        void ReplaceAll()
        {
            string text = findBox.Text;
            if (text.Length == 0) return;
            editor.SearchFlags = matchCase.Checked ? SearchFlags.MatchCase : SearchFlags.None;
            string rep = replaceBox.Text;
            int count = 0, pos = 0;
            editor.BeginUndoAction();
            try
            {
                while (true)
                {
                    editor.TargetStart = pos;
                    editor.TargetEnd = editor.TextLength;
                    if (editor.SearchInTarget(text) < 0) break;
                    editor.ReplaceTarget(rep);
                    pos = editor.TargetEnd;
                    count++;
                }
            }
            finally { editor.EndUndoAction(); }
            RefreshMatches();
            countLabel.Text = count == 0 ? L.T("Find.NotFound") : L.F("Find.Replaced", count);
        }

        bool SelectionIsMatch(string text)
        {
            int s = editor.SelectionStart, e = editor.SelectionEnd;
            if (e - s != text.Length) return false;
            var sel = editor.SelectedText;
            return matchCase.Checked ? sel == text : string.Equals(sel, text, StringComparison.CurrentCultureIgnoreCase);
        }

        void RefreshMatches()
        {
            ClearHighlights();
            matches.Clear();
            tooMany = false;
            string text = findBox.Text;
            if (!Visible || text.Length == 0) { countLabel.Text = ""; SetFindBack(DarkTheme.InputBack); return; }

            editor.SearchFlags = matchCase.Checked ? SearchFlags.MatchCase : SearchFlags.None;
            int pos = 0, len = editor.TextLength;
            while (pos <= len)
            {
                editor.TargetStart = pos;
                editor.TargetEnd = len;
                int at = editor.SearchInTarget(text);
                if (at < 0) break;
                int end = editor.TargetEnd;
                matches.Add(at);
                matchEnds.Add(end);
                if (matches.Count >= MaxHighlights) { tooMany = true; break; }
                pos = end > at ? end : at + 1;
            }
            SetFindBack(matches.Count == 0 ? DarkTheme.FindNoMatch : DarkTheme.InputBack);
            UpdateCount();
            editor.Invalidate();
        }

        void UpdateCount()
        {
            if (!Visible) return;
            if (findBox.TextLength == 0) { countLabel.Text = ""; return; }
            if (matches.Count == 0) { countLabel.Text = L.T("Find.NotFound"); return; }
            int idx = matches.BinarySearch(editor.SelectionStart);
            string total = matches.Count + (tooMany ? "+" : "");
            countLabel.Text = idx >= 0 && editor.SelectionEnd > editor.SelectionStart
                ? L.F("Find.Position", idx + 1, total)
                : L.F("Find.Total", total);
        }

        void ClearHighlights()
        {
            if (matches.Count == 0) return;
            matches.Clear();
            matchEnds.Clear();
            if (editor.IsHandleCreated) editor.Invalidate();
        }

        /// <summary>只畫畫面上看得到的符合文字，而且只畫在這次重畫的範圍內。</summary>
        void DrawHighlights()
        {
            if (!Visible) return;
            editor.DrawRanges(matches, matchEnds, MarkColor);
        }

        void OnBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                if (sender == replaceBox && !e.Shift) ReplaceOne();
                else FindNext(!e.Shift);
                e.Handled = e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape)
            {
                Close();
                e.Handled = e.SuppressKeyPress = true;
            }
        }

        // ───────────── 外觀 ─────────────

        void SetFindBack(Color c)
        {
            if (findBox.BackColor == c) return;
            findBox.BackColor = c;
            findHost.BackColor = c;
            countLabel.BackColor = c;
        }

        /// <summary>「Aa」切換鈕整個自己畫：開啟時藍底白字藍框，關閉時暗灰字。</summary>
        void PaintMatchCase(object sender, PaintEventArgs e)
        {
            bool on = matchCase.Checked;
            var rc = matchCase.ClientRectangle;
            Color back = on ? DarkTheme.ToggleOn : hoverCase ? DarkTheme.Hover : DarkTheme.Panel;
            using (var br = new SolidBrush(back)) e.Graphics.FillRectangle(br, rc);
            using (var pen = new Pen(on ? DarkTheme.Accent : DarkTheme.Border))
                e.Graphics.DrawRectangle(pen, 0, 0, rc.Width - 1, rc.Height - 1);
            TextRenderer.DrawText(e.Graphics, "Aa", matchCase.Font, rc, on ? DarkTheme.ToggleOnText : DarkTheme.DimText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        /// <summary>TextBox 本身無法垂直置中，所以去掉邊框放進自己畫框的面板，再把它放在面板正中間。</summary>
        static Control Boxed(TextBox inner, Label right)
        {
            var host = new Panel { Width = 300, Height = 28, BackColor = DarkTheme.InputBack, Margin = new Padding(0, 2, 4, 2), Cursor = Cursors.IBeam };
            host.Controls.Add(inner);
            if (right != null) host.Controls.Add(right);
            host.Layout += (s, e) =>
            {
                int rw = right != null ? right.Width + 4 : 0;
                inner.Width = host.Width - 16 - rw;
                // 中文字型上方留白較多，往下多挪 2 像素看起來才置中
                inner.Location = new Point(8, Math.Max(0, (host.Height - inner.Height) / 2 + 2));
                if (right != null) right.Bounds = new Rectangle(host.Width - 1 - rw, 1, right.Width, host.Height - 2);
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

        static FlowLayoutPanel MakeRow() => new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 32, WrapContents = false, BackColor = DarkTheme.Panel,
            Margin = new Padding(0), Padding = new Padding(0),
        };

        static TextBox MakeTextBox(string placeholder)
        {
            var t = new TextBox
            {
                BorderStyle = System.Windows.Forms.BorderStyle.None, BackColor = DarkTheme.InputBack,
                ForeColor = DarkTheme.Text,
            };
            SetCue(t, placeholder);
            return t;
        }

        static Button MakeButton(string text, string tip, EventHandler onClick, bool wide = false)
        {
            var b = new Button
            {
                Text = text, Width = wide ? 76 : 28, Height = 28, FlatStyle = FlatStyle.Flat,
                BackColor = DarkTheme.Panel, ForeColor = DarkTheme.Text, Margin = new Padding(0, 2, 2, 2),
                TabStop = false, Cursor = Cursors.Hand,
            };
            // 外語的按鈕文字可能比較長：依文字寬度加寬
            if (wide) b.Width = Math.Max(76, TextRenderer.MeasureText(text, b.Font).Width + 18);
            b.FlatAppearance.BorderColor = DarkTheme.Border;
            b.FlatAppearance.MouseOverBackColor = DarkTheme.Hover;
            b.Click += onClick;
            new ToolTip().SetToolTip(b, tip);
            return b;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        static void SetCue(TextBox t, string text)
        {
            t.HandleCreated += (s, e) => SendMessage(t.Handle, 0x1501 /* EM_SETCUEBANNER */, (IntPtr)1, text);
        }
    }
}

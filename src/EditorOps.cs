using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ScintillaNET;

namespace LightNib
{
    /// <summary>仿 VS Code 的行操作：複製本行、移動本行。</summary>
    internal static class LineOps
    {
        /// <summary>
        /// 複製目前這一行（有選取時複製選取範圍涵蓋的所有行）。
        /// 往上：原本的游標留在上面那份；往下：游標跟到下面那份。
        /// </summary>
        public static void Duplicate(Scintilla ed, bool down)
        {
            int anchor = ed.AnchorPosition, caret = ed.CurrentPosition;
            int selStart = Math.Min(anchor, caret), selEnd = Math.Max(anchor, caret);
            int l1 = ed.LineFromPosition(selStart), l2 = ed.LineFromPosition(selEnd);
            // 選取停在下一行的行首時，不算那一行
            if (l2 > l1 && selEnd == ed.Lines[l2].Position) l2--;
            int start = ed.Lines[l1].Position;
            int end = ed.Lines[l2].EndPosition;   // 含換行
            string block = ed.GetTextRange(start, end - start);
            string insert = block.EndsWith("\n") || block.EndsWith("\r") ? block : EolText(ed) + block;

            ed.BeginUndoAction();
            try
            {
                ed.InsertText(end, insert);   // 複本放在下面，原本那幾行的位置不變
                if (down) ed.SetSelection(caret + insert.Length, anchor + insert.Length);
                else ed.SetSelection(caret, anchor);
            }
            finally { ed.EndUndoAction(); }
            ed.ScrollCaret();
        }

        /// <summary>把目前這一行（或選取涵蓋的所有行）往上／下移一行。</summary>
        public static void Move(Scintilla ed, bool down)
        {
            ed.ExecuteCmd(down ? Command.MoveSelectedLinesDown : Command.MoveSelectedLinesUp);
            ed.ScrollCaret();
        }

        /// <summary>
        /// 按 Enter 之後呼叫：新的一行開頭補上和上一行相同的空白（空格、Tab、全形空白）。
        /// 多重選取時每個游標都補。
        /// </summary>
        public static void AutoIndent(Scintilla ed)
        {
            int n = ed.Selections.Count;
            for (int i = 0; i < n; i++)
            {
                var sel = ed.Selections[i];
                int caret = sel.Caret;
                if (sel.Anchor != caret) continue;
                int line = ed.LineFromPosition(caret);
                if (line == 0 || caret != ed.Lines[line].Position) continue;   // 只處理剛換出來的新行行首
                string prev = ed.Lines[line - 1].Text;
                int k = 0;
                while (k < prev.Length && (prev[k] == ' ' || prev[k] == '\t' || prev[k] == '　')) k++;
                if (k == 0) continue;
                string indent = prev.Substring(0, k);
                ed.InsertText(caret, indent);
                sel.Caret = caret + indent.Length;
                sel.Anchor = caret + indent.Length;
            }
            ed.ChooseCaretX();
        }

        static string EolText(Scintilla ed)
        {
            switch (ed.EolMode)
            {
                case ScintillaNET.Eol.Lf: return "\n";
                case ScintillaNET.Eol.Cr: return "\r";
                default: return "\r\n";
            }
        }
    }

    /// <summary>
    /// 選取文字後按住 Ctrl：把文件中其他相同的字串標示出來，放開 Ctrl 才消失。
    /// 用 Scintilla 的指示器（indicator）由編輯元件自己畫，重畫時不會閃爍或消失。
    /// </summary>
    internal sealed class OccurrenceMarker
    {
        const int MaxMarks = 10000;
        const int MaxLength = 500;
        const int Indicator = 8;   // 8 以後是留給程式自己用的指示器

        readonly PlainEditor editor;
        bool held, marked;
        string word;

        public OccurrenceMarker(PlainEditor editor)
        {
            this.editor = editor;
            ApplyColor();
            editor.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.ControlKey && !held) { held = true; Refresh(); }
            };
            editor.KeyUp += (s, e) => { if (e.KeyCode == Keys.ControlKey) Release(); };
            editor.LostFocus += (s, e) => Release();
            editor.TextChanged += (s, e) => { if (marked) { Clear(); word = null; } };
            // 按住 Ctrl 時換了選取（例如 Ctrl+方向鍵、Ctrl+點選），重新標示
            editor.UpdateUI += (s, e) => { if (held && (e.Change & UpdateChange.Selection) != 0) Refresh(); };
        }

        /// <summary>設定標示的顏色（跟搜尋標記同色、半透明）。</summary>
        public void ApplyColor()
        {
            var ind = editor.Indicators[Indicator];
            ind.Style = IndicatorStyle.FullBox;
            ind.ForeColor = DarkTheme.FindMark;
            ind.Alpha = 85;
            ind.OutlineAlpha = 85;
            ind.Under = false;
        }

        void Release()
        {
            held = false;
            word = null;
            Clear();
        }

        void Clear()
        {
            if (!marked) return;
            marked = false;
            editor.IndicatorCurrent = Indicator;
            editor.IndicatorClearRange(0, editor.TextLength);
        }

        void Refresh()
        {
            // 放開 Ctrl 的訊息可能被別的視窗收走，這裡再確認一次
            if ((Control.ModifierKeys & Keys.Control) == 0) { Release(); return; }
            string w = editor.Selections.Count == 1 ? editor.SelectedText : "";
            if (w.Length == 0 || w.Length > MaxLength || w.IndexOf('\n') >= 0 || w.IndexOf('\r') >= 0) w = null;
            if (w == word) return;
            word = w;
            Clear();
            if (w == null) return;

            int selStart = editor.SelectionStart;
            int oldStart = editor.TargetStart, oldEnd = editor.TargetEnd;
            var oldFlags = editor.SearchFlags;
            editor.SearchFlags = SearchFlags.MatchCase;
            editor.IndicatorCurrent = Indicator;
            int pos = 0, len = editor.TextLength, count = 0;
            while (count < MaxMarks)
            {
                editor.TargetStart = pos;
                editor.TargetEnd = len;
                int found = editor.SearchInTarget(w);
                if (found < 0) break;
                int fe = editor.TargetEnd;
                if (found != selStart)   // 選取中的那個本來就有底色
                {
                    editor.IndicatorFillRange(found, fe - found);
                    count++;
                    marked = true;
                }
                pos = Math.Max(fe, found + 1);
            }
            editor.SearchFlags = oldFlags;
            editor.TargetStart = oldStart;
            editor.TargetEnd = oldEnd;
        }
    }

    /// <summary>
    /// 自動成對：輸入左邊的字元（例如「）時，自動在游標後補上右邊的字元（」）。
    /// 接著打出右邊的字元會直接跳過補上的那個；在一對空括號中間按 Backspace 會一起刪掉；
    /// 選取文字後輸入左邊的字元，會把選取的文字包起來。
    /// 字元用 CharAdded 處理，注音等輸入法打出來的字也適用。
    /// </summary>
    internal sealed class AutoPair
    {
        readonly PlainEditor editor;
        readonly Dictionary<char, char> pairs = new Dictionary<char, char>();
        readonly HashSet<char> closers = new HashSet<char>();
        bool enabled;
        readonly List<char> pending = new List<char>();   // 自動補上、還沒被跳過的右邊字元（巢狀時由外到內）
        int pendingLine = -1;
        bool busy;

        public AutoPair(PlainEditor editor)
        {
            this.editor = editor;
            editor.KeyPress += OnKeyPress;
            editor.CharAdded += OnCharAdded;
            editor.KeyDown += OnKeyDown;
        }

        /// <summary>套用設定。spec 例如「() [] 「」」：每組兩個字元，用空白隔開。</summary>
        public void Configure(bool on, string spec)
        {
            pairs.Clear();
            closers.Clear();
            pending.Clear();
            foreach (var token in (spec ?? "").Split(new[] { ' ', '\t', '　' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.Length != 2 || char.IsSurrogate(token[0]) || char.IsSurrogate(token[1])) continue;
                if (pairs.ContainsKey(token[0])) continue;
                pairs[token[0]] = token[1];
                closers.Add(token[1]);
            }
            enabled = on && pairs.Count > 0;
        }

        int CharAt(int pos) => pos >= 0 && pos < editor.TextLength ? editor.GetCharAt(pos) : -1;

        /// <summary>選取文字後輸入左邊的字元：把選取的文字包起來（只處理鍵盤直接輸入的字元）。</summary>
        void OnKeyPress(object sender, KeyPressEventArgs e)
        {
            if (!enabled || editor.ReadOnly) return;
            char c = e.KeyChar;
            if (!pairs.TryGetValue(c, out char close)) return;
            if (editor.Selections.Count != 1 || editor.SelectionStart == editor.SelectionEnd) return;
            e.Handled = true;
            int start = editor.SelectionStart;
            string text = editor.SelectedText;
            busy = true;
            editor.BeginUndoAction();
            try
            {
                editor.ReplaceSelection(c + text + close);
                editor.SetSelection(start + 1 + text.Length, start + 1);
            }
            finally { editor.EndUndoAction(); busy = false; }
        }

        void OnCharAdded(object sender, CharAddedEventArgs e)
        {
            if (!enabled || busy || e.Char > char.MaxValue) return;
            char c = (char)e.Char;
            int line = editor.LineFromPosition(editor.CurrentPosition);

            // 1. 打出剛才自動補上的右邊字元：刪掉補上的那個，看起來就像游標跳過去
            if (line != pendingLine) pending.Clear();
            int k = pending.LastIndexOf(c);
            if (k >= 0 && CharAt(editor.CurrentPosition) == c)
            {
                pending.RemoveRange(k, pending.Count - k);
                busy = true;
                try
                {
                    foreach (var sel in SelectionsFromEnd())
                        if (sel.Caret == sel.Anchor && CharAt(sel.Caret) == c) editor.DeleteRange(sel.Caret, 1);
                }
                finally { busy = false; }
                return;
            }

            // 2. 左邊的字元：游標後面是行尾、空白或右邊的字元時才補上，避免在一段文字前面多出一個
            if (!pairs.TryGetValue(c, out char close)) return;
            int pos = editor.CurrentPosition;
            int next = CharAt(pos);
            bool nextOk = next < 0 || next == '\r' || next == '\n' || next == ' ' || next == '\t' || next == '　' || closers.Contains((char)next);
            if (!nextOk) return;
            if (close == c)
            {   // 左右相同（例如 ""）：前面緊貼著英文字母或數字時多半是要結束（或 don't 的撇號），不補。
                // 中日韓文字前後不空格，不能這樣判斷，改看這一行前面是不是有一個還沒結束的
                int prev = CharAt(pos - 2);
                if (prev >= 0 && char.IsLetterOrDigit((char)prev) && !IsCjkOrHangul((char)prev)) return;
                if (HasUnclosed(c, line, pos - 1)) return;
            }
            busy = true;
            try
            {
                foreach (var sel in SelectionsFromEnd())
                {
                    int p = sel.Caret;
                    if (p != sel.Anchor) continue;
                    editor.InsertText(p, close.ToString());
                    sel.Caret = p;
                    sel.Anchor = p;
                }
            }
            finally { busy = false; }
            pending.Add(close);
            pendingLine = line;
        }

        static bool IsCjkOrHangul(char c) => CjkWrap.IsCjk(c) || (c >= 0xAC00 && c <= 0xD7A3);

        /// <summary>這一行在 end 之前有奇數個 c（左右相同的字元），代表有一個還沒結束。英文單字中間的撇號不算。</summary>
        bool HasUnclosed(char c, int line, int end)
        {
            int start = editor.Lines[line].Position;
            if (end <= start) return false;
            string t = editor.GetTextRange(start, end - start);
            bool open = false;
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] != c) continue;
                if (i > 0 && i + 1 < t.Length && IsLatinWord(t[i - 1]) && IsLatinWord(t[i + 1])) continue;
                open = !open;
            }
            return open;
        }

        static bool IsLatinWord(char c) => char.IsLetterOrDigit(c) && !IsCjkOrHangul(c);

        /// <summary>在一對空的成對字元中間按 Backspace：兩個一起刪。</summary>
        void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (!enabled || e.KeyData != Keys.Back || editor.ReadOnly) return;
            if (editor.Selections.Count != 1 || editor.SelectionStart != editor.SelectionEnd) return;
            int pos = editor.CurrentPosition;
            int prev = CharAt(pos - 1), next = CharAt(pos);
            if (prev < 0 || next < 0 || !pairs.TryGetValue((char)prev, out char close) || close != next) return;
            editor.DeleteRange(pos - 1, 2);
            if (pending.Count > 0) pending.RemoveAt(pending.Count - 1);
            e.Handled = e.SuppressKeyPress = true;
        }

        /// <summary>多重選取時由後往前處理，前面的位置才不會因為插入或刪除而跑掉。</summary>
        List<ScintillaNET.Selection> SelectionsFromEnd()
        {
            var list = new List<ScintillaNET.Selection>();
            for (int i = 0; i < editor.Selections.Count; i++) list.Add(editor.Selections[i]);
            list.Sort((a, b) => b.Caret.CompareTo(a.Caret));
            return list;
        }
    }

    /// <summary>
    /// Alt＋滑鼠點選、Alt＋↑↓ 之後放開 Alt，Windows 會以為只按了 Alt，把焦點移到選單列。
    /// 按住 Alt 的期間送出一個沒有用途的按鍵（vkE8），Windows 就知道 Alt 是組合鍵的一部分。
    /// </summary>
    internal static class AltMask
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        const byte VK_MASK = 0xE8;   // 未定義的虛擬鍵
        const uint KEYEVENTF_KEYUP = 0x0002;

        public static void Send()
        {
            if ((Control.ModifierKeys & Keys.Alt) == 0) return;
            keybd_event(VK_MASK, 0, 0, UIntPtr.Zero);
            keybd_event(VK_MASK, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
    }
}

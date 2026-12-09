using System;

namespace LightNib
{
    /// <summary>
    /// 雙擊選詞的範圍：從點到的字往左右延伸，遇到空白、停止字元就停；
    /// 開啟 splitCjkLatin 時，中文（含日韓）和英數字的交界也會停。
    /// 中文沒有斷詞字典，所以連續的中文字會整段選取，直到標點為止。
    /// </summary>
    internal static class WordSelector
    {
        enum Kind { Stop, Cjk, Other }

        public static bool TryGetRange(string text, int pos, string stopChars, bool splitCjkLatin, out int start, out int end)
        {
            start = end = pos;
            if (string.IsNullOrEmpty(text)) return false;
            if (pos >= text.Length) pos = text.Length - 1;
            if (pos < 0) return false;

            // 點在字的右半邊時 Scintilla 給的位置可能是下一個字；若那是停止字元，改用前一個字
            var kind = KindOf(text, pos, stopChars);
            if (kind == Kind.Stop && pos > 0 && KindOf(text, pos - 1, stopChars) != Kind.Stop) { pos--; kind = KindOf(text, pos, stopChars); }
            if (kind == Kind.Stop) return false;   // 點在標點或空白上：交給 Scintilla 預設行為

            int s = pos, e = pos + 1;
            if (char.IsLowSurrogate(text[pos]) && pos > 0) s = pos - 1;
            if (char.IsHighSurrogate(text[pos]) && e < text.Length) e++;

            while (s > 0)
            {
                int prev = s - 1;
                if (char.IsLowSurrogate(text[prev]) && prev > 0) prev--;
                var k = KindOf(text, prev, stopChars);
                if (k == Kind.Stop || (splitCjkLatin && k != kind)) break;
                s = prev;
            }
            while (e < text.Length)
            {
                var k = KindOf(text, e, stopChars);
                if (k == Kind.Stop || (splitCjkLatin && k != kind)) break;
                e += char.IsHighSurrogate(text[e]) && e + 1 < text.Length ? 2 : 1;
            }
            start = s; end = e;
            return e > s;
        }

        static Kind KindOf(string text, int i, string stopChars)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c) || char.IsControl(c)) return Kind.Stop;
            if (stopChars != null && stopChars.IndexOf(c) >= 0) return Kind.Stop;
            if (char.IsSurrogate(c))
            {
                // 擴充區漢字（例如 𠀀）都在補充平面，視為中文
                int cp = char.IsHighSurrogate(c) && i + 1 < text.Length ? char.ConvertToUtf32(c, text[i + 1])
                       : i > 0 && char.IsHighSurrogate(text[i - 1]) ? char.ConvertToUtf32(text[i - 1], c) : 0;
                return cp >= 0x20000 && cp <= 0x3FFFF ? Kind.Cjk : Kind.Other;
            }
            if ((c >= 0x3040 && c <= 0x30FF) ||   // 日文假名
                (c >= 0x3400 && c <= 0x9FFF) ||   // 中日韓漢字
                (c >= 0xF900 && c <= 0xFAFF) ||   // 相容漢字
                (c >= 0xAC00 && c <= 0xD7AF) ||   // 韓文
                (c >= 0x3100 && c <= 0x312F) ||   // 注音
                c == 0x3005 || c == 0x3007)       // 々 〇
                return Kind.Cjk;
            return Kind.Other;
        }
    }
}

using System;
using System.Runtime.InteropServices;

namespace LightNib
{
    /// <summary>
    /// 自動換行時，中文（漢字、假名、全形符號）以字元為單位換行，英文單字仍然整個字換行。
    /// Scintilla 的 Word 換行只在空白和「樣式改變」的地方斷開，中文沒有空白就會整句移到下一列。
    /// 這裡把外觀完全相同的樣式 0 和 1 交替套在可以換行的地方，讓它知道哪裡能斷。
    /// 標點避頭尾：「，。」不會出現在一列的開頭，「（「」不會留在一列的結尾。
    /// </summary>
    internal sealed class CjkWrap
    {
        const int SCI_GETENDSTYLED = 2028, SCI_STARTSTYLING = 2032, SCI_SETSTYLINGEX = 2073;
        const int SCI_LINEFROMPOSITION = 2166, SCI_POSITIONFROMLINE = 2167, SCI_GETLENGTH = 2006, SCI_GETRANGEPOINTER = 2643;
        const int ChunkSize = 32 * 1024;

        readonly PlainEditor editor;
        readonly byte[] text = new byte[ChunkSize];
        readonly byte[] styles = new byte[ChunkSize];

        public CjkWrap(PlainEditor editor) { this.editor = editor; }

        long Send(int msg, long w = 0, long l = 0) => (long)editor.DirectMessage(msg, (IntPtr)w, (IntPtr)l);

        /// <summary>Scintilla 要換行或重畫前呼叫：從還沒處理的那一行開頭做到 endPos（位元組位置）所在行的結尾。</summary>
        public void StyleTo(long endPos)
        {
            long length = Send(SCI_GETLENGTH);
            long pos = Send(SCI_POSITIONFROMLINE, Send(SCI_LINEFROMPOSITION, Send(SCI_GETENDSTYLED)));
            long next = Send(SCI_POSITIONFROMLINE, Send(SCI_LINEFROMPOSITION, endPos) + 1);
            long end = next < 0 || next > length ? length : next;
            if (pos >= end) return;

            Send(SCI_STARTSTYLING, pos);
            var prev = Kind.LineStart;
            byte style = 0;
            var pin = GCHandle.Alloc(styles, GCHandleType.Pinned);
            try
            {
                while (pos < end)
                {
                    int n = (int)Math.Min(ChunkSize, end - pos);
                    var p = (IntPtr)Send(SCI_GETRANGEPOINTER, pos, n);
                    if (p == IntPtr.Zero) return;
                    Marshal.Copy(p, text, 0, n);
                    // 不要把一個字切在兩段中間
                    if (pos + n < end)
                    {
                        int cut = n;
                        while (cut > n - 4 && cut > 1 && (text[cut - 1] & 0xC0) == 0x80) cut--;
                        if (text[cut - 1] >= 0xC0) n = cut - 1;
                    }
                    for (int i = 0; i < n;)
                    {
                        int len = Decode(i, n, out int cp);
                        var kind = Classify(cp);
                        if (kind == Kind.LineStart) style = 0;   // 每行從同一個樣式開始，改一行不會影響後面的行
                        else if (CanBreak(prev, kind)) style ^= 1;
                        for (int k = 0; k < len; k++) styles[i + k] = style;
                        i += len;
                        if (kind != Kind.Extend) prev = kind;
                    }
                    Send(SCI_SETSTYLINGEX, n, (long)pin.AddrOfPinnedObject());
                    pos += n;
                }
            }
            finally { pin.Free(); }
        }

        int Decode(int i, int n, out int cp)
        {
            byte b = text[i];
            int len = b < 0xC0 ? 1 : b < 0xE0 ? 2 : b < 0xF0 ? 3 : 4;
            if (len == 1 || i + len > n) { cp = b < 0x80 ? b : 0xFFFD; return 1; }
            cp = b & (0xFF >> (len + 1));
            for (int k = 1; k < len; k++)
            {
                if ((text[i + k] & 0xC0) != 0x80) { cp = 0xFFFD; return 1; }   // 不合法的位元組
                cp = (cp << 6) | (text[i + k] & 0x3F);
            }
            return len;
        }

        enum Kind : byte
        {
            LineStart,            // 換行字元
            Other,                // 英數字等
            Wide,                 // 漢字、假名、全形字
            WideOpen, WideClose,  // 全形的左括號類、右括號與標點
            Open, Close,          // 半形的左括號類、右括號與標點（含空白）
            Extend,               // 附加在前一個字上的符號
        }

        static bool IsWideKind(Kind k) => k == Kind.Wide || k == Kind.WideOpen || k == Kind.WideClose;

        static bool CanBreak(Kind a, Kind b)
            => a != Kind.LineStart && a != Kind.Open && a != Kind.WideOpen
               && b != Kind.Close && b != Kind.WideClose && b != Kind.Extend
               && (IsWideKind(a) || IsWideKind(b));

        static Kind Classify(int cp)
        {
            if (cp < 0x80)
            {
                if (cp == '\n' || cp == '\r') return Kind.LineStart;
                if ("([{<".IndexOf((char)cp) >= 0) return Kind.Open;
                return " \t)]}>,.!?:;%'\"".IndexOf((char)cp) >= 0 ? Kind.Close : Kind.Other;
            }
            if ((cp >= 0x300 && cp <= 0x36F) || cp == 0x200D || (cp >= 0xFE00 && cp <= 0xFE0F)
                || cp == 0x3099 || cp == 0x309A || (cp >= 0xE0100 && cp <= 0xE01EF)) return Kind.Extend;
            if (cp <= 0xFFFF)
            {
                char c = (char)cp;
                if ("“‘".IndexOf(c) >= 0) return Kind.Open;
                if ("”’…—·‧".IndexOf(c) >= 0) return Kind.Close;
                if ("〈《「『【〔〖〘〚〝（［｛｟".IndexOf(c) >= 0) return Kind.WideOpen;
                if ("、。〉》」』】〕〗〙〛〞〟！），．：；？］｝｠～％・ー々〜　".IndexOf(c) >= 0) return Kind.WideClose;
            }
            return IsCjk(cp) ? Kind.Wide : Kind.Other;
        }

        /// <summary>漢字、假名、注音、全形符號。</summary>
        public static bool IsCjk(int cp)
            => cp >= 0x2E80 && (cp <= 0x312F || (cp >= 0x3190 && cp <= 0x9FFF) || (cp >= 0xF900 && cp <= 0xFAFF)
               || (cp >= 0xFE30 && cp <= 0xFE4F) || (cp >= 0xFF01 && cp <= 0xFF60) || (cp >= 0xFFE0 && cp <= 0xFFE6)
               || (cp >= 0x20000 && cp <= 0x3FFFF));
    }
}

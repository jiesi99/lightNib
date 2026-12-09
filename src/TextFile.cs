using System;
using System.IO;
using System.Text;

namespace LightNib
{
    internal enum LineEnding { CRLF, LF, CR }

    /// <summary>讀檔時辨識到的編碼與換行，存檔時原樣保留。</summary>
    internal sealed class FileFormat
    {
        public Encoding Encoding;
        public bool HasBom;
        public LineEnding LineEnding = LineEnding.CRLF;

        public string EncodingName
        {
            get
            {
                if (Encoding.CodePage == 950) return "Big5";
                if (Encoding.CodePage == 65001) return HasBom ? "UTF-8 BOM" : "UTF-8";
                if (Encoding.CodePage == 1200) return "UTF-16 LE";
                if (Encoding.CodePage == 1201) return "UTF-16 BE";
                return Encoding.WebName;
            }
        }

        public string LineEndingName => LineEnding == LineEnding.CRLF ? "CRLF" : LineEnding == LineEnding.LF ? "LF" : "CR";

        /// <summary>新檔：UTF-8 無 BOM、CRLF。</summary>
        public static FileFormat Default() => new FileFormat { Encoding = new UTF8Encoding(false), HasBom = false, LineEnding = LineEnding.CRLF };
    }

    internal sealed class NotTextFileException : Exception
    {
        public NotTextFileException() : base(L.T("Err.NotText")) { }
    }

    /// <summary>檔案超過可開啟的大小上限。</summary>
    internal sealed class FileTooLargeException : Exception
    {
        public FileTooLargeException(int mb) : base(L.F("Err.TooLarge", mb)) { }
    }

    internal static class TextFile
    {
        static readonly Encoding Big5 = Encoding.GetEncoding(950);

        /// <summary>可以開啟的檔案大小上限（MB），0 = 不限制。由設定檔的 MaxFileSizeMB 決定。</summary>
        public static int MaxSizeMB = 50;

        public static string Read(string path, out FileFormat format)
        {
            if (MaxSizeMB > 0 && new FileInfo(path).Length > (long)MaxSizeMB * 1024 * 1024)
                throw new FileTooLargeException(MaxSizeMB);
            var bytes = File.ReadAllBytes(path);
            format = new FileFormat();
            string text;
            int bom = 0;

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                format.Encoding = new UTF8Encoding(true); format.HasBom = true; bom = 3;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                format.Encoding = new UnicodeEncoding(false, true); format.HasBom = true; bom = 2;
            }
            else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                format.Encoding = new UnicodeEncoding(true, true); format.HasBom = true; bom = 2;
            }
            else
            {
                if (LooksBinary(bytes)) throw new NotTextFileException();
                format.Encoding = IsValidUtf8(bytes) ? (Encoding)new UTF8Encoding(false) : Big5;
            }

            text = format.Encoding.GetString(bytes, bom, bytes.Length - bom);
            format.LineEnding = DetectLineEnding(text);
            return text;
        }

        /// <summary>依原格式存檔（換行統一成原檔的換行）。先寫暫存檔再取代，斷電也不會寫壞原檔。</summary>
        public static void Write(string path, string text, FileFormat format)
        {
            text = NormalizeLineEndings(text, format.LineEnding);
            Encoding enc = format.Encoding;
            if (enc.CodePage == 65001) enc = new UTF8Encoding(format.HasBom);
            WriteAllTextAtomic(path, text, enc);
        }

        /// <summary>
        /// 依原格式寫檔，但文字是一段一段向編輯器拿（備份用）：不必先複製出整份文字，記憶體只多用一小段。
        /// range(起點, 長度) 回傳那一段文字。
        /// </summary>
        public static void WriteChunked(string path, int length, Func<int, int, string> range, FileFormat format)
        {
            const int Chunk = 32 * 1024;
            string eol = format.LineEnding == LineEnding.CRLF ? "\r\n" : format.LineEnding == LineEnding.LF ? "\n" : "\r";
            Encoding enc = format.Encoding;
            if (enc.CodePage == 65001) enc = new UTF8Encoding(format.HasBom);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
            using (var sw = new StreamWriter(fs, enc, 16 * 1024))
            {
                bool afterCR = false;
                int pos = 0;
                while (pos < length)
                {
                    string s = range(pos, Math.Min(Chunk, length - pos));
                    if (string.IsNullOrEmpty(s)) break;
                    int n = s.Length;
                    // 不把一個字（代理字組）切成兩半
                    if (n > 1 && pos + n < length && char.IsHighSurrogate(s[n - 1])) n--;
                    for (int i = 0; i < n; i++)
                    {
                        char c = s[i];
                        if (afterCR) { afterCR = false; if (c == '\n') continue; }
                        if (c == '\r') { sw.Write(eol); afterCR = true; }
                        else if (c == '\n') sw.Write(eol);
                        else sw.Write(c);
                    }
                    pos += n;
                }
            }
        }

        public static void WriteAllTextAtomic(string path, string text, Encoding enc)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            var tmp = Path.Combine(dir, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var sw = new StreamWriter(fs, enc))
                {
                    sw.Write(text);
                    sw.Flush();
                    fs.Flush(true);
                }
                if (File.Exists(path))
                {
                    // 保留原檔屬性；File.Replace 是 Windows 上的原子取代
                    var attr = File.GetAttributes(path);
                    if ((attr & FileAttributes.ReadOnly) != 0) throw new UnauthorizedAccessException(L.T("Err.ReadOnly") + path);
                    File.Replace(tmp, path, null, true);
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }

        public static string NormalizeLineEndings(string text, LineEnding le)
        {
            string eol = le == LineEnding.CRLF ? "\r\n" : le == LineEnding.LF ? "\n" : "\r";
            var sb = new StringBuilder(text.Length + 64);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                    sb.Append(eol);
                }
                else if (c == '\n') sb.Append(eol);
                else sb.Append(c);
            }
            return sb.ToString();
        }

        static LineEnding DetectLineEnding(string text)
        {
            int crlf = 0, lf = 0, cr = 0;
            int limit = Math.Min(text.Length, 1 << 20);
            for (int i = 0; i < limit; i++)
            {
                if (text[i] == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n') { crlf++; i++; } else cr++;
                }
                else if (text[i] == '\n') lf++;
            }
            if (lf > crlf && lf >= cr) return LineEnding.LF;
            if (cr > crlf && cr > lf) return LineEnding.CR;
            return LineEnding.CRLF;
        }

        /// <summary>前 8 KB 出現 NUL 位元組就視為二進位檔。</summary>
        static bool LooksBinary(byte[] b)
        {
            int n = Math.Min(b.Length, 8192);
            for (int i = 0; i < n; i++) if (b[i] == 0) return true;
            return false;
        }

        static bool IsValidUtf8(byte[] b)
        {
            int i = 0, n = b.Length;
            while (i < n)
            {
                byte c = b[i];
                if (c < 0x80) { i++; continue; }
                int len;
                if ((c & 0xE0) == 0xC0) { if (c < 0xC2) return false; len = 2; }
                else if ((c & 0xF0) == 0xE0) len = 3;
                else if ((c & 0xF8) == 0xF0) { if (c > 0xF4) return false; len = 4; }
                else return false;
                if (i + len > n) return TailOk(b, i, n); // 檔尾字元被截斷時仍視為 UTF-8
                for (int k = 1; k < len; k++) if ((b[i + k] & 0xC0) != 0x80) return false;
                i += len;
            }
            return true;
        }

        static bool TailOk(byte[] b, int start, int n)
        {
            for (int k = start + 1; k < n; k++) if ((b[k] & 0xC0) != 0x80) return false;
            return true;
        }
    }
}

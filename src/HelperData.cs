using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace LightNib
{
    /// <summary>小幫手的種類：符號盒、Emoji 盒、詞語盒。</summary>
    internal enum HelperKind { Symbols, Emoji, Phrases }

    /// <summary>小幫手的一個分頁：名稱與項目。</summary>
    internal sealed class HelperPage
    {
        public string Id = "";
        public string Name = "";
        public readonly List<string> Items = new List<string>();
    }

    /// <summary>
    /// 小幫手設定檔：主程式旁的 Helpers 資料夾。
    ///   Symbols.ini、Emoji.ini：內建（嵌入 exe，資源名稱 Helpers.檔名.ini），缺少時補上，可在進階設定更新。
    ///   Phrases.ini：使用者自己的常用詞，第一次開啟時建立，程式只會依使用者的操作修改它。
    /// 格式：
    ///   [分頁代號]
    ///   Name=預設名稱        Name.zh-TW=各語言名稱（找不到就用 Name）
    ///   Items=項目 項目 項目  （符號／表情：一行可放多個，用空白隔開；可以有多行 Items=）
    ///   Item=一個項目         （詞語：一行一個，\n 代表換行，\\ 代表反斜線）
    /// </summary>
    internal static class HelperData
    {
        public static readonly string Dir = Path.Combine(AppSettings.AppDir, "Helpers");
        public const string ResourcePrefix = "Helpers.";

        public static string FileName(HelperKind k) => k == HelperKind.Symbols ? "Symbols.ini" : k == HelperKind.Emoji ? "Emoji.ini" : "Phrases.ini";
        public static string PathOf(HelperKind k) => Path.Combine(Dir, FileName(k));

        /// <summary>程式啟動時呼叫：Helpers 資料夾缺少內建檔案時補上；已存在的檔案不覆蓋。</summary>
        public static void EnsureBuiltIns()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var asm = Assembly.GetExecutingAssembly();
                foreach (var res in asm.GetManifestResourceNames())
                {
                    if (!res.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !res.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) continue;
                    var path = Path.Combine(Dir, res.Substring(ResourcePrefix.Length));
                    if (File.Exists(path)) continue;
                    using (var src = asm.GetManifestResourceStream(res))
                    using (var dst = File.Create(path))
                        src.CopyTo(dst);
                }
            }
            catch { }
        }

        /// <summary>讀取一種小幫手的分頁。檔案不在時：內建的從 exe 讀，詞語盒建立預設內容。</summary>
        public static List<HelperPage> Load(HelperKind kind)
        {
            string path = PathOf(kind);
            string text = null;
            try { if (File.Exists(path)) text = File.ReadAllText(path, Encoding.UTF8); } catch { }
            if (text == null && kind != HelperKind.Phrases)
            {
                try
                {
                    using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + FileName(kind)))
                    using (var r = new StreamReader(s, Encoding.UTF8)) text = r.ReadToEnd();
                }
                catch { }
            }
            var pages = text == null ? new List<HelperPage>() : Parse(text, kind == HelperKind.Phrases);
            if (kind == HelperKind.Phrases && pages.Count == 0)
            {
                var p = new HelperPage { Id = "1", Name = L.T("Helper.DefaultPage") };
                p.Items.Add(L.T("Helper.DefaultPhrase"));
                pages.Add(p);
                if (text == null) SavePhrases(pages);
            }
            return pages;
        }

        static List<HelperPage> Parse(string text, bool phrases)
        {
            var pages = new List<HelperPage>();
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            HelperPage cur = null;

            void Finish()
            {
                if (cur == null) return;
                cur.Name = PickName(names, cur.Id);
                pages.Add(cur);
                names.Clear();
            }

            foreach (var raw in text.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                string t = line.Trim();
                if (t.Length == 0 || t[0] == ';' || t[0] == '#') continue;
                if (t[0] == '[' && t.EndsWith("]"))
                {
                    Finish();
                    cur = new HelperPage { Id = t.Substring(1, t.Length - 2).Trim() };
                    continue;
                }
                if (cur == null) continue;
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                string key = line.Substring(0, i).Trim();
                string val = line.Substring(i + 1);
                if (key.StartsWith("Name", StringComparison.OrdinalIgnoreCase)) names[key] = val.Trim();
                else if (key.Equals("Items", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (var it in val.Split(new[] { ' ', '\t', '　' }, StringSplitOptions.RemoveEmptyEntries)) cur.Items.Add(it);
                }
                else if (key.Equals("Item", StringComparison.OrdinalIgnoreCase))
                {
                    string v = phrases ? Unescape(val) : val.Trim();
                    if (v.Length > 0) cur.Items.Add(v);
                }
            }
            Finish();
            return pages;
        }

        /// <summary>依目前介面語言挑分頁名稱：Name.zh-TW → Name.zh → Name.en → Name → 分頁代號。</summary>
        static string PickName(Dictionary<string, string> names, string id)
        {
            string code = L.CurrentCode ?? "";
            int dash = code.IndexOf('-');
            foreach (var key in new[] { "Name." + code, dash > 0 ? "Name." + code.Substring(0, dash) : null, "Name.en", "Name" })
                if (key != null && names.TryGetValue(key, out var v) && v.Length > 0) return v;
            return id;
        }

        /// <summary>把詞語盒寫回 Phrases.ini。</summary>
        public static bool SavePhrases(List<HelperPage> pages)
        {
            var sb = new StringBuilder();
            sb.AppendLine("; LightNib 詞語盒 / Phrases");
            sb.AppendLine("; 建議在詞語盒視窗裡新增、修改。手動編輯時：[ ] 是分頁，Name= 是分頁名稱，每個 Item= 是一個詞語，\\n 代表換行。");
            sb.AppendLine("; Edit these in the Phrases window. [ ] starts a page, Name= is its title, each Item= is one phrase, \\n = new line.");
            int n = 1;
            foreach (var p in pages)
            {
                sb.AppendLine();
                sb.AppendLine("[" + n++ + "]");
                sb.AppendLine("Name=" + p.Name.Replace("\r", " ").Replace("\n", " "));
                foreach (var it in p.Items) sb.AppendLine("Item=" + Escape(it));
            }
            try
            {
                Directory.CreateDirectory(Dir);
                TextFile.WriteAllTextAtomic(PathOf(HelperKind.Phrases), sb.ToString(), new UTF8Encoding(true));
                return true;
            }
            catch { return false; }
        }

        static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\\n");

        static string Unescape(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char d = s[i + 1];
                    if (d == 'n') { sb.Append('\n'); i++; continue; }
                    if (d == 't') { sb.Append('\t'); i++; continue; }
                    if (d == '\\') { sb.Append('\\'); i++; continue; }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }
    }
}

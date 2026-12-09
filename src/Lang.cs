using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

namespace LightNib
{
    /// <summary>
    /// 多語系：主程式旁的 lang 資料夾，每個 .ini 檔是一種介面語言（[Language] Name=顯示名稱，[Strings] key=文字）。
    /// 先載入內建英文當底，再蓋上選定的語言檔，所以語言檔沒寫到的項目會顯示英文。
    /// 使用者複製 en.ini 改檔名、翻譯，就能加入新的語言。
    /// </summary>
    internal static class L
    {
        public static readonly string Dir = Path.Combine(AppSettings.AppDir, "lang");
        public const string Fallback = "en";
        public static string CurrentCode { get; private set; } = Fallback;

        static readonly Dictionary<string, string> strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>程式啟動時呼叫：補上內建語言檔，然後載入指定的語言。</summary>
        public static void Init(string code)
        {
            try { EnsureBuiltIns(); } catch { }
            strings.Clear();
            // 底：內建英文，再蓋上同語言的內建版（嵌入 exe）。
            // 這樣舊版留下的語言檔缺少新項目時，會顯示內建的翻譯，而不是英文。
            if (string.IsNullOrWhiteSpace(code)) code = Fallback;
            MergeEmbedded(Fallback);
            if (!code.Equals(Fallback, StringComparison.OrdinalIgnoreCase)) MergeEmbedded(code);
            if (LoadFile(code)) CurrentCode = code;
            else if (!code.Equals(Fallback, StringComparison.OrdinalIgnoreCase) && LoadFile(Fallback)) CurrentCode = Fallback;
        }

        static void MergeEmbedded(string code)
        {
            try
            {
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Lang." + code + ".ini"))
                    if (s != null) using (var r = new StreamReader(s, Encoding.UTF8)) Merge(Parse(r.ReadToEnd()));
            }
            catch { }
        }

        static bool LoadFile(string code)
        {
            var path = Path.Combine(Dir, code + ".ini");
            if (!File.Exists(path)) return code.Equals(Fallback, StringComparison.OrdinalIgnoreCase);
            try { Merge(Parse(File.ReadAllText(path, Encoding.UTF8))); return true; }
            catch { return false; }
        }

        static void Merge(Dictionary<string, string> d)
        {
            foreach (var kv in d) if (kv.Value.Length > 0) strings[kv.Key] = kv.Value;
        }

        /// <summary>讀語言檔：只讀 [Strings] 和 [Language] 區段；值不去頭尾空白（有些字串開頭需要空白），\n 轉成換行。</summary>
        static Dictionary<string, string> Parse(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                var t = line.TrimStart();
                if (t.Length == 0 || t[0] == ';' || t[0] == '#' || t[0] == '[') continue;
                int i = t.IndexOf('=');
                if (i <= 0) continue;
                d[t.Substring(0, i).Trim()] = t.Substring(i + 1).TrimEnd().Replace("\\n", "\n");
            }
            return d;
        }

        /// <summary>取字串；找不到就回傳 key 本身，方便發現漏翻的項目。</summary>
        public static string T(string key) => strings.TryGetValue(key, out var v) ? v : key;

        /// <summary>取字串並代入 {0}、{1}…；格式寫錯時不讓程式當掉。</summary>
        public static string F(string key, params object[] args)
        {
            var s = T(key);
            try { return string.Format(s, args); } catch { return s + " " + string.Join(" ", args); }
        }

        /// <summary>去掉選單用的「…」和 (&amp;X)、&amp;，給說明文件等地方使用。</summary>
        public static string Plain(string key)
        {
            var s = T(key).Replace("…", "");
            int p = s.IndexOf("(&", StringComparison.Ordinal);
            if (p >= 0) { int q = s.IndexOf(')', p); if (q > p) s = s.Remove(p, q - p + 1); }
            return s.Replace("&", "").Trim();
        }

        /// <summary>列出 lang 資料夾裡的所有語言：（檔名, 顯示名稱）。</summary>
        public static List<(string Code, string Name)> List()
        {
            var list = new List<(string, string)>();
            try
            {
                foreach (var f in Directory.GetFiles(Dir, "*.ini"))
                {
                    string code = Path.GetFileNameWithoutExtension(f), name = code;
                    // 內建語言以 exe 裡的名稱為準（舊版留下的語言檔可能還是舊名稱）
                    var n = EmbeddedName(code);
                    if (n == null) try { if (Parse(File.ReadAllText(f, Encoding.UTF8)).TryGetValue("Name", out var dn)) n = dn; } catch { }
                    if (n != null && n.Trim().Length > 0) name = n.Trim();
                    list.Add((code, name));
                }
            }
            catch { }
            if (list.Count == 0) list.Add((Fallback, "English"));
            list.Sort((a, b) => string.Compare(a.Item1, b.Item1, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        static string EmbeddedName(string code)
        {
            try
            {
                using (var st = Assembly.GetExecutingAssembly().GetManifestResourceStream("Lang." + code + ".ini"))
                    if (st != null) using (var r = new StreamReader(st, Encoding.UTF8))
                            return Parse(r.ReadToEnd()).TryGetValue("Name", out var n) ? n : null;
            }
            catch { }
            return null;
        }

        /// <summary>沒有設定語言時，依 Windows 介面語言挑一個內建語言。</summary>
        public static string DetectSystem()
        {
            var c = CultureInfo.CurrentUICulture;
            string name = c.Name, two = c.TwoLetterISOLanguageName;
            if (two == "zh")
            {
                if (name.StartsWith("zh-CN", StringComparison.OrdinalIgnoreCase) || name.StartsWith("zh-SG", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase)) return "zh-CN";
                return "zh-TW";
            }
            switch (two) { case "ja": case "ko": case "de": case "fr": return two; }
            return Fallback;
        }

        /// <summary>
        /// 補上或更新內建語言檔：
        /// 缺少就補上；檔案沒被使用者改過（Checksum 相符）但內容和這一版不同就更新；
        /// v0.3.3 以前的檔案沒有 Checksum，先另存成 .old 再更新；使用者改過的檔案不動。
        /// </summary>
        static void EnsureBuiltIns()
        {
            Directory.CreateDirectory(Dir);
            var asm = Assembly.GetExecutingAssembly();
            foreach (var res in asm.GetManifestResourceNames())
            {
                if (!res.StartsWith("Lang.", StringComparison.Ordinal) || !res.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) continue;
                var path = Path.Combine(Dir, res.Substring("Lang.".Length));
                byte[] builtIn;
                using (var src = asm.GetManifestResourceStream(res))
                using (var ms = new MemoryStream()) { src.CopyTo(ms); builtIn = ms.ToArray(); }
                try
                {
                    if (File.Exists(path))
                    {
                        var disk = File.ReadAllBytes(path);
                        if (SameBytes(disk, builtIn)) continue;
                        var text = new UTF8Encoding(false).GetString(disk).TrimStart('\uFEFF');
                        Parse(text).TryGetValue("Checksum", out var stated);
                        if (string.IsNullOrEmpty(stated))
                            File.Copy(path, path + ".old", true);            // 舊版的檔案：留一份再更新
                        else if (!string.Equals(stated.Trim(), StringsChecksum(text), StringComparison.OrdinalIgnoreCase))
                            continue;                                        // 使用者改過：不動
                    }
                    File.WriteAllBytes(path, builtIn);
                }
                catch { }
            }
        }

        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>[Strings] 區段（去掉 \r 和結尾空行，以 \n 相接）的 MD5，和 gen_lang.py 的算法相同。</summary>
        static string StringsChecksum(string text)
        {
            var lines = new List<string>();
            bool inStrings = false;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.Trim().StartsWith("[", StringComparison.Ordinal)) { inStrings = line.Trim().Equals("[Strings]", StringComparison.OrdinalIgnoreCase); continue; }
                if (inStrings) lines.Add(line);
            }
            while (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                var h = md5.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", lines)));
                var sb = new StringBuilder();
                foreach (var x in h) sb.Append(x.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}

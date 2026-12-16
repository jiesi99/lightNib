using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace LightNib
{
    /// <summary>
    /// 工作階段：與主程式同資料夾的 session.ini，記住開著的檔案、游標位置與「最近編輯」清單。
    /// </summary>
    internal sealed class Session
    {
        public static readonly string FilePath = System.IO.Path.Combine(AppSettings.AppDir, "session.ini");
        public const int MaxRecent = 30;

        public sealed class OpenEntry { public string Path; public int Caret; public int FirstVisibleLine; }

        public readonly List<OpenEntry> Open = new List<OpenEntry>();
        public int Active;
        public readonly List<string> Recent = new List<string>();
        public readonly List<string> Bookmarks = new List<string>();

        public static Session Load()
        {
            var s = new Session();
            if (!File.Exists(FilePath)) return s;
            try
            {
                string section = "";
                foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == ';') continue;
                    if (line[0] == '[') { section = line.Trim('[', ']').ToLowerInvariant(); continue; }
                    int i = line.IndexOf('=');
                    if (i <= 0) continue;
                    string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                    if (section == "session" && k.Equals("Active", StringComparison.OrdinalIgnoreCase)) int.TryParse(v, out s.Active);
                    else if (section == "open" && k.Equals("File", StringComparison.OrdinalIgnoreCase))
                    {
                        // 格式：路徑|游標位置|第一個可見行
                        var parts = v.Split('|');
                        var e = new OpenEntry { Path = parts[0] };
                        if (parts.Length > 1) int.TryParse(parts[1], out e.Caret);
                        if (parts.Length > 2) int.TryParse(parts[2], out e.FirstVisibleLine);
                        if (e.Path.Length > 0) s.Open.Add(e);
                    }
                    else if (section == "recent" && k.Equals("File", StringComparison.OrdinalIgnoreCase) && v.Length > 0)
                        s.Recent.Add(v);
                    else if (section == "bookmarks" && k.Equals("File", StringComparison.OrdinalIgnoreCase) && v.Length > 0)
                        s.Bookmarks.Add(v);
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; LightNib session, maintained by the program.");
            sb.AppendLine("[Session]");
            sb.AppendLine("Active=" + Active);
            sb.AppendLine();
            sb.AppendLine("[Open]");
            foreach (var e in Open) sb.AppendLine("File=" + e.Path + "|" + e.Caret + "|" + e.FirstVisibleLine);
            sb.AppendLine();
            sb.AppendLine("[Recent]");
            foreach (var r in Recent) sb.AppendLine("File=" + r);
            sb.AppendLine();
            sb.AppendLine("[Bookmarks]");
            foreach (var b in Bookmarks) sb.AppendLine("File=" + b);
            try { TextFile.WriteAllTextAtomic(FilePath, sb.ToString(), new UTF8Encoding(false)); }
            catch { }
        }

        public void TouchRecent(string path)
        {
            Recent.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            Recent.Insert(0, path);
            if (Recent.Count > MaxRecent) Recent.RemoveRange(MaxRecent, Recent.Count - MaxRecent);
        }

        public bool IsBookmarked(string path) =>
            path != null && Bookmarks.Exists(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));

        /// <summary>加入或移除書籤，回傳加入後是否為書籤。</summary>
        public bool ToggleBookmark(string path)
        {
            if (IsBookmarked(path)) { Bookmarks.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)); return false; }
            Bookmarks.Add(path);
            return true;
        }
    }
}

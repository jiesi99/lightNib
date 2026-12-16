using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace LightNib
{
    /// <summary>
    /// 便攜設定檔：與主程式同資料夾的 settings.ini（UTF-8、key=value，可以手動修改）。
    /// </summary>
    internal sealed class AppSettings
    {
        public static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly string FilePath = Path.Combine(AppDir, "settings.ini");

        // 文字
        public string FontName = "Microsoft JhengHei";
        public float FontSize = 12f;
        public int LineSpacing = 6;          // 每行額外增加的像素（上下各一半）
        public Color? TextColor = null;      // null = 跟隨主題的文字顏色
        public string Theme = "Dark";        // Themes 資料夾裡的主題檔名（不含 .ini）
        public string Language = "";         // lang 資料夾裡的語言檔名（不含 .ini）；空白 = 依 Windows 語言
        public bool WordWrap = true;

        // 雙擊選詞：遇到空白或下列字元就停；中文和英數字交界也會斷開（可關閉）
        public const string DefaultWordStopChars = ".,;:!?'\"()[]{}<>/\\|=+*&^%$#@~`，。、；：？！…—「」『』（）【】《》〈〉“”‘’．·～";
        public string WordStopChars = DefaultWordStopChars;
        public bool WordSplitCjkLatin = true;
        public bool AutoIndent = true;       // 按 Enter 時新行對齊上一行的開頭空白
        public bool AutoPair = true;         // 輸入左邊的字元時自動補上右邊的字元
        public const string DefaultAutoPairChars = "() [] {} 「」 『』 （） 【】 《》 “”";
        public string AutoPairChars = DefaultAutoPairChars;

        // 檔案
        public string DefaultFolder = DefaultFolderName;
        public int BackupMinutes = 10;       // 定時備份的間隔（分鐘），0 = 關閉
        public int MaxFileSizeMB = 50;       // 可以開啟的檔案大小上限（MB），0 = 不限制
        public const string DefaultFolderName = "User_Files";   // 空白也視為這個

        // 視窗
        public Rectangle WindowBounds = Rectangle.Empty;
        public bool WindowMaximized = false;

        // 側邊欄
        public bool SidebarVisible = true;
        public int SidebarWidth = 220;
        public string SidebarTab = "open";   // open / folder / recent / bookmarks

        // 小幫手視窗：x,y,寬,高,分頁
        public string HelperSymbols = "", HelperEmoji = "", HelperPhrases = "";

        // 舊版（v0.0.2 以前）只記一個檔案，現在改存在 session.ini；讀進來只為了轉移
        public string LastFile = "";

        public string ResolvedDefaultFolder
        {
            get
            {
                if (string.IsNullOrWhiteSpace(DefaultFolder)) return Path.Combine(AppDir, DefaultFolderName);
                var p = Environment.ExpandEnvironmentVariables(DefaultFolder.Trim());
                return Path.IsPathRooted(p) ? p : Path.GetFullPath(Path.Combine(AppDir, p));
            }
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            if (!File.Exists(FilePath)) return s;
            Dictionary<string, string> d;
            try { d = ReadIni(FilePath); }
            catch { return s; }

            s.FontName = Get(d, "FontName", s.FontName);
            s.FontSize = GetFloat(d, "FontSize", s.FontSize, 6, 72);
            s.LineSpacing = (int)GetFloat(d, "LineSpacing", s.LineSpacing, 0, 60);
            if (d.TryGetValue("TextColor", out var tc) && tc.Trim().Length > 0)
            {
                var c = GetColor(d, "TextColor", Color.Empty);
                // v0.2.5 以前一律寫入預設 #D4D4D4，視為「沒有自訂」，改為跟隨主題
                if (c != Color.Empty && !(c.R == 0xD4 && c.G == 0xD4 && c.B == 0xD4 && !d.ContainsKey("Theme"))) s.TextColor = c;
            }
            s.Theme = Get(d, "Theme", s.Theme);
            s.Language = Get(d, "Language", s.Language);
            s.WordWrap = GetBool(d, "WordWrap", s.WordWrap);
            if (d.TryGetValue("WordStopChars", out var stops)) s.WordStopChars = stops;
            s.WordSplitCjkLatin = GetBool(d, "WordSplitCjkLatin", s.WordSplitCjkLatin);
            s.AutoIndent = GetBool(d, "AutoIndent", s.AutoIndent);
            s.AutoPair = GetBool(d, "AutoPair", s.AutoPair);
            if (d.TryGetValue("AutoPairChars", out var pairs)) s.AutoPairChars = pairs;
            s.DefaultFolder = Get(d, "DefaultFolder", s.DefaultFolder);
            s.BackupMinutes = (int)GetFloat(d, "BackupMinutes", s.BackupMinutes, 0, 1440);
            s.MaxFileSizeMB = (int)GetFloat(d, "MaxFileSizeMB", s.MaxFileSizeMB, 0, 4096);
            s.WindowMaximized = GetBool(d, "WindowMaximized", s.WindowMaximized);
            s.LastFile = Get(d, "LastFile", s.LastFile);
            s.SidebarVisible = GetBool(d, "SidebarVisible", s.SidebarVisible);
            s.SidebarWidth = (int)GetFloat(d, "SidebarWidth", s.SidebarWidth, 120, 800);
            s.SidebarTab = Get(d, "SidebarTab", s.SidebarTab).ToLowerInvariant();
            s.HelperSymbols = Get(d, "HelperSymbols", "");
            s.HelperEmoji = Get(d, "HelperEmoji", "");
            s.HelperPhrases = Get(d, "HelperPhrases", "");

            var b = Get(d, "WindowBounds", "").Split(',');
            if (b.Length == 4 && int.TryParse(b[0], out var x) && int.TryParse(b[1], out var y)
                && int.TryParse(b[2], out var w) && int.TryParse(b[3], out var h) && w > 200 && h > 150)
                s.WindowBounds = new Rectangle(x, y, w, h);
            return s;
        }

        public void Save()
        {
            var sb = new StringBuilder();
            sb.AppendLine("; LightNib settings. Best changed in Settings > Preferences / Advanced settings; edits here apply when saved. Details: Help (F1).");
            sb.AppendLine("[Editor]");
            sb.AppendLine("; Font name, e.g. Consolas, Microsoft JhengHei");
            sb.AppendLine("FontName=" + FontName);
            sb.AppendLine("; Font size (pt)");
            sb.AppendLine("FontSize=" + FontSize.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("; Extra pixels between lines");
            sb.AppendLine("LineSpacing=" + LineSpacing);
            sb.AppendLine("; Theme file name in Themes (without .ini); restart to apply");
            sb.AppendLine("Theme=" + Theme);
            sb.AppendLine("; Language file name in lang (without .ini), e.g. en, zh-TW; empty = Windows language; restart to apply");
            sb.AppendLine("Language=" + Language);
            sb.AppendLine("; Text color #RRGGBB, overrides the theme; empty = use theme");
            sb.AppendLine("TextColor=" + (TextColor is Color c ? "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2") : ""));
            sb.AppendLine("; Word wrap: true / false");
            sb.AppendLine("WordWrap=" + (WordWrap ? "true" : "false"));
            sb.AppendLine("; Double-click selection stops at spaces and these characters");
            sb.AppendLine("WordStopChars=" + WordStopChars);
            sb.AppendLine("; Double-click also stops where CJK meets Latin letters/digits: true / false");
            sb.AppendLine("WordSplitCjkLatin=" + (WordSplitCjkLatin ? "true" : "false"));
            sb.AppendLine("; Auto-indent new lines like the previous line: true / false");
            sb.AppendLine("AutoIndent=" + (AutoIndent ? "true" : "false"));
            sb.AppendLine("; Auto-close pairs: true / false");
            sb.AppendLine("AutoPair=" + (AutoPair ? "true" : "false"));
            sb.AppendLine("; Pairs to auto-close: two characters (open, close) per pair, separated by spaces");
            sb.AppendLine("AutoPairChars=" + AutoPairChars);
            sb.AppendLine();
            sb.AppendLine("[File]");
            sb.AppendLine("; Folder for new files; relative to the program folder; empty = User_Files");
            sb.AppendLine("DefaultFolder=" + (string.IsNullOrWhiteSpace(DefaultFolder) ? DefaultFolderName : DefaultFolder));
            sb.AppendLine("; Backup interval in minutes (to the backup folder); 0 = off");
            sb.AppendLine("BackupMinutes=" + BackupMinutes);
            sb.AppendLine("; Largest file that can be opened, in MB; 0 = no limit");
            sb.AppendLine("MaxFileSizeMB=" + MaxFileSizeMB);
            sb.AppendLine();
            sb.AppendLine("[Window]");
            sb.AppendLine("WindowBounds=" + WindowBounds.X + "," + WindowBounds.Y + "," + WindowBounds.Width + "," + WindowBounds.Height);
            sb.AppendLine("WindowMaximized=" + (WindowMaximized ? "true" : "false"));
            sb.AppendLine("SidebarVisible=" + (SidebarVisible ? "true" : "false"));
            sb.AppendLine("SidebarWidth=" + SidebarWidth);
            sb.AppendLine("SidebarTab=" + SidebarTab);
            sb.AppendLine("; Helper windows: x,y,width,height,page");
            sb.AppendLine("HelperSymbols=" + HelperSymbols);
            sb.AppendLine("HelperEmoji=" + HelperEmoji);
            sb.AppendLine("HelperPhrases=" + HelperPhrases);
            try { TextFile.WriteAllTextAtomic(FilePath, sb.ToString(), new UTF8Encoding(false)); }
            catch { /* 程式資料夾唯讀時不影響使用 */ }
        }

        public AppSettings Clone() => (AppSettings)MemberwiseClone();

        internal static Dictionary<string, string> ReadIni(string path)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] == ';' || line[0] == '#' || line[0] == '[') continue;
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
            }
            return d;
        }

        static string Get(Dictionary<string, string> d, string k, string def) => d.TryGetValue(k, out var v) ? v : def;

        static float GetFloat(Dictionary<string, string> d, string k, float def, float min, float max)
        {
            if (d.TryGetValue(k, out var v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var f))
                return Math.Max(min, Math.Min(max, f));
            return def;
        }

        static bool GetBool(Dictionary<string, string> d, string k, bool def)
        {
            if (!d.TryGetValue(k, out var v)) return def;
            v = v.ToLowerInvariant();
            if (v == "true" || v == "1" || v == "yes") return true;
            if (v == "false" || v == "0" || v == "no") return false;
            return def;
        }

        internal static Color GetColor(Dictionary<string, string> d, string k, Color def)
        {
            if (!d.TryGetValue(k, out var v)) return def;
            v = v.TrimStart('#');
            if (v.Length == 6 && int.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
                return Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            return def;
        }
    }
}

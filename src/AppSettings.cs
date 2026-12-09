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
            sb.AppendLine("; LightNib 設定檔。建議從「設置 → 偏好設定」「設置 → 進階設定」修改；也可以直接編輯這個檔案，存檔後立即套用。");
            sb.AppendLine("[Editor]");
            sb.AppendLine("; 字型名稱，例如 Microsoft JhengHei、Consolas、細明體");
            sb.AppendLine("FontName=" + FontName);
            sb.AppendLine("; 字級（點）");
            sb.AppendLine("FontSize=" + FontSize.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("; 行距：每行額外增加的像素");
            sb.AppendLine("LineSpacing=" + LineSpacing);
            sb.AppendLine("; 主題：Themes 資料夾裡的主題檔名（不含 .ini），換主題需重新啟動");
            sb.AppendLine("Theme=" + Theme);
            sb.AppendLine("; 介面語言：lang 資料夾裡的語言檔名（不含 .ini），例如 zh-TW、en；換語言需重新啟動");
            sb.AppendLine("Language=" + Language);
            sb.AppendLine("; 文字顏色 #RRGGBB，會蓋過主題的文字顏色；留空 = 跟隨主題");
            sb.AppendLine("TextColor=" + (TextColor is Color c ? "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2") : ""));
            sb.AppendLine("; 自動換行 true / false");
            sb.AppendLine("WordWrap=" + (WordWrap ? "true" : "false"));
            sb.AppendLine("; 雙擊選詞時，遇到空白或這些字元就停止");
            sb.AppendLine("WordStopChars=" + WordStopChars);
            sb.AppendLine("; 雙擊選詞時，中文和英文／數字的交界也斷開 true / false");
            sb.AppendLine("WordSplitCjkLatin=" + (WordSplitCjkLatin ? "true" : "false"));
            sb.AppendLine("; 按 Enter 換行時，新的一行自動加上和上一行開頭相同的空白（自動縮排） true / false");
            sb.AppendLine("AutoIndent=" + (AutoIndent ? "true" : "false"));
            sb.AppendLine("; 自動成對：輸入左邊的字元時自動補上右邊的字元 true / false");
            sb.AppendLine("AutoPair=" + (AutoPair ? "true" : "false"));
            sb.AppendLine("; 自動成對的字元：每組兩個字元（左、右），組與組之間用空白隔開");
            sb.AppendLine("AutoPairChars=" + AutoPairChars);
            sb.AppendLine();
            sb.AppendLine("[File]");
            sb.AppendLine("; 建立新檔的資料夾。相對路徑以主程式所在資料夾為準；空白 = User_Files。");
            sb.AppendLine("DefaultFolder=" + (string.IsNullOrWhiteSpace(DefaultFolder) ? DefaultFolderName : DefaultFolder));
            sb.AppendLine("; 定時備份的間隔（分鐘）。已開啟的檔案會備份到主程式旁的 backup 資料夾；0 = 關閉");
            sb.AppendLine("BackupMinutes=" + BackupMinutes);
            sb.AppendLine("; 可以開啟的檔案大小上限（MB），超過就不開啟；0 = 不限制");
            sb.AppendLine("MaxFileSizeMB=" + MaxFileSizeMB);
            sb.AppendLine();
            sb.AppendLine("[Window]");
            sb.AppendLine("WindowBounds=" + WindowBounds.X + "," + WindowBounds.Y + "," + WindowBounds.Width + "," + WindowBounds.Height);
            sb.AppendLine("WindowMaximized=" + (WindowMaximized ? "true" : "false"));
            sb.AppendLine("SidebarVisible=" + (SidebarVisible ? "true" : "false"));
            sb.AppendLine("SidebarWidth=" + SidebarWidth);
            sb.AppendLine("SidebarTab=" + SidebarTab);
            sb.AppendLine("; 小幫手視窗的位置、大小與分頁（x,y,寬,高,分頁）");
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

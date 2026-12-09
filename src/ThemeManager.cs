using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;

namespace LightNib
{
    /// <summary>
    /// 主題系統：主程式旁的 Themes 資料夾，每個 .ini 檔是一個主題（[Theme] Name=名稱，[Colors] 各項顏色）。
    /// 主題檔沒寫到的顏色沿用內建深色主題。進階使用者複製一個檔案改顏色，就能做出自己的配色。
    /// </summary>
    internal static class ThemeManager
    {
        public static readonly string Dir = Path.Combine(AppSettings.AppDir, "Themes");
        public const string DefaultId = "Dark";

        /// <summary>主題檔裡的每個顏色：欄位名稱＝主題檔的 key，後面是給使用者看的說明。順序就是主題檔裡的順序。</summary>
        public static readonly (string Key, string Desc)[] Keys =
        {
            ("Back", "編輯區背景"),
            ("EditorText", "編輯區文字（偏好設定的「文字顏色」可以蓋過它）"),
            ("LineNumber", "行號"),
            ("CurrentLine", "游標所在行的底色"),
            ("Selection", "選取文字的底色"),
            ("Caret", "游標"),
            ("Panel", "選單列、狀態列、搜尋列、對話框的背景"),
            ("Border", "邊框與分隔線"),
            ("Hover", "滑鼠移到選單項目、按鈕上的底色"),
            ("Text", "介面文字"),
            ("DimText", "次要文字（路徑、提示、搜尋計數）"),
            ("TitleText", "標題文字（側邊欄標題、說明標題）"),
            ("Accent", "強調色（輸入框焦點外框、頁籤底線）"),
            ("InputBack", "輸入框背景"),
            ("SidebarBack", "側邊欄背景"),
            ("ItemHover", "側邊欄項目：滑鼠移過的底色"),
            ("ItemActive", "側邊欄項目：目前檔案的底色"),
            ("ActiveText", "目前檔案的文字、選單列右側的搜尋／取代／關閉"),
            ("OpenText", "最近、書籤清單中，正開著的檔案"),
            ("FolderText", "資料夾名稱、書籤金星"),
            ("FindMark", "搜尋標記（會以半透明疊在文字上）"),
            ("FindNoMatch", "搜尋找不到時，搜尋框的底色"),
            ("ToggleOn", "開啟狀態的切換鈕（Aa）底色"),
            ("ToggleOnText", "開啟狀態的切換鈕文字"),
            ("CloseHover", "清單上 ✕ 的滑鼠移過顏色"),
            ("TitleBar", "視窗標題列底色（Windows 11 才有效；留空＝依系統）"),
            ("TitleBarText", "視窗標題列文字（Windows 11 才有效；留空＝依系統）"),
        };

        static readonly Dictionary<string, Color> builtIn = Snapshot();
        public static string CurrentId { get; private set; } = DefaultId;
        public static string CurrentName { get; private set; } = "Dark";

        static Dictionary<string, Color> Snapshot()
        {
            var d = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, _) in Keys) d[k] = (Color)Field(k).GetValue(null);
            return d;
        }

        static FieldInfo Field(string key) => typeof(DarkTheme).GetField(key, BindingFlags.Public | BindingFlags.Static);

        /// <summary>程式啟動時呼叫：補上內建主題檔，然後載入設定指定的主題（找不到就用深色）。</summary>
        public static void Init(string id)
        {
            try { EnsureBuiltIns(); } catch { }
            if (!Load(id)) Load(DefaultId);
        }

        public static bool Load(string id)
        {
            // 先回到內建值，主題檔沒寫的顏色才不會殘留上一個主題的
            foreach (var kv in builtIn) Field(kv.Key).SetValue(null, kv.Value);
            CurrentId = DefaultId; CurrentName = "Dark";
            if (string.IsNullOrWhiteSpace(id)) return false;
            var path = Path.Combine(Dir, id + ".ini");
            if (!File.Exists(path)) return id.Equals(DefaultId, StringComparison.OrdinalIgnoreCase);
            Dictionary<string, string> d;
            try { d = AppSettings.ReadIni(path); } catch { return false; }
            foreach (var (k, _) in Keys)
            {
                var c = AppSettings.GetColor(d, k, Color.Empty);
                if (c != Color.Empty) Field(k).SetValue(null, c);
            }
            CurrentId = id;
            CurrentName = d.TryGetValue("Name", out var n) && n.Length > 0 ? n : id;
            return true;
        }

        /// <summary>列出 Themes 資料夾裡的所有主題：（檔名, 顯示名稱）。</summary>
        public static List<(string Id, string Name)> List()
        {
            var list = new List<(string, string)>();
            try
            {
                foreach (var f in Directory.GetFiles(Dir, "*.ini"))
                {
                    string id = Path.GetFileNameWithoutExtension(f), name = id;
                    try { if (AppSettings.ReadIni(f).TryGetValue("Name", out var n) && n.Length > 0) name = n; } catch { }
                    list.Add((id, name));
                }
            }
            catch { }
            if (!list.Exists(t => t.Item1.Equals(DefaultId, StringComparison.OrdinalIgnoreCase))) list.Insert(0, (DefaultId, "Dark"));
            list.Sort((a, b) => a.Item1.Equals(DefaultId, StringComparison.OrdinalIgnoreCase) ? -1
                              : b.Item1.Equals(DefaultId, StringComparison.OrdinalIgnoreCase) ? 1
                              : string.Compare(a.Item2, b.Item2, StringComparison.CurrentCulture));
            return list;
        }

        // ───────────── 內建主題 ─────────────

        /// <summary>
        /// 內建主題檔（專案的 themes 資料夾，編譯時嵌入 exe，資源名稱 Themes.檔名.ini）。
        /// Themes 資料夾缺少某個內建主題時補上；已存在的檔案不覆蓋（使用者可能改過）。
        /// </summary>
        static void EnsureBuiltIns()
        {
            Directory.CreateDirectory(Dir);
            var asm = Assembly.GetExecutingAssembly();
            foreach (var res in asm.GetManifestResourceNames())
            {
                if (!res.StartsWith("Themes.", StringComparison.Ordinal) || !res.EndsWith(".ini", StringComparison.OrdinalIgnoreCase)) continue;
                var path = Path.Combine(Dir, res.Substring("Themes.".Length));
                if (File.Exists(path)) continue;
                using (var src = asm.GetManifestResourceStream(res))
                using (var dst = File.Create(path))
                    src.CopyTo(dst);
            }
        }

        static Color Hex(string h) => Color.FromArgb(Convert.ToInt32(h, 16) | unchecked((int)0xFF000000));
    }
}

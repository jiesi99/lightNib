using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace LightNibTheme
{
    /// <summary>介面文字：中文或英文（依 LightNib 的語言設定，沒有設定就依 Windows 語言）。</summary>
    internal static class UI
    {
        public static bool Zh = DetectZh();

        public static string T(string zh, string en) => Zh ? zh : en;

        static bool DetectZh()
        {
            try
            {
                var ini = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.ini");
                if (File.Exists(ini))
                    foreach (var line in File.ReadAllLines(ini, Encoding.UTF8))
                    {
                        var t = line.Trim();
                        if (!t.StartsWith("Language=", StringComparison.OrdinalIgnoreCase)) continue;
                        var v = t.Substring(9).Trim();
                        if (v.Length > 0) return v.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                    }
            }
            catch { }
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "zh";
        }
    }

    /// <summary>主題裡的一個顏色項目。</summary>
    internal sealed class ColorKey
    {
        public string Key, Group, Zh, En;
        public bool Optional;   // 可以留空（標題列：留空＝依系統）
        public string Label => UI.T(Zh, En);
    }

    /// <summary>LightNib 主題檔（Themes\*.ini）：[Theme] Name，[Colors] 各項 #RRGGBB。</summary>
    internal sealed class ThemeFile
    {
        public const string GEditor = "editor", GSidebar = "sidebar", GPanel = "panel", GTitle = "title";

        /// <summary>所有顏色，順序與 LightNib 主題檔相同。En 說明也直接寫進主題檔的註解（主題檔註解一律英文）。</summary>
        public static readonly ColorKey[] Keys =
        {
            K("Back", GEditor, "編輯區背景", "Editor background"),
            K("EditorText", GEditor, "編輯區文字（偏好設定的「文字顏色」可以蓋過它）", "Editor text"),
            K("LineNumber", GEditor, "行號", "Line numbers"),
            K("CurrentLine", GEditor, "游標所在行的底色", "Current line background"),
            K("Selection", GEditor, "選取文字的底色", "Selection background"),
            K("Caret", GEditor, "游標", "Caret"),
            K("Panel", GPanel, "選單列、狀態列、搜尋列、對話框的背景", "Menu bar, status bar, find bar, dialogs"),
            K("Border", GPanel, "邊框與分隔線", "Borders and separators"),
            K("Hover", GPanel, "滑鼠移到選單項目、按鈕上的底色", "Menu item / button hover"),
            K("Text", GPanel, "介面文字", "Interface text"),
            K("DimText", GPanel, "次要文字（路徑、提示、搜尋計數）", "Secondary text (paths, hints, counts)"),
            K("TitleText", GPanel, "標題文字（側邊欄標題、說明標題）", "Headings"),
            K("Accent", GPanel, "強調色（輸入框焦點外框、頁籤底線）", "Accent (focus border, tab underline)"),
            K("InputBack", GPanel, "輸入框背景", "Input box background"),
            K("SidebarBack", GSidebar, "側邊欄背景", "Sidebar background"),
            K("ItemHover", GSidebar, "側邊欄項目：滑鼠移過的底色", "Sidebar item hover"),
            K("ItemActive", GSidebar, "側邊欄項目：目前檔案的底色", "Sidebar current file"),
            K("ActiveText", GSidebar, "目前檔案的文字、選單列右側的搜尋／取代／關閉", "Current file text, Find / Replace / Close"),
            K("OpenText", GSidebar, "最近、書籤清單中，正開著的檔案", "Open files in Recent / Bookmarks"),
            K("FolderText", GSidebar, "資料夾名稱、書籤金星", "Folder names, bookmark star"),
            K("FindMark", GEditor, "搜尋標記（會以半透明疊在文字上）", "Find highlight (semi-transparent)"),
            K("FindNoMatch", GPanel, "搜尋找不到時，搜尋框的底色", "Find box when nothing matches"),
            K("ToggleOn", GPanel, "開啟狀態的切換鈕（Aa）底色", "Toggle button (Aa) when on"),
            K("ToggleOnText", GPanel, "開啟狀態的切換鈕文字", "Toggle button text when on"),
            K("CloseHover", GSidebar, "清單上 ✕ 的滑鼠移過顏色", "✕ in lists on hover"),
            K("TitleBar", GTitle, "視窗標題列底色（Windows 11 才有效；留空＝依系統）", "Window title bar (Windows 11; empty = system)", true),
            K("TitleBarText", GTitle, "視窗標題列文字（Windows 11 才有效；留空＝依系統）", "Title bar text (Windows 11; empty = system)", true),
        };

        static ColorKey K(string key, string group, string zh, string en, bool optional = false)
            => new ColorKey { Key = key, Group = group, Zh = zh, En = en, Optional = optional };

        /// <summary>LightNib 內建深色主題：主題檔沒寫到的顏色用這些值。</summary>
        public static readonly Dictionary<string, string> DarkDefaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Back"] = "#1E1E1E", ["EditorText"] = "#D4D4D4", ["LineNumber"] = "#858585", ["CurrentLine"] = "#262628",
            ["Selection"] = "#264F78", ["Caret"] = "#AEAFAD", ["Panel"] = "#252526", ["Border"] = "#3C3C3C",
            ["Hover"] = "#3E3E40", ["Text"] = "#D4D4D4", ["DimText"] = "#858585", ["TitleText"] = "#ECECEC",
            ["Accent"] = "#4E9CE6", ["InputBack"] = "#3C3C3C", ["SidebarBack"] = "#171718", ["ItemHover"] = "#222225",
            ["ItemActive"] = "#252938", ["ActiveText"] = "#9DB8F5", ["OpenText"] = "#9FD8AE", ["FolderText"] = "#DCC28C",
            ["FindMark"] = "#E8A24C", ["FindNoMatch"] = "#5A1D1D", ["ToggleOn"] = "#2A4A75", ["ToggleOnText"] = "#FFFFFF",
            ["CloseHover"] = "#FFFFFF", ["TitleBar"] = "", ["TitleBarText"] = "",
        };

        public string Path;     // null = 還沒存過的新主題
        public string Name = "";
        /// <summary>key → 顏色；Color.Empty 代表留空（只有標題列可以留空）。</summary>
        public readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);

        public string Id => Path != null ? System.IO.Path.GetFileNameWithoutExtension(Path) : null;

        public static ThemeFile CreateDefault(string name)
        {
            var t = new ThemeFile { Name = name };
            foreach (var k in Keys) t.Colors[k.Key] = Parse(DarkDefaults[k.Key]);
            return t;
        }

        public static ThemeFile Load(string path)
        {
            var t = CreateDefault(System.IO.Path.GetFileNameWithoutExtension(path));
            t.Path = path;
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                var line = raw.Trim().TrimStart('﻿');
                if (line.Length == 0 || line[0] == ';' || line[0] == '#' || line[0] == '[') continue;
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                string k = line.Substring(0, i).Trim(), v = line.Substring(i + 1).Trim();
                if (k.Equals("Name", StringComparison.OrdinalIgnoreCase)) { if (v.Length > 0) t.Name = v; continue; }
                if (!t.Colors.ContainsKey(k)) continue;
                var c = Parse(v);
                if (c != Color.Empty || v.Length == 0) t.Colors[k] = c;
            }
            return t;
        }

        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("; LightNib theme (made with LightNibTheme " + Program.Version + ")");
            sb.AppendLine("; Colors are #RRGGBB. Colors left out use the built-in Dark theme.");
            sb.AppendLine("; How to make your own theme: Help (F1) > Themes.");
            sb.AppendLine();
            sb.AppendLine("[Theme]");
            sb.AppendLine("; Name shown in the Theme menu");
            sb.AppendLine("Name=" + Name);
            sb.AppendLine();
            sb.AppendLine("[Colors]");
            foreach (var k in Keys)
            {
                sb.AppendLine("; " + k.En);
                sb.AppendLine(k.Key + "=" + Hex(Colors[k.Key]));
            }
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString().Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(true));
            if (File.Exists(path)) File.Replace(tmp, path, null, true);
            else File.Move(tmp, path);
            Path = path;
        }

        public ThemeFile Clone()
        {
            var t = new ThemeFile { Path = Path, Name = Name };
            foreach (var kv in Colors) t.Colors[kv.Key] = kv.Value;
            return t;
        }

        public bool SameColors(ThemeFile o)
        {
            if (o == null || Name != o.Name) return false;
            foreach (var kv in Colors) if (!o.Colors.TryGetValue(kv.Key, out var c) || c.ToArgb() != kv.Value.ToArgb()) return false;
            return true;
        }

        /// <summary>取顏色；留空的標題列顏色依明暗給一個像系統的預設值（只用於預覽）。</summary>
        public Color Get(string key)
        {
            var c = Colors[key];
            if (c != Color.Empty) return c;
            bool dark = Palette.IsDark(Colors["Back"]);
            if (key == "TitleBar") return dark ? Color.FromArgb(0x20, 0x20, 0x20) : Color.FromArgb(0xF3, 0xF3, 0xF3);
            return dark ? Color.White : Color.Black;
        }

        public static Color Parse(string v)
        {
            if (v == null) return Color.Empty;
            v = v.Trim().TrimStart('#');
            if (v.Length == 6 && int.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb))
                return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
            return Color.Empty;
        }

        public static string Hex(Color c) => c == Color.Empty ? "" : "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");

        /// <summary>檔名可用的主題名稱：去掉不合法字元，空白改成底線。</summary>
        public static string SafeFileName(string name)
        {
            var sb = new StringBuilder();
            foreach (var ch in name.Trim())
                sb.Append(Array.IndexOf(System.IO.Path.GetInvalidFileNameChars(), ch) >= 0 ? '_' : ch == ' ' ? '_' : ch);
            var s = sb.ToString().Trim('.', '_');
            return s.Length > 0 ? s : "MyTheme";
        }
    }
}

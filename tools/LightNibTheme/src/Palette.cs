using System;
using System.Drawing;

namespace LightNibTheme
{
    /// <summary>顏色計算，以及「由背景色＋強調色自動產生整套配色」。</summary>
    internal static class Palette
    {
        /// <summary>相對亮度 0～1（sRGB 近似）。</summary>
        public static double Luma(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

        public static bool IsDark(Color c) => Luma(c) < 0.5;

        /// <summary>a 往 b 混合 t（0 = a，1 = b）。</summary>
        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(255,
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        static readonly Color White = Color.FromArgb(255, 255, 255, 255), Black = Color.FromArgb(255, 0, 0, 0);

        // ── HSL ──
        public static void ToHsl(Color c, out double h, out double s, out double l)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            l = (max + min) / 2;
            if (max == min) { h = 0; s = 0; return; }
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
            else if (max == g) h = (b - r) / d + 2;
            else h = (r - g) / d + 4;
            h *= 60;
        }

        public static Color FromHsl(double h, double s, double l)
        {
            h = ((h % 360) + 360) % 360 / 360.0;
            s = Math.Max(0, Math.Min(1, s)); l = Math.Max(0, Math.Min(1, l));
            if (s == 0) { int v = (int)Math.Round(l * 255); return Color.FromArgb(255, v, v, v); }
            double q = l < 0.5 ? l * (1 + s) : l + s - l * s, p = 2 * l - q;
            double Hue(double t)
            {
                if (t < 0) t += 1; if (t > 1) t -= 1;
                if (t < 1.0 / 6) return p + (q - p) * 6 * t;
                if (t < 1.0 / 2) return q;
                if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
                return p;
            }
            return Color.FromArgb(255, (int)Math.Round(Hue(h + 1.0 / 3) * 255), (int)Math.Round(Hue(h) * 255), (int)Math.Round(Hue(h - 1.0 / 3) * 255));
        }

        /// <summary>
        /// 由背景色和強調色推算整套主題。背景的明暗決定是深色還是淺色主題；
        /// 介面各層的底色從背景微調亮度，文字從背景往白（或黑）推，帶一點背景的色調，
        /// 綠色／金色／橘色等提示色取強調色的飽和度，讓整體色調一致。
        /// </summary>
        public static void Generate(ThemeFile t, Color back, Color accent)
        {
            bool dark = IsDark(back);
            Color ink = dark ? White : Black;          // 文字方向
            ToHsl(accent, out _, out double aS, out _);
            double satHint = Math.Max(0.35, Math.Min(0.7, aS));

            Color text = Mix(back, ink, dark ? 0.80 : 0.86);
            void Set(string k, Color c) => t.Colors[k] = c;

            Set("Back", back);
            Set("EditorText", text);
            Set("Text", text);
            Set("TitleText", Mix(back, ink, dark ? 0.90 : 0.93));
            Set("DimText", Mix(back, ink, dark ? 0.48 : 0.55));
            Set("LineNumber", Mix(back, ink, dark ? 0.45 : 0.42));
            Set("CurrentLine", Mix(back, dark ? ink : accent, dark ? 0.035 : 0.05));
            Set("Selection", Mix(back, accent, dark ? 0.42 : 0.30));
            Set("Caret", Mix(back, ink, dark ? 0.70 : 0.88));

            Set("Panel", Mix(back, ink, dark ? 0.03 : 0.045));
            Set("SidebarBack", dark ? Mix(back, Black, 0.25) : Mix(back, Black, 0.08));
            Set("Border", Mix(back, ink, dark ? 0.14 : 0.18));
            Set("Hover", Mix(back, ink, dark ? 0.14 : 0.11));
            Set("InputBack", dark ? Mix(back, ink, 0.12) : back);
            Set("ItemHover", Mix(t.Colors["SidebarBack"], ink, dark ? 0.05 : 0.06));
            Set("ItemActive", Mix(t.Colors["SidebarBack"], accent, dark ? 0.16 : 0.15));

            Set("Accent", accent);
            Set("ActiveText", dark ? Mix(accent, White, 0.40) : Mix(accent, Black, 0.20));
            Set("OpenText", FromHsl(140, satHint, dark ? 0.73 : 0.30));
            Set("FolderText", FromHsl(40, satHint, dark ? 0.70 : 0.30));
            Set("FindMark", FromHsl(32, 0.80, 0.60));
            Set("FindNoMatch", Mix(back, Color.FromArgb(255, 0xD0, 0x30, 0x30), dark ? 0.30 : 0.22));
            Set("ToggleOn", dark ? Mix(back, accent, 0.50) : accent);
            Set("ToggleOnText", Luma(t.Colors["ToggleOn"]) < 0.55 ? White : Black);
            Set("CloseHover", dark ? White : Black);

            Set("TitleBar", t.Colors["Panel"]);
            Set("TitleBarText", text);
        }
    }
}

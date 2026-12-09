using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LightNib
{
    internal static class DarkTheme
    {
        public static Color Back = Color.FromArgb(0x1E, 0x1E, 0x1E);
        public static Color Panel = Color.FromArgb(0x25, 0x25, 0x26);
        public static Color Border = Color.FromArgb(0x3C, 0x3C, 0x3C);
        public static Color Hover = Color.FromArgb(0x3E, 0x3E, 0x40);
        public static Color Text = Color.FromArgb(0xD4, 0xD4, 0xD4);
        public static Color DimText = Color.FromArgb(0x85, 0x85, 0x85);
        public static Color Selection = Color.FromArgb(0x26, 0x4F, 0x78);
        public static Color CurrentLine = Color.FromArgb(0x26, 0x26, 0x28);
        public static Color Caret = Color.FromArgb(0xAE, 0xAF, 0xAD);
        public static Color Accent = Color.FromArgb(0x4E, 0x9C, 0xE6);
        public static Color FolderText = Color.FromArgb(0xDC, 0xC2, 0x8C);
        public static Color InputBack = Color.FromArgb(0x3C, 0x3C, 0x3C);
        // 側邊欄（比編輯區再暗一點，項目用圓角卡片）
        public static Color SidebarBack = Color.FromArgb(0x17, 0x17, 0x18);
        public static Color ItemHover = Color.FromArgb(0x22, 0x22, 0x25);
        public static Color ItemActive = Color.FromArgb(0x25, 0x29, 0x38);
        public static Color ActiveText = Color.FromArgb(0x9D, 0xB8, 0xF5);
        public static Color OpenText = Color.FromArgb(0x9F, 0xD8, 0xAE);   // 最近／書籤裡已開啟的檔案
        public static Color TitleText = Color.FromArgb(0xEC, 0xEC, 0xEC);
        // 以下為主題系統加入的項目（原本寫死在各處）
        public static Color EditorText = Color.FromArgb(0xD4, 0xD4, 0xD4);
        public static Color LineNumber = Color.FromArgb(0x85, 0x85, 0x85);
        public static Color FindMark = Color.FromArgb(0xE8, 0xA2, 0x4C);
        public static Color FindNoMatch = Color.FromArgb(0x5A, 0x1D, 0x1D);
        public static Color ToggleOn = Color.FromArgb(0x2A, 0x4A, 0x75);
        public static Color ToggleOnText = Color.FromArgb(0xFF, 0xFF, 0xFF);
        public static Color CloseHover = Color.FromArgb(0xFF, 0xFF, 0xFF);
        // 標題列（Windows 11 才支援；Color.Empty = 不指定，依系統暗色／淺色）
        public static Color TitleBar = Color.Empty;
        public static Color TitleBarText = Color.Empty;

        /// <summary>背景是暗色時，捲軸與標題列用 Windows 暗色樣式；淺色主題則用一般樣式。</summary>
        public static bool IsDark => Back.GetBrightness() < 0.5f;

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        // Windows 未公開但穩定的暗色模式 API（Notepad++、檔案總管都用這組）
        [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
        [DllImport("uxtheme.dll", EntryPoint = "#133")] static extern bool AllowDarkModeForWindow(IntPtr hwnd, bool allow);
        [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        /// <summary>程式啟動時呼叫一次：允許整個程式使用暗色捲軸與選單（Windows 10 1903 以上）。</summary>
        public static void EnableAppDarkMode()
        {
            try { SetPreferredAppMode(IsDark ? 2 : 3); FlushMenuThemes(); }   // 2 = ForceDark、3 = ForceLight
            catch { }
        }

        /// <summary>讓清單、樹狀、編輯區的捲軸使用 Windows 的暗色樣式。</summary>
        public static void ApplyControl(Control c)
        {
            try
            {
                var h = c.Handle;
                try { AllowDarkModeForWindow(h, IsDark); } catch { }
                SetWindowTheme(h, IsDark ? "DarkMode_Explorer" : "Explorer", null);
                SendMessage(h, 0x031A /* WM_THEMECHANGED */, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Windows 10 1809+ / 11 的暗色標題列。</summary>
        public static void ApplyTitleBar(IntPtr hwnd)
        {
            int on = IsDark ? 1 : 0;
            try
            {
                if (DwmSetWindowAttribute(hwnd, 20, ref on, 4) != 0)   // DWMWA_USE_IMMERSIVE_DARK_MODE
                    DwmSetWindowAttribute(hwnd, 19, ref on, 4);        // 舊版 Windows 10 的編號
                // Windows 11：主題指定的標題列底色、文字色（Windows 10 會忽略）
                if (TitleBar != Color.Empty)
                {
                    int bg = ColorRef(TitleBar);
                    DwmSetWindowAttribute(hwnd, 35, ref bg, 4);         // DWMWA_CAPTION_COLOR
                    DwmSetWindowAttribute(hwnd, 34, ref bg, 4);         // DWMWA_BORDER_COLOR
                }
                if (TitleBarText != Color.Empty)
                {
                    int fg = ColorRef(TitleBarText);
                    DwmSetWindowAttribute(hwnd, 36, ref fg, 4);         // DWMWA_TEXT_COLOR
                }
            }
            catch { }
        }

        static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);   // Win32 COLORREF = 0x00BBGGRR

        public static void Apply(ToolStrip strip)
        {
            strip.Renderer = new DarkRenderer();
            strip.BackColor = Panel;
            strip.ForeColor = Text;
            bool isDropDown = strip is ToolStripDropDown;
            foreach (ToolStripItem it in strip.Items) ApplyItem(it, isDropDown);
        }

        // 選單項目上下各加 3 像素（約為原本高度的 1.3 倍）
        static readonly Padding MenuItemPadding = new Padding(0, 3, 0, 3);

        static void ApplyItem(ToolStripItem it, bool inDropDown)
        {
            it.ForeColor = Text;
            if (inDropDown && it is ToolStripMenuItem) it.Padding = MenuItemPadding;
            if (it is ToolStripDropDownItem dd)
            {
                dd.DropDown.BackColor = Panel;
                foreach (ToolStripItem c in dd.DropDownItems) ApplyItem(c, true);
            }
        }

        /// <summary>選單項目加了上下間距後，文字（含快捷鍵）改成在整個項目高度內垂直置中。</summary>
        sealed class DarkRenderer : ToolStripProfessionalRenderer
        {
            public DarkRenderer() : base(new Colors()) { RoundedEdges = false; }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (e.Item is ToolStripMenuItem && e.Item.IsOnDropDown)
                {
                    var r = e.TextRectangle;
                    e.TextRectangle = new Rectangle(r.X, 0, r.Width, e.Item.Height);
                    e.TextFormat = (e.TextFormat & ~(TextFormatFlags.Top | TextFormatFlags.Bottom))
                                   | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
                }
                base.OnRenderItemText(e);
            }
        }

        sealed class Colors : ProfessionalColorTable
        {
            public override Color MenuStripGradientBegin => Panel;
            public override Color MenuStripGradientEnd => Panel;
            public override Color ToolStripDropDownBackground => Panel;
            public override Color ImageMarginGradientBegin => Panel;
            public override Color ImageMarginGradientMiddle => Panel;
            public override Color ImageMarginGradientEnd => Panel;
            public override Color MenuBorder => Border;
            public override Color MenuItemBorder => Hover;
            public override Color MenuItemSelected => Hover;
            public override Color MenuItemSelectedGradientBegin => Hover;
            public override Color MenuItemSelectedGradientEnd => Hover;
            public override Color MenuItemPressedGradientBegin => Hover;
            public override Color MenuItemPressedGradientMiddle => Hover;
            public override Color MenuItemPressedGradientEnd => Hover;
            public override Color SeparatorDark => Border;
            public override Color SeparatorLight => Border;
            public override Color StatusStripGradientBegin => Panel;
            public override Color StatusStripGradientEnd => Panel;
            public override Color ToolStripBorder => Panel;
            public override Color ToolStripGradientBegin => Panel;
            public override Color ToolStripGradientMiddle => Panel;
            public override Color ToolStripGradientEnd => Panel;
            public override Color ButtonSelectedHighlight => Hover;
            public override Color ButtonSelectedGradientBegin => Hover;
            public override Color ButtonSelectedGradientMiddle => Hover;
            public override Color ButtonSelectedGradientEnd => Hover;
            public override Color ButtonSelectedBorder => Hover;
            public override Color CheckBackground => Hover;
            public override Color CheckSelectedBackground => Hover;
        }
    }
}

using System;
using System.Drawing;
using Microsoft.Win32;

namespace HyperShot
{
    /// <summary>
    /// Colour tokens of the design (design spec, section 3.1). Panels, menus, tooltips and the settings window
    /// follow the dark or light theme; the selection frame, dim, accent-fill and record buttons do not.
    /// </summary>
    internal sealed class Theme
    {
        public bool Light;

        // theme-independent tokens
        public static readonly Color Accent = Hex(0x3D9BFF);
        public static readonly Color AccentFill = Hex(0x1F6FD9);
        public static readonly Color AccentFillHover = Hex(0x1C66C9);
        public static readonly Color AccentFillPressed = Hex(0x17549F);
        public static readonly Color Record = Hex(0xD92D27);
        public static readonly Color RecordHover = Hex(0xC4241E);
        public static readonly Color RecordPressed = Hex(0xA81E19);
        public static readonly Color PausedDot = Hex(0x8A8F99);
        public static readonly Color TrayRecDot = Hex(0xFF453A);
        public static readonly Color Dim = Color.FromArgb(128, 0, 0, 0);
        public static readonly Color TextVeil = Color.FromArgb(128, 0, 0, 0);
        public static readonly Color FrameHairline = Color.FromArgb(77, 0, 0, 0);
        public static readonly Color TextSelection = Color.FromArgb(128, AccentFill);
        public static readonly Color ChipOutline = Color.FromArgb(71, 255, 255, 255);

        // themed tokens
        public Color RecDot { get { return Light ? Hex(0xD92D27) : Hex(0xFF453A); } }
        public Color Panel { get { return Light ? Color.FromArgb(245, 255, 255, 255) : Color.FromArgb(240, 0x1C, 0x1D, 0x21); } }
        public Color PanelOpaque { get { return Light ? Color.White : Hex(0x1C1D21); } }
        public Color PanelBorder { get { return Light ? Hex(0xD3D6DD) : Hex(0x383A42); } }
        public Color Icon { get { return Light ? Hex(0x24262C) : Hex(0xE9EBF0); } }
        public Color Text { get { return Light ? Hex(0x1E2025) : Hex(0xE9EBF0); } }
        public Color TextSecondary { get { return Light ? Hex(0x5A5F6A) : Hex(0xA9ADB8); } }
        public Color Hover { get { return Light ? Color.FromArgb(15, 0, 0, 0) : Color.FromArgb(26, 255, 255, 255); } }
        public Color Pressed { get { return Light ? Color.FromArgb(28, 0, 0, 0) : Color.FromArgb(43, 255, 255, 255); } }
        public Color Separator { get { return Light ? Hex(0xDADDE3) : Hex(0x3A3C44); } }
        public Color TooltipFill { get { return Light ? Color.White : Hex(0x2A2B31); } }
        public Color TooltipBorder { get { return Light ? Hex(0xD3D6DD) : Hex(0x40424A); } }
        public Color KeyChipFill { get { return Light ? Color.FromArgb(18, 0, 0, 0) : Color.FromArgb(31, 255, 255, 255); } }
        public Color KeyChipText { get { return Light ? Hex(0x3B3F48) : Hex(0xD5D8DF); } }
        public Color SelectedTint { get { return Light ? Color.FromArgb(31, AccentFill) : Color.FromArgb(46, Accent); } }
        public Color SelectedText { get { return Light ? Hex(0x1A5CB8) : Hex(0x8CC2FF); } }
        public Color Field { get { return Light ? Color.White : Hex(0x141518); } }
        public Color FieldBorder { get { return Light ? Hex(0xC9CDD5) : Hex(0x40424A); } }
        public Color NavBackground { get { return Light ? Hex(0xF4F5F7) : Hex(0x17181B); } }
        public Color PaletteRing { get { return Light ? Hex(0x24262C) : Color.White; } }

        public static Color Hex(int rgb)
        {
            return Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
        }

        public static Color Alpha(Color c, double a)
        {
            return Color.FromArgb((int)Math.Round(c.A * a), c.R, c.G, c.B);
        }

        // ------------------------------------------------------------------ current theme

        private static Theme current = new Theme();
        public static Theme Current { get { return current; } }

        /// <summary>Applies Theme=system|dark|light; "system" follows the Windows app theme.</summary>
        public static void Apply(string setting)
        {
            string s = (setting ?? "system").ToLowerInvariant();
            Theme t = new Theme();
            if (s == "light") t.Light = true;
            else if (s == "dark") t.Light = false;
            else t.Light = ReadPersonalize("AppsUseLightTheme", false);
            current = t;
        }

        /// <summary>Taskbar theme (for the tray icon): true when the taskbar is light.</summary>
        public static bool TaskbarLight { get { return ReadPersonalize("SystemUsesLightTheme", false); } }

        private static bool ReadPersonalize(string name, bool fallback)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue(name);
                    if (v is int) return (int)v != 0;
                }
            }
            catch (Exception) { }
            return fallback;
        }
    }
}

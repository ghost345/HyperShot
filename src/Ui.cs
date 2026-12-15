using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HyperShot
{
    /// <summary>
    /// Shared painting of the design components: panels with shadow, key chips, tooltips, pills, spinners.
    /// All sizes are given at 100 % and multiplied by the monitor scale S.
    /// </summary>
    internal static class Ui
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct ICONINFO
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [DllImport("user32.dll")] private static extern bool GetIconInfo(IntPtr hIcon, ref ICONINFO info);
        [DllImport("user32.dll")] private static extern IntPtr CreateIconIndirect(ref ICONINFO info);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr hIcon);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);

        /// <summary>Picture of the crosshair cursor; <paramref name="c"/> is the hotspot (centre).</summary>
        internal static Bitmap CrossBitmap(float S, out int c)
        {
            int n = Math.Max(32, (int)Math.Round(32 * S));
            if (n % 2 == 0) n++;
            c = n / 2; int arm = (int)Math.Round(11 * S), gap = Math.Max(2, (int)Math.Round(3 * S));
            float core = Math.Max(1f, (float)Math.Round(1.2f * S)), edge = core + 2f * Math.Max(1f, (float)Math.Round(S));
            Bitmap b = new Bitmap(n, n, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                PointF[][] arms = {
                    new PointF[] { new PointF(c - arm, c), new PointF(c - gap, c) },
                    new PointF[] { new PointF(c + gap, c), new PointF(c + arm, c) },
                    new PointF[] { new PointF(c, c - arm), new PointF(c, c - gap) },
                    new PointF[] { new PointF(c, c + gap), new PointF(c, c + arm) } };
                using (Pen dark = new Pen(Color.FromArgb(230, 0, 0, 0), edge))
                using (Pen light = new Pen(Color.White, core))
                {
                    dark.StartCap = dark.EndCap = LineCap.Square;
                    foreach (PointF[] a in arms) g.DrawLine(dark, a[0].X + 0.5f, a[0].Y + 0.5f, a[1].X + 0.5f, a[1].Y + 0.5f);
                    foreach (PointF[] a in arms) g.DrawLine(light, a[0].X + 0.5f, a[0].Y + 0.5f, a[1].X + 0.5f, a[1].Y + 0.5f);
                    // centre dot
                    g.FillRectangle(Brushes.Black, c - 1, c - 1, 3, 3);
                    g.FillRectangle(Brushes.White, c, c, 1, 1);
                }
            }
            return b;
        }

        /// <summary>
        /// Crosshair cursor: white lines with a dark outline, so it shows on white, black and busy backgrounds
        /// (the system cross is a thin black line). Falls back to the system cross if it cannot be made.
        /// </summary>
        public static Cursor CrossCursor(float S)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return Cursors.Cross;
            try
            {
                int c;
                using (Bitmap b = CrossBitmap(S, out c))
                {
                    IntPtr hIcon = b.GetHicon();
                    ICONINFO info = new ICONINFO();
                    GetIconInfo(hIcon, ref info);
                    DestroyIcon(hIcon);
                    info.fIcon = false;
                    info.xHotspot = c;
                    info.yHotspot = c;
                    IntPtr hCur = CreateIconIndirect(ref info);
                    if (info.hbmMask != IntPtr.Zero) DeleteObject(info.hbmMask);
                    if (info.hbmColor != IntPtr.Zero) DeleteObject(info.hbmColor);
                    if (hCur == IntPtr.Zero) return Cursors.Cross;
                    return new Cursor(hCur);
                }
            }
            catch (Exception) { return Cursors.Cross; }
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(Math.Min(r.Width, r.Height), radius * 2);
            if (d < 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, RectangleF r, float radius, Color c)
        {
            using (GraphicsPath p = Round(r, radius))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        /// <summary>Outline drawn on the inner edge of the shape.</summary>
        public static void Stroke(Graphics g, RectangleF r, float radius, Color c, float width)
        {
            RectangleF ri = RectangleF.Inflate(r, -width / 2f, -width / 2f);
            using (GraphicsPath p = Round(ri, Math.Max(0, radius - width / 2f)))
            using (Pen pen = new Pen(c, width))
                g.DrawPath(pen, p);
        }

        /// <summary>Panel shadow (spec 3.5): offset rounded rectangles, no blur.</summary>
        public static void Shadow(Graphics g, RectangleF r, float radius, float S, Theme t)
        {
            int[] a = t.Light ? new int[] { 15, 23, 15, 8 } : new int[] { 56, 31, 20, 10 };
            RectangleF r1 = r; r1.Offset(0, Math.Max(1, (float)Math.Round(S)));
            Fill(g, r1, radius, Color.FromArgb(a[0], 0, 0, 0));
            float dy = (float)Math.Round(4 * S);
            for (int i = 1; i <= 3; i++)
            {
                float k = (float)Math.Round(i * S);
                RectangleF ri = RectangleF.Inflate(r, k, k);
                ri.Offset(0, dy);
                Fill(g, ri, radius + k, Color.FromArgb(a[i], 0, 0, 0));
            }
        }

        /// <summary>Panel: shadow, fill, 1 px border on the inner edge.</summary>
        public static void Panel(Graphics g, RectangleF r, float radius, float S, Theme t, Color fill, Color border)
        {
            Shadow(g, r, radius, S, t);
            Fill(g, r, radius, fill);
            if (border.A > 0) Stroke(g, r, radius, border, Math.Max(1f, (float)Math.Floor(S)));
        }

        public static void Panel(Graphics g, RectangleF r, float radius, float S, Theme t)
        {
            Panel(g, r, radius, S, t, t.Panel, t.PanelBorder);
        }

        // ------------------------------------------------------------------ fonts and text

        public static Font Font(float px, bool semibold)
        {
            if (semibold)
            {
                Font f = new Font("Segoe UI Semibold", px, FontStyle.Regular, GraphicsUnit.Pixel);
                if (f.Name == "Segoe UI Semibold") return f;
                f.Dispose();
                return new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
            }
            return new Font("Segoe UI", px, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        private static StringFormat typo;
        public static StringFormat Typo
        {
            get
            {
                if (typo == null)
                {
                    typo = (StringFormat)StringFormat.GenericTypographic.Clone();
                    typo.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                }
                return typo;
            }
        }

        public static float TextWidth(Graphics g, string s, Font f)
        {
            if (string.IsNullOrEmpty(s)) return 0;
            return g.MeasureString(s, f, PointF.Empty, Typo).Width;
        }

        /// <summary>Draws one line of text vertically centred on <paramref name="cy"/>.</summary>
        public static void Text(Graphics g, string s, Font f, Color c, float x, float cy)
        {
            if (string.IsNullOrEmpty(s)) return;
            float h = f.GetHeight(g);
            using (SolidBrush b = new SolidBrush(c))
                g.DrawString(s, f, b, x, cy - h / 2f, Typo);
        }

        /// <summary>Draws digits in cells as wide as the widest digit, so a running timer does not jitter.</summary>
        public static float MonoDigits(Graphics g, string s, Font f, Color c, float x, float cy, bool draw)
        {
            float cell = 0;
            for (char ch = '0'; ch <= '9'; ch++) cell = Math.Max(cell, TextWidth(g, ch.ToString(), f));
            float start = x;
            foreach (char ch in s)
            {
                string one = ch.ToString();
                float w = char.IsDigit(ch) ? cell : TextWidth(g, one, f);
                float ox = char.IsDigit(ch) ? (cell - TextWidth(g, one, f)) / 2f : 0;
                if (draw) Text(g, one, f, c, x + ox, cy);
                x += w;
            }
            return x - start;
        }

        // ------------------------------------------------------------------ rich lines: tooltips, pills, flash

        /// <summary>
        /// A one-line label made of segments. Markup: **bold**, [Key] = key chip, ~secondary~, | = vertical separator,
        /// {icon:name} = 18 px icon, {dot} = red dot. Other text uses the base colour.
        /// </summary>
        public sealed class Rich
        {
            private enum K { Text, Bold, Second, Chip, Sep, Icon, Dot }
            private struct Seg { public K Kind; public string S; }
            private readonly List<Seg> segs = new List<Seg>();
            public float FontPx = 12;

            public Rich(string markup, float fontPx)
            {
                FontPx = fontPx;
                int i = 0;
                while (i < markup.Length)
                {
                    char c = markup[i];
                    if (c == '*' && i + 1 < markup.Length && markup[i + 1] == '*')
                    {
                        int e = markup.IndexOf("**", i + 2);
                        if (e < 0) e = markup.Length;
                        Add(K.Bold, markup.Substring(i + 2, e - i - 2));
                        i = Math.Min(markup.Length, e + 2);
                    }
                    else if (c == '[')
                    {
                        int e = markup.IndexOf(']', i + 1);
                        if (e < 0) e = markup.Length;
                        Add(K.Chip, markup.Substring(i + 1, e - i - 1));
                        i = Math.Min(markup.Length, e + 1);
                    }
                    else if (c == '~')
                    {
                        int e = markup.IndexOf('~', i + 1);
                        if (e < 0) e = markup.Length;
                        Add(K.Second, markup.Substring(i + 1, e - i - 1));
                        i = Math.Min(markup.Length, e + 1);
                    }
                    else if (c == '|') { Add(K.Sep, ""); i++; }
                    else if (c == '{')
                    {
                        int e = markup.IndexOf('}', i + 1);
                        if (e < 0) e = markup.Length;
                        string tag = markup.Substring(i + 1, e - i - 1);
                        if (tag == "dot") Add(K.Dot, "");
                        else Add(K.Icon, tag.StartsWith("icon:") ? tag.Substring(5) : tag);
                        i = Math.Min(markup.Length, e + 1);
                    }
                    else
                    {
                        int e = i;
                        while (e < markup.Length && "*[~|{".IndexOf(markup[e]) < 0) e++;
                        if (e == i) e++;
                        Add(K.Text, markup.Substring(i, e - i));
                        i = e;
                    }
                }
            }

            private void Add(K k, string s)
            {
                if (k == K.Text || k == K.Second || k == K.Bold)
                {
                    s = s.Trim();
                    if (s.Length == 0) return;
                }
                Seg sg; sg.Kind = k; sg.S = s;
                segs.Add(sg);
            }

            /// <summary>Measures (draw = false) or draws the line starting at x, centred on cy. Returns the width.</summary>
            public float Layout(Graphics g, float x, float cy, float S, Theme t, Color text, Color second, bool onAccent, bool draw)
            {
                float gap = 6 * S;
                float start = x;
                using (Font f = Font(FontPx * S, false))
                using (Font fb = Font(13 * S, true))
                using (Font fk = Font(11 * S, true))
                {
                    for (int i = 0; i < segs.Count; i++)
                    {
                        Seg s = segs[i];
                        if (i > 0) x += s.Kind == K.Sep || (i > 0 && segs[i - 1].Kind == K.Sep) ? 8 * S : gap;
                        switch (s.Kind)
                        {
                            case K.Text:
                            case K.Second:
                                if (draw) Ui.Text(g, s.S, f, s.Kind == K.Second ? second : text, x, cy);
                                x += TextWidth(g, s.S, f);
                                break;
                            case K.Bold:
                                if (draw) Ui.Text(g, s.S, fb, text, x, cy);
                                x += TextWidth(g, s.S, fb);
                                break;
                            case K.Chip:
                                x += Chip(g, s.S, fk, x, cy, S, t, onAccent, draw);
                                break;
                            case K.Sep:
                                if (draw)
                                    using (SolidBrush b = new SolidBrush(Theme.Alpha(text, 0.3)))
                                        g.FillRectangle(b, x, cy - 8 * S, Math.Max(1f, (float)Math.Floor(S)), 16 * S);
                                x += Math.Max(1f, (float)Math.Floor(S));
                                break;
                            case K.Icon:
                                if (draw) Icons.Draw(g, s.S, new RectangleF(x, cy - 9 * S, 18 * S, 18 * S), text, text);
                                x += 18 * S;
                                break;
                            case K.Dot:
                                if (draw)
                                    using (SolidBrush b = new SolidBrush(t.RecDot))
                                        g.FillEllipse(b, x + 4 * S, cy - 5 * S, 10 * S, 10 * S);
                                x += 18 * S;
                                break;
                        }
                    }
                }
                return x - start;
            }
        }

        /// <summary>Key chip: 11 Semibold, padding 3 × 5, radius 4.</summary>
        public static float Chip(Graphics g, string key, Font fk, float x, float cy, float S, Theme t, bool onAccent, bool draw)
        {
            float w = TextWidth(g, key, fk) + 10 * S;
            float h = fk.GetHeight(g) + 2 * S;
            if (draw)
            {
                RectangleF r = new RectangleF(x, cy - h / 2f, w, h);
                Fill(g, r, 4 * S, onAccent ? Color.FromArgb(46, 255, 255, 255) : t.KeyChipFill);
                Text(g, key, fk, onAccent ? Color.White : t.KeyChipText, x + 5 * S, cy);
            }
            return w;
        }

        /// <summary>Size of a tooltip / flash / size-label style box for the markup line.</summary>
        public static SizeF BoxSize(Graphics g, Rich rich, float height, float padX, float S, Theme t)
        {
            float w = rich.Layout(g, 0, 0, S, t, t.Text, t.TextSecondary, false, false);
            return new SizeF((float)Math.Ceiling(w + padX * 2 * S), (float)Math.Round(height * S));
        }

        /// <summary>Tooltip/flash box: fill, border, shadow, radius 6, the line inside.</summary>
        public static void Box(Graphics g, Rich rich, RectangleF r, float padX, float S, Theme t, Color fill, Color border)
        {
            Panel(g, r, 6 * S, S, t, fill, border);
            rich.Layout(g, r.X + padX * S, r.Y + r.Height / 2f, S, t, t.Text, t.TextSecondary, false, true);
        }

        // ------------------------------------------------------------------ spinner

        /// <summary>Angle of the spinners: one turn in 800 ms.</summary>
        public static float SpinnerAngle { get { return (Environment.TickCount % 800) * 360f / 800f; } }

        public static void Spinner(Graphics g, RectangleF box, Color c)
        {
            Icons.DrawRotated(g, "spinner", box, c, SpinnerAngle);
        }

        public static void SetQuality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }
    }
}

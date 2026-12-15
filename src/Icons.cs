using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HyperShot
{
    /// <summary>
    /// Draws the design icons (24×24 grid, stroke 1.8, round caps). Data comes from Icons.Data.cs, generated
    /// from the SVG files. Flags of each part: s = stroke with the icon colour, f = fill with the icon colour,
    /// p = fill with the current pen colour (the example red in the SVG).
    /// </summary>
    internal static partial class Icons
    {
        private sealed class Part
        {
            public bool Stroke, Fill, PenFill;
            public float StrokeWidth, Opacity;
            public GraphicsPath Path;
        }

        private static readonly Dictionary<string, Part[]> cache = new Dictionary<string, Part[]>();

        public static bool Has(string name) { return Data.ContainsKey(name); }

        /// <summary>Draws icon <paramref name="name"/> into the square <paramref name="box"/> (20 px × scale in buttons).</summary>
        public static void Draw(Graphics g, string name, RectangleF box, Color fg, Color pen)
        {
            Part[] parts = Get(name);
            if (parts == null) return;
            float k = Math.Min(box.Width, box.Height) / 24f;
            GraphicsState st = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.TranslateTransform(box.X + (box.Width - 24 * k) / 2f, box.Y + (box.Height - 24 * k) / 2f);
            g.ScaleTransform(k, k);
            foreach (Part p in parts)
            {
                if (p.Fill || p.PenFill)
                {
                    Color c = p.PenFill ? pen : fg;
                    using (SolidBrush b = new SolidBrush(Theme.Alpha(c, p.Opacity)))
                        g.FillPath(b, p.Path);
                }
                if (p.Stroke)
                {
                    using (Pen pn = new Pen(Theme.Alpha(fg, p.Opacity), p.StrokeWidth))
                    {
                        pn.StartCap = LineCap.Round;
                        pn.EndCap = LineCap.Round;
                        pn.LineJoin = LineJoin.Round;
                        g.DrawPath(pn, p.Path);
                    }
                }
            }
            g.Restore(st);
        }

        /// <summary>Draws the icon rotated around its centre (spinners).</summary>
        public static void DrawRotated(Graphics g, string name, RectangleF box, Color fg, float degrees)
        {
            GraphicsState st = g.Save();
            float cx = box.X + box.Width / 2f, cy = box.Y + box.Height / 2f;
            g.TranslateTransform(cx, cy);
            g.RotateTransform(degrees);
            g.TranslateTransform(-cx, -cy);
            Draw(g, name, box, fg, fg);
            g.Restore(st);
        }

        private static Part[] Get(string name)
        {
            Part[] parts;
            if (cache.TryGetValue(name, out parts)) return parts;
            string[] src;
            if (!Data.TryGetValue(name, out src)) return null;
            parts = new Part[src.Length];
            for (int i = 0; i < src.Length; i++) parts[i] = Parse(src[i]);
            cache[name] = parts;
            return parts;
        }

        private static float F(string s) { return float.Parse(s, CultureInfo.InvariantCulture); }

        private static Part Parse(string s)
        {
            int bar = s.IndexOf('|');
            string[] head = s.Substring(0, bar).Split(' ');
            Part p = new Part();
            p.Stroke = head[0].IndexOf('s') >= 0;
            p.Fill = head[0].IndexOf('f') >= 0;
            p.PenFill = head[0].IndexOf('p') >= 0;
            p.StrokeWidth = F(head[1]);
            p.Opacity = F(head[2]);
            p.Path = new GraphicsPath();
            string[] t = s.Substring(bar + 1).Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            PointF cur = PointF.Empty;
            int i = 0;
            while (i < t.Length)
            {
                string op = t[i++];
                switch (op)
                {
                    case "M":
                        p.Path.StartFigure();
                        cur = new PointF(F(t[i]), F(t[i + 1])); i += 2;
                        break;
                    case "L":
                        {
                            PointF n = new PointF(F(t[i]), F(t[i + 1])); i += 2;
                            p.Path.AddLine(cur, n);
                            cur = n;
                            break;
                        }
                    case "C":
                        {
                            PointF c1 = new PointF(F(t[i]), F(t[i + 1]));
                            PointF c2 = new PointF(F(t[i + 2]), F(t[i + 3]));
                            PointF n = new PointF(F(t[i + 4]), F(t[i + 5])); i += 6;
                            p.Path.AddBezier(cur, c1, c2, n);
                            cur = n;
                            break;
                        }
                    case "Z":
                        p.Path.CloseFigure();
                        break;
                    case "E":
                        {
                            float cx = F(t[i]), cy = F(t[i + 1]), rx = F(t[i + 2]), ry = F(t[i + 3]); i += 4;
                            p.Path.StartFigure();
                            p.Path.AddEllipse(cx - rx, cy - ry, rx * 2, ry * 2);
                            break;
                        }
                }
            }
            return p;
        }
    }
}

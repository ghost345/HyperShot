using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace HyperShot
{
    internal enum Tool
    {
        None,
        Pen,
        Line,
        Arrow,
        Rect,
        Marker,
        Text
    }

    internal abstract class Shape
    {
        public Color Color;
        public float Width;

        public abstract void Draw(Graphics g);
        public abstract Rectangle Bounds { get; }

        protected static Rectangle Inflate(RectangleF r, float by)
        {
            Rectangle rr = Rectangle.Round(r);
            int m = (int)Math.Ceiling(by) + 2;
            rr.Inflate(m, m);
            return rr;
        }
    }

    internal sealed class StrokeShape : Shape
    {
        public readonly List<PointF> Points = new List<PointF>();
        public bool IsMarker;

        public override void Draw(Graphics g)
        {
            if (Points.Count == 0) return;
            Color c = IsMarker ? Color.FromArgb(110, Color) : Color;
            float w = IsMarker ? Width * 4f : Width;
            using (Pen p = new Pen(c, w))
            {
                p.StartCap = IsMarker ? LineCap.Square : LineCap.Round;
                p.EndCap = IsMarker ? LineCap.Square : LineCap.Round;
                p.LineJoin = LineJoin.Round;
                if (Points.Count == 1)
                {
                    using (SolidBrush b = new SolidBrush(c))
                        g.FillEllipse(b, Points[0].X - w / 2, Points[0].Y - w / 2, w, w);
                }
                else
                {
                    g.DrawLines(p, Points.ToArray());
                }
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                if (Points.Count == 0) return Rectangle.Empty;
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                foreach (PointF p in Points)
                {
                    x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y);
                    x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y);
                }
                return Inflate(RectangleF.FromLTRB(x0, y0, x1, y1), IsMarker ? Width * 4 : Width);
            }
        }
    }

    internal sealed class LineShape : Shape
    {
        public PointF A, B;
        public bool IsArrow;
        public bool IsRect;

        public override void Draw(Graphics g)
        {
            using (Pen p = new Pen(Color, Width))
            {
                p.LineJoin = LineJoin.Round;
                if (IsRect)
                {
                    RectangleF r = RectangleF.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y));
                    g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
                    return;
                }
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (!IsArrow)
                {
                    g.DrawLine(p, A, B);
                    return;
                }
                float dx = B.X - A.X, dy = B.Y - A.Y;
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (len < 1) return;
                float ux = dx / len, uy = dy / len;
                float head = Math.Min(len * 0.6f, Width * 3.2f + 10f);
                float half = head * 0.55f;
                PointF basePt = new PointF(B.X - ux * head, B.Y - uy * head);
                PointF l = new PointF(basePt.X - uy * half, basePt.Y + ux * half);
                PointF r2 = new PointF(basePt.X + uy * half, basePt.Y - ux * half);
                PointF shaftEnd = new PointF(B.X - ux * head * 0.8f, B.Y - uy * head * 0.8f);
                g.DrawLine(p, A, shaftEnd);
                using (SolidBrush b = new SolidBrush(Color))
                    g.FillPolygon(b, new PointF[] { B, l, r2 });
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                RectangleF r = RectangleF.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y));
                return Inflate(r, IsArrow ? Width * 4 + 12 : Width);
            }
        }
    }

    internal sealed class TextShape : Shape
    {
        public PointF Location;
        public string Text = "";
        public float FontPx;

        public static Font MakeFont(float px)
        {
            return new Font("Segoe UI", Math.Max(6f, px), FontStyle.Bold, GraphicsUnit.Pixel);
        }

        public override void Draw(Graphics g)
        {
            if (string.IsNullOrEmpty(Text)) return;
            using (Font f = MakeFont(FontPx))
            using (SolidBrush b = new SolidBrush(Color))
            {
                System.Drawing.Text.TextRenderingHint old = g.TextRenderingHint;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.DrawString(Text, f, b, Location, StringFormat.GenericTypographic);
                g.TextRenderingHint = old;
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                using (Bitmap tmp = new Bitmap(1, 1))
                using (Graphics g = Graphics.FromImage(tmp))
                using (Font f = MakeFont(FontPx))
                {
                    SizeF s = g.MeasureString(Text, f, PointF.Empty, StringFormat.GenericTypographic);
                    return Inflate(new RectangleF(Location, s), FontPx * 0.3f);
                }
            }
        }
    }
}

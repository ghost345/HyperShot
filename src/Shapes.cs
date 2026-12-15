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
        Ellipse,
        Marker,
        Text
    }

    internal abstract class Shape
    {
        public Color Color;
        public float Width;

        public abstract void Draw(Graphics g);
        public abstract Rectangle Bounds { get; }

        /// <summary>Visible extent of the figure (stroke included), for the dashed hover box.</summary>
        public virtual RectangleF Extent { get { return Bounds; } }

        /// <summary>Deep copy (used for undo history and for editing from a fixed original).</summary>
        public abstract Shape Clone();

        /// <summary>Distance from p to the visible stroke of the shape (0 inside text).</summary>
        public abstract float DistanceTo(PointF p);

        /// <summary>Points the user can drag to reshape the figure (may be empty).</summary>
        public abstract PointF[] Handles();

        /// <summary>
        /// Rebuilds this shape from <paramref name="orig"/> with handle <paramref name="handle"/> moved by (dx, dy);
        /// handle -1 moves the whole shape. Shift snaps lines to 45° and rectangles to squares.
        /// </summary>
        public abstract void EditFrom(Shape orig, int handle, float dx, float dy, bool shift);

        protected void CopyStyleTo(Shape s)
        {
            s.Color = Color;
            s.Width = Width;
        }

        internal static float SegDist(PointF p, PointF a, PointF b)
        {
            float vx = b.X - a.X, vy = b.Y - a.Y;
            float len2 = vx * vx + vy * vy;
            float t = len2 <= 0 ? 0 : ((p.X - a.X) * vx + (p.Y - a.Y) * vy) / len2;
            t = Math.Max(0, Math.Min(1, t));
            float cx = a.X + vx * t - p.X, cy = a.Y + vy * t - p.Y;
            return (float)Math.Sqrt(cx * cx + cy * cy);
        }

        internal static PointF Snap(PointF a, PointF b, bool square)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            if (square)
            {
                float m = Math.Max(Math.Abs(dx), Math.Abs(dy));
                return new PointF(a.X + Math.Sign(dx) * m, a.Y + Math.Sign(dy) * m);
            }
            double ang = Math.Atan2(dy, dx);
            double stepA = Math.PI / 4;
            ang = Math.Round(ang / stepA) * stepA;
            double len = Math.Sqrt(dx * dx + dy * dy);
            return new PointF(a.X + (float)(Math.Cos(ang) * len), a.Y + (float)(Math.Sin(ang) * len));
        }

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
        /// <summary>Indices into Points that are shown as draggable handles (built when the stroke is finished).</summary>
        public readonly List<int> Anchors = new List<int>();

        public override Shape Clone()
        {
            StrokeShape s = new StrokeShape();
            CopyStyleTo(s);
            s.IsMarker = IsMarker;
            s.Points.AddRange(Points);
            s.Anchors.AddRange(Anchors);
            return s;
        }

        public override float DistanceTo(PointF p)
        {
            if (Points.Count == 0) return float.MaxValue;
            float best = Shape.SegDist(p, Points[0], Points[0]);
            for (int i = 1; i < Points.Count; i++) best = Math.Min(best, Shape.SegDist(p, Points[i - 1], Points[i]));
            return Math.Max(0, best - (IsMarker ? Width * 2f : Width / 2f));
        }

        public override PointF[] Handles()
        {
            PointF[] h = new PointF[Anchors.Count];
            for (int i = 0; i < h.Length; i++) h[i] = Points[Anchors[i]];
            return h;
        }

        /// <summary>
        /// Picks the handle points: Ramer–Douglas–Peucker keeps the corners and bends of the stroke
        /// (tolerance <paramref name="tolerance"/> px), then handles closer than <paramref name="minGap"/> px
        /// along the stroke are dropped so they never pile up.
        /// </summary>
        public void BuildAnchors(float tolerance, float minGap)
        {
            Anchors.Clear();
            int n = Points.Count;
            if (n == 0) return;
            if (n == 1) { Anchors.Add(0); return; }
            bool[] keep = new bool[n];
            keep[0] = keep[n - 1] = true;
            Stack<int[]> st = new Stack<int[]>();
            st.Push(new int[] { 0, n - 1 });
            while (st.Count > 0)
            {
                int[] r = st.Pop();
                int a = r[0], b = r[1], idx = -1;
                float max = tolerance;
                for (int i = a + 1; i < b; i++)
                {
                    float d = Shape.SegDist(Points[i], Points[a], Points[b]);
                    if (d > max) { max = d; idx = i; }
                }
                if (idx < 0) continue;
                keep[idx] = true;
                st.Push(new int[] { a, idx });
                st.Push(new int[] { idx, b });
            }
            float[] arc = ArcLengths(Points);
            float total = arc[n - 1];
            Anchors.Add(0);
            for (int i = 1; i < n - 1; i++)
            {
                if (!keep[i]) continue;
                if (arc[i] - arc[Anchors[Anchors.Count - 1]] < minGap) continue;
                if (total - arc[i] < minGap) continue;
                Anchors.Add(i);
            }
            if (n - 1 != 0) Anchors.Add(n - 1);
        }

        private static float[] ArcLengths(List<PointF> pts)
        {
            float[] arc = new float[pts.Count];
            for (int i = 1; i < pts.Count; i++)
            {
                float dx = pts[i].X - pts[i - 1].X, dy = pts[i].Y - pts[i - 1].Y;
                arc[i] = arc[i - 1] + (float)Math.Sqrt(dx * dx + dy * dy);
            }
            return arc;
        }

        public override void EditFrom(Shape orig, int handle, float dx, float dy, bool shift)
        {
            StrokeShape o = (StrokeShape)orig;
            Points.Clear();
            if (handle < 0 || handle >= o.Anchors.Count)
            {
                foreach (PointF p in o.Points) Points.Add(new PointF(p.X + dx, p.Y + dy));
                return;
            }
            // The dragged handle moves fully; the stroke on both sides follows it with a smooth falloff
            // that reaches zero at the neighbouring handles, so the hand-drawn detail is kept.
            int k = o.Anchors[handle];
            int lo = handle > 0 ? o.Anchors[handle - 1] : k;
            int hi = handle < o.Anchors.Count - 1 ? o.Anchors[handle + 1] : k;
            float[] arc = ArcLengths(o.Points);
            for (int i = 0; i < o.Points.Count; i++)
            {
                float w = 0;
                if (i == k) w = 1;
                else if (i > lo && i < k) w = Smooth((arc[i] - arc[lo]) / Math.Max(1e-3f, arc[k] - arc[lo]));
                else if (i > k && i < hi) w = Smooth((arc[hi] - arc[i]) / Math.Max(1e-3f, arc[hi] - arc[k]));
                PointF p = o.Points[i];
                Points.Add(new PointF(p.X + dx * w, p.Y + dy * w));
            }
        }

        private static float Smooth(float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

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

        public override RectangleF Extent
        {
            get
            {
                if (Points.Count == 0) return RectangleF.Empty;
                float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
                foreach (PointF p in Points)
                {
                    x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y);
                    x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y);
                }
                float h = (IsMarker ? Width * 4 : Width) / 2f;
                return RectangleF.FromLTRB(x0 - h, y0 - h, x1 + h, y1 + h);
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
        public bool IsEllipse;   // ellipse inscribed in the rectangle A–B; edited like a rectangle

        private bool Boxy { get { return IsRect || IsEllipse; } }

        public override Shape Clone()
        {
            LineShape s = new LineShape();
            CopyStyleTo(s);
            s.A = A; s.B = B; s.IsArrow = IsArrow; s.IsRect = IsRect; s.IsEllipse = IsEllipse;
            return s;
        }

        private static PointF[] Corners(PointF a, PointF b)
        {
            return new PointF[] { a, new PointF(b.X, a.Y), b, new PointF(a.X, b.Y) };
        }

        public override float DistanceTo(PointF p)
        {
            float d;
            if (IsEllipse) d = EllipseDist(p);
            else if (IsRect)
            {
                PointF[] c = Corners(A, B);
                d = float.MaxValue;
                for (int i = 0; i < 4; i++) d = Math.Min(d, Shape.SegDist(p, c[i], c[(i + 1) % 4]));
            }
            else d = Shape.SegDist(p, A, B);
            return Math.Max(0, d - Width / 2f);
        }

        public override PointF[] Handles()
        {
            return Boxy ? Corners(A, B) : new PointF[] { A, B };
        }

        public override void EditFrom(Shape orig, int handle, float dx, float dy, bool shift)
        {
            LineShape o = (LineShape)orig;
            A = o.A; B = o.B;
            if (handle < 0)
            {
                A = new PointF(o.A.X + dx, o.A.Y + dy);
                B = new PointF(o.B.X + dx, o.B.Y + dy);
                return;
            }
            if (Boxy)
            {
                PointF[] c = Corners(o.A, o.B);
                PointF fixedPt = c[(handle + 2) % 4];
                PointF moved = new PointF(c[handle].X + dx, c[handle].Y + dy);
                if (shift) moved = Shape.Snap(fixedPt, moved, true);
                A = fixedPt;
                B = moved;
                return;
            }
            if (handle == 0)
            {
                PointF moved = new PointF(o.A.X + dx, o.A.Y + dy);
                A = shift ? Shape.Snap(o.B, moved, false) : moved;
            }
            else
            {
                PointF moved = new PointF(o.B.X + dx, o.B.Y + dy);
                B = shift ? Shape.Snap(o.A, moved, false) : moved;
            }
        }

        public override void Draw(Graphics g)
        {
            using (Pen p = new Pen(Color, Width))
            {
                p.LineJoin = LineJoin.Round;
                if (IsEllipse)
                {
                    RectangleF e = Box;
                    g.DrawEllipse(p, e.X, e.Y, Math.Max(0.5f, e.Width), Math.Max(0.5f, e.Height));
                    return;
                }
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

        private RectangleF Box
        {
            get { return RectangleF.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y)); }
        }

        /// <summary>Distance from p to the outline of the ellipse inscribed in the box (polyline approximation).</summary>
        private float EllipseDist(PointF p)
        {
            RectangleF e = Box;
            float cx = e.X + e.Width / 2f, cy = e.Y + e.Height / 2f, rx = e.Width / 2f, ry = e.Height / 2f;
            const int N = 72;
            float best = float.MaxValue;
            PointF prev = new PointF(cx + rx, cy);
            for (int i = 1; i <= N; i++)
            {
                double a = i * 2 * Math.PI / N;
                PointF cur = new PointF(cx + rx * (float)Math.Cos(a), cy + ry * (float)Math.Sin(a));
                best = Math.Min(best, Shape.SegDist(p, prev, cur));
                prev = cur;
            }
            return best;
        }

        public override RectangleF Extent
        {
            get
            {
                RectangleF r = Box;
                float h = IsArrow ? Width * 1.6f + 5f : Width / 2f;
                r.Inflate(h, h);
                return r;
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                return Inflate(Box, IsArrow ? Width * 4 + 12 : Width);
            }
        }
    }

    internal sealed class TextShape : Shape
    {
        public PointF Location;
        public string Text = "";
        public float FontPx;

        public override Shape Clone()
        {
            TextShape s = new TextShape();
            CopyStyleTo(s);
            s.Location = Location; s.Text = Text; s.FontPx = FontPx;
            return s;
        }

        public override float DistanceTo(PointF p)
        {
            Rectangle b = Bounds;
            float dx = Math.Max(0, Math.Max(b.Left - p.X, p.X - b.Right));
            float dy = Math.Max(0, Math.Max(b.Top - p.Y, p.Y - b.Bottom));
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public override PointF[] Handles()
        {
            return new PointF[0];
        }

        /// <summary>Box of the typed text itself (no margin).</summary>
        public RectangleF TextRect
        {
            get
            {
                using (Bitmap tmp = new Bitmap(1, 1))
                using (Graphics g = Graphics.FromImage(tmp))
                using (Font f = MakeFont(FontPx))
                    return new RectangleF(Location, g.MeasureString(Text, f, PointF.Empty, StringFormat.GenericTypographic));
            }
        }

        public override void EditFrom(Shape orig, int handle, float dx, float dy, bool shift)
        {
            TextShape o = (TextShape)orig;
            Location = new PointF(o.Location.X + dx, o.Location.Y + dy);
        }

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

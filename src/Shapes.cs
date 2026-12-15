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
        Text,
        Redact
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
        /// <summary>
        /// Lines and arrows only: where the middle of the curve is, relative to the middle of A–B.
        /// Zero is a straight line; dragging the middle handle bends it into a quadratic curve through that point.
        /// </summary>
        public PointF Bend;

        private bool Boxy { get { return IsRect || IsEllipse; } }
        private bool Curved { get { return !Boxy && (Math.Abs(Bend.X) > 0.5f || Math.Abs(Bend.Y) > 0.5f); } }

        /// <summary>The point in the middle of the curve (the middle handle).</summary>
        public PointF Mid { get { return new PointF((A.X + B.X) / 2f + Bend.X, (A.Y + B.Y) / 2f + Bend.Y); } }

        /// <summary>Control point of the quadratic curve that passes through <see cref="Mid"/> at t = 0.5.</summary>
        private PointF Ctrl { get { PointF m = Mid; return new PointF(2 * m.X - (A.X + B.X) / 2f, 2 * m.Y - (A.Y + B.Y) / 2f); } }

        private static PointF Quad(PointF a, PointF c, PointF b, float t)
        {
            float u = 1 - t;
            return new PointF(u * u * a.X + 2 * u * t * c.X + t * t * b.X, u * u * a.Y + 2 * u * t * c.Y + t * t * b.Y);
        }

        /// <summary>The quadratic curve a–c–b as a cubic Bézier for GDI+.</summary>
        private static void AddQuad(GraphicsPath path, PointF a, PointF c, PointF b)
        {
            PointF c1 = new PointF(a.X + 2f / 3f * (c.X - a.X), a.Y + 2f / 3f * (c.Y - a.Y));
            PointF c2 = new PointF(b.X + 2f / 3f * (c.X - b.X), b.Y + 2f / 3f * (c.Y - b.Y));
            path.AddBezier(a, c1, c2, b);
        }

        public override Shape Clone()
        {
            LineShape s = new LineShape();
            CopyStyleTo(s);
            s.A = A; s.B = B; s.IsArrow = IsArrow; s.IsRect = IsRect; s.IsEllipse = IsEllipse; s.Bend = Bend;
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
            else if (Curved)
            {
                PointF c = Ctrl, prev = A;
                d = float.MaxValue;
                for (int i = 1; i <= 32; i++)
                {
                    PointF cur = Quad(A, c, B, i / 32f);
                    d = Math.Min(d, Shape.SegDist(p, prev, cur));
                    prev = cur;
                }
            }
            else d = Shape.SegDist(p, A, B);
            return Math.Max(0, d - Width / 2f);
        }

        public override PointF[] Handles()
        {
            return Boxy ? Corners(A, B) : new PointF[] { A, B, Mid };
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
            Bend = o.Bend;
            if (handle == 2)
            {
                // middle handle: bend; Shift keeps the bend square to the line (a symmetric arc)
                PointF bend = new PointF(o.Bend.X + dx, o.Bend.Y + dy);
                if (shift)
                {
                    float vx = o.B.X - o.A.X, vy = o.B.Y - o.A.Y, len = (float)Math.Sqrt(vx * vx + vy * vy);
                    if (len > 0)
                    {
                        float nx = -vy / len, ny = vx / len, k = bend.X * nx + bend.Y * ny;
                        bend = new PointF(nx * k, ny * k);
                    }
                }
                Bend = bend;
                ClampBend();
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
            if (!Boxy) { Bend = o.Bend; ClampBend(); }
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
                bool curved = Curved;
                PointF ctrl = Ctrl;
                if (!IsArrow)
                {
                    if (!curved) { g.DrawLine(p, A, B); return; }
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        AddQuad(path, A, ctrl, B);
                        g.DrawPath(p, path);
                    }
                    return;
                }
                float chord = (float)Math.Sqrt((B.X - A.X) * (B.X - A.X) + (B.Y - A.Y) * (B.Y - A.Y));
                if (chord < 1) return;
                float head = Math.Min(chord * 0.6f, Width * 3.2f + 10f);
                // the head points along the last head-length of the drawn curve (from where the curve is one head
                // away from the tip, to the tip), so it always sits on the shaft, even when the middle handle is
                // dragged close to or past the end and the tangent at B alone would point sideways
                float dx = B.X - A.X, dy = B.Y - A.Y;
                if (curved)
                {
                    float tb = CurveAt(ctrl, head);
                    PointF q = Quad(A, ctrl, B, tb);
                    dx = B.X - q.X;
                    dy = B.Y - q.Y;
                }
                float len = (float)Math.Sqrt(dx * dx + dy * dy);
                if (len < 1) return;
                float ux = dx / len, uy = dy / len;
                float half = head * 0.55f;
                PointF basePt = new PointF(B.X - ux * head, B.Y - uy * head);
                PointF l = new PointF(basePt.X - uy * half, basePt.Y + ux * half);
                PointF r2 = new PointF(basePt.X + uy * half, basePt.Y - ux * half);
                if (curved)
                {
                    // shaft: the curve cut where it is 0.8 head away from the tip (de Casteljau split at t)
                    float t = CurveAt(ctrl, head * 0.8f);
                    PointF c0 = new PointF(A.X + t * (ctrl.X - A.X), A.Y + t * (ctrl.Y - A.Y));
                    using (GraphicsPath path = new GraphicsPath())
                    {
                        AddQuad(path, A, c0, Quad(A, ctrl, B, t));
                        g.DrawPath(p, path);
                    }
                }
                else
                {
                    PointF shaftEnd = new PointF(B.X - ux * head * 0.8f, B.Y - uy * head * 0.8f);
                    g.DrawLine(p, A, shaftEnd);
                }
                using (SolidBrush b = new SolidBrush(Color))
                    g.FillPolygon(b, new PointF[] { B, l, r2 });
            }
        }

        /// <summary>
        /// Keeps the curve from running past its ends (it would hook back and the arrowhead would sit on the hook):
        /// along the line, the middle handle stays within the middle half of it.
        /// </summary>
        public void ClampBend()
        {
            float lx = B.X - A.X, ly = B.Y - A.Y, l2 = lx * lx + ly * ly;
            if (l2 <= 0) return;
            float along = (Bend.X * lx + Bend.Y * ly) / l2, lim = 0.25f;
            if (along <= lim && along >= -lim) return;
            float c = Math.Max(-lim, Math.Min(lim, along)) - along;
            Bend = new PointF(Bend.X + lx * c, Bend.Y + ly * c);
        }

        /// <summary>Largest t at which the curve is <paramref name="dist"/> away from B (walking back from the tip).</summary>
        private float CurveAt(PointF ctrl, float dist)
        {
            float t = 1f;
            while (t > 0.02f)
            {
                PointF q = Quad(A, ctrl, B, t);
                if ((q.X - B.X) * (q.X - B.X) + (q.Y - B.Y) * (q.Y - B.Y) >= dist * dist) break;
                t -= 0.005f;
            }
            return t;
        }

        /// <summary>Box that holds the whole figure, curve included (a quadratic stays inside A, control, B).</summary>
        private RectangleF Hull
        {
            get
            {
                RectangleF r = Box;
                if (!Curved) return r;
                PointF c = Ctrl;
                return RectangleF.FromLTRB(Math.Min(r.Left, c.X), Math.Min(r.Top, c.Y), Math.Max(r.Right, c.X), Math.Max(r.Bottom, c.Y));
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
                RectangleF r = Hull;
                float h = IsArrow ? Width * 1.6f + 5f : Width / 2f;
                r.Inflate(h, h);
                return r;
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                return Inflate(Hull, IsArrow ? Width * 4 + 12 : Width);
            }
        }
    }

    internal sealed class TextShape : Shape
    {
        public PointF Location;
        public string Text = "";
        public float FontPx;
        /// <summary>Rotation in degrees, clockwise, around <see cref="Pivot"/>.</summary>
        public float Angle;

        /// <summary>Distance of the rotation handle above the text, in pixels (set from the screen scale).</summary>
        public static float RotateHandleGap = 24f;

        public override Shape Clone()
        {
            TextShape s = new TextShape();
            CopyStyleTo(s);
            s.Location = Location; s.Text = Text; s.FontPx = FontPx; s.Angle = Angle;
            return s;
        }

        /// <summary>The text turns around the centre of its box.</summary>
        public PointF Pivot
        {
            get { RectangleF r = TextRect; return new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f); }
        }

        /// <summary>
        /// Changes the text and/or its size so that the start of the text stays where it is on the screen. The pivot
        /// is the centre of the box, which moves as the text grows; without this a rotated label would drift while typing.
        /// </summary>
        public void SetContent(string text, float fontPx)
        {
            PointF before = ToScreen(Location);
            Text = text ?? "";
            FontPx = fontPx;
            if (Angle == 0f) return;
            PointF after = ToScreen(Location);
            Location = new PointF(Location.X + before.X - after.X, Location.Y + before.Y - after.Y);
        }

        public Matrix Transform()
        {
            Matrix m = new Matrix();
            if (Angle != 0f) m.RotateAt(Angle, Pivot);
            return m;
        }

        public PointF ToScreen(PointF local)
        {
            if (Angle == 0f) return local;
            PointF[] a = { local };
            using (Matrix m = Transform()) m.TransformPoints(a);
            return a[0];
        }

        public PointF ToLocal(PointF screen)
        {
            if (Angle == 0f) return screen;
            PointF[] a = { screen };
            using (Matrix m = Transform()) { m.Invert(); m.TransformPoints(a); }
            return a[0];
        }

        /// <summary>Corners of <paramref name="r"/> (in the text's own, unrotated frame) on the screen.</summary>
        public PointF[] Corners(RectangleF r)
        {
            PointF[] a = { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Bottom) };
            if (Angle != 0f) using (Matrix m = Transform()) m.TransformPoints(a);
            return a;
        }

        public override float DistanceTo(PointF p)
        {
            PointF q = ToLocal(p);
            RectangleF b = TextRect;
            b.Inflate(FontPx * 0.15f, FontPx * 0.1f);
            float dx = Math.Max(0, Math.Max(b.Left - q.X, q.X - b.Right));
            float dy = Math.Max(0, Math.Max(b.Top - q.Y, q.Y - b.Bottom));
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>One handle: the rotation knob above the middle of the text.</summary>
        public override PointF[] Handles()
        {
            RectangleF r = TextRect;
            return new PointF[] { ToScreen(new PointF(r.X + r.Width / 2f, r.Y - RotateHandleGap)) };
        }

        /// <summary>Line height used for the caret and for empty text.</summary>
        public float LineHeight
        {
            get { using (Font f = MakeFont(FontPx)) return f.GetHeight(); }
        }

        /// <summary>Box of the typed text itself (no margin), in the text's own frame; never empty.</summary>
        public RectangleF TextRect
        {
            get
            {
                using (Bitmap tmp = new Bitmap(1, 1))
                using (Graphics g = Graphics.FromImage(tmp))
                using (Font f = MakeFont(FontPx))
                {
                    SizeF sz = string.IsNullOrEmpty(Text) ? SizeF.Empty : g.MeasureString(Text, f, PointF.Empty, Typographic);
                    return new RectangleF(Location, new SizeF(Math.Max(sz.Width, FontPx * 0.5f), Math.Max(sz.Height, f.GetHeight())));
                }
            }
        }

        private static StringFormat typographic;
        /// <summary>Typographic format that also counts trailing spaces (so the caret and frame follow them).</summary>
        public static StringFormat Typographic
        {
            get
            {
                if (typographic == null)
                {
                    typographic = (StringFormat)StringFormat.GenericTypographic.Clone();
                    typographic.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                }
                return typographic;
            }
        }

        public override void EditFrom(Shape orig, int handle, float dx, float dy, bool shift)
        {
            TextShape o = (TextShape)orig;
            if (handle == 0)
            {
                // rotation knob: turn by the angle the knob moved around the pivot; Shift — 15° steps
                PointF c = o.Pivot, h = o.Handles()[0];
                double a0 = Math.Atan2(h.Y - c.Y, h.X - c.X), a1 = Math.Atan2(h.Y + dy - c.Y, h.X + dx - c.X);
                double ang = o.Angle + (a1 - a0) * 180.0 / Math.PI;
                if (shift) ang = Math.Round(ang / 15.0) * 15.0;
                ang = ang % 360.0;
                if (ang > 180) ang -= 360; else if (ang <= -180) ang += 360;
                if (Math.Abs(ang) < 0.01) ang = 0;
                Angle = (float)ang;
                Location = o.Location;
                return;
            }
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
                Matrix saved = null;
                if (Angle != 0f)
                {
                    saved = g.Transform;
                    using (Matrix m = Transform()) g.MultiplyTransform(m);
                }
                g.DrawString(Text, f, b, Location, Typographic);
                if (saved != null) { g.Transform = saved; saved.Dispose(); }
                g.TextRenderingHint = old;
            }
        }

        public override Rectangle Bounds
        {
            get
            {
                PointF[] c = Corners(TextRect);
                float l = c[0].X, t = c[0].Y, r = l, b = t;
                foreach (PointF p in c) { l = Math.Min(l, p.X); t = Math.Min(t, p.Y); r = Math.Max(r, p.X); b = Math.Max(b, p.Y); }
                return Inflate(RectangleF.FromLTRB(l, t, r, b), FontPx * 0.3f);
            }
        }
    }
}

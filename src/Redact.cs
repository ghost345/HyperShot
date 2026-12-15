using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HyperShot
{
    /// <summary>How the Redact tool hides what is under it.</summary>
    internal enum RedactEffect
    {
        Blur,
        Pixelate,
        Bar,
        Frosted
    }

    /// <summary>
    /// Redact tool: a rectangle that hides the screenshot under it with blur, pixelation (mosaic), a solid bar
    /// or frosted glass. Works on the original screenshot, so the markup drawn before it stays visible on top
    /// only if it is drawn later. Edited like a rectangle; the mouse wheel changes the effect.
    /// </summary>
    internal sealed class RedactShape : Shape
    {
        public PointF A, B;
        public RedactEffect Effect;
        /// <summary>The whole captured screen, in the same coordinates as the shape.</summary>
        public Bitmap Source;

        private Bitmap cache;
        private Rectangle cacheRect;
        private RedactEffect cacheEffect;

        public static readonly RedactEffect[] All = { RedactEffect.Blur, RedactEffect.Pixelate, RedactEffect.Bar, RedactEffect.Frosted };

        public static string Name(RedactEffect e)
        {
            switch (e)
            {
                case RedactEffect.Pixelate: return L.T("Pixelate", "Пикселизация");
                case RedactEffect.Bar: return L.T("Black bar", "Чёрная плашка");
                case RedactEffect.Frosted: return L.T("Frosted glass", "Матовое стекло");
                default: return L.T("Blur", "Размытие");
            }
        }

        public static RedactEffect Parse(string s)
        {
            foreach (RedactEffect e in All)
                if (string.Equals(e.ToString(), s, StringComparison.OrdinalIgnoreCase)) return e;
            return RedactEffect.Blur;
        }

        public static RedactEffect Next(RedactEffect e, int dir)
        {
            int i = Array.IndexOf(All, e);
            return All[((i + dir) % All.Length + All.Length) % All.Length];
        }

        public override Shape Clone()
        {
            RedactShape s = new RedactShape();
            CopyStyleTo(s);
            s.A = A; s.B = B; s.Effect = Effect; s.Source = Source;
            return s;
        }

        /// <summary>The covered area in whole pixels, limited to the screenshot.</summary>
        public Rectangle Box
        {
            get
            {
                Rectangle r = Rectangle.FromLTRB((int)Math.Round(Math.Min(A.X, B.X)), (int)Math.Round(Math.Min(A.Y, B.Y)),
                    (int)Math.Round(Math.Max(A.X, B.X)), (int)Math.Round(Math.Max(A.Y, B.Y)));
                if (Source != null) r.Intersect(new Rectangle(0, 0, Source.Width, Source.Height));
                return r;
            }
        }

        public override float DistanceTo(PointF p)
        {
            RectangleF b = RectangleF.FromLTRB(Math.Min(A.X, B.X), Math.Min(A.Y, B.Y), Math.Max(A.X, B.X), Math.Max(A.Y, B.Y));
            float dx = Math.Max(0, Math.Max(b.Left - p.X, p.X - b.Right));
            float dy = Math.Max(0, Math.Max(b.Top - p.Y, p.Y - b.Bottom));
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public override PointF[] Handles()
        {
            return new PointF[] { A, new PointF(B.X, A.Y), B, new PointF(A.X, B.Y) };
        }

        public override void EditFrom(Shape orig, int handle, float dx, float dy, bool shift)
        {
            RedactShape o = (RedactShape)orig;
            if (handle < 0)
            {
                A = new PointF(o.A.X + dx, o.A.Y + dy);
                B = new PointF(o.B.X + dx, o.B.Y + dy);
                return;
            }
            PointF[] c = o.Handles();
            PointF fixedPt = c[(handle + 2) % 4];
            PointF moved = new PointF(c[handle].X + dx, c[handle].Y + dy);
            if (shift) moved = Shape.Snap(fixedPt, moved, true);
            A = fixedPt;
            B = moved;
        }

        public override RectangleF Extent { get { return Box; } }

        public override Rectangle Bounds { get { Rectangle r = Box; r.Inflate(2, 2); return r; } }

        public override void Draw(Graphics g)
        {
            Rectangle r = Box;
            if (r.Width < 1 || r.Height < 1) return;
            if (Effect == RedactEffect.Bar || Source == null)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 18, 18, 20))) g.FillRectangle(b, r);
                return;
            }
            if (cache == null || cacheRect != r || cacheEffect != Effect)
            {
                if (cache != null) cache.Dispose();
                cache = Render(Source, r, Effect);
                cacheRect = r;
                cacheEffect = Effect;
            }
            InterpolationMode im = g.InterpolationMode;
            PixelOffsetMode pm = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(cache, r, 0, 0, r.Width, r.Height, GraphicsUnit.Pixel);
            g.InterpolationMode = im;
            g.PixelOffsetMode = pm;
        }

        // ------------------------------------------------------------------ effects

        /// <summary>Renders the effect for area <paramref name="r"/> of <paramref name="src"/> (same size as r).</summary>
        internal static Bitmap Render(Bitmap src, Rectangle r, RedactEffect effect)
        {
            int w = r.Width, h = r.Height;
            int[] px = Read(src, r);
            int m = Math.Min(w, h);
            switch (effect)
            {
                case RedactEffect.Pixelate:
                    Pixelate(px, w, h, Clamp(m / 4, 8, 20));
                    break;
                case RedactEffect.Frosted:
                    {
                        int rad = Clamp(m / 10, 3, 8);
                        BoxBlur(px, w, h, rad);
                        BoxBlur(px, w, h, rad);
                        Scatter(px, w, h, Clamp(m / 8, 3, 7), r.X * 7919 + r.Y * 104729);
                        Tint(px, 0.18f);
                        break;
                    }
                default:
                    {
                        // three box blurs ≈ a Gaussian; strong enough that letters are gone
                        int rad = Clamp(m / 5, 4, 14);
                        BoxBlur(px, w, h, rad);
                        BoxBlur(px, w, h, rad);
                        BoxBlur(px, w, h, rad);
                        break;
                    }
            }
            return Write(px, w, h);
        }

        private static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }

        private static int[] Read(Bitmap src, Rectangle r)
        {
            using (Bitmap part = src.Clone(r, PixelFormat.Format32bppArgb))
            {
                BitmapData d = part.LockBits(new Rectangle(0, 0, r.Width, r.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    int[] px = new int[r.Width * r.Height];
                    for (int y = 0; y < r.Height; y++)
                        Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * r.Width, r.Width);
                    return px;
                }
                finally { part.UnlockBits(d); }
            }
        }

        private static Bitmap Write(int[] px, int w, int h)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(px, y * w, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), w);
            }
            finally { b.UnlockBits(d); }
            return b;
        }

        /// <summary>Every block becomes the average colour of its pixels.</summary>
        private static void Pixelate(int[] px, int w, int h, int block)
        {
            for (int by = 0; by < h; by += block)
                for (int bx = 0; bx < w; bx += block)
                {
                    int x1 = Math.Min(w, bx + block), y1 = Math.Min(h, by + block);
                    long sr = 0, sg = 0, sb = 0, n = 0;
                    for (int y = by; y < y1; y++)
                        for (int x = bx; x < x1; x++)
                        {
                            int c = px[y * w + x];
                            sr += (c >> 16) & 255; sg += (c >> 8) & 255; sb += c & 255; n++;
                        }
                    int avg = unchecked((int)0xFF000000) | (int)(sr / n) << 16 | (int)(sg / n) << 8 | (int)(sb / n);
                    for (int y = by; y < y1; y++)
                        for (int x = bx; x < x1; x++) px[y * w + x] = avg;
                }
        }

        /// <summary>Separable box blur with radius <paramref name="rad"/>; edges repeat the border pixel.</summary>
        private static void BoxBlur(int[] px, int w, int h, int rad)
        {
            int[] tmp = new int[px.Length];
            Pass(px, tmp, w, h, rad, true);
            Pass(tmp, px, w, h, rad, false);
        }

        private static void Pass(int[] src, int[] dst, int w, int h, int rad, bool horizontal)
        {
            int lines = horizontal ? h : w, len = horizontal ? w : h;
            int div = rad * 2 + 1;
            for (int l = 0; l < lines; l++)
            {
                int sr = 0, sg = 0, sb = 0;
                for (int k = -rad; k <= rad; k++)
                {
                    int c = At(src, w, horizontal, l, Math.Max(0, Math.Min(len - 1, k)));
                    sr += (c >> 16) & 255; sg += (c >> 8) & 255; sb += c & 255;
                }
                for (int i = 0; i < len; i++)
                {
                    int idx = horizontal ? l * w + i : i * w + l;
                    dst[idx] = unchecked((int)0xFF000000) | (sr / div) << 16 | (sg / div) << 8 | (sb / div);
                    int cOut = At(src, w, horizontal, l, Math.Max(0, Math.Min(len - 1, i - rad)));
                    int cIn = At(src, w, horizontal, l, Math.Max(0, Math.Min(len - 1, i + rad + 1)));
                    sr += ((cIn >> 16) & 255) - ((cOut >> 16) & 255);
                    sg += ((cIn >> 8) & 255) - ((cOut >> 8) & 255);
                    sb += (cIn & 255) - (cOut & 255);
                }
            }
        }

        private static int At(int[] px, int w, bool horizontal, int line, int i)
        {
            return horizontal ? px[line * w + i] : px[i * w + line];
        }

        /// <summary>Frosted glass: each pixel takes a nearby pixel at random (fixed seed, so it never flickers).</summary>
        private static void Scatter(int[] px, int w, int h, int rad, int seed)
        {
            int[] src = (int[])px.Clone();
            Random rnd = new Random(seed);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int sx = Math.Max(0, Math.Min(w - 1, x + rnd.Next(-rad, rad + 1)));
                    int sy = Math.Max(0, Math.Min(h - 1, y + rnd.Next(-rad, rad + 1)));
                    px[y * w + x] = src[sy * w + sx];
                }
        }

        /// <summary>Mixes in white, as frosted glass looks lighter.</summary>
        private static void Tint(int[] px, float amount)
        {
            for (int i = 0; i < px.Length; i++)
            {
                int c = px[i];
                int r = (c >> 16) & 255, g = (c >> 8) & 255, b = c & 255;
                r += (int)((255 - r) * amount); g += (int)((255 - g) * amount); b += (int)((255 - b) * amount);
                px[i] = unchecked((int)0xFF000000) | r << 16 | g << 8 | b;
            }
        }
    }
}

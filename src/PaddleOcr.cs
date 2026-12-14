using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace HyperShot
{
    /// <summary>
    /// PaddleOCR (PP-OCRv5) through ONNX Runtime, fully offline:
    /// a text detector (DB) finds the lines, then each line is read by two recognisers —
    /// East Slavic (Cyrillic + Latin + symbols such as arrows) and English. Word boxes come from the positions
    /// of the characters in the recogniser's output, so the result plugs into the same word-by-word fusion.
    /// </summary>
    internal sealed class PaddleOcr : IDisposable
    {
        internal sealed class RecModel
        {
            public string Name;
            public bool Cyrillic;
            public Ort.Session Session;
            public string[] Chars;   // [0] = CTC blank, last = space
        }

        private sealed class DetBox
        {
            public Rectangle Crop;     // source pixels, expanded ("unclipped") region fed to the recogniser
            public RectangleF Tight;   // source pixels, the detector's text region
        }

        public const string DetFile = "pp-ocrv5_mobile_det.onnx";
        public static readonly string[][] RecFiles =
        {
            new string[] { "eslav", "eslav_pp-ocrv5_mobile_rec.onnx", "ppocrv5_eslav_dict.txt", "1" },
            new string[] { "en", "en_pp-ocrv5_mobile_rec.onnx", "ppocrv5_en_dict.txt", "0" }
        };

        private static readonly object sync = new object();
        private static PaddleOcr instance;
        private static string loadError;

        private readonly Ort.Session det;
        private readonly List<RecModel> recs = new List<RecModel>();

        public List<RecModel> Recognizers { get { return recs; } }
        public long LastDetMs;

        public static string ModelsFolder
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "models"); }
        }

        /// <summary>Loads the models once (≈0.2 s). Returns null and an explanation if something is missing.</summary>
        public static PaddleOcr Get(out string error)
        {
            lock (sync)
            {
                if (instance != null || loadError != null) { error = loadError; return instance; }
                try
                {
                    string ortError;
                    if (!Ort.Init(AppDomain.CurrentDomain.BaseDirectory, out ortError)) throw new InvalidOperationException(ortError);
                    instance = new PaddleOcr(ModelsFolder);
                }
                catch (Exception ex)
                {
                    loadError = ex.Message;
                }
                error = loadError;
                return instance;
            }
        }

        public static bool FilesPresent()
        {
            string m = ModelsFolder;
            if (!File.Exists(Path.Combine(m, DetFile))) return false;
            foreach (string[] r in RecFiles)
                if (!File.Exists(Path.Combine(m, r[1])) || !File.Exists(Path.Combine(m, r[2]))) return false;
            return Environment.OSVersion.Platform != PlatformID.Win32NT || File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "onnxruntime.dll"));
        }

        private PaddleOcr(string folder)
        {
            det = new Ort.Session(Path.Combine(folder, DetFile));
            foreach (string[] r in RecFiles)
            {
                RecModel m = new RecModel();
                m.Name = r[0];
                m.Cyrillic = r[3] == "1";
                m.Session = new Ort.Session(Path.Combine(folder, r[1]));
                List<string> chars = new List<string>();
                chars.Add("");
                foreach (string line in File.ReadAllText(Path.Combine(folder, r[2]), Encoding.UTF8).Split('\n'))
                {
                    string c = line.TrimEnd('\r');
                    if (c.Length > 0) chars.Add(c);
                }
                chars.Add(" ");
                m.Chars = chars.ToArray();
                recs.Add(m);
            }
        }

        public void Dispose()
        {
            det.Dispose();
            foreach (RecModel m in recs) m.Session.Dispose();
        }

        /// <summary>
        /// Reads the image. Result: one list of lines per recogniser (wanted == null → all), words in source pixels.
        /// Not thread-safe for the same Bitmap: pass a private copy.
        /// </summary>
        public List<List<OLine>> Recognize(Bitmap src, List<RecModel> wanted)
        {
            if (wanted == null) wanted = recs;
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            List<DetBox> boxes = Detect(src);
            LastDetMs = sw.ElapsedMilliseconds;
            List<List<OLine>> result = new List<List<OLine>>();
            for (int i = 0; i < wanted.Count; i++) result.Add(new List<OLine>());
            if (boxes.Count == 0) return result;

            // line crops, resized to the recogniser's height of 48 px
            List<Bitmap> crops = new List<Bitmap>();
            try
            {
                foreach (DetBox b in boxes)
                {
                    int w = Math.Max(1, (int)Math.Ceiling(48.0 * b.Crop.Width / Math.Max(1, b.Crop.Height)));
                    Bitmap c = new Bitmap(w, 48, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(c))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        using (ImageAttributes ia = new ImageAttributes())
                        {
                            ia.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(src, new Rectangle(0, 0, w, 48), b.Crop.X, b.Crop.Y, b.Crop.Width, b.Crop.Height, GraphicsUnit.Pixel, ia);
                        }
                    }
                    crops.Add(c);
                }

                // similar widths together, so a batch isn't padded to one very long line
                List<int> order = new List<int>();
                for (int i = 0; i < crops.Count; i++) order.Add(i);
                order.Sort(delegate(int a, int b) { return crops[a].Width.CompareTo(crops[b].Width); });

                OLine[] first = null;
                for (int mi = 0; mi < wanted.Count; mi++)
                {
                    RecModel model = wanted[mi];
                    // The Latin-only model is a second opinion for lines that contain Latin letters, digits or
                    // look-alikes; on pure Cyrillic lines it can only produce noise, so those are skipped.
                    List<int> todo = new List<int>();
                    foreach (int i in order)
                        if (first == null || model.Cyrillic || NeedsLatinPass(first[i])) todo.Add(i);
                    OLine[] lines = RecognizeLines(model, crops, boxes, todo, mi);
                    if (first == null) { DropBullets(lines); first = lines; }
                    else for (int i = 0; i < lines.Length; i++) if (first[i] == null) lines[i] = null;
                    foreach (OLine l in lines)
                        if (l != null && l.Words.Count > 0) result[mi].Add(l);
                }
            }
            finally
            {
                foreach (Bitmap c in crops) c.Dispose();
            }
            return result;
        }

        /// <summary>
        /// List bullets and icon specks: a single small mark right before a line of text on the same row.
        /// Symbols inside text (code, punctuation) stay.
        /// </summary>
        private static void DropBullets(OLine[] lines)
        {
            List<double> hs = new List<double>();
            foreach (OLine l in lines) if (l != null && l.Words.Count > 0) hs.Add(l.B - l.T);
            if (hs.Count < 3) return;
            hs.Sort();
            double med = hs[hs.Count / 2];
            for (int i = 0; i < lines.Length; i++)
            {
                OLine l = lines[i];
                if (l == null || l.Words.Count != 1) continue;
                string t = l.Words[0].Text.Trim();
                if (t.Length > 2 || (l.B - l.T) > med * 0.8) continue;
                double cy = (l.T + l.B) / 2;
                foreach (OLine o in lines)
                {
                    if (o == null || o == l || o.Words.Count < 2) continue;
                    double gap = o.L - l.R;
                    if (cy > o.T && cy < o.B && gap > 0 && gap < med * 2.5) { lines[i] = null; break; }
                }
            }
        }

        private static bool NeedsLatinPass(OLine line)
        {
            if (line == null) return false;
            foreach (OWord w in line.Words)
                foreach (char ch in w.Text)
                    if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || char.IsDigit(ch) || "іІјЈѕЅ".IndexOf(ch) >= 0 || "→←↑↓⇒~{}[]<>=_\\/|@#$%^&*".IndexOf(ch) >= 0)
                        return true;
            return false;
        }

        /// <summary>Reads the given lines (indices in width order) with one recogniser, in batches of similar width.</summary>
        private OLine[] RecognizeLines(RecModel model, List<Bitmap> crops, List<DetBox> boxes, List<int> todo, int eng)
        {
            OLine[] lines = new OLine[boxes.Count];
            int pos = 0;
            while (pos < todo.Count)
            {
                int n = 1;
                int maxW = crops[todo[pos]].Width;
                // up to 8 per batch, and stop when the next one would make the batch twice as wide
                while (pos + n < todo.Count && n < 8 && crops[todo[pos + n]].Width <= Math.Max(maxW * 2, 160))
                {
                    maxW = Math.Max(maxW, crops[todo[pos + n]].Width);
                    n++;
                }
                int bw = (maxW + 7) / 8 * 8;
                float[] input = new float[n * 3 * 48 * bw];
                for (int k = 0; k < n; k++) FillRec(crops[todo[pos + k]], input, k * 3 * 48 * bw, bw);
                long[] outShape;
                float[] output = model.Session.Run(input, new long[] { n, 3, 48, bw }, out outShape);
                int T = (int)outShape[1], C = (int)outShape[2];
                double step = (double)bw / T;   // resized pixels per output step
                for (int k = 0; k < n; k++)
                {
                    int idx = todo[pos + k];
                    lines[idx] = Decode(output, k * T * C, T, C, model, step, boxes[idx], eng);
                }
                pos += n;
            }
            return lines;
        }

        // ------------------------------------------------------------------ detection (DB)

        private List<DetBox> Detect(Bitmap src)
        {
            int W = src.Width, H = src.Height;
            // small text needs room: up to 2x, but keep the detector input within ~3 Mpx
            double k = Math.Max(1.0, Math.Min(2.0, Math.Sqrt(3e6 / Math.Max(1.0, (double)W * H))));
            int dw = Math.Max(32, (int)Math.Round(W * k / 32) * 32);
            int dh = Math.Max(32, (int)Math.Round(H * k / 32) * 32);
            double kx = (double)dw / W, ky = (double)dh / H;

            float[] input = new float[3 * dw * dh];
            using (Bitmap r = new Bitmap(dw, dh, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(r))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(src, new Rectangle(0, 0, dw, dh), 0, 0, W, H, GraphicsUnit.Pixel, ia);
                    }
                }
                // BGR planes, ImageNet mean/std (as PaddleOCR does on its BGR images)
                byte[] px = ReadPixels(r);
                int plane = dw * dh;
                for (int i = 0; i < plane; i++)
                {
                    int o = i * 4;
                    input[i] = (px[o] / 255f - 0.485f) / 0.229f;
                    input[plane + i] = (px[o + 1] / 255f - 0.456f) / 0.224f;
                    input[plane * 2 + i] = (px[o + 2] / 255f - 0.406f) / 0.225f;
                }
            }
            long[] shape;
            float[] prob = det.Run(input, new long[] { 1, 3, dh, dw }, out shape);
            int ph = (int)shape[2], pw = (int)shape[3];

            // connected regions above the threshold → boxes
            const float thresh = 0.3f, boxThresh = 0.6f, unclip = 1.5f;
            int[] label = new int[pw * ph];
            int[] stack = new int[pw * ph];
            List<DetBox> boxes = new List<DetBox>();
            int next = 0;
            for (int start = 0; start < prob.Length; start++)
            {
                if (prob[start] <= thresh || label[start] != 0) continue;
                next++;
                int sp = 0, count = 0, x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
                double sum = 0;
                stack[sp++] = start;
                label[start] = next;
                while (sp > 0)
                {
                    int p = stack[--sp];
                    int x = p % pw, y = p / pw;
                    count++;
                    sum += prob[p];
                    if (x < x0) x0 = x; if (x > x1) x1 = x;
                    if (y < y0) y0 = y; if (y > y1) y1 = y;
                    if (x > 0 && label[p - 1] == 0 && prob[p - 1] > thresh) { label[p - 1] = next; stack[sp++] = p - 1; }
                    if (x + 1 < pw && label[p + 1] == 0 && prob[p + 1] > thresh) { label[p + 1] = next; stack[sp++] = p + 1; }
                    if (y > 0 && label[p - pw] == 0 && prob[p - pw] > thresh) { label[p - pw] = next; stack[sp++] = p - pw; }
                    if (y + 1 < ph && label[p + pw] == 0 && prob[p + pw] > thresh) { label[p + pw] = next; stack[sp++] = p + pw; }
                }
                int bw = x1 - x0 + 1, bh = y1 - y0 + 1;
                if (Math.Min(bw, bh) < 3) continue;
                if (sum / count < boxThresh) continue;
                double d = (double)bw * bh * unclip / (2.0 * (bw + bh));   // DB "unclip" for a rectangle
                RectangleF tight = RectangleF.FromLTRB((float)(x0 / kx), (float)(y0 / ky), (float)((x1 + 1) / kx), (float)((y1 + 1) / ky));
                RectangleF wide = RectangleF.FromLTRB((float)((x0 - d) / kx), (float)((y0 - d) / ky), (float)((x1 + 1 + d) / kx), (float)((y1 + 1 + d) / ky));
                Rectangle crop = Rectangle.Intersect(Rectangle.Round(wide), new Rectangle(0, 0, W, H));
                if (crop.Width < 2 || crop.Height < 2) continue;
                DetBox tb = new DetBox();
                tb.Crop = crop;
                // the probability map marks the "shrunk" core of the text; the real glyphs sit between core and crop
                float gx = (float)(d * 0.5 / kx), gy = (float)(d * 0.5 / ky);
                tb.Tight = RectangleF.FromLTRB(Math.Max(0, tight.Left - gx), Math.Max(0, tight.Top - gy), Math.Min(W, tight.Right + gx), Math.Min(H, tight.Bottom + gy));
                boxes.Add(tb);
            }
            boxes.Sort(delegate(DetBox a, DetBox b)
            {
                int c = a.Tight.Top.CompareTo(b.Tight.Top);
                return c != 0 ? c : a.Tight.Left.CompareTo(b.Tight.Left);
            });
            return boxes;
        }

        // ------------------------------------------------------------------ recognition (CTC)

        private static void FillRec(Bitmap crop, float[] dst, int offset, int bw)
        {
            byte[] px = ReadPixels(crop);
            int w = crop.Width, plane = 48 * bw;
            for (int y = 0; y < 48; y++)
                for (int x = 0; x < w && x < bw; x++)
                {
                    int o = (y * w + x) * 4;
                    int i = offset + y * bw + x;
                    dst[i] = px[o] / 127.5f - 1f;
                    dst[plane + i] = px[o + 1] / 127.5f - 1f;
                    dst[plane * 2 + i] = px[o + 2] / 127.5f - 1f;
                }
        }

        private static OLine Decode(float[] o, int offset, int T, int C, RecModel model, double step, DetBox box, int eng)
        {
            // greedy CTC: best class per step, collapse repeats, drop blanks; remember where each character sits
            List<string> chars = new List<string>();
            List<int> t0 = new List<int>(), t1 = new List<int>();
            int prev = 0;
            for (int t = 0; t < T; t++)
            {
                int best = 0;
                float bv = float.MinValue;
                int row = offset + t * C;
                for (int c = 0; c < C; c++)
                    if (o[row + c] > bv) { bv = o[row + c]; best = c; }
                if (best != 0 && best == prev && chars.Count > 0) t1[t1.Count - 1] = t;
                else if (best != 0 && best < model.Chars.Length)
                {
                    chars.Add(model.Chars[best]);
                    t0.Add(t);
                    t1.Add(t);
                }
                prev = best;
            }

            OLine line = new OLine();
            line.Eng = eng;
            double sx = (double)box.Crop.Height / 48.0;   // resized → source
            float top = box.Tight.Top, bottom = box.Tight.Bottom;
            int i = 0;
            while (i < chars.Count)
            {
                if (chars[i] == " ") { i++; continue; }
                int j = i;
                StringBuilder sb = new StringBuilder();
                while (j < chars.Count && chars[j] != " ") { sb.Append(chars[j]); j++; }
                // a character spans roughly from half a step before its first step to half after its last
                double x0 = box.Crop.X + Math.Max(0, (t0[i] - 0.6) * step) * sx;
                double x1 = box.Crop.X + Math.Min(box.Crop.Width / sx, (t1[j - 1] + 1.6) * step) * sx;
                x0 = Math.Max(x0, box.Tight.Left);
                x1 = Math.Min(x1, box.Tight.Right);
                if (x1 <= x0) x1 = x0 + 1;
                line.Add(new OWord(sb.ToString(), x0, top, x1, bottom, eng));
                i = j;
            }
            return line;
        }

        private static byte[] ReadPixels(Bitmap bmp)
        {
            Rectangle r = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData d = bmp.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] px = new byte[bmp.Width * bmp.Height * 4];
            try
            {
                int row = bmp.Width * 4;
                for (int y = 0; y < bmp.Height; y++)
                    Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), px, y * row, row);
            }
            finally
            {
                bmp.UnlockBits(d);
            }
            return px;
        }
    }
}

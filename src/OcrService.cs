using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace HyperShot
{
    internal sealed class OcrLanguageInfo
    {
        public string Tag;
        public string Name;
    }

    /// <summary>Offline text recognition through the OCR engine built into Windows 10/11.</summary>
    internal static class OcrService
    {
        public static List<OcrLanguageInfo> AvailableLanguages()
        {
            List<OcrLanguageInfo> list = new List<OcrLanguageInfo>();
            try
            {
                foreach (Language l in OcrEngine.AvailableRecognizerLanguages)
                {
                    OcrLanguageInfo info = new OcrLanguageInfo();
                    info.Tag = l.LanguageTag;
                    info.Name = l.DisplayName + " (" + l.LanguageTag + ")";
                    list.Add(info);
                }
            }
            catch (Exception) { }
            return list;
        }

        /// <summary>Label for the automatic mode, e.g. "Авто — все языки сразу (ru + en-US)".</summary>
        public static string AutoLabel()
        {
            List<string> tags = new List<string>();
            foreach (OcrEngine e in CreateEngines("auto")) tags.Add(e.RecognizerLanguage.LanguageTag);
            if (tags.Count <= 1) return L.T("Auto (Windows language)", "Авто (язык Windows)");
            return L.T("Auto — all languages at once (", "Авто — все языки сразу (") + string.Join(" + ", tags.ToArray()) + ")";
        }

        /// <summary>
        /// "auto": every installed OCR language (one per base language, Windows display language first, max 4);
        /// "ru+en-US": exactly those; "ru": just one.
        /// </summary>
        private static List<OcrEngine> CreateEngines(string tag)
        {
            List<OcrEngine> engines = new List<OcrEngine>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool auto = string.IsNullOrEmpty(tag) || string.Equals(tag, "auto", StringComparison.OrdinalIgnoreCase);
            if (!auto)
            {
                foreach (string t in tag.Split('+', ',', ';', ' '))
                {
                    if (t.Trim().Length == 0) continue;
                    OcrEngine e = null;
                    try { e = OcrEngine.TryCreateFromLanguage(new Language(t.Trim())); } catch (Exception) { }
                    AddEngine(engines, seen, e);
                }
                if (engines.Count > 0) return engines;
            }
            try { AddEngine(engines, seen, OcrEngine.TryCreateFromUserProfileLanguages()); } catch (Exception) { }
            if (auto || engines.Count == 0)
            {
                foreach (Language l in OcrEngine.AvailableRecognizerLanguages)
                {
                    if (engines.Count >= 4) break;
                    OcrEngine e = null;
                    try { e = OcrEngine.TryCreateFromLanguage(l); } catch (Exception) { }
                    AddEngine(engines, seen, e);
                }
            }
            return engines;
        }

        private static void AddEngine(List<OcrEngine> engines, HashSet<string> seen, OcrEngine e)
        {
            if (e == null) return;
            string t = e.RecognizerLanguage.LanguageTag;
            int dash = t.IndexOf('-');
            string baseLang = dash > 0 ? t.Substring(0, dash) : t;   // en-US and en-GB read the same alphabet
            if (seen.Add(baseLang)) engines.Add(e);
        }

        private sealed class Run
        {
            public OcrEngine Engine;
            public bool Cyrillic;
            public bool Invert;
            public int Family;
        }

        /// <summary>Greyscale copy of the source with the numbers needed for preprocessing.</summary>
        private sealed class Gray
        {
            public byte[] Px;
            public int W, H;
            public byte Lo = 0, Hi = 255;
            public bool Normal, Inverted;
        }

        /// <summary>
        /// Recognises the image with every selected language. Pass 1 reads the whole picture and measures the text;
        /// if the letters are small, pass 2 re-reads horizontal strips (cut between lines) at a larger scale.
        /// Coordinates of the result are in source-image pixels.
        /// </summary>
        private sealed class RunSet
        {
            public readonly List<List<OLine>> Runs = new List<List<OLine>>();
            public readonly List<bool> Cyrillic = new List<bool>();
            public readonly List<int> Family = new List<int>();

            public void Add(List<OLine> lines, bool cyr, int family)
            {
                Renumber(lines, Runs.Count);
                Runs.Add(lines);
                Cyrillic.Add(cyr);
                Family.Add(family);
            }
        }

        /// <summary>Which PaddleOCR recognisers fit the language setting (null = PaddleOCR off).</summary>
        private static List<PaddleOcr.RecModel> PaddleModelsFor(PaddleOcr p, string tag)
        {
            List<PaddleOcr.RecModel> list = new List<PaddleOcr.RecModel>();
            bool auto = string.IsNullOrEmpty(tag) || string.Equals(tag, "auto", StringComparison.OrdinalIgnoreCase);
            foreach (PaddleOcr.RecModel m in p.Recognizers)
            {
                if (auto) { list.Add(m); continue; }
                foreach (string t0 in tag.Split('+', ',', ';', ' '))
                {
                    string t = t0.Trim().ToLowerInvariant();
                    if (t.Length == 0) continue;
                    bool cyr = IsCyrillicLanguage(t);
                    if ((m.Cyrillic && cyr) || (!m.Cyrillic && t.StartsWith("en"))) { list.Add(m); break; }
                }
            }
            return list;
        }

        /// <summary>Why PaddleOCR is not used (null when it works). For the tray menu.</summary>
        public static string PaddleStatus
        {
            get
            {
                if (!PaddleOcr.FilesPresent()) return L.T("not installed (run build.bat)", "не установлен (запустите build.bat)");
                string err;
                PaddleOcr p = PaddleOcr.Get(out err);
                return p != null ? null : err;
            }
        }

        /// <summary>
        /// Recognises the image with every available engine and picks the best reading word by word:
        /// PaddleOCR (PP-OCRv5, ONNX) and the Windows engine with each installed language.
        /// Coordinates of the result are in source-image pixels.
        /// </summary>
        public static async Task<OcrDoc> RecognizeAsync(Bitmap source, string languageTag, bool upscale, string enginesMode)
        {
            string mode = (enginesMode ?? "auto").Trim().ToLowerInvariant();
            bool useWindows = mode != "paddle";
            bool usePaddle = mode != "windows" && PaddleOcr.FilesPresent();

            List<OcrEngine> engines = useWindows ? CreateEngines(languageTag) : new List<OcrEngine>();
            // The bundled PaddleOCR models read English and East Slavic Cyrillic only. Next to Windows engines for
            // other languages (German, Chinese…) they would out-vote the right reading ("Grofe" for "Größe").
            if (usePaddle && engines.Count > 0)
                foreach (OcrEngine e in engines)
                    if (!PaddleFits(e.RecognizerLanguage.LanguageTag)) { usePaddle = false; break; }

            // PaddleOCR runs on worker threads at the same time as the Windows engine
            Task<List<List<OLine>>> paddleJob = null;
            List<PaddleOcr.RecModel> paddleModels = null;
            if (usePaddle)
            {
                Bitmap copy = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(copy))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.DrawImage(source, 0, 0, source.Width, source.Height);
                }
                string lang = languageTag;
                paddleJob = Task.Run(new Func<List<List<OLine>>>(delegate
                {
                    try
                    {
                        string err;
                        PaddleOcr p = PaddleOcr.Get(out err);
                        if (p == null) return null;
                        List<PaddleOcr.RecModel> models = PaddleModelsFor(p, lang);
                        if (models.Count == 0) return null;
                        paddleModels = models;
                        return p.Recognize(copy, models);
                    }
                    finally
                    {
                        copy.Dispose();
                    }
                }));
            }

            RunSet win = engines.Count > 0 ? await ReadWindows(source, engines, upscale) : new RunSet();

            List<List<OLine>> paddleRuns = null;
            string paddleError = null;
            if (paddleJob != null)
            {
                try { paddleRuns = await paddleJob; }
                catch (Exception ex) { paddleError = ex.Message; }
            }

            RunSet all = new RunSet();
            List<string> names = new List<string>();
            if (paddleRuns != null && paddleModels != null)
            {
                for (int i = 0; i < paddleRuns.Count; i++) all.Add(paddleRuns[i], paddleModels[i].Cyrillic, 100 + i);
                names.Add("PaddleOCR");
            }
            for (int i = 0; i < win.Runs.Count; i++) all.Add(win.Runs[i], win.Cyrillic[i], win.Family[i]);
            if (engines.Count > 0)
            {
                List<string> tags = new List<string>();
                foreach (OcrEngine e in engines) tags.Add(e.RecognizerLanguage.LanguageTag);
                names.Add("Windows (" + string.Join(", ", tags.ToArray()) + ")");
            }

            if (all.Runs.Count == 0)
            {
                if (paddleError != null) throw new InvalidOperationException("PaddleOCR: " + paddleError);
                throw new InvalidOperationException(
                    L.T("No recognition engine is available.\r\n\r\n", "Нет ни одного движка распознавания.\r\n\r\n") +
                    "PaddleOCR: " + (PaddleStatus ?? L.T("does not fit the chosen language", "не подходит для выбранного языка")) + ".\r\n" +
                    L.T("Windows OCR: no language installed. Install one in PowerShell as administrator:\r\n", "Windows OCR: не установлен ни один язык. Установите его в PowerShell от администратора:\r\n") +
                    "Add-WindowsCapability -Online -Name \"Language.OCR~~~ru-RU~0.0.1.0\"");
            }
            OcrDoc doc = OcrFusion.Combine(all.Runs, all.Cyrillic.ToArray(), all.Family.ToArray());
            doc.Engines = string.Join(" + ", names.ToArray());
            return doc;
        }

        /// <summary>
        /// Windows engine: pass 1 reads the whole picture and measures the text; if the letters are small,
        /// pass 2 re-reads horizontal strips (cut between lines) at a larger scale.
        /// </summary>
        private static async Task<RunSet> ReadWindows(Bitmap source, List<OcrEngine> engines, bool upscale)
        {
            Gray gray = ToGray(source);
            List<Run> runs = new List<Run>();
            // the polarity that matches the picture goes first (wins ties)
            bool[] order = gray.Inverted && !gray.Normal ? new bool[] { true } :
                           (!gray.Inverted ? new bool[] { false } : new bool[] { false, true });
            foreach (bool inv in order)
                foreach (OcrEngine e in engines)
                {
                    Run r = new Run();
                    r.Engine = e;
                    r.Invert = inv;
                    r.Cyrillic = IsCyrillicLanguage(e.RecognizerLanguage.LanguageTag);
                    r.Family = engines.IndexOf(e);
                    runs.Add(r);
                }
            int maxDim = (int)OcrEngine.MaxImageDimension;
            Rectangle full = new Rectangle(0, 0, gray.W, gray.H);

            // ---- pass 1: whole image
            double k1 = 1;
            if (upscale)
            {
                k1 = (gray.H <= 400 && Math.Max(gray.W, gray.H) * 3 <= maxDim) ? 3 : 2;
                k1 = Math.Min(k1, Math.Sqrt(16e6 / Math.Max(1.0, (double)gray.W * gray.H)));
            }
            k1 = Math.Min(k1, (maxDim - 64.0) / Math.Max(gray.W, gray.H));
            List<List<OLine>> pass1 = await ReadRegion(gray, full, k1, runs);
            bool[] cyr1 = new bool[runs.Count];
            for (int i = 0; i < runs.Count; i++) cyr1[i] = runs[i].Cyrillic;
            int[] fam1 = new int[runs.Count];
            for (int i = 0; i < runs.Count; i++) fam1[i] = runs[i].Family;
            // measure the text on a throw-away copy: fusion normalises words in place
            OcrDoc doc1 = OcrFusion.Combine(CopyRuns(pass1), cyr1, fam1);
            RunSet onlyPass1 = new RunSet();
            for (int i = 0; i < runs.Count; i++) onlyPass1.Add(pass1[i], runs[i].Cyrillic, runs[i].Family);
            if (!upscale || doc1.Lines.Count == 0) return onlyPass1;

            // ---- pass 2: small text again, larger
            const double target = 42;        // comfortable word height for the engine, px
            List<float> small = new List<float>();
            foreach (OcrTextLine l in doc1.Lines)
                if (l.Height * k1 < target * 0.75) small.Add(l.Height);
            if (small.Count == 0) return onlyPass1;
            small.Sort();
            double hs = Math.Max(4, small[small.Count / 4]);
            double k2 = Math.Min(5.0, target / hs);
            k2 = Math.Min(k2, (maxDim - 64.0) / gray.W);
            if (k2 < k1 * 1.3) return onlyPass1;

            List<List<OLine>> pass2 = new List<List<OLine>>();
            for (int i = 0; i < runs.Count; i++) pass2.Add(new List<OLine>());
            foreach (Rectangle strip in Strips(doc1, gray.W, gray.H, k1, k2, target))
            {
                List<List<OLine>> part = await ReadRegion(gray, strip, k2, runs);
                for (int i = 0; i < runs.Count; i++) pass2[i].AddRange(part[i]);
            }

            // larger-scale readings first: they win ties for the small text they were made for
            RunSet set = new RunSet();
            for (int i = 0; i < runs.Count; i++) set.Add(pass2[i], runs[i].Cyrillic, runs[i].Family);
            for (int i = 0; i < runs.Count; i++) set.Add(pass1[i], runs[i].Cyrillic, runs[i].Family);
            return set;
        }

        private static List<List<OLine>> CopyRuns(List<List<OLine>> runs)
        {
            List<List<OLine>> copy = new List<List<OLine>>();
            foreach (List<OLine> lines in runs)
            {
                List<OLine> lc = new List<OLine>();
                foreach (OLine l in lines)
                {
                    OLine nl = new OLine();
                    nl.Eng = l.Eng;
                    foreach (OWord w in l.Words) nl.Add(new OWord(w.Text, w.L, w.T, w.R, w.B, w.Eng));
                    lc.Add(nl);
                }
                copy.Add(lc);
            }
            return copy;
        }

        private static List<OLine> Renumber(List<OLine> lines, int eng)
        {
            foreach (OLine l in lines)
            {
                l.Eng = eng;
                foreach (OWord w in l.Words) w.Eng = eng;
            }
            return lines;
        }

        /// <summary>Horizontal strips around lines with small text, cut in the gaps between lines.</summary>
        private static List<Rectangle> Strips(OcrDoc doc, int w, int h, double k1, double k2, double target)
        {
            List<OcrTextLine> lines = new List<OcrTextLine>(doc.Lines);
            lines.Sort(delegate(OcrTextLine a, OcrTextLine b) { return a.Box.Top.CompareTo(b.Box.Top); });
            double budget = 8e6 / (k2 * k2 * w);   // max strip height in source px
            List<Rectangle> strips = new List<Rectangle>();
            int i = 0;
            float prevEnd = 0;
            while (i < lines.Count)
            {
                float top = Math.Max(prevEnd, lines[i].Box.Top - lines[i].Height);
                float bottom = lines[i].Box.Bottom;
                bool hasSmall = lines[i].Height * k1 < target * 0.75;
                int j = i + 1;
                while (j < lines.Count)
                {
                    bool overlaps = lines[j].Box.Top < bottom;   // can't cut through a line
                    if (!overlaps && lines[j].Box.Bottom - top > budget) break;
                    bottom = Math.Max(bottom, lines[j].Box.Bottom);
                    if (lines[j].Height * k1 < target * 0.75) hasSmall = true;
                    j++;
                }
                float end = j < lines.Count ? (bottom + lines[j].Box.Top) / 2f : Math.Min(h, bottom + lines[i].Height);
                end = Math.Max(end, bottom);
                if (hasSmall)
                {
                    int y0 = (int)Math.Floor(Math.Max(0, top));
                    int y1 = (int)Math.Ceiling(Math.Min(h, end));
                    if (y1 > y0) strips.Add(new Rectangle(0, y0, w, y1 - y0));
                }
                prevEnd = end;
                i = j;
            }
            return strips;
        }

        /// <summary>Reads one region of the image with every run in parallel; words come back in source pixels.</summary>
        private static async Task<List<List<OLine>>> ReadRegion(Gray gray, Rectangle region, double k, List<Run> runs)
        {
            List<Bitmap> works = new List<Bitmap>();
            List<SoftwareBitmap> sbs = new List<SoftwareBitmap>();
            try
            {
                Bitmap normal = null, inverted = null;
                int pad = 0;
                double kx = k, ky = k;
                List<Task<OcrResult>> jobs = new List<Task<OcrResult>>();
                foreach (Run r in runs)
                {
                    Bitmap work = r.Invert ? inverted : normal;
                    if (work == null)
                    {
                        work = MakeWork(gray, region, k, r.Invert, out pad, out kx, out ky);
                        works.Add(work);
                        if (r.Invert) inverted = work; else normal = work;
                    }
                    SoftwareBitmap sb = ToSoftwareBitmap(work);
                    sbs.Add(sb);
                    jobs.Add(AsTask(r.Engine.RecognizeAsync(sb)));
                }
                OcrResult[] results = await Task.WhenAll(jobs);
                List<List<OLine>> perRun = new List<List<OLine>>();
                for (int i = 0; i < results.Length; i++)
                    perRun.Add(ToLines(results[i], i, region.X, region.Y, pad, kx, ky));
                return perRun;
            }
            finally
            {
                foreach (SoftwareBitmap sb in sbs) { try { sb.Dispose(); } catch (Exception) { } }
                foreach (Bitmap b in works) b.Dispose();
            }
        }

        private static Gray ToGray(Bitmap src)
        {
            Gray g = new Gray();
            g.W = src.Width;
            g.H = src.Height;
            g.Px = new byte[g.W * g.H];
            Rectangle r = new Rectangle(0, 0, g.W, g.H);
            BitmapData data = src.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] row = new byte[g.W * 4];
            int[] hist = new int[256];
            try
            {
                for (int y = 0; y < g.H; y++)
                {
                    Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row, 0, row.Length);
                    int o = y * g.W;
                    for (int x = 0; x < g.W; x++)
                    {
                        int b = row[x * 4], gg = row[x * 4 + 1], rr = row[x * 4 + 2];
                        byte v = (byte)((rr * 77 + gg * 150 + b * 29) >> 8);
                        g.Px[o + x] = v;
                        hist[v]++;
                    }
                }
            }
            finally
            {
                src.UnlockBits(data);
            }
            int n = g.W * g.H, acc = 0, lo = 0, hi = 255;
            for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc >= n * 0.01) { lo = i; break; } }
            acc = 0;
            for (int i = 255; i >= 0; i--) { acc += hist[i]; if (acc >= n * 0.01) { hi = i; break; } }
            if (hi - lo >= 40) { g.Lo = (byte)lo; g.Hi = (byte)hi; }
            int dark = 0, light = 0;
            for (int i = 0; i < 256; i++) { if (i < 100) dark += hist[i]; else if (i > 155) light += hist[i]; }
            // Mostly light picture: read as is. Mostly dark (dark theme): read inverted — the engine prefers
            // dark text on light. Mixed (light page with dark code blocks): read both ways and let fusion pick.
            if (light >= n * 0.55) { g.Normal = true; g.Inverted = false; }
            else if (dark >= n * 0.55) { g.Normal = false; g.Inverted = true; }
            else { g.Normal = true; g.Inverted = true; }
            return g;
        }

        /// <summary>Greyscale, contrast-stretched, optionally inverted, scaled and padded copy of a region.</summary>
        private static Bitmap MakeWork(Gray g, Rectangle region, double k, bool invert, out int pad, out double kx, out double ky)
        {
            int rw = region.Width, rh = region.Height;
            byte[] lut = new byte[256];
            double span = Math.Max(1, g.Hi - g.Lo);
            for (int i = 0; i < 256; i++)
            {
                double v = (i - g.Lo) / span;
                v = Math.Max(0, Math.Min(1, v));
                if (invert) v = 1 - v;
                lut[i] = (byte)Math.Round(v * 255);
            }
            Bitmap small = new Bitmap(rw, rh, PixelFormat.Format32bppArgb);
            try
            {
                BitmapData d = small.LockBits(new Rectangle(0, 0, rw, rh), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                byte[] row = new byte[rw * 4];
                try
                {
                    for (int y = 0; y < rh; y++)
                    {
                        int o = (region.Y + y) * g.W + region.X;
                        for (int x = 0; x < rw; x++)
                        {
                            byte v = lut[g.Px[o + x]];
                            row[x * 4] = v; row[x * 4 + 1] = v; row[x * 4 + 2] = v; row[x * 4 + 3] = 255;
                        }
                        Marshal.Copy(row, 0, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row.Length);
                    }
                }
                finally
                {
                    small.UnlockBits(d);
                }

                int w = Math.Max(1, (int)Math.Round(rw * k));
                int h = Math.Max(1, (int)Math.Round(rh * k));
                kx = (double)w / rw;
                ky = (double)h / rh;
                pad = (int)Math.Max(8, Math.Round(8 * k));
                Bitmap dst = new Bitmap(w + pad * 2, h + pad * 2, PixelFormat.Format32bppArgb);
                using (Graphics gr = Graphics.FromImage(dst))
                {
                    gr.Clear(small.GetPixel(0, 0));
                    gr.InterpolationMode = k > 1.01 ? InterpolationMode.HighQualityBicubic : InterpolationMode.HighQualityBilinear;
                    gr.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    gr.CompositingMode = CompositingMode.SourceCopy;
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        gr.DrawImage(small, new Rectangle(pad, pad, w, h), 0, 0, rw, rh, GraphicsUnit.Pixel, ia);
                    }
                }
                return dst;
            }
            finally
            {
                small.Dispose();
            }
        }

        /// <summary>true for languages the bundled PaddleOCR models can read: English, Russian, Ukrainian, Belarusian, Bulgarian.</summary>
        private static bool PaddleFits(string tag)
        {
            string t = (tag ?? "").ToLowerInvariant();
            foreach (string c in new[] { "en", "ru", "uk", "be", "bg" })
                if (t == c || t.StartsWith(c + "-")) return true;
            return false;
        }

        private static bool IsCyrillicLanguage(string tag)
        {
            string t = tag.ToLowerInvariant();
            string[] cyr = { "ru", "uk", "be", "bg", "sr", "mk", "kk", "ky", "mn", "tg", "tt", "ba" };
            foreach (string c in cyr)
                if (t == c || t.StartsWith(c + "-")) return !t.Contains("latn");
            return false;
        }

        private static List<OLine> ToLines(OcrResult result, int eng, int ox, int oy, int pad, double kx, double ky)
        {
            List<OLine> lines = new List<OLine>();
            foreach (OcrLine line in result.Lines)
            {
                OLine ol = new OLine();
                ol.Eng = eng;
                foreach (OcrWord w in line.Words)
                {
                    double x0 = ox + (w.BoundingRect.X - pad) / kx;
                    double y0 = oy + (w.BoundingRect.Y - pad) / ky;
                    double x1 = ox + (w.BoundingRect.X + w.BoundingRect.Width - pad) / kx;
                    double y1 = oy + (w.BoundingRect.Y + w.BoundingRect.Height - pad) / ky;
                    ol.Add(new OWord(w.Text, x0, y0, x1, y1, eng));
                }
                if (ol.Words.Count > 0) lines.Add(ol);
            }
            return lines;
        }

        private static SoftwareBitmap ToSoftwareBitmap(Bitmap bmp)
        {
            Rectangle r = new Rectangle(0, 0, bmp.Width, bmp.Height);
            BitmapData data = bmp.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            byte[] bytes = new byte[bmp.Width * bmp.Height * 4];
            try
            {
                int rowBytes = bmp.Width * 4;
                for (int y = 0; y < bmp.Height; y++)
                    Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), bytes, y * rowBytes, rowBytes);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            // Force opaque alpha: BGRA8 + premultiplied with alpha 255 equals the straight colours.
            for (int i = 3; i < bytes.Length; i += 4) bytes[i] = 255;
            // byte[] -> IBuffer through a WinRT DataWriter (no dependency on System.Runtime.WindowsRuntime helpers,
            // which only bind against the SDK's union Windows.winmd, not against System32\WinMetadata).
            DataWriter writer = new DataWriter();
            writer.WriteBytes(bytes);
            IBuffer buffer = writer.DetachBuffer();
            return SoftwareBitmap.CreateCopyFromBuffer(buffer, BitmapPixelFormat.Bgra8, bmp.Width, bmp.Height, BitmapAlphaMode.Premultiplied);
        }

        /// <summary>Awaitable wrapper for IAsyncOperation without System.Runtime.WindowsRuntime extensions.</summary>
        private static Task<T> AsTask<T>(IAsyncOperation<T> op)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            op.Completed = new AsyncOperationCompletedHandler<T>(delegate(IAsyncOperation<T> o, AsyncStatus status)
            {
                try
                {
                    if (status == AsyncStatus.Canceled) tcs.TrySetCanceled();
                    else tcs.TrySetResult(o.GetResults()); // throws the WinRT error for AsyncStatus.Error
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });
            return tcs.Task;
        }
    }
}

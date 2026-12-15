using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HyperShot
{
    /// <summary>
    /// Text view of the overlay: the recognised text is typeset right over the screenshot, line by line,
    /// in the original colours. Drag to select and copy a part, Space shows the original underneath.
    /// </summary>
    internal sealed partial class CaptureOverlay
    {
        private enum TextState { None, Busy, Ready }

        private sealed class SpanView
        {
            public OcrSpan Span;
            public int Line;
            public RectangleF Rect;     // client coordinates
            public float ScaleX = 1f;
            public float DrawY;
        }

        private sealed class LineView
        {
            public RectangleF Back;     // client coordinates
            public Color Bg, Fg;
            public Font Font;
        }

        private static readonly Btn[] TextButtons = new Btn[] { Btn.TCopy, Btn.None, Btn.TJoin, Btn.TLang, Btn.TOrig, Btn.None, Btn.TBack, Btn.Close };

        private TextState textState = TextState.None;
        private OcrDoc doc;
        private readonly List<SpanView> spanViews = new List<SpanView>();
        private readonly List<LineView> lineViews = new List<LineView>();
        private Rectangle textArea;      // selection rectangle the text belongs to
        private int selA = -1, selB = -1;
        private bool selectingText;
        private bool showOriginal;
        private int ocrVersion;
        private string busyText;
        private OcrDoc origDoc, transDoc;   // recognised text and its translation; doc is the one shown
        private string transTarget;          // language of transDoc
        private bool translating;

        private bool InTextView { get { return textState != TextState.None; } }

        // Preview harness hook (not used by the app).
        internal void DebugShowText(Rectangle selection, OcrDoc d, int a, int b, bool original)
        {
            sel = selection;
            hasSel = true;
            textArea = sel;
            doc = d;
            S = 1f;
            BuildTextViews();
            textState = TextState.Ready;
            selA = a;
            selB = b;
            showOriginal = origLatched = original;
            LayoutToolbars();
        }

        // ------------------------------------------------------------------ recognition

        private async void StartOcr()
        {
            if (!hasSel || sel.Width < 3 || sel.Height < 3) return;
            if (textBox != null) CommitText();
            int version = ++ocrVersion;
            translating = false;
            textArea = sel;
            textState = TextState.Busy;
            busyText = L.T("Recognising text…", "Распознаю текст…");
            tool = Tool.None;
            paletteOpen = false;
            ClearTextViews();
            Cursor = Cursors.AppStarting;
            InvalidateAll();
            StartSpinner();

            OcrDoc result = null;
            string error = null, onlineError = null;
            using (Bitmap clean = Crop(false))
            {
                bool online = string.Equals(settings.OcrEngines, OnlineOcr.Mode, StringComparison.OrdinalIgnoreCase);
                if (online && !string.IsNullOrEmpty(settings.OnlineOcrKey))
                {
                    try { result = await OnlineOcr.RecognizeAsync(clean, settings.OnlineOcrKey, settings.OcrLanguage); }
                    catch (Exception ex) { onlineError = ex.Message; }
                }
                else if (online) onlineError = L.T("no API key in Settings", "нет ключа API в настройках");
                if (result == null)
                {
                    // offline engines: the normal choice, and the fallback when online recognition fails
                    try
                    {
                        result = await OcrService.RecognizeAsync(clean, settings.OcrLanguage, settings.OcrUpscale, online ? "auto" : settings.OcrEngines);
                    }
                    catch (Exception ex)
                    {
                        error = ex.Message;
                    }
                }
            }
            if (IsDisposed || version != ocrVersion || textState != TextState.Busy) return;
            Cursor = Cursors.Default;

            if (error != null)
            {
                textState = TextState.None;
                InvalidateAll();
                MessageBox.Show(this, error, L.T("HyperShot — text recognition", "HyperShot — распознавание текста"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            doc = origDoc = result;
            transDoc = null;
            BuildTextViews();
            textState = TextState.Ready;
            selA = selB = -1;
            string all = doc.Text;
            if (all.Trim().Length == 0)
            {
                InvalidateAll();
                Flash(L.T("No text found", "Текст не найден"));
                return;
            }
            string toCopy = settings.OcrJoinLines ? OcrDoc.JoinLines(all) : all;
            TrayApp.SetClipboardText(toCopy);

            if (textMode && !settings.TextModeKeepOpen)
            {
                host.Notify(L.T("Text copied (", "Текст скопирован (") + toCopy.Length + L.T(" chars)", " симв.)"), Preview(toCopy));
                Close();
                return;
            }
            InvalidateAll();
            if (onlineError != null)
                Flash(L.T("Online recognition failed (", "Онлайн-распознавание не удалось (") + Preview(onlineError) + L.T(") · offline text copied", ") · скопирован офлайн-текст"));
            else
                Flash(L.T("All text copied · drag to copy a part", "Весь текст скопирован · выделите, чтобы скопировать часть"));
        }

        private static string Preview(string t)
        {
            string p = t.Replace("\r\n", " ");
            return p.Length > 110 ? p.Substring(0, 110) + "…" : p;
        }

        private void ExitTextView()
        {
            ocrVersion++;
            textState = TextState.None;
            ClearTextViews();
            doc = origDoc = transDoc = null;
            translating = false;
            textMode = false;
            showOriginal = origLatched = spaceHeld = false;
            Cursor = Cursors.Default;
            InvalidateAll();
        }

        // ------------------------------------------------------------------ layout of the typeset text

        private void ClearTextViews()
        {
            foreach (LineView lv in lineViews) if (lv.Font != null) lv.Font.Dispose();
            lineViews.Clear();
            spanViews.Clear();
        }

        private void BuildTextViews()
        {
            ClearTextViews();
            if (doc == null) return;
            PixelReader px = new PixelReader(screen, textArea);
            try
            {
                using (Bitmap tmp = new Bitmap(1, 1))
                using (Graphics mg = Graphics.FromImage(tmp))
                using (FontFamily ff = new FontFamily("Segoe UI"))
                {
                    mg.TextRenderingHint = TextRenderingHint.AntiAlias;
                    float ascent = ff.GetCellAscent(FontStyle.Regular) / (float)ff.GetEmHeight(FontStyle.Regular);
                    float capRatio, xRatio;
                    MeasureFont(ff, out capRatio, out xRatio);

                    // per-line sizes, then snap lines that are close to the common size to it (body text stays even)
                    float[] baselines = new float[doc.Lines.Count];
                    float[] sizes = new float[doc.Lines.Count];
                    List<float> allSizes = new List<float>();
                    for (int li = 0; li < doc.Lines.Count; li++)
                    {
                        OcrTextLine ln = doc.Lines[li];
                        float h0 = Math.Max(4f, ln.Height);
                        // measure the real glyphs in the screenshot; fall back to the word boxes
                        if (!MetricsFromPixels(px, ln, textArea, capRatio, xRatio, out baselines[li], out sizes[li]))
                            LineMetrics(ln, h0, capRatio, xRatio, out baselines[li], out sizes[li]);
                        // Segoe UI is usually wider than the font on the screen. Squeezing the letters sideways made the
                        // text look condensed, so instead the whole line gets a smaller size with normal proportions.
                        if (!doc.Translated) sizes[li] *= WidthFit(mg, ff, ln, sizes[li], 0.72f);
                        allSizes.Add(sizes[li]);
                    }
                    float common = allSizes.Count > 0 ? Median(new List<float>(allSizes)) : 0;
                    for (int li = 0; li < sizes.Length; li++)
                        if (common > 0 && Math.Abs(sizes[li] / common - 1f) < 0.3f) sizes[li] = common;
                    if (doc.Translated)
                    {
                        // a translation is often longer than the original: shrink each paragraph evenly until it fits
                        for (int li = 0; li < sizes.Length; li++)
                            sizes[li] *= WidthFit(mg, ff, doc.Lines[li], sizes[li], 0.4f);
                        int start = 0;
                        for (int li = 1; li <= sizes.Length; li++)
                        {
                            if (li < sizes.Length && !doc.Lines[li].ParagraphBefore) continue;
                            float min = float.MaxValue;
                            for (int k = start; k < li; k++) min = Math.Min(min, sizes[k]);
                            for (int k = start; k < li; k++) sizes[k] = min;
                            start = li;
                        }
                    }

                    for (int li = 0; li < doc.Lines.Count; li++)
                    {
                        OcrTextLine line = doc.Lines[li];
                        float h = Math.Max(4f, line.Height);
                        RectangleF box = line.Box;
                        box.Offset(textArea.X, textArea.Y);

                        LineView lv = new LineView();
                        // line backing: the OCR box plus 6 px sideways and a little vertically (spec 5.3)
                        float padY = Math.Max(2f * S, h * 0.12f);
                        lv.Back = RectangleF.FromLTRB(box.Left - 6f * S, box.Top - padY, box.Right + 6f * S, box.Bottom + padY);
                        SampleColors(px, lv.Back, box, out lv.Bg, out lv.Fg);
                        float baseline = baselines[li] + textArea.Y, fontPx = sizes[li];
                        lv.Font = new Font(ff, fontPx, FontStyle.Regular, GraphicsUnit.Pixel);
                        lineViews.Add(lv);

                        foreach (OcrSpan span in line.Spans)
                        {
                            SpanView sv = new SpanView();
                            sv.Span = span;
                            sv.Line = li;
                            RectangleF r = span.Box;
                            r.Offset(textArea.X, textArea.Y);
                            sv.Rect = r;
                            SizeF m = mg.MeasureString(span.Text, lv.Font, PointF.Empty, StringFormat.GenericTypographic);
                            // only a light horizontal correction, so the letters keep their normal shape
                            sv.ScaleX = m.Width > 1 ? Math.Max(0.85f, Math.Min(1.1f, r.Width * 0.97f / m.Width)) : 1f;
                            // every word of the line sits on one baseline
                            sv.DrawY = baseline - ascent * fontPx;
                            spanViews.Add(sv);
                        }
                    }
                }
            }
            finally
            {
                px.Dispose();
            }
        }

        /// <summary>
        /// Factor (0.72..1) by which the font size must shrink for the line's words to fit their boxes at normal width.
        /// </summary>
        private static float WidthFit(Graphics mg, FontFamily ff, OcrTextLine line, float fontPx, float minFactor)
        {
            float boxes = 0, natural = 0;
            using (Font f = new Font(ff, Math.Max(4f, fontPx), FontStyle.Regular, GraphicsUnit.Pixel))
                foreach (OcrSpan sp in line.Spans)
                {
                    if (string.IsNullOrEmpty(sp.Text)) continue;
                    boxes += sp.Box.Width;
                    natural += mg.MeasureString(sp.Text, f, PointF.Empty, StringFormat.GenericTypographic).Width;
                }
            if (natural < 1 || boxes < 1) return 1f;
            float k = boxes * 0.97f / natural;
            return Math.Max(minFactor, Math.Min(1f, k));
        }

        private const string TallChars = "bdfhklt0123456789бйё";

        private static bool HasTall(string t)
        {
            foreach (char ch in t)
                if (char.IsUpper(ch) || TallChars.IndexOf(ch) >= 0) return true;
            return false;
        }

        private static float Median(List<float> v)
        {
            v.Sort();
            return v[v.Count / 2];
        }

        /// <summary>
        /// Baseline and font size of a line from its word boxes. The baseline is where most words end; the size is
        /// the median of per-word estimates: tall words (capitals, ascenders, digits) give the cap height,
        /// short words give the x-height, both divided by the real proportions of the font.
        /// </summary>
        private static void LineMetrics(OcrTextLine line, float h, float capRatio, float xRatio, out float baseline, out float fontPx)
        {
            List<float> bottoms = new List<float>();
            foreach (OcrSpan sp in line.Spans) bottoms.Add(sp.Box.Bottom);
            // words with descenders (р, у, д, g, p) end lower: the baseline is where the higher quarter ends
            bottoms.Sort();
            baseline = bottoms[(bottoms.Count - 1) / 4];
            List<float> est = new List<float>();
            foreach (OcrSpan sp in line.Spans)
            {
                float above = baseline - sp.Box.Top;
                if (above <= 1) continue;
                est.Add(HasTall(sp.Text) ? above / capRatio : above / xRatio);
            }
            float e = est.Count > 0 ? Median(est) : h / 0.88f;
            if (float.IsNaN(e) || e < h * 0.5f || e > h * 2f) e = h / 0.88f;
            fontPx = Math.Max(6f, e);
        }

        /// <summary>
        /// Baseline and size from the ink of the line itself: the vertical profile of "text-coloured" pixels is
        /// dense between the x-height line and the baseline, thin above (capitals, ascenders) and below (descenders).
        /// Works the same for any engine, whatever its word boxes look like.
        /// </summary>
        private static bool MetricsFromPixels(PixelReader px, OcrTextLine line, Rectangle area, float capRatio, float xRatio, out float baseline, out float fontPx)
        {
            baseline = 0;
            fontPx = 0;
            RectangleF b = line.Box;
            b.Offset(area.X, area.Y);
            float h = Math.Max(4f, b.Height);
            int y0 = (int)Math.Floor(b.Top - h * 0.35f), y1 = (int)Math.Ceiling(b.Bottom + h * 0.35f);
            int x0 = (int)b.Left, x1 = (int)b.Right;
            if (y1 - y0 < 4 || x1 - x0 < 4) return false;

            // background = most common colour along the top and bottom edges of the band
            List<int> lums = new List<int>();
            for (int x = x0; x < x1; x += 2)
            {
                Color c;
                if (px.TryGet(x, y0, out c)) lums.Add(Lum(c));
                if (px.TryGet(x, y1, out c)) lums.Add(Lum(c));
            }
            if (lums.Count < 4) return false;
            lums.Sort();
            int bgL = lums[lums.Count / 2];

            int rows = y1 - y0 + 1;
            int[] ink = new int[rows];
            int max = 0;
            for (int y = y0; y <= y1; y++)
            {
                int n = 0;
                for (int x = x0; x < x1; x++)
                {
                    Color c;
                    if (px.TryGet(x, y, out c) && Math.Abs(Lum(c) - bgL) > 70) n++;
                }
                ink[y - y0] = n;
                if (n > max) max = n;
            }
            if (max < 3) return false;
            int top = -1, xTop = -1, base_ = -1;
            for (int i = 0; i < rows; i++) if (ink[i] > max * 0.04) { top = i; break; }
            for (int i = 0; i < rows; i++) if (ink[i] > max * 0.45) { xTop = i; break; }
            for (int i = rows - 1; i >= 0; i--) if (ink[i] > max * 0.45) { base_ = i; break; }
            if (top < 0 || xTop < 0 || base_ <= xTop) return false;
            float xh = base_ + 1 - xTop;            // x-height band
            float cap = base_ + 1 - top;            // capitals / ascenders
            float byX = xh / xRatio, byCap = cap / capRatio;
            // a line without capitals or ascenders has cap ≈ x-height: trust the x-height then
            float size = cap > xh * 1.2f ? (byX + byCap) / 2f : byX;
            if (size < 5f || size > h * 3f) return false;
            baseline = y0 + base_ + 1 - area.Y;     // back to doc coordinates (area-relative)
            fontPx = size;
            return true;
        }

        /// <summary>Cap height and x-height of a font family as a fraction of the em size.</summary>
        private static void MeasureFont(FontFamily ff, out float capRatio, out float xRatio)
        {
            capRatio = 0.70f;
            xRatio = 0.50f;
            try
            {
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddString("H", ff, (int)FontStyle.Regular, 100f, PointF.Empty, StringFormat.GenericTypographic);
                    float c = gp.GetBounds().Height / 100f;
                    if (c > 0.4f && c < 0.95f) capRatio = c;
                }
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddString("x", ff, (int)FontStyle.Regular, 100f, PointF.Empty, StringFormat.GenericTypographic);
                    float x = gp.GetBounds().Height / 100f;
                    if (x > 0.3f && x < 0.8f) xRatio = x;
                }
            }
            catch (Exception) { }
        }

        /// <summary>Background = median of the border around the line, text = the pixel most unlike it.</summary>
        private static void SampleColors(PixelReader px, RectangleF back, RectangleF box, out Color bg, out Color fg)
        {
            List<int> rs = new List<int>(), gs = new List<int>(), bs = new List<int>();
            int x0 = (int)back.Left, x1 = (int)back.Right - 1, y0 = (int)back.Top, y1 = (int)back.Bottom - 1;
            int stepX = Math.Max(1, (x1 - x0) / 60), stepY = Math.Max(1, (y1 - y0) / 8);
            for (int x = x0; x <= x1; x += stepX) { Add(px, x, y0, rs, gs, bs); Add(px, x, y1, rs, gs, bs); }
            for (int y = y0; y <= y1; y += stepY) { Add(px, x0, y, rs, gs, bs); Add(px, x1, y, rs, gs, bs); }
            if (rs.Count == 0) { bg = Color.White; fg = Color.Black; return; }
            rs.Sort(); gs.Sort(); bs.Sort();
            bg = Color.FromArgb(rs[rs.Count / 2], gs[gs.Count / 2], bs[bs.Count / 2]);

            // text colour: among pixels inside the box, take one from the most distant 3%
            List<KeyValuePair<int, Color>> cand = new List<KeyValuePair<int, Color>>();
            int sx = Math.Max(1, (int)(box.Width / 160)), sy = Math.Max(1, (int)(box.Height / 14));
            for (int y = (int)box.Top; y < (int)box.Bottom; y += sy)
                for (int x = (int)box.Left; x < (int)box.Right; x += sx)
                {
                    Color c;
                    if (!px.TryGet(x, y, out c)) continue;
                    int d = Math.Abs(c.R - bg.R) + Math.Abs(c.G - bg.G) + Math.Abs(c.B - bg.B);
                    cand.Add(new KeyValuePair<int, Color>(d, c));
                }
            if (cand.Count == 0) { fg = Lum(bg) > 128 ? Color.Black : Color.White; return; }
            cand.Sort(delegate(KeyValuePair<int, Color> a, KeyValuePair<int, Color> b) { return b.Key.CompareTo(a.Key); });
            KeyValuePair<int, Color> pick = cand[Math.Min(cand.Count - 1, cand.Count * 3 / 100)];
            fg = pick.Key < 90 ? (Lum(bg) > 128 ? Color.FromArgb(20, 20, 20) : Color.FromArgb(240, 240, 240)) : pick.Value;
        }

        private static void Add(PixelReader px, int x, int y, List<int> rs, List<int> gs, List<int> bs)
        {
            Color c;
            if (!px.TryGet(x, y, out c)) return;
            rs.Add(c.R); gs.Add(c.G); bs.Add(c.B);
        }

        private static int Lum(Color c) { return (c.R * 77 + c.G * 150 + c.B * 29) >> 8; }

        /// <summary>Fast read-only pixel access to a rectangle of the frozen screenshot.</summary>
        private sealed class PixelReader : IDisposable
        {
            private readonly byte[] data;
            private readonly Rectangle area;
            private readonly int stride;

            public PixelReader(Bitmap bmp, Rectangle r)
            {
                area = Rectangle.Intersect(Rectangle.Inflate(r, 64, 64), new Rectangle(0, 0, bmp.Width, bmp.Height));
                stride = area.Width * 4;
                data = new byte[Math.Max(0, stride * area.Height)];
                if (area.Width <= 0 || area.Height <= 0) return;
                BitmapData d = bmp.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < area.Height; y++)
                        Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), data, y * stride, stride);
                }
                finally
                {
                    bmp.UnlockBits(d);
                }
            }

            public bool TryGet(int x, int y, out Color c)
            {
                c = Color.Empty;
                if (!area.Contains(x, y)) return false;
                int o = (y - area.Y) * stride + (x - area.X) * 4;
                c = Color.FromArgb(data[o + 2], data[o + 1], data[o]);
                return true;
            }

            public void Dispose() { }
        }

        // ------------------------------------------------------------------ painting

        private void RenderText(Graphics g)
        {
            if (textState == TextState.Busy)
            {
                DrawBusy(g);
                return;
            }
            if (!showOriginal)
            {
                Region oldClip = g.Clip;
                g.SetClip(textArea);
                // veil over the whole area: recognised lines are redrawn on their own background on top of it,
                // so text that the engines missed stays under the veil and is easy to spot
                using (SolidBrush veil = new SolidBrush(Theme.TextVeil))
                    g.FillRectangle(veil, textArea);
                foreach (LineView lv in lineViews)
                    using (SolidBrush b = new SolidBrush(lv.Bg))
                    using (GraphicsPath p = Ui.Round(lv.Back, Math.Min(4f * S, lv.Back.Height / 3)))
                    {
                        g.FillPath(b, p);
                        // dark backgrounds blend with the veil: outline them (luminance < 0.35)
                        if (Lum(lv.Bg) < 90)
                            using (Pen edge = new Pen(Theme.ChipOutline, Math.Max(1f, (float)Math.Floor(S))))
                                g.DrawPath(edge, p);
                    }
                DrawSelection(g);
                TextRenderingHint oldHint = g.TextRenderingHint;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                foreach (SpanView sv in spanViews)
                {
                    LineView lv = lineViews[sv.Line];
                    using (SolidBrush fb = new SolidBrush(lv.Fg))
                    {
                        GraphicsState st = g.Save();
                        g.TranslateTransform(sv.Rect.Left, sv.DrawY);
                        g.ScaleTransform(sv.ScaleX, 1f);
                        g.DrawString(sv.Span.Text, lv.Font, fb, 0, 0, StringFormat.GenericTypographic);
                        g.Restore(st);
                    }
                }
                g.TextRenderingHint = oldHint;
                g.Clip = oldClip;
            }
            else
            {
                // original: no veil, every recognised word outlined, so the missed ones stand out
                DrawSelection(g);
                using (Pen p = new Pen(Accent, Math.Max(1f, (float)Math.Floor(S))))
                    foreach (SpanView sv in spanViews)
                        using (GraphicsPath gp = Ui.Round(RectangleF.Inflate(sv.Rect, 1, 1), 2 * S))
                            g.DrawPath(p, gp);
            }
        }

        private Rectangle BusyRect()
        {
            float w;
            using (Font f = Ui.Font(13 * S, true)) w = Ui.TextWidth(MeasureG, busyText ?? "", f);
            int bw = (int)Math.Ceiling(12 * S + 16 * S + 8 * S + w + 14 * S), bh = (int)Math.Round(32 * S);
            return new Rectangle(textArea.X + (textArea.Width - bw) / 2, textArea.Y + (textArea.Height - bh) / 2, bw, bh);
        }

        private void DrawBusy(Graphics g)
        {
            using (SolidBrush veil = new SolidBrush(Theme.TextVeil))
                g.FillRectangle(veil, textArea);
            Rectangle r = BusyRect();
            Ui.Panel(g, r, 8 * S, S, T, Theme.AccentFill, Color.Transparent);
            Ui.Spinner(g, new RectangleF(r.X + 12 * S, r.Y + (r.Height - 16 * S) / 2f, 16 * S, 16 * S), Color.White);
            using (Font f = Ui.Font(13 * S, true))
                Ui.Text(g, busyText, f, Color.White, r.X + 36 * S, r.Y + r.Height / 2f);
        }

        private Timer spinTimer;

        /// <summary>Turns the busy spinner (one turn in 800 ms, ~30 fps) while recognition runs.</summary>
        private void StartSpinner()
        {
            if (spinTimer == null)
            {
                spinTimer = new Timer();
                spinTimer.Interval = 33;
                spinTimer.Tick += delegate
                {
                    if (textState != TextState.Busy) { spinTimer.Stop(); return; }
                    Invalidate(Rectangle.Inflate(BusyRect(), 2, 2));
                };
            }
            spinTimer.Start();
        }

        private void DrawSelection(Graphics g)
        {
            if (selA < 0 || selB < 0) return;
            int a = Math.Min(selA, selB), b = Math.Max(selA, selB);
            using (SolidBrush hl = new SolidBrush(Theme.TextSelection))
            {
                for (int i = a; i <= b; i++)
                {
                    RectangleF r = spanViews[i].Rect;
                    float pad = Math.Max(2f, r.Height * 0.12f);
                    r = RectangleF.FromLTRB(r.Left - pad, r.Top - pad, r.Right + pad, r.Bottom + pad);
                    // bridge the gap to the next selected span of the same line
                    if (i < b && spanViews[i + 1].Line == spanViews[i].Line)
                        r = RectangleF.FromLTRB(r.Left, r.Top, spanViews[i + 1].Rect.Left - pad, r.Bottom);
                    g.FillRectangle(hl, r);
                }
            }
        }

        /// <summary>The selection changed: repaint the text and the main button («Copy all» / «Copy selection»).</summary>
        private void TextSelChanged()
        {
            Invalidate(textArea);
            InvalidateDecor();
        }

        // ------------------------------------------------------------------ input

        private int NearestSpan(Point p)
        {
            if (spanViews.Count == 0) return -1;
            // the line under the cursor (or the nearest one vertically), then the nearest span in it
            int bestLine = -1;
            float bestDy = float.MaxValue;
            for (int i = 0; i < spanViews.Count; i++)
            {
                RectangleF r = spanViews[i].Rect;
                float dy = p.Y < r.Top ? r.Top - p.Y : (p.Y > r.Bottom ? p.Y - r.Bottom : 0);
                if (dy < bestDy) { bestDy = dy; bestLine = spanViews[i].Line; }
            }
            int best = -1;
            float bestDx = float.MaxValue;
            for (int i = 0; i < spanViews.Count; i++)
            {
                if (spanViews[i].Line != bestLine) continue;
                RectangleF r = spanViews[i].Rect;
                float dx = p.X < r.Left ? r.Left - p.X : (p.X > r.Right ? p.X - r.Right : 0);
                if (dx < bestDx) { bestDx = dx; best = i; }
            }
            return best;
        }

        private bool OverText(Point p)
        {
            foreach (SpanView sv in spanViews)
            {
                RectangleF r = sv.Rect;
                r.Inflate(r.Height * 0.2f, r.Height * 0.2f);
                if (r.Contains(p)) return true;
            }
            return false;
        }

        private void TextMouseDown(MouseEventArgs e)
        {
            Point p = e.Location;
            Btn b = HitButton(p);
            if (b != Btn.None) { ClickButton(b); return; }
            if (textState != TextState.Ready) return;
            if (!textArea.Contains(p)) { if (selA >= 0) { selA = selB = -1; TextSelChanged(); } return; }
            if (e.Clicks >= 2)
            {
                int i = NearestSpan(p);
                if (i >= 0) { SelectRangeAndCopy(i, i); }
                return;
            }
            selectingText = true;
            selA = selB = NearestSpan(p);
            TextSelChanged();
        }

        private void TextMouseMove(Point p)
        {
            if (selectingText)
            {
                int i = NearestSpan(p);
                if (i != selB) { selB = i; Invalidate(textArea); }
                return;
            }
            Btn hb = HitButton(p);
            SetHover(hb);
            if (hb != Btn.None) Cursor = Cursors.Hand;
            else if (textState == TextState.Busy) Cursor = Cursors.AppStarting;
            else if (OverText(p)) Cursor = Cursors.IBeam;
            else Cursor = Cursors.Default;
        }

        private void TextMouseUp()
        {
            if (!selectingText) return;
            selectingText = false;
            if (selA >= 0 && selB >= 0 && selA != selB) SelectRangeAndCopy(selA, selB);
            else { selA = selB = -1; TextSelChanged(); }
        }

        private void SelectRangeAndCopy(int a, int b)
        {
            selA = a;
            selB = b;
            TextSelChanged();
            CopyTextSelection();
        }

        private void CopyTextSelection()
        {
            if (doc == null) return;
            string t = selA >= 0 && selB >= 0 ? doc.GetText(selA, selB) : doc.Text;
            if (settings.OcrJoinLines) t = OcrDoc.JoinLines(t);
            if (t.Length == 0) return;
            if (TrayApp.SetClipboardText(t))
                Flash(selA >= 0 ? L.T("Selection copied", "Выделенное скопировано") : L.T("All text copied", "Весь текст скопирован"));
        }

        private bool TextKey(Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Escape:
                    if (selA >= 0) { selA = selB = -1; TextSelChanged(); return true; }
                    Close();
                    return true;
                case Keys.Control | Keys.C:
                case Keys.Enter:
                    CopyTextSelection();
                    return true;
                case Keys.Control | Keys.A:
                    if (spanViews.Count > 0) { selA = 0; selB = spanViews.Count - 1; TextSelChanged(); CopyTextSelection(); }
                    return true;
                case Keys.Space:
                    // held Space shows the other view: the original over the text, or the text when «Show original» is on
                    if (!spaceHeld)
                    {
                        spaceHeld = true;
                        showOriginal = !origLatched;
                        Invalidate(textArea);
                        InvalidateDecor();
                    }
                    return true;
                case Keys.Back:
                    ExitTextView();
                    return true;
                case Keys.J:
                    ToggleJoin();
                    return true;
                case Keys.L:
                    ShowLanguageMenu();
                    return true;
                case Keys.T:
                    ToggleTranslation();
                    return true;
            }
            return false;
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            if ((e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.ControlKey) && (drag == Drag.NewSel || drag == Drag.Resize))
                UpdateSelDrag(mouse);
            if (e.KeyCode == Keys.Space && InTextView && spaceHeld)
            {
                spaceHeld = false;
                showOriginal = origLatched;
                Invalidate(textArea);
                InvalidateDecor();
            }
        }

        private bool origLatched;   // «Show original» button is on
        private bool spaceHeld;

        private void ToggleOriginal()
        {
            origLatched = !origLatched;
            showOriginal = spaceHeld ? !origLatched : origLatched;
            Invalidate(textArea);
            InvalidateDecor();
        }

        private void ToggleJoin()
        {
            settings.OcrJoinLines = !settings.OcrJoinLines;
            settings.Save();
            InvalidateDecor();
            Flash(settings.OcrJoinLines ? L.T("Join lines: **on**", "Склеивать строки: **вкл**") : L.T("Join lines: **off**", "Склеивать строки: **выкл**"));
        }

        private void ShowLanguageMenu()
        {
            ContextMenuStrip menu = ThemedMenu.Create();
            AddLangItem(menu, "auto", OcrService.AutoLabel());
            foreach (OcrLanguageInfo l in OcrService.AvailableLanguages()) AddLangItem(menu, l.Tag, l.Name);
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem tr = new ToolStripMenuItem(Translator.Enabled(settings)
                ? L.T("Translate into ", "Перевести на ") + Translator.LanguageName(Translator.Target(settings)).ToLower() + " (" + Translator.ProviderName(settings.TranslateProvider) + ")"
                : L.T("Translate…", "Перевести…"));
            tr.ShortcutKeyDisplayString = "T";
            tr.Checked = doc != null && doc.Translated;
            tr.Click += delegate { ToggleTranslation(); };
            menu.Items.Add(tr);
            menu.Closed += delegate { BeginInvoke(new MethodInvoker(menu.Dispose)); };
            Rectangle br;
            Point at = buttons.TryGetValue(Btn.TLang, out br) ? new Point(br.Left, actionsPanel.Bottom + (int)(6 * S)) : mouse;
            menu.Show(this, at);
        }

        private void AddLangItem(ContextMenuStrip menu, string tag, string name)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(name);
            it.Checked = string.Equals(settings.OcrLanguage, tag, StringComparison.OrdinalIgnoreCase);
            it.Click += delegate
            {
                settings.OcrLanguage = tag;
                settings.Save();
                StartOcr();
            };
            menu.Items.Add(it);
        }
    
        // ------------------------------------------------------------------ translation

        /// <summary>T: shows the translation of the recognised text (made once, then cached) or goes back to the original.</summary>
        private async void ToggleTranslation()
        {
            if (textState != TextState.Ready || origDoc == null || translating) return;
            if (doc != null && doc.Translated) { ShowDoc(origDoc, L.T("Original text · copied", "Исходный текст · скопирован")); return; }
            if (!Translator.Enabled(settings))
            {
                Flash(L.T("Translation is off · turn it on in Settings → Recognition", "Перевод выключен · включите в Настройках → Распознавание"));
                return;
            }
            string target = Translator.Target(settings);
            if (transDoc != null && transTarget == target) { ShowDoc(transDoc, null); return; }
            List<string> texts = new List<string>();
            List<int[]> paras = Translator.Paragraphs(origDoc, texts);
            if (texts.Count == 0) return;

            int version = ocrVersion;
            translating = true;
            textState = TextState.Busy;
            busyText = L.T("Translating…", "Перевожу…");
            Cursor = Cursors.AppStarting;
            InvalidateAll();
            StartSpinner();
            string[] result = null;
            string error = null;
            try { result = await Translator.TranslateAsync(settings, texts.ToArray()); }
            catch (Exception ex) { error = ex.Message; }
            if (IsDisposed || version != ocrVersion) return;
            translating = false;
            textState = TextState.Ready;
            Cursor = Cursors.Default;
            if (error != null)
            {
                InvalidateAll();
                Flash(L.T("Translation failed: ", "Перевод не удался: ") + Preview(error));
                return;
            }
            transDoc = Translator.LayOut(origDoc, paras, result);
            transTarget = target;
            ShowDoc(transDoc, null);
        }

        private void ShowDoc(OcrDoc d, string flash)
        {
            doc = d;
            selA = selB = -1;
            BuildTextViews();
            LayoutToolbars();
            InvalidateAll();
            string all = doc.Text;
            TrayApp.SetClipboardText(settings.OcrJoinLines ? OcrDoc.JoinLines(all) : all);
            Flash(flash ?? (L.T("Translation (", "Перевод (") + Translator.ProviderName(settings.TranslateProvider)
                + L.T(") copied · T — original", ") скопирован · T — оригинал")));
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace HyperShot
{
    internal enum Btn
    {
        None,
        Pen,
        Line,
        Arrow,
        Rect,
        Ellipse,
        Marker,
        Text,
        Redact,
        Color,
        Undo,
        Ocr,
        Search,
        Copy,
        Save,
        Close,
        TCopy,
        TJoin,
        TLang,
        TOrig,
        TBack,
        Video,
        Record,
        Sound,
        Mic
    }

    /// <summary>Interface used by the overlay to hand results back to the application.</summary>
    internal interface IOverlayHost
    {
        void CopyImage(Bitmap bmp);
        bool SaveImage(Bitmap bmp);
        void Notify(string title, string text);
        void SearchImage(Bitmap bmp, SearchEngine engine);
        void StartRecording(Rectangle screenRect);
    }

    /// <summary>Full-virtual-screen frozen overlay: select an area, annotate it, copy / save / OCR it.</summary>
    internal sealed partial class CaptureOverlay : Form
    {
        private enum Drag { None, NewSel, Move, Resize, Draw, Edit }

        private static readonly Color[] Palette = new Color[]
        {
            Color.FromArgb(255, 59, 48), Color.FromArgb(255, 149, 0), Color.FromArgb(255, 214, 10),
            Color.FromArgb(52, 199, 89), Color.FromArgb(0, 199, 190), Color.FromArgb(61, 155, 255),
            Color.FromArgb(175, 82, 222), Color.FromArgb(255, 45, 160), Color.White, Color.FromArgb(20, 20, 20)
        };

        // Btn.None in a row is a group separator
        private static readonly Btn[] ToolButtons = new Btn[] { Btn.Pen, Btn.Line, Btn.Arrow, Btn.Rect, Btn.Ellipse, Btn.Marker, Btn.Text, Btn.Redact, Btn.None, Btn.Color, Btn.None, Btn.Undo };
        private static readonly Btn[] ActionButtons = new Btn[] { Btn.Ocr, Btn.None, Btn.Search, Btn.Video, Btn.None, Btn.Copy, Btn.Save, Btn.None, Btn.Close };
        private static readonly Btn[] VideoButtons = new Btn[] { Btn.Sound, Btn.Mic, Btn.None, Btn.Record, Btn.None, Btn.Close };

        private readonly IOverlayHost host;
        private readonly Settings settings;
        private readonly Bitmap screen;   // frozen screenshot, PArgb, client coordinates
        private readonly Bitmap dimmed;
        private readonly Rectangle virtualBounds;
        private bool textMode;
        private bool videoMode;                     // selection for a screen recording

        /// <summary>Set before Show(): the selection is for a video, the toolbar is only "Record".</summary>
        public bool VideoMode { get { return videoMode; } set { videoMode = value; } }

        private Rectangle sel = Rectangle.Empty;
        private bool hasSel;
        private Drag drag = Drag.None;
        private Point dragStart;
        private Rectangle selAtDragStart;
        private int resizeHandle = -1;

        private Tool tool = Tool.None;
        private Color color;
        private float width;
        private readonly List<Shape> shapes = new List<Shape>();
        private Shape current;
        private Rectangle lastShapeBounds = Rectangle.Empty;
        private int strokeShiftAnchor = -1;         // pen/highlighter: index of the point where Shift was pressed

        // editing of finished shapes
        private Shape selShape;                     // shape with visible handles, or null
        private Shape editOrig;                     // copy of selShape taken when the drag started
        private int editHandle = -1;                // dragged handle, -1 = whole shape
        private Point editStart;
        private bool editChanged;
        private bool styleUndoPushed;               // one undo step per selected shape for colour/width changes
        private readonly List<List<Shape>> history = new List<List<Shape>>();

        private TextBox textBox;
        private TextShape pendingText;

        private float S = 1f;                       // UI scale of the monitor with the selection
        private readonly Dictionary<Btn, Rectangle> buttons = new Dictionary<Btn, Rectangle>();
        private Rectangle toolsPanel = Rectangle.Empty;
        private Rectangle actionsPanel = Rectangle.Empty;
        private bool paletteOpen;
        private Rectangle palettePanel = Rectangle.Empty;
        private readonly List<Rectangle> swatches = new List<Rectangle>();
        private Btn hover = Btn.None;
        private Btn pressedBtn = Btn.None;
        private Shape hoverShape;                   // shape under the cursor (dashed box)
        private int hoverHandle = -1;               // handle of the selected shape under the cursor
        private Rectangle lastDecor = Rectangle.Empty;
        private Point mouse;

        private string flashText;
        private readonly Timer flashTimer = new Timer();
        private readonly Timer caretTimer = new Timer();
        private RedactEffect redactEffect;          // effect for new Redact areas (the wheel changes it)
        private Cursor crossCursor;                 // crosshair with a dark outline, visible on any background
        private bool caretOn = true;

        public CaptureOverlay(IOverlayHost host, Settings settings, Bitmap screen, Rectangle virtualBounds, bool textMode)
        {
            this.host = host;
            this.settings = settings;
            this.screen = screen;
            this.virtualBounds = virtualBounds;
            this.textMode = textMode;

            dimmed = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(dimmed))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(screen, 0, 0);
                g.CompositingMode = CompositingMode.SourceOver;
                using (SolidBrush b = new SolidBrush(Theme.Dim))
                    g.FillRectangle(b, 0, 0, screen.Width, screen.Height);
            }

            color = settings.PenColor;
            mouse = Cursor.Position;
            mouse.Offset(-virtualBounds.X, -virtualBounds.Y);
            S = Native.ScaleAt(Cursor.Position);
            TextShape.RotateHandleGap = 24 * S;
            width = settings.PenWidth > 0 ? settings.PenWidth : (float)Math.Max(2, Math.Round(3 * S));

            Text = "HyperShot";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            redactEffect = RedactShape.Parse(settings.RedactEffect);
            crossCursor = Ui.CrossCursor(S);
            Cursor = crossCursor;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            Bounds = virtualBounds;

            tipTimer.Interval = 400;
            tipTimer.Tick += delegate
            {
                tipTimer.Stop();
                tipVisible = true;
                InvalidateDecor();
            };
            flashTimer.Interval = 1000;
            caretTimer.Interval = 530;
            caretTimer.Tick += delegate
            {
                caretOn = !caretOn;
                if (textBox != null && pendingText != null) Invalidate(EditBounds(pendingText));
            };
            flashTimer.Tick += delegate
            {
                flashTimer.Stop();
                flashText = null;
                InvalidateDecor();
            };
        }

        // Test hook: lets the preview harness set up a state without mouse input.
        internal void DebugSetup(Rectangle selection, Tool t, Btn hovered, bool palette, IEnumerable<Shape> extra)
        {
            sel = selection;
            hasSel = true;
            tool = t;
            hover = hovered;
            paletteOpen = palette;
            tipVisible = true;
            S = 1.5f;
            if (extra != null) shapes.AddRange(extra);
            LayoutToolbars();
        }

        internal void DebugRender(Graphics g)
        {
            Render(g, new Rectangle(0, 0, screen.Width, screen.Height));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = virtualBounds;
            Activate();
            Native.SetForegroundWindow(Handle);
            Focus();
        }

        protected override void WndProc(ref Message m)
        {
            // Never let Windows/WinForms rescale this window when it spans monitors with different DPI.
            if (m.Msg == 0x02E0 /* WM_DPICHANGED */)
            {
                m.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ocrVersion++;
            ClearTextViews();
            flashTimer.Dispose();
            tipTimer.Dispose();
            caretTimer.Dispose();
            if (crossCursor != System.Windows.Forms.Cursors.Cross) crossCursor.Dispose();
            dimmed.Dispose();
            screen.Dispose();
            base.OnFormClosed(e);
        }

        // ------------------------------------------------------------------ painting

        private static Theme T { get { return Theme.Current; } }
        private static readonly Color Accent = Theme.Accent;

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Render(e.Graphics, e.ClipRectangle);
        }

        private void Render(Graphics g, Rectangle clip)
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(dimmed, clip, clip, GraphicsUnit.Pixel);
            if (hasSel)
            {
                Rectangle bright = Rectangle.Intersect(sel, clip);
                if (bright.Width > 0 && bright.Height > 0)
                    g.DrawImage(screen, bright, bright, GraphicsUnit.Pixel);
            }
            g.CompositingMode = CompositingMode.SourceOver;
            g.PixelOffsetMode = PixelOffsetMode.Default;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            if (!hasSel)
            {
                DrawModePill(g);
                return;
            }

            if (InTextView)
            {
                RenderText(g);
                DrawFrame(g);
                DrawToolbars(g);
                DrawModePill(g);
                DrawTooltip(g);
                DrawFlash(g);
                return;
            }

            if (shapes.Count > 0 || current != null || EditingText)
            {
                DrawShapesOutside(g, clip);
                Region oldClip = g.Clip;
                g.SetClip(sel);
                foreach (Shape s in shapes) s.Draw(g);
                if (current != null) current.Draw(g);
                if (EditingText) pendingText.Draw(g);
                g.Clip = oldClip;
            }
            if (drag == Drag.None && hoverShape != null && hoverShape != selShape && tool == Tool.None) DrawShapeHover(g, hoverShape);
            if (selShape != null && drag != Drag.NewSel) DrawShapeSelection(g, selShape);
            if (textBox != null) DrawTextBoxFrame(g);

            DrawFrame(g);
            if (!textMode && (videoMode || drag == Drag.NewSel || drag == Drag.Resize || (tool == Tool.None && drag != Drag.Draw)))
            {
                Color edge = Theme.AccentFill;
                using (Pen p = new Pen(edge, 1f))
                {
                    g.SmoothingMode = SmoothingMode.None;
                    foreach (Rectangle h in HandleRects())
                    {
                        g.FillRectangle(Brushes.White, h);
                        g.DrawRectangle(p, h.X, h.Y, h.Width - 1, h.Height - 1);
                    }
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                }
            }

            DrawSizeLabel(g);
            if (!textMode && drag != Drag.NewSel)
            {
                DrawToolbars(g);
                DrawTooltip(g);
            }
            DrawModePill(g);
            DrawFlash(g);
        }

        /// <summary>Selection frame: 1 px accent with a 1 px black 30 % hairline outside, so it shows on white too.</summary>
        private void DrawFrame(Graphics g)
        {
            int w = Math.Max(1, (int)Math.Round(S));
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (SolidBrush hair = new SolidBrush(Theme.FrameHairline))
            using (SolidBrush acc = new SolidBrush(Accent))
            {
                Rectangle o = Rectangle.Inflate(sel, w, w);
                g.FillRectangle(hair, o.X, o.Y, o.Width, w);
                g.FillRectangle(hair, o.X, o.Bottom - w, o.Width, w);
                g.FillRectangle(hair, o.X, o.Y + w, w, o.Height - 2 * w);
                g.FillRectangle(hair, o.Right - w, o.Y + w, w, o.Height - 2 * w);
                g.FillRectangle(acc, sel.X, sel.Y, sel.Width, w);
                g.FillRectangle(acc, sel.X, sel.Bottom - w, sel.Width, w);
                g.FillRectangle(acc, sel.X, sel.Y + w, w, sel.Height - 2 * w);
                g.FillRectangle(acc, sel.Right - w, sel.Y + w, w, sel.Height - 2 * w);
            }
            g.SmoothingMode = old;
        }

        // ------------------------------------------------------------------ mode pill, size label, flash

        /// <summary>Markup of the mode pill (spec 5.1) and whether it is the blue text-mode pill.</summary>
        private string PillMarkup(out bool blue)
        {
            blue = false;
            if (InTextView || textMode)
            {
                blue = true;
                string space = " [" + L.T("Space", "Пробел") + "] ";
                if (textState == TextState.Ready && showOriginal)
                    return "{icon:original} **" + L.T("Original", "Оригинал") + "** | "
                        + (spaceHeld ? L.T("Release", "Отпустите") + space + L.T("— back to text", "— вернуться к тексту")
                                     : L.T("Hold", "Удерживайте") + space + L.T("— show text", "— показать текст"));
                if (textState == TextState.Ready && spaceHeld && origLatched)
                    return "{icon:ocr} **" + L.T("Text", "Текст") + "** | " + L.T("Release", "Отпустите") + space + L.T("— back to original", "— вернуться к оригиналу");
                if (textState == TextState.Ready && doc != null)
                    return "{icon:ocr} **" + L.T("Text", "Текст") + "** | "
                        + L.T(doc.Lines.Count + (doc.Lines.Count == 1 ? " line recognised" : " lines recognised"), "Распознано строк: " + doc.Lines.Count)
                        + " [" + L.T("Space", "Пробел") + "] " + L.T("original", "оригинал") + " [Esc] " + L.T("close", "закрыть");
                return "{icon:ocr} **" + L.T("Text", "Текст") + "** | " + L.T("Drag over text", "Выделите текст") + " [Esc] " + L.T("cancel", "отмена");
            }
            if (videoMode)
                return "{dot} **" + L.T("Video", "Видео") + "** | " + L.T("Drag to select", "Выделите область") + (hasSel ? " [Enter] " + L.T("record", "запись") : "") + " [Esc] " + L.T("cancel", "отмена");
            if (hasSel)
                return "{icon:capture} **" + L.T("Screenshot", "Снимок") + "** | [Enter] " + L.T("copy", "копировать") + " [Esc] " + L.T("cancel", "отмена");
            return "{icon:capture} **" + L.T("Screenshot", "Снимок") + "** | " + L.T("Drag to select", "Выделите область")
                + " [Shift] " + L.T("square", "квадрат") + " [Ctrl] " + L.T("round size", "ровный размер") + " [Esc] " + L.T("cancel", "отмена");
        }

        private Rectangle PillMonitor()
        {
            if (hasSel) return MonitorOf(sel);
            Point screenPt = new Point(mouse.X + virtualBounds.X, mouse.Y + virtualBounds.Y);
            Rectangle mon = Screen.FromPoint(screenPt).Bounds;
            mon.Offset(-virtualBounds.X, -virtualBounds.Y);
            return mon;
        }

        private Rectangle LayoutPill()
        {
            bool blue;
            Ui.Rich rich = new Ui.Rich(PillMarkup(out blue), 13);
            float sp = hasSel ? S : Native.ScaleAt(new Point(mouse.X + virtualBounds.X, mouse.Y + virtualBounds.Y));
            Rectangle mon = PillMonitor();
            float w = rich.Layout(MeasureG, 0, 0, sp, T, Color.White, Color.White, blue, false) + 22 * sp;
            int h = (int)Math.Round(32 * sp);
            return new Rectangle(mon.X + (mon.Width - (int)w) / 2, mon.Y + (int)Math.Round(16 * sp), (int)Math.Ceiling(w), h);
        }

        private void DrawModePill(Graphics g)
        {
            if (drag == Drag.NewSel || drag == Drag.Move || drag == Drag.Resize) return;
            bool blue;
            Ui.Rich rich = new Ui.Rich(PillMarkup(out blue), 13);
            float sp = hasSel ? S : Native.ScaleAt(new Point(mouse.X + virtualBounds.X, mouse.Y + virtualBounds.Y));
            Rectangle r = LayoutPill();
            if (blue) Ui.Panel(g, r, 8 * sp, sp, T, Theme.AccentFill, Color.Transparent);
            else Ui.Panel(g, r, 8 * sp, sp, T);
            Color text = blue ? Color.White : T.Text;
            Color second = blue ? Color.FromArgb(217, 255, 255, 255) : T.TextSecondary;
            rich.Layout(g, r.X + 10 * sp, r.Y + r.Height / 2f, sp, T, text, second, blue, true);
        }

        private Rectangle SizeLabelRect(Graphics g)
        {
            string text = sel.Width + " × " + sel.Height;
            float w;
            using (Font f = Ui.Font(12 * S, true)) w = Ui.TextWidth(g, text, f) + 16 * S;
            int h = (int)Math.Round(22 * S), gap = (int)Math.Round(6 * S);
            Rectangle mon = MonitorOf(sel);
            Rectangle r = new Rectangle(sel.X, sel.Y - h - gap, (int)Math.Ceiling(w), h);
            if (r.Y < mon.Top) r = new Rectangle(sel.X + gap, sel.Y + gap, r.Width, h);
            return r;
        }

        private void DrawSizeLabel(Graphics g)
        {
            Rectangle r = SizeLabelRect(g);
            Ui.Panel(g, r, 6 * S, S, T);
            using (Font f = Ui.Font(12 * S, true))
                Ui.Text(g, sel.Width + " × " + sel.Height, f, T.Text, r.X + 8 * S, r.Y + r.Height / 2f);
        }

        private Rectangle FlashRect()
        {
            if (string.IsNullOrEmpty(flashText)) return Rectangle.Empty;
            Ui.Rich rich = new Ui.Rich(flashText, 12);
            SizeF sz = Ui.BoxSize(MeasureG, rich, 28, 12, S, T);
            Rectangle r = new Rectangle(mouse.X + (int)(16 * S), mouse.Y + (int)(20 * S), (int)sz.Width, (int)sz.Height);
            Rectangle mon = PillMonitor();
            if (r.Right > mon.Right) r.X = mouse.X - (int)(16 * S) - r.Width;
            if (r.Bottom > mon.Bottom) r.Y = mouse.Y - (int)(20 * S) - r.Height;
            return r;
        }

        private void DrawFlash(Graphics g)
        {
            if (string.IsNullOrEmpty(flashText)) return;
            Rectangle r = FlashRect();
            Ui.Box(g, new Ui.Rich(flashText, 12), r, 12, S, T, T.Panel, T.PanelBorder);
        }

        private Rectangle MonitorOf(Rectangle r)
        {
            Rectangle sr = r;
            sr.Offset(virtualBounds.X, virtualBounds.Y);
            Rectangle mon = Screen.FromRectangle(sr).Bounds;
            mon.Offset(-virtualBounds.X, -virtualBounds.Y);
            return mon;
        }

        private static Graphics measureG;
        /// <summary>Graphics used only for measuring text during layout.</summary>
        private static Graphics MeasureG
        {
            get
            {
                if (measureG == null)
                {
                    measureG = Graphics.FromImage(new Bitmap(1, 1));
                    measureG.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                }
                return measureG;
            }
        }

        // ------------------------------------------------------------------ toolbar

        private int BtnSize { get { return (int)Math.Round(32 * S); } }
        private int Pad { get { return (int)Math.Round(4 * S); } }
        private int BtnGap { get { return (int)Math.Round(2 * S); } }
        private int SepSpan { get { return Math.Max(1, (int)Math.Floor(S)) + 2 * (int)Math.Round(3 * S); } }
        private int PanelGap { get { return (int)Math.Round(8 * S); } }

        private readonly List<Rectangle> separators = new List<Rectangle>();

        /// <summary>Caption of a wide button (or null for icon buttons).</summary>
        private string WideLabel(Btn b)
        {
            switch (b)
            {
                case Btn.Ocr: return L.T("Text", "Текст");
                case Btn.Record: return L.T("Record", "Запись");
                case Btn.TCopy: return selA >= 0 && selB >= 0 ? L.T("Copy selection", "Копировать выделенное") : L.T("Copy all", "Копировать всё");
            }
            return null;
        }

        private string LangCode()
        {
            if (doc != null && doc.Translated && transTarget != null) return "→ " + transTarget.ToUpperInvariant();
            string tag = settings.OcrLanguage ?? "auto";
            if (tag.Equals("auto", StringComparison.OrdinalIgnoreCase)) return L.T("Auto", "Авто");
            int dash = tag.IndexOf('-');
            return (dash > 0 ? tag.Substring(0, dash) : tag).ToUpperInvariant();
        }

        private int ButtonWidth(Btn b)
        {
            string label = WideLabel(b);
            if (label != null)
                using (Font f = Ui.Font(13 * S, true))
                    return (int)Math.Ceiling(9 * S + 20 * S + 6 * S + Ui.TextWidth(MeasureG, label, f) + 12 * S);
            if (b == Btn.TLang)
                using (Font f = Ui.Font(12 * S, true))
                    return (int)Math.Ceiling(7 * S + 20 * S + 4 * S + Ui.TextWidth(MeasureG, LangCode(), f) + 2 * S + 14 * S + 10 * S);
            return BtnSize;
        }

        /// <summary>Lays out a horizontal row; Btn.None in the list is a group separator. Returns the panel width.</summary>
        private int RowWidth(Btn[] row)
        {
            int w = Pad * 2;
            for (int i = 0; i < row.Length; i++)
            {
                if (row[i] == Btn.None) { w += SepSpan; continue; }
                if (i > 0 && row[i - 1] != Btn.None) w += BtnGap;
                w += ButtonWidth(row[i]);
            }
            return w;
        }

        private void PlaceRow(Btn[] row, int x, int y)
        {
            x += Pad;
            int b = BtnSize, line = Math.Max(1, (int)Math.Floor(S)), m = (int)Math.Round(3 * S);
            for (int i = 0; i < row.Length; i++)
            {
                if (row[i] == Btn.None)
                {
                    separators.Add(new Rectangle(x + m, y + Pad + (b - (int)Math.Round(20 * S)) / 2, line, (int)Math.Round(20 * S)));
                    x += SepSpan;
                    continue;
                }
                if (i > 0 && row[i - 1] != Btn.None) x += BtnGap;
                int w = ButtonWidth(row[i]);
                buttons[row[i]] = new Rectangle(x, y + Pad, w, b);
                x += w;
            }
        }

        /// <summary>
        /// Chooses positions for the vertical tools panel and the horizontal actions panel: preferred is tools to the
        /// right of the selection and actions under it, right aligned; otherwise the first combination that keeps both
        /// on the monitor without touching each other.
        /// </summary>
        private void PlacePanels(Rectangle mon, int tw, int th, int aw, int ah, out Rectangle tools, out Rectangle acts)
        {
            int gap = PanelGap;
            Rectangle inner = Rectangle.Inflate(mon, -gap, -gap);
            int[] txs = { sel.Right + gap, sel.Left - gap - tw, sel.Right - tw - gap, sel.Left + gap };
            int[] tys = { Clamp(sel.Top, inner.Top, inner.Bottom - th), Clamp(sel.Bottom - th, inner.Top, inner.Bottom - th), inner.Top, inner.Bottom - th };
            int[] ays = { sel.Bottom + gap, sel.Top - gap - ah, sel.Bottom - ah - gap, sel.Top + gap };
            Rectangle fallbackT = Rectangle.Empty, fallbackA = Rectangle.Empty;
            foreach (int ty in tys)
                foreach (int tx in txs)
                {
                    Rectangle t = new Rectangle(tx, ty, tw, th);
                    if (!inner.Contains(t)) continue;
                    if (fallbackT.IsEmpty) fallbackT = t;
                    foreach (int ay in ays)
                    {
                        if (ay < inner.Top || ay + ah > inner.Bottom) continue;
                        int[] axs = { sel.Right - aw, t.Left - gap - aw, t.Right + gap, sel.Left };
                        foreach (int ax0 in axs)
                        {
                            int ax = Clamp(ax0, inner.Left, inner.Right - aw);
                            Rectangle a = new Rectangle(ax, ay, aw, ah);
                            if (fallbackA.IsEmpty) fallbackA = a;
                            if (Rectangle.Inflate(t, gap / 2, gap / 2).IntersectsWith(a)) continue;
                            tools = t;
                            acts = a;
                            return;
                        }
                    }
                }
            // tiny monitor or huge panels: keep the old behaviour
            tools = fallbackT.IsEmpty ? new Rectangle(Clamp(sel.Right + gap, inner.Left, inner.Right - tw), inner.Top, tw, th) : fallbackT;
            acts = fallbackA.IsEmpty ? PlaceUnder(aw, tools) : fallbackA;
        }

        private static int Clamp(int v, int lo, int hi)
        {
            return hi < lo ? lo : Math.Max(lo, Math.Min(v, hi));
        }

        /// <summary>Places a horizontal panel under the selection (right aligned), or above, or inside.</summary>
        private Rectangle PlaceUnder(int aw, Rectangle avoid)
        {
            Rectangle mon = MonitorOf(sel);
            int gap = PanelGap, ah = BtnSize + Pad * 2;
            int ax = sel.Right - aw;
            int ay = sel.Bottom + gap;
            if (ay + ah > mon.Bottom) ay = sel.Top - gap - ah;
            if (ay < mon.Top) ay = sel.Bottom - ah - gap;
            if (!avoid.IsEmpty && avoid.IntersectsWith(new Rectangle(ax, ay, aw, ah))) ax = avoid.Left - gap - aw;
            ax = Math.Max(mon.Left + gap, Math.Min(ax, mon.Right - aw - gap));
            return new Rectangle(ax, ay, aw, ah);
        }

        private void UpdateScale()
        {
            S = Native.ScaleAt(new Point(sel.X + sel.Width / 2 + virtualBounds.X, sel.Y + sel.Height / 2 + virtualBounds.Y));
            TextShape.RotateHandleGap = 24 * S;
        }

        private void LayoutToolbars()
        {
            buttons.Clear();
            swatches.Clear();
            separators.Clear();
            toolsPanel = actionsPanel = palettePanel = Rectangle.Empty;
            if (!hasSel) return;
            if (InTextView) { LayoutTextToolbar(); return; }
            if (textMode) return;
            if (videoMode) { LayoutVideoToolbar(); return; }

            UpdateScale();
            Rectangle mon = MonitorOf(sel);
            int b = BtnSize, pad = Pad, gap = PanelGap;

            // vertical tools panel: right of the selection, or left, or inside
            int tw = b + pad * 2;
            int th = pad * 2;
            for (int i = 0; i < ToolButtons.Length; i++)
            {
                if (ToolButtons[i] == Btn.None) th += SepSpan;
                else { if (i > 0 && ToolButtons[i - 1] != Btn.None) th += BtnGap; th += b; }
            }
            // both panels are placed together, so they never overlap (near monitor edges and in corners
            // the vertical panel may move inside the selection and the row above it or to the side)
            int aw = RowWidth(ActionButtons), ah = b + pad * 2;
            Rectangle tools, acts;
            PlacePanels(mon, tw, th, aw, ah, out tools, out acts);
            toolsPanel = tools;
            actionsPanel = acts;
            int tx = tools.X, ty = tools.Y;
            int y = ty + pad, line = Math.Max(1, (int)Math.Floor(S)), m = (int)Math.Round(3 * S), sl = (int)Math.Round(20 * S);
            for (int i = 0; i < ToolButtons.Length; i++)
            {
                if (ToolButtons[i] == Btn.None)
                {
                    separators.Add(new Rectangle(tx + (tw - sl) / 2, y + m, sl, line));
                    y += SepSpan;
                    continue;
                }
                if (i > 0 && ToolButtons[i - 1] != Btn.None) y += BtnGap;
                buttons[ToolButtons[i]] = new Rectangle(tx + pad, y, b, b);
                y += b;
            }

            PlaceRow(ActionButtons, actionsPanel.X, actionsPanel.Y);

            if (paletteOpen)
            {
                Rectangle cb = buttons[Btn.Color];
                int sw = (int)Math.Round(22 * S), sg = (int)Math.Round(8 * S), pp = (int)Math.Round(10 * S);
                int cols = 5;
                int rows = (Palette.Length + cols - 1) / cols;
                int pw = cols * sw + (cols - 1) * sg + pp * 2;
                int ph = rows * sw + (rows - 1) * sg + pp * 2;
                // on the side of the selection, centred on the Colour button
                bool selOnLeft = toolsPanel.Left + toolsPanel.Width / 2 > sel.Left + sel.Width / 2;
                int px = selOnLeft ? toolsPanel.Left - gap - pw : toolsPanel.Right + gap;
                if (px < mon.Left) px = toolsPanel.Right + gap;
                if (px + pw > mon.Right) px = toolsPanel.Left - gap - pw;
                int py = Math.Max(mon.Top, Math.Min(cb.Top + cb.Height / 2 - ph / 2, mon.Bottom - ph));
                palettePanel = new Rectangle(px, py, pw, ph);
                for (int i = 0; i < Palette.Length; i++)
                {
                    int cx = px + pp + (i % cols) * (sw + sg);
                    int cy = py + pp + (i / cols) * (sw + sg);
                    swatches.Add(new Rectangle(cx, cy, sw, sw));
                }
            }
        }

        private void LayoutVideoToolbar()
        {
            UpdateScale();
            actionsPanel = PlaceUnder(RowWidth(VideoButtons), Rectangle.Empty);
            PlaceRow(VideoButtons, actionsPanel.X, actionsPanel.Y);
        }

        private void LayoutTextToolbar()
        {
            UpdateScale();
            actionsPanel = PlaceUnder(RowWidth(TextButtons), Rectangle.Empty);
            PlaceRow(TextButtons, actionsPanel.X, actionsPanel.Y);
        }

        private static string IconOf(Btn b, Settings st)
        {
            switch (b)
            {
                case Btn.Pen: return "pen";
                case Btn.Line: return "line";
                case Btn.Arrow: return "arrow";
                case Btn.Rect: return "rect";
                case Btn.Ellipse: return "ellipse";
                case Btn.Marker: return "highlighter";
                case Btn.Redact: return "redact";
                case Btn.Text: return "texttool";
                case Btn.Color: return "colour";
                case Btn.Undo: return "undo";
                case Btn.Ocr: return "ocr";
                case Btn.Search: return "search";
                case Btn.Video: return "video";
                case Btn.Copy: return "copy";
                case Btn.Save: return "save";
                case Btn.Close: return "close";
                case Btn.TCopy: return "copytext";
                case Btn.TJoin: return "join";
                case Btn.TLang: return "language";
                case Btn.TOrig: return "original";
                case Btn.TBack: return "back";
                case Btn.Record: return "record";
                case Btn.Sound: return st.VideoSystemAudio ? "sound_on" : "sound_off";
                case Btn.Mic: return st.VideoMicrophone ? "mic_on" : "mic_off";
            }
            return null;
        }

        private bool IsActive(Btn btn)
        {
            return (ToolOf(btn) != Tool.None && ToolOf(btn) == tool)
                || (btn == Btn.TJoin && settings.OcrJoinLines) || (btn == Btn.TOrig && showOriginal)
                || (btn == Btn.Sound && settings.VideoSystemAudio) || (btn == Btn.Mic && settings.VideoMicrophone);
        }

        private void DrawToolbars(Graphics g)
        {
            if (actionsPanel.IsEmpty) return;
            Theme t = T;
            if (!toolsPanel.IsEmpty) Ui.Panel(g, toolsPanel, 10 * S, S, t);
            Ui.Panel(g, actionsPanel, 10 * S, S, t);

            foreach (Rectangle sr in separators)
                using (SolidBrush sb = new SolidBrush(t.Separator))
                    g.FillRectangle(sb, sr);

            foreach (KeyValuePair<Btn, Rectangle> kv in buttons)
                DrawButton(g, kv.Key, kv.Value);

            if (paletteOpen && !palettePanel.IsEmpty)
            {
                Ui.Panel(g, palettePanel, 10 * S, S, t);
                for (int i = 0; i < swatches.Count; i++)
                {
                    Rectangle sr = swatches[i];
                    bool selected = Palette[i].ToArgb() == color.ToArgb();
                    // rounded squares: a red circle read as a Record button
                    float rad = 4 * S;
                    if (selected)
                    {
                        Ui.Fill(g, RectangleF.Inflate(sr, 4 * S, 4 * S), rad + 4 * S, t.PaletteRing);
                        Ui.Fill(g, RectangleF.Inflate(sr, 2 * S, 2 * S), rad + 2 * S, t.PanelOpaque);
                    }
                    Ui.Fill(g, sr, rad, Palette[i]);
                    int argb = Palette[i].ToArgb();
                    if (argb == Color.White.ToArgb() || argb == Color.FromArgb(20, 20, 20).ToArgb())
                        Ui.Stroke(g, sr, rad, argb == Color.White.ToArgb() ? Color.FromArgb(64, 0, 0, 0) : Color.FromArgb(64, 255, 255, 255), 1f);
                }
            }
        }

        private void DrawButton(Graphics g, Btn btn, Rectangle r)
        {
            Theme t = T;
            bool hot = btn == hover, down = btn == pressedBtn && hot;
            // Space held in the text view presses «Show original» for as long as it is held
            if (btn == Btn.TOrig && spaceHeld) down = true;
            float rad = 6 * S;
            string label = WideLabel(btn);
            bool disabled = btn == Btn.Undo && history.Count == 0;
            if (label != null)
            {
                // blue (Text, Copy all) and red (Record) buttons: hover and press make them darker
                bool red = btn == Btn.Record;
                Color fill = red ? (down ? Theme.RecordPressed : hot ? Theme.RecordHover : Theme.Record)
                                 : (down ? Theme.AccentFillPressed : hot ? Theme.AccentFillHover : Theme.AccentFill);
                Ui.Fill(g, r, rad, fill);
                Icons.Draw(g, IconOf(btn, settings), new RectangleF(r.X + 9 * S, r.Y + (r.Height - 20 * S) / 2f, 20 * S, 20 * S), Color.White, color);
                using (Font f = Ui.Font(13 * S, true))
                    Ui.Text(g, label, f, Color.White, r.X + 35 * S, r.Y + r.Height / 2f);
                return;
            }
            if (btn == Btn.Close)
            {
                // Close is red: red icon, red fill with a white icon on hover
                if (hot || down) Ui.Fill(g, r, rad, down ? Theme.RecordPressed : Theme.Record);
                Icons.Draw(g, IconOf(btn, settings), new RectangleF(r.X + (r.Width - 20 * S) / 2f, r.Y + (r.Height - 20 * S) / 2f, 20 * S, 20 * S),
                    hot || down ? Color.White : Theme.Record, color);
                return;
            }
            bool active = IsActive(btn);
            bool pressedLook = down || (btn == Btn.Color && paletteOpen);
            if (active) Ui.Fill(g, r, rad, down ? Theme.AccentFillPressed : hot ? Theme.AccentFillHover : Theme.AccentFill);
            else if (pressedLook) Ui.Fill(g, r, rad, t.Pressed);
            else if (hot && !disabled) Ui.Fill(g, r, rad, t.Hover);
            Color fg = active ? Color.White : disabled ? Theme.Alpha(t.Icon, 0.35) : t.Icon;
            if (btn == Btn.TLang)
            {
                Icons.Draw(g, "language", new RectangleF(r.X + 7 * S, r.Y + (r.Height - 20 * S) / 2f, 20 * S, 20 * S), fg, color);
                string code = LangCode();
                float x = r.X + 31 * S;
                using (Font f = Ui.Font(12 * S, true))
                {
                    Ui.Text(g, code, f, fg, x, r.Y + r.Height / 2f);
                    x += Ui.TextWidth(g, code, f) + 2 * S;
                }
                Icons.Draw(g, "chevron", new RectangleF(x, r.Y + (r.Height - 14 * S) / 2f, 14 * S, 14 * S), fg, color);
                return;
            }
            Icons.Draw(g, IconOf(btn, settings), new RectangleF(r.X + (r.Width - 20 * S) / 2f, r.Y + (r.Height - 20 * S) / 2f, 20 * S, 20 * S), fg, color);
        }

        // ------------------------------------------------------------------ tooltips

        private bool tipVisible;
        private readonly Timer tipTimer = new Timer();

        private Rectangle TooltipRect(Graphics g, Ui.Rich rich)
        {
            Rectangle br = buttons[hover];
            SizeF sz = Ui.BoxSize(g, rich, 28, 10, S, T);
            Rectangle r = new Rectangle(0, 0, (int)sz.Width, (int)sz.Height);
            Rectangle mon = MonitorOf(sel);
            int gap = (int)Math.Round(6 * S);
            if (Array.IndexOf(ToolButtons, hover) >= 0 && !toolsPanel.IsEmpty)
            {
                // beside the vertical panel, on the side away from the selection
                bool right = toolsPanel.Left + toolsPanel.Width / 2 >= sel.Left + sel.Width / 2;
                r.X = right ? toolsPanel.Right + gap : toolsPanel.Left - gap - r.Width;
                if (r.Right > mon.Right) r.X = toolsPanel.Left - gap - r.Width;
                if (r.Left < mon.Left) r.X = toolsPanel.Right + gap;
                r.Y = br.Top + (br.Height - r.Height) / 2;
            }
            else
            {
                r.X = br.Left;
                r.Y = actionsPanel.Bottom + gap;
                if (r.Bottom > mon.Bottom) r.Y = actionsPanel.Top - gap - r.Height;
                r.X = Math.Max(mon.Left, Math.Min(r.X, mon.Right - r.Width));
            }
            return r;
        }

        private void DrawTooltip(Graphics g)
        {
            if (!tipVisible || hover == Btn.None || !buttons.ContainsKey(hover)) return;
            Ui.Rich rich = new Ui.Rich(TooltipOf(hover), 12);
            Rectangle r = TooltipRect(g, rich);
            Ui.Box(g, rich, r, 10, S, T, T.TooltipFill, T.TooltipBorder);
        }

        private void SetHover(Btn hb)
        {
            if (hb == hover) return;
            hover = hb;
            tipVisible = false;
            tipTimer.Stop();
            if (hb != Btn.None) tipTimer.Start();
            InvalidateDecor();
        }

        private string TooltipOf(Btn b)
        {
            switch (b)
            {
                case Btn.Pen: return L.T("Pen [P] ~Shift — straight line~", "Перо [P] ~Shift — прямая~");
                case Btn.Line: return L.T("Line [L] ~Shift — 45° steps~", "Линия [L] ~Shift — шаг 45°~");
                case Btn.Arrow: return L.T("Arrow [A] ~Shift — 45° steps~", "Стрелка [A] ~Shift — шаг 45°~");
                case Btn.Rect: return L.T("Rectangle [R] ~Shift — square~", "Рамка [R] ~Shift — квадрат~");
                case Btn.Ellipse: return L.T("Ellipse [E] ~Shift — circle~", "Эллипс [E] ~Shift — круг~");
                case Btn.Marker: return L.T("Highlighter [M] ~Shift — horizontal / vertical~", "Маркер [M] ~Shift — по горизонтали / вертикали~");
                case Btn.Redact: return L.T("Hide [B] ~Wheel — ", "Скрыть [B] ~Колесо — ") + RedactShape.Name(redactEffect).ToLower() + "~";
                case Btn.Text: return L.T("Text [T] ~Click, type, Enter~", "Текст [T] ~Клик, ввод, Enter~");
                case Btn.Color: return L.T("Colour [C] ~Wheel — thickness~", "Цвет [C] ~Колесо — толщина~");
                case Btn.Undo: return L.T("Undo [Ctrl+Z]", "Отменить [Ctrl+Z]");
                case Btn.Ocr: return L.T("Recognise text [Ctrl+T]", "Распознать текст [Ctrl+T]");
                case Btn.Search: return L.T("Search similar images [Ctrl+F]", "Найти похожие картинки [Ctrl+F]");
                case Btn.Copy: return L.T("Copy [Ctrl+C] ~or Enter~", "Копировать [Ctrl+C] ~или Enter~");
                case Btn.Save: return L.T("Save [Ctrl+S]", "Сохранить [Ctrl+S]");
                case Btn.Close: return videoMode ? L.T("Cancel [Esc]", "Отмена [Esc]") : L.T("Close [Esc]", "Закрыть [Esc]");
                case Btn.TCopy: return (selA >= 0 && selB >= 0 ? L.T("Copy selection", "Копировать выделенное") : L.T("Copy all", "Копировать всё")) + " [Ctrl+C]";
                case Btn.TJoin: return L.T("Join lines when copying [J] ", "Склеивать строки при копировании [J] ") + (settings.OcrJoinLines ? L.T("~on~", "~вкл~") : L.T("~off~", "~выкл~"));
                case Btn.TLang: return L.T("Recognition language [L] · translate [T]", "Язык распознавания [L] · перевод [T]");
                case Btn.TOrig: return L.T("Show original [Space] ~or hold~", "Показать оригинал [Пробел] ~или удерживайте~");
                case Btn.TBack: return L.T("Back to drawing [Backspace]", "Назад к рисованию [Backspace]");
                case Btn.Video: return L.T("Record video of this area [Ctrl+R]", "Записать видео этой области [Ctrl+R]");
                case Btn.Record: return L.T("Start recording [Enter]", "Начать запись [Enter]");
                case Btn.Sound: return settings.VideoSystemAudio ? L.T("System sound: on [S]", "Звук системы: вкл [S]") : L.T("System sound: off [S]", "Звук системы: выкл [S]");
                case Btn.Mic: return settings.VideoMicrophone ? L.T("Microphone: on [M]", "Микрофон: вкл [M]") : L.T("Microphone: off [M]", "Микрофон: выкл [M]");
            }
            return "";
        }

        private static Tool ToolOf(Btn b)
        {
            switch (b)
            {
                case Btn.Pen: return Tool.Pen;
                case Btn.Line: return Tool.Line;
                case Btn.Arrow: return Tool.Arrow;
                case Btn.Rect: return Tool.Rect;
                case Btn.Ellipse: return Tool.Ellipse;
                case Btn.Marker: return Tool.Marker;
                case Btn.Redact: return Tool.Redact;
                case Btn.Text: return Tool.Text;
            }
            return Tool.None;
        }

        private Rectangle[] HandleRects()
        {
            int h = Math.Max(6, (int)Math.Round(8 * S));
            int x0 = sel.Left - h / 2, x1 = sel.Left + sel.Width / 2 - h / 2, x2 = sel.Right - (h + 1) / 2;
            int y0 = sel.Top - h / 2, y1 = sel.Top + sel.Height / 2 - h / 2, y2 = sel.Bottom - (h + 1) / 2;
            return new Rectangle[]
            {
                new Rectangle(x0, y0, h, h), new Rectangle(x1, y0, h, h), new Rectangle(x2, y0, h, h),
                new Rectangle(x2, y1, h, h), new Rectangle(x2, y2, h, h), new Rectangle(x1, y2, h, h),
                new Rectangle(x0, y2, h, h), new Rectangle(x0, y1, h, h)
            };
        }

        private int HitHandle(Point p)
        {
            Rectangle[] hs = HandleRects();
            for (int i = 0; i < hs.Length; i++)
            {
                Rectangle r = Rectangle.Inflate(hs[i], (int)(4 * S), (int)(4 * S));
                if (r.Contains(p)) return i;
            }
            return -1;
        }

        private Btn HitButton(Point p)
        {
            foreach (KeyValuePair<Btn, Rectangle> kv in buttons)
                if (kv.Value.Contains(p)) return kv.Key;
            return Btn.None;
        }

        private Rectangle DecorBounds()
        {
            Rectangle r;
            if (!hasSel)
            {
                Point screenPt = new Point(mouse.X + virtualBounds.X, mouse.Y + virtualBounds.Y);
                Rectangle mon = Screen.FromPoint(screenPt).Bounds;
                mon.Offset(-virtualBounds.X, -virtualBounds.Y);
                return Rectangle.Union(new Rectangle(mon.X, mon.Y, mon.Width, (int)(80 * S)), Rectangle.Inflate(LayoutPill(), (int)(8 * S), (int)(10 * S)));
            }
            int sh = (int)Math.Ceiling(8 * S); // shadows
            r = Rectangle.Inflate(sel, (int)(48 * S), (int)(48 * S));
            if (!toolsPanel.IsEmpty) r = Rectangle.Union(r, Rectangle.Inflate(toolsPanel, (int)(420 * S), sh));
            if (!actionsPanel.IsEmpty) r = Rectangle.Union(r, Rectangle.Inflate(actionsPanel, (int)(420 * S), (int)(48 * S)));
            if (!palettePanel.IsEmpty) r = Rectangle.Union(r, Rectangle.Inflate(palettePanel, sh, sh));
            r = Rectangle.Union(r, Rectangle.Inflate(LayoutPill(), sh, sh));
            Rectangle fr = FlashRect();
            if (!fr.IsEmpty) r = Rectangle.Union(r, Rectangle.Inflate(fr, sh, sh));
            return r;
        }

        private void InvalidateDecor()
        {
            LayoutToolbars();
            Rectangle now = DecorBounds();
            Rectangle area = lastDecor.IsEmpty ? now : Rectangle.Union(lastDecor, now);
            Invalidate(area);
            lastDecor = now;
        }

        private void InvalidateFlashMove(Point prevMouse)
        {
            int sh = (int)Math.Ceiling(8 * S);
            Point now = mouse;
            mouse = prevMouse;
            Rectangle a = FlashRect();
            mouse = now;
            Invalidate(Rectangle.Inflate(a, sh, sh));
            Invalidate(Rectangle.Inflate(FlashRect(), sh, sh));
        }

        /// <summary>Tracks the shape and the handle under the cursor (dashed box, enlarged handle).</summary>
        private void UpdateShapeHover(Point p, Btn hb)
        {
            Shape hs = null;
            int hh = -1;
            if (hb == Btn.None && !textMode && drag == Drag.None)
            {
                if (EditTarget != null) hh = HitShapeHandle(EditTarget, p);
                if (hh < 0 && tool == Tool.None) hs = HitShape(p);
            }
            if (hs != hoverShape)
            {
                if (hoverShape != null) Invalidate(EditBounds(hoverShape));
                hoverShape = hs;
                if (hs != null) Invalidate(EditBounds(hs));
            }
            if (hh != hoverHandle)
            {
                hoverHandle = hh;
                if (EditTarget != null) Invalidate(EditBounds(EditTarget));
            }
        }

        private void Flash(string text)
        {
            flashText = text;
            flashTimer.Stop();
            flashTimer.Start();
            InvalidateDecor();
        }

        // ------------------------------------------------------------------ input

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Point p = e.Location;
            mouse = p;
            if (InTextView)
            {
                if (e.Button == MouseButtons.Right) Close();
                else if (e.Button == MouseButtons.Left) TextMouseDown(e);
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                if (textBox != null) { CancelText(); return; }
                Close();
                return;
            }
            if (e.Button != MouseButtons.Left) return;

            if (EditingText)
            {
                if (HitShapeHandle(pendingText, p) == 0) { BeginEdit(0, p); return; }
                if (pendingText.DistanceTo(p) <= 6 * S) { BeginEdit(-1, p); return; }
                CommitText();
            }

            if (hasSel && !textMode)
            {
                Btn b = HitButton(p);
                if (b != Btn.None) { pressedBtn = b; ClickButton(b); if (!IsDisposed) InvalidateDecor(); return; }
                if (paletteOpen)
                {
                    for (int i = 0; i < swatches.Count; i++)
                    {
                        if (swatches[i].Contains(p))
                        {
                            color = Palette[i];
                            settings.PenColor = color;
                            paletteOpen = false;
                            if (selShape != null) RestyleSelected(true, false);
                            else if (tool == Tool.None) tool = Tool.Pen;
                            InvalidateDecor();
                            return;
                        }
                    }
                    bool inPalette = palettePanel.Contains(p);
                    paletteOpen = false;
                    InvalidateDecor();
                    if (inPalette) return;
                }
            }

            if (hasSel && !textMode)
            {
                // handles of the selected shape win over everything else, in any tool
                if (selShape != null)
                {
                    int sh = HitShapeHandle(selShape, p);
                    if (sh >= 0) { BeginEdit(sh, p); return; }
                }
                // without a tool, a click on a shape selects it and starts moving it
                if (tool == Tool.None)
                {
                    Shape hit = HitShape(p);
                    if (hit != null)
                    {
                        SelectShape(hit);
                        BeginEdit(-1, p);
                        return;
                    }
                }
                SelectShape(null);
            }

            if (hasSel && tool != Tool.None && !textMode)
            {
                if (!sel.Contains(p)) return;
                if (tool == Tool.Text) { BeginText(p); return; }
                StartShape(p);
                return;
            }

            if (hasSel && !textMode)
            {
                int h = HitHandle(p);
                if (h >= 0)
                {
                    drag = Drag.Resize;
                    resizeHandle = h;
                    dragStart = p;
                    selAtDragStart = sel;
                    return;
                }
                if (sel.Contains(p))
                {
                    drag = Drag.Move;
                    dragStart = p;
                    selAtDragStart = sel;
                    return;
                }
            }

            // new selection
            shapes.Clear();
            history.Clear();
            selShape = null;
            drag = Drag.NewSel;
            dragStart = p;
            sel = new Rectangle(p, Size.Empty);
            hasSel = true;
            InvalidateAll();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = e.Location;
            Point prevMouse = mouse;
            mouse = p;
            if (InTextView)
            {
                if (!string.IsNullOrEmpty(flashText)) InvalidateFlashMove(prevMouse);
                TextMouseMove(p);
                return;
            }
            switch (drag)
            {
                case Drag.NewSel:
                case Drag.Resize:
                    UpdateSelDrag(p);
                    return;
                case Drag.Move:
                    {
                        Rectangle old = sel;
                        Rectangle n = selAtDragStart;
                        n.Offset(p.X - dragStart.X, p.Y - dragStart.Y);
                        n.X = Math.Max(0, Math.Min(n.X, screen.Width - n.Width));
                        n.Y = Math.Max(0, Math.Min(n.Y, screen.Height - n.Height));
                        sel = n;
                        InvalidateSelChange(old);
                        return;
                    }
                case Drag.Draw:
                    UpdateShape(p);
                    return;
                case Drag.Edit:
                    UpdateEdit(p);
                    return;
            }

            if (!string.IsNullOrEmpty(flashText)) InvalidateFlashMove(prevMouse);

            if (!hasSel)
            {
                // hint follows the monitor under the cursor
                Point a = new Point(prevMouse.X + virtualBounds.X, prevMouse.Y + virtualBounds.Y);
                Point b2 = new Point(p.X + virtualBounds.X, p.Y + virtualBounds.Y);
                if (Screen.FromPoint(a).DeviceName != Screen.FromPoint(b2).DeviceName) InvalidateDecor();
                return;
            }

            Btn hb = textMode ? Btn.None : HitButton(p);
            SetHover(hb);
            UpdateShapeHover(p, hb);
            UpdateCursor(p);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            if (pressedBtn != Btn.None) { pressedBtn = Btn.None; InvalidateDecor(); }
            if (InTextView) { TextMouseUp(); return; }
            Drag d = drag;
            drag = Drag.None;
            if (d == Drag.Draw)
            {
                FinishShape();
                return;
            }
            if (d == Drag.Edit)
            {
                EndEdit();
                UpdateCursor(e.Location);
                return;
            }
            if (d == Drag.NewSel || d == Drag.Resize)
            {
                if (sel.Width < 3 || sel.Height < 3)
                {
                    hasSel = false;
                    sel = Rectangle.Empty;
                    InvalidateAll();
                    return;
                }
                if (textMode)
                {
                    StartOcr();
                    return;
                }
            }
            InvalidateDecor();
            UpdateCursor(e.Location);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (videoMode)
            {
                if (e.Button == MouseButtons.Left && hasSel && sel.Contains(e.Location) && HitButton(e.Location) == Btn.None) StartVideo();
                return;
            }
            if (e.Button == MouseButtons.Left && hasSel && !textMode && !InTextView && tool == Tool.None && sel.Contains(e.Location) && HitButton(e.Location) == Btn.None
                && HitShape(e.Location) == null && (selShape == null || HitShapeHandle(selShape, e.Location) < 0))
                DoCopy();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!hasSel || textMode || videoMode || InTextView) return;
            RedactShape selRedact = selShape as RedactShape;
            if (selRedact != null || (tool == Tool.Redact && selShape == null))
            {
                // the wheel changes the Redact effect (of the selected area, and for the next one)
                int dir = e.Delta > 0 ? -1 : 1;
                redactEffect = RedactShape.Next(selRedact != null ? selRedact.Effect : redactEffect, dir);
                if (selRedact != null)
                {
                    if (!styleUndoPushed) { PushHistory(); styleUndoPushed = true; }
                    selRedact.Effect = redactEffect;
                    Invalidate(EditBounds(selRedact));
                }
                Flash(L.T("Hide: ", "Скрыть: ") + "**" + RedactShape.Name(redactEffect) + "**");
                InvalidateDecor();
                return;
            }
            float step = Math.Max(1f, (float)Math.Round(S));
            width = Math.Max(1f, Math.Min(60f, width + (e.Delta > 0 ? step : -step)));
            settings.PenWidth = (int)width;
            if (selShape != null) RestyleSelected(false, true);
            if (textBox != null && pendingText != null)
            {
                Rectangle before = EditBounds(pendingText);
                pendingText.SetContent(pendingText.Text, FontPxFor(width));
                Invalidate(before);
                ResizeTextBox();
            }
            Flash(L.T("Thickness: ", "Толщина: ") + "**" + (int)width + " px**");
        }

        private void UpdateCursor(Point p)
        {
            if (!hasSel || textMode) { Cursor = crossCursor; return; }
            if (HitButton(p) != Btn.None || palettePanel.Contains(p)) { Cursor = Cursors.Hand; return; }
            if (EditTarget != null && HitShapeHandle(EditTarget, p) >= 0) { Cursor = Cursors.Hand; return; }
            if (EditingText && pendingText.DistanceTo(p) <= 6 * S) { Cursor = Cursors.SizeAll; return; }
            if (tool == Tool.None && HitShape(p) != null) { Cursor = Cursors.SizeAll; return; }
            if (tool != Tool.None)
            {
                Cursor = sel.Contains(p) ? (tool == Tool.Text ? Cursors.IBeam : crossCursor) : Cursors.Default;
                return;
            }
            int h = HitHandle(p);
            if (h == 0 || h == 4) Cursor = Cursors.SizeNWSE;
            else if (h == 2 || h == 6) Cursor = Cursors.SizeNESW;
            else if (h == 1 || h == 5) Cursor = Cursors.SizeNS;
            else if (h == 3 || h == 7) Cursor = Cursors.SizeWE;
            else if (sel.Contains(p)) Cursor = Cursors.SizeAll;
            else Cursor = crossCursor;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (textBox != null)
            {
                if (keyData == Keys.Escape) { CancelText(); return true; }
                if (keyData == Keys.Enter) { CommitText(); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (InTextView)
            {
                if (TextKey(keyData)) return true;
                return base.ProcessCmdKey(ref msg, keyData);
            }
            switch (keyData)
            {
                case Keys.Escape:
                    if (paletteOpen) { paletteOpen = false; InvalidateDecor(); return true; }
                    if (selShape != null && drag == Drag.None) { SelectShape(null); return true; }
                    if (tool != Tool.None) { tool = Tool.None; InvalidateDecor(); return true; }
                    Close();
                    return true;
            }
            if (!hasSel || textMode || drag != Drag.None) return base.ProcessCmdKey(ref msg, keyData);
            if (videoMode)
            {
                if (keyData == Keys.Enter || keyData == Keys.R || keyData == (Keys.Control | Keys.R)) { StartVideo(); return true; }
                if (keyData == Keys.S) { ClickButton(Btn.Sound); return true; }
                if (keyData == Keys.M) { ClickButton(Btn.Mic); return true; }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            switch (keyData)
            {
                case Keys.Control | Keys.R: StartVideo(); return true;
                case Keys.Control | Keys.C: DoCopy(); return true;
                case Keys.Control | Keys.S: DoSave(); return true;
                case Keys.Control | Keys.Z: Undo(); return true;
                case Keys.Delete:
                case Keys.Back:
                    if (selShape != null) { DeleteSelected(); return true; }
                    break;
                case Keys.Control | Keys.T: DoOcr(); return true;
                case Keys.Control | Keys.F: ShowSearchMenu(); return true;
                case Keys.Enter:
                    // like Esc, Enter first confirms the shape being edited; with nothing selected it copies
                    if (selShape != null) { SelectShape(null); return true; }
                    DoCopy();
                    return true;
                case Keys.P: ClickButton(Btn.Pen); return true;
                case Keys.L: ClickButton(Btn.Line); return true;
                case Keys.A: ClickButton(Btn.Arrow); return true;
                case Keys.R: ClickButton(Btn.Rect); return true;
                case Keys.E: ClickButton(Btn.Ellipse); return true;
                case Keys.M: ClickButton(Btn.Marker); return true;
                case Keys.B: ClickButton(Btn.Redact); return true;
                case Keys.T: ClickButton(Btn.Text); return true;
                case Keys.C: ClickButton(Btn.Color); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ClickButton(Btn b)
        {
            Tool t = ToolOf(b);
            if (t != Tool.None)
            {
                tool = tool == t ? Tool.None : t;
                paletteOpen = false;
                InvalidateDecor();
                return;
            }
            switch (b)
            {
                case Btn.Color: paletteOpen = !paletteOpen; InvalidateDecor(); break;
                case Btn.Undo: Undo(); break;
                case Btn.Ocr: DoOcr(); break;
                case Btn.Search: ShowSearchMenu(); break;
                case Btn.Copy: DoCopy(); break;
                case Btn.Save: DoSave(); break;
                case Btn.Close: Close(); break;
                case Btn.TCopy: CopyTextSelection(); break;
                case Btn.TJoin: ToggleJoin(); break;
                case Btn.TLang: ShowLanguageMenu(); break;
                case Btn.TOrig: ToggleOriginal(); break;
                case Btn.TBack: ExitTextView(); break;
                case Btn.Video:
                case Btn.Record: StartVideo(); break;
                case Btn.Sound: settings.VideoSystemAudio = !settings.VideoSystemAudio; settings.Save(); InvalidateDecor(); break;
                case Btn.Mic: settings.VideoMicrophone = !settings.VideoMicrophone; settings.Save(); InvalidateDecor(); break;
            }
        }

        /// <summary>Closes the frozen overlay and hands the selected screen rectangle to the recorder.</summary>
        private void StartVideo()
        {
            if (!hasSel || sel.Width < 3 || sel.Height < 3) return;
            Rectangle r = sel;
            r.Offset(virtualBounds.X, virtualBounds.Y);
            Close();
            host.StartRecording(r);
        }

        // ------------------------------------------------------------------ selection helpers

        private static Rectangle Normalize(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);
        }

        // ------------------------------------------------------------------ Shift / Ctrl while selecting

        /// <summary>New selection or resize: Shift keeps it square, Ctrl rounds each side (see <see cref="NiceSize"/>).</summary>
        private void UpdateSelDrag(Point p)
        {
            Rectangle old = sel;
            bool square = (ModifierKeys & Keys.Shift) != 0, snap = (ModifierKeys & Keys.Control) != 0;
            if (drag == Drag.NewSel)
                sel = ConstrainSel(dragStart, p, square, snap);
            else
            {
                Rectangle r = selAtDragStart;
                int dx = p.X - dragStart.X, dy = p.Y - dragStart.Y;
                int h = resizeHandle;
                if (h == 0 || h == 2 || h == 4 || h == 6)
                {
                    // corner: the opposite corner stays, the dragged one follows the mouse
                    bool left = h == 0 || h == 6, top = h == 0 || h == 2;
                    Point anchor = new Point(left ? r.Right - 1 : r.Left, top ? r.Bottom - 1 : r.Top);
                    Point corner = new Point((left ? r.Left : r.Right - 1) + dx, (top ? r.Top : r.Bottom - 1) + dy);
                    sel = (square || snap) ? ConstrainSel(anchor, corner, square, snap) : ResizeSel(r, h, dx, dy);
                }
                else
                {
                    Rectangle n = ResizeSel(r, h, dx, dy);
                    if (snap && n.Width > 0 && n.Height > 0)
                    {
                        // side: only the dragged side moves
                        if (h == 3) n.Width = Math.Min(NiceSize(n.Width), NiceFloor(screen.Width - n.X));
                        if (h == 5) n.Height = Math.Min(NiceSize(n.Height), NiceFloor(screen.Height - n.Y));
                        if (h == 7) { int w = Math.Min(NiceSize(n.Width), NiceFloor(n.Right)); n = Rectangle.FromLTRB(n.Right - w, n.Top, n.Right, n.Bottom); }
                        if (h == 1) { int hh = Math.Min(NiceSize(n.Height), NiceFloor(n.Bottom)); n = Rectangle.FromLTRB(n.Left, n.Bottom - hh, n.Right, n.Bottom); }
                    }
                    sel = n;
                }
            }
            InvalidateSelChange(old);
        }

        /// <summary>Rectangle from a fixed corner to the mouse, made square and/or rounded, kept on the screen.</summary>
        private Rectangle ConstrainSel(Point a, Point p, bool square, bool snap)
        {
            int sx = p.X >= a.X ? 1 : -1, sy = p.Y >= a.Y ? 1 : -1;
            int w = Math.Abs(p.X - a.X) + 1, h = Math.Abs(p.Y - a.Y) + 1;
            if (square) w = h = Math.Max(w, h);
            if (snap) { w = NiceSize(w); h = NiceSize(h); }
            int availW = sx > 0 ? screen.Width - a.X : a.X + 1;
            int availH = sy > 0 ? screen.Height - a.Y : a.Y + 1;
            if (w > availW) w = snap ? NiceFloor(availW) : availW;
            if (h > availH) h = snap ? NiceFloor(availH) : availH;
            if (square) w = h = Math.Min(w, h);
            int x = sx > 0 ? a.X : a.X + 1 - w, y = sy > 0 ? a.Y : a.Y + 1 - h;
            return new Rectangle(x, y, w, h);
        }

        /// <summary>
        /// Ctrl size: the nearest multiple of 10, or a power of two (16 … 4096) when that is closer,
        /// so 254 becomes 256 and 247 becomes 250.
        /// </summary>
        internal static int NiceSize(int v)
        {
            int ten = Math.Max(10, (int)Math.Round(v / 10.0, MidpointRounding.AwayFromZero) * 10);
            int best = ten;
            for (int pw = 16; pw <= 4096; pw *= 2)
                if (Math.Abs(pw - v) < Math.Abs(best - v)) best = pw;
            return best;
        }

        /// <summary>The largest Ctrl size that is not more than <paramref name="v"/>.</summary>
        internal static int NiceFloor(int v)
        {
            if (v < 10) return Math.Max(1, v);
            int best = v / 10 * 10;
            for (int pw = 16; pw <= v; pw *= 2) best = Math.Max(best, pw);
            return Math.Min(best, Math.Max(1, v));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if ((e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.ControlKey) && (drag == Drag.NewSel || drag == Drag.Resize))
                UpdateSelDrag(mouse);
        }

        private Rectangle ResizeSel(Rectangle r, int handle, int dx, int dy)
        {
            int l = r.Left, t = r.Top, rr = r.Right, b = r.Bottom;
            if (handle == 0 || handle == 6 || handle == 7) l += dx;
            if (handle == 2 || handle == 3 || handle == 4) rr += dx;
            if (handle == 0 || handle == 1 || handle == 2) t += dy;
            if (handle == 4 || handle == 5 || handle == 6) b += dy;
            Rectangle n = Rectangle.FromLTRB(Math.Min(l, rr), Math.Min(t, b), Math.Max(l, rr), Math.Max(t, b));
            return Rectangle.Intersect(n, new Rectangle(0, 0, screen.Width, screen.Height));
        }

        private void InvalidateSelChange(Rectangle old)
        {
            LayoutToolbars();
            Rectangle now = DecorBounds();
            Rectangle a = Rectangle.Union(Rectangle.Inflate(old, (int)(48 * S), (int)(48 * S)), now);
            if (!lastDecor.IsEmpty) a = Rectangle.Union(a, lastDecor);
            Invalidate(a);
            lastDecor = now;
        }

        private void InvalidateAll()
        {
            LayoutToolbars();
            lastDecor = DecorBounds();
            Invalidate();
        }

        // ------------------------------------------------------------------ drawing shapes

        private void StartShape(Point p)
        {
            drag = Drag.Draw;
            PointF pf = new PointF(p.X, p.Y);
            switch (tool)
            {
                case Tool.Pen:
                case Tool.Marker:
                    {
                        StrokeShape s = new StrokeShape();
                        s.IsMarker = tool == Tool.Marker;
                        s.Points.Add(pf);
                        current = s;
                        break;
                    }
                case Tool.Redact:
                    {
                        RedactShape s = new RedactShape();
                        s.A = s.B = pf;
                        s.Effect = redactEffect;
                        s.Source = screen;
                        current = s;
                        break;
                    }
                default:
                    {
                        LineShape s = new LineShape();
                        s.A = pf;
                        s.B = pf;
                        s.IsArrow = tool == Tool.Arrow;
                        s.IsRect = tool == Tool.Rect;
                        s.IsEllipse = tool == Tool.Ellipse;
                        current = s;
                        break;
                    }
            }
            current.Color = color;
            current.Width = width;
            strokeShiftAnchor = -1;
            lastShapeBounds = current.Bounds;
            Invalidate(lastShapeBounds);
        }

        private void UpdateShape(Point p)
        {
            if (current == null) return;
            PointF pf = new PointF(p.X, p.Y);
            StrokeShape st = current as StrokeShape;
            Rectangle dirty;
            RedactShape rs = current as RedactShape;
            if (rs != null)
            {
                if ((ModifierKeys & Keys.Shift) != 0) pf = Shape.Snap(rs.A, pf, true);
                rs.B = pf;
                Rectangle nb = current.Bounds;
                dirty = Rectangle.Union(lastShapeBounds, nb);
                lastShapeBounds = nb;
            }
            else if (st != null && st.IsMarker)
            {
                // the highlighter is always a straight stroke from the press point; Shift keeps it horizontal or vertical
                PointF a = st.Points[0];
                PointF b = pf;
                if ((ModifierKeys & Keys.Shift) != 0)
                    b = Math.Abs(pf.X - a.X) >= Math.Abs(pf.Y - a.Y) ? new PointF(pf.X, a.Y) : new PointF(a.X, pf.Y);
                if (st.Points.Count > 1) st.Points.RemoveRange(1, st.Points.Count - 1);
                st.Points.Add(b);
                Rectangle nb = current.Bounds;
                dirty = Rectangle.Union(lastShapeBounds, nb);
                lastShapeBounds = nb;
            }
            else if (st != null)
            {
                float w = st.IsMarker ? width * 4 : width;
                if ((ModifierKeys & Keys.Shift) != 0)
                {
                    // Shift: a straight horizontal or vertical segment from the point where Shift was pressed
                    if (strokeShiftAnchor < 0) strokeShiftAnchor = st.Points.Count - 1;
                    PointF a = st.Points[strokeShiftAnchor];
                    PointF old = st.Points[st.Points.Count - 1];
                    if (st.Points.Count > strokeShiftAnchor + 1) st.Points.RemoveRange(strokeShiftAnchor + 1, st.Points.Count - strokeShiftAnchor - 1);
                    PointF b = Math.Abs(pf.X - a.X) >= Math.Abs(pf.Y - a.Y) ? new PointF(pf.X, a.Y) : new PointF(a.X, pf.Y);
                    st.Points.Add(b);
                    dirty = Rectangle.Round(RectangleF.FromLTRB(
                        Math.Min(Math.Min(a.X, b.X), old.X), Math.Min(Math.Min(a.Y, b.Y), old.Y),
                        Math.Max(Math.Max(a.X, b.X), old.X), Math.Max(Math.Max(a.Y, b.Y), old.Y)));
                }
                else
                {
                    strokeShiftAnchor = -1; // released: continue freehand from the end of the straight part
                    PointF last = st.Points[st.Points.Count - 1];
                    st.Points.Add(pf);
                    dirty = Rectangle.Round(RectangleF.FromLTRB(Math.Min(last.X, pf.X), Math.Min(last.Y, pf.Y), Math.Max(last.X, pf.X), Math.Max(last.Y, pf.Y)));
                }
                dirty.Inflate((int)w + 3, (int)w + 3);
            }
            else
            {
                LineShape ls = (LineShape)current;
                if ((ModifierKeys & Keys.Shift) != 0) pf = Shape.Snap(ls.A, pf, ls.IsRect || ls.IsEllipse);
                ls.B = pf;
                Rectangle nb = current.Bounds;
                dirty = Rectangle.Union(lastShapeBounds, nb);
                lastShapeBounds = nb;
            }
            Invalidate(dirty);
        }

        private void FinishShape()
        {
            if (current == null) return;
            PushHistory();
            Shape done = current;
            current = null;
            StrokeShape st = done as StrokeShape;
            if (st != null) st.BuildAnchors(3f * S, 22f * S);
            shapes.Add(done);
            Invalidate(Rectangle.Inflate(done.Bounds, 2, 2));
            // every finished figure shows its handles right away, so it can be adjusted without changing the tool
            SelectShape(done);
            InvalidateDecor(); // Undo button state
        }

        private void Undo()
        {
            if (history.Count == 0) return;
            Rectangle dirty = ShapesArea();
            List<Shape> prev = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            selShape = null;
            shapes.Clear();
            shapes.AddRange(prev);
            dirty = Rectangle.Union(dirty, ShapesArea());
            if (!dirty.IsEmpty) Invalidate(dirty);
            InvalidateDecor();
        }

        // ------------------------------------------------------------------ editing finished shapes

        private void PushHistory()
        {
            List<Shape> snap = new List<Shape>(shapes.Count);
            foreach (Shape s in shapes) snap.Add(s.Clone());
            history.Add(snap);
            if (history.Count > 200) history.RemoveAt(0);
        }

        private float HandleRadius { get { return Math.Max(4f, 4.5f * S); } }

        /// <summary>Area covered by the shape together with its selection handles.</summary>
        private Rectangle EditBounds(Shape s)
        {
            Rectangle r = s.Bounds;
            int m = (int)Math.Ceiling(HandleRadius + 2 * S) + 2;
            foreach (PointF h in s.Handles())
                r = Rectangle.Union(r, new Rectangle((int)h.X - m, (int)h.Y - m, 2 * m, 2 * m));
            r.Inflate(m, m);
            return r;
        }

        /// <summary>
        /// The parts of the markup that stick out of the capture region are drawn at 35 % opacity:
        /// they stay visible while editing but clearly will not be in the picture.
        /// </summary>
        private void DrawShapesOutside(Graphics g, Rectangle clip)
        {
            Rectangle area = ShapesArea();
            if (current != null) area = area.IsEmpty ? EditBounds(current) : Rectangle.Union(area, EditBounds(current));
            if (EditingText) area = area.IsEmpty ? EditBounds(pendingText) : Rectangle.Union(area, EditBounds(pendingText));
            if (area.IsEmpty || sel.Contains(area)) return;
            area = Rectangle.Intersect(area, clip);
            if (area.Width <= 0 || area.Height <= 0) return;
            using (Bitmap layer = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics lg = Graphics.FromImage(layer))
                {
                    lg.SmoothingMode = SmoothingMode.AntiAlias;
                    lg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    lg.TranslateTransform(-area.X, -area.Y);
                    foreach (Shape s in shapes) s.Draw(lg);
                    if (current != null) current.Draw(lg);
                    if (EditingText) pendingText.Draw(lg);
                    lg.SetClip(sel);
                    lg.CompositingMode = CompositingMode.SourceCopy;
                    using (SolidBrush clear = new SolidBrush(Color.Transparent)) lg.FillRectangle(clear, sel);
                }
                ColorMatrix cm = new ColorMatrix();
                cm.Matrix33 = 0.35f;
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    g.DrawImage(layer, area, 0, 0, area.Width, area.Height, GraphicsUnit.Pixel, ia);
                }
            }
        }

        private Rectangle ShapesArea()
        {
            Rectangle r = Rectangle.Empty;
            foreach (Shape s in shapes) r = r.IsEmpty ? EditBounds(s) : Rectangle.Union(r, EditBounds(s));
            return r;
        }

        private Shape HitShape(Point p)
        {
            if (!sel.Contains(p)) return null;
            float tol = 6f * S;
            for (int i = shapes.Count - 1; i >= 0; i--)
                if (shapes[i].DistanceTo(p) <= tol) return shapes[i];
            return null;
        }

        private int HitShapeHandle(Shape s, Point p)
        {
            PointF[] hs = s.Handles();
            // while the pen or marker is active, a new stroke may start right next to the previous one,
            // so only a click right on a handle grabs it
            bool drawing = tool == Tool.Pen || tool == Tool.Marker;
            float r = drawing ? HandleRadius + 1f * S : HandleRadius + 4f * S;
            int best = -1;
            float bestD = r * r;
            for (int i = 0; i < hs.Length; i++)
            {
                float dx = hs[i].X - p.X, dy = hs[i].Y - p.Y;
                float d = dx * dx + dy * dy;
                if (d <= bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private void SelectShape(Shape s)
        {
            if (s == selShape) return;
            if (selShape != null) Invalidate(EditBounds(selShape));
            selShape = s;
            styleUndoPushed = false;
            if (selShape != null) Invalidate(EditBounds(selShape));
        }

        /// <summary>Text being typed (not yet in <see cref="shapes"/>).</summary>
        private bool EditingText { get { return textBox != null && pendingText != null; } }

        /// <summary>The shape whose handles are shown and dragged: the text being typed, else the selected shape.</summary>
        private Shape EditTarget { get { return EditingText ? (Shape)pendingText : selShape; } }

        private bool editPushed;

        private void BeginEdit(int handle, Point p)
        {
            drag = Drag.Edit;
            editHandle = handle;
            editStart = p;
            editOrig = EditTarget.Clone();
            editChanged = false;
            lastShapeBounds = EditBounds(EditTarget);
            // the text being typed is not in the picture yet, so moving it is not an undo step
            editPushed = !EditingText;
            if (editPushed) PushHistory();
        }

        private void UpdateEdit(Point p)
        {
            Shape target = EditTarget;
            if (target == null || editOrig == null) return;
            int dx = p.X - editStart.X, dy = p.Y - editStart.Y;
            if (!editChanged && dx == 0 && dy == 0) return;
            editChanged = true;
            target.EditFrom(editOrig, editHandle, dx, dy, (ModifierKeys & Keys.Shift) != 0);
            Rectangle nb = EditBounds(target);
            Invalidate(Rectangle.Union(lastShapeBounds, nb));
            lastShapeBounds = nb;
        }

        private void EndEdit()
        {
            if (editPushed && !editChanged && history.Count > 0) history.RemoveAt(history.Count - 1);
            editOrig = null;
            editHandle = -1;
            editPushed = false;
            if (EditingText) textBox.Focus();
            InvalidateDecor();
        }

        private void DeleteSelected()
        {
            if (selShape == null) return;
            PushHistory();
            Rectangle r = EditBounds(selShape);
            shapes.Remove(selShape);
            selShape = null;
            Invalidate(r);
            InvalidateDecor();
        }

        /// <summary>Applies the current colour and/or width to the selected shape.</summary>
        private void RestyleSelected(bool applyColor, bool applyWidth)
        {
            if (selShape == null) return;
            if (!styleUndoPushed) { PushHistory(); styleUndoPushed = true; }
            Rectangle before = EditBounds(selShape);
            if (applyColor) selShape.Color = color;
            if (applyWidth)
            {
                selShape.Width = width;
                TextShape ts = selShape as TextShape;
                if (ts != null) ts.SetContent(ts.Text, FontPxFor(width));
            }
            Invalidate(Rectangle.Union(before, EditBounds(selShape)));
            InvalidateDecor();
        }

        private void DrawShapeSelection(Graphics g, Shape s)
        {
            if (s is TextShape)
            {
                DrawTextFrame(g, (TextShape)s, true);
                return;
            }
            float r = HandleRadius;
            PointF[] hs = s.Handles();
            using (Pen hp = new Pen(Theme.AccentFill, Math.Max(1f, 1.5f * S)))
            using (Pen wp = new Pen(Color.White, Math.Max(1f, 2f * S)))
            using (SolidBrush fill = new SolidBrush(Theme.AccentFill))
            {
                for (int i = 0; i < hs.Length; i++)
                {
                    PointF h = hs[i];
                    if (i == hoverHandle && drag == Drag.None || (drag == Drag.Edit && i == editHandle))
                    {
                        float rr = 6.5f * S;
                        g.FillEllipse(fill, h.X - rr, h.Y - rr, 2 * rr, 2 * rr);
                        g.DrawEllipse(wp, h.X - rr, h.Y - rr, 2 * rr, 2 * rr);
                    }
                    else
                    {
                        g.FillEllipse(Brushes.White, h.X - r, h.Y - r, 2 * r, 2 * r);
                        g.DrawEllipse(hp, h.X - r, h.Y - r, 2 * r, 2 * r);
                    }
                }
            }
        }

        /// <summary>Shape under the cursor: dashed 1 px accent box around it, 4 px out.</summary>
        private void DrawShapeHover(Graphics g, Shape s)
        {
            if (s is TextShape) { DrawTextFrame(g, (TextShape)s, false); return; }
            DrawDashedBox(g, RectangleF.Inflate(s.Extent, 4 * S, 4 * S));
        }

        private void DrawDashedBox(Graphics g, RectangleF b)
        {
            using (Pen dp = new Pen(Accent, Math.Max(1f, (float)Math.Round(S))))
            {
                dp.DashPattern = new float[] { 3f, 3f };
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.None;
                g.DrawRectangle(dp, (float)Math.Round(b.X), (float)Math.Round(b.Y), (float)Math.Round(b.Width), (float)Math.Round(b.Height));
                g.SmoothingMode = old;
            }
        }

        /// <summary>
        /// Dashed frame around a text (turned with it). With <paramref name="knob"/> also the rotation knob
        /// on a short stem above the middle.
        /// </summary>
        private void DrawTextFrame(Graphics g, TextShape ts, bool knob)
        {
            PointF[] c = ts.Corners(RectangleF.Inflate(ts.TextRect, 6 * S, 2 * S));
            SmoothingMode old = g.SmoothingMode;
            using (Pen dp = new Pen(Accent, Math.Max(1f, (float)Math.Round(S))))
            {
                dp.DashPattern = new float[] { 3f, 3f };
                if (ts.Angle == 0f)
                {
                    g.SmoothingMode = SmoothingMode.None;
                    for (int i = 0; i < 4; i++) c[i] = new PointF((float)Math.Round(c[i].X), (float)Math.Round(c[i].Y));
                }
                g.DrawPolygon(dp, c);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (knob)
            {
                PointF h = ts.Handles()[0];
                PointF top = new PointF((c[0].X + c[1].X) / 2f, (c[0].Y + c[1].Y) / 2f);
                using (Pen sp = new Pen(Theme.AccentFill, Math.Max(1f, 1.5f * S))) g.DrawLine(sp, top, h);
                bool hot = (hoverHandle == 0 && drag == Drag.None) || (drag == Drag.Edit && editHandle == 0);
                float r = hot ? 6.5f * S : HandleRadius;
                using (SolidBrush fill = new SolidBrush(hot ? Theme.AccentFill : Color.White))
                using (Pen hp = new Pen(hot ? Color.White : Theme.AccentFill, Math.Max(1f, (hot ? 2f : 1.5f) * S)))
                {
                    g.FillEllipse(fill, h.X - r, h.Y - r, 2 * r, 2 * r);
                    g.DrawEllipse(hp, h.X - r, h.Y - r, 2 * r, 2 * r);
                }
            }
            g.SmoothingMode = old;
        }

        /// <summary>
        /// Text being typed: drawn straight onto the screenshot (no background), with the frame, the knob,
        /// the selection and a blinking caret. The keys go to a TextBox kept off screen.
        /// </summary>
        private void DrawTextBoxFrame(Graphics g)
        {
            if (!EditingText) return;
            TextShape ts = pendingText;
            DrawTextFrame(g, ts, true);
            string text = textBox.Text;
            int selStart = Math.Min(textBox.SelectionStart, text.Length);
            int selEnd = Math.Min(selStart + textBox.SelectionLength, text.Length);
            Matrix saved = g.Transform;
            using (Matrix m = ts.Transform()) g.MultiplyTransform(m);
            using (Font f = TextShape.MakeFont(ts.FontPx))
            {
                float lh = f.GetHeight(g);
                int lineStart = 0, line = 0;
                while (true)
                {
                    int nl = text.IndexOf('\n', lineStart);
                    int lineEnd = nl < 0 ? text.Length : nl;
                    int contentEnd = lineEnd > lineStart && text[lineEnd - 1] == '\r' ? lineEnd - 1 : lineEnd;
                    float y = ts.Location.Y + line * lh;
                    int a = Math.Max(selStart, lineStart), b = Math.Min(selEnd, contentEnd);
                    if (selEnd > selStart && b > a)
                    {
                        float xa = ts.Location.X + XAt(g, f, text, lineStart, a), xb = ts.Location.X + XAt(g, f, text, lineStart, b);
                        using (SolidBrush sb = new SolidBrush(Theme.Alpha(Theme.AccentFill, 0.45)))
                            g.FillRectangle(sb, xa, y, xb - xa, lh);
                    }
                    if (caretOn && selEnd == selStart && selStart >= lineStart && selStart <= contentEnd)
                    {
                        float x = ts.Location.X + XAt(g, f, text, lineStart, selStart);
                        using (Pen cp = new Pen(ts.Color, Math.Max(1.5f, ts.FontPx / 14f)))
                            g.DrawLine(cp, x, y + lh * 0.08f, x, y + lh * 0.92f);
                    }
                    if (nl < 0) break;
                    lineStart = nl + 1;
                    line++;
                }
            }
            g.Transform = saved;
            saved.Dispose();
        }

        private static float XAt(Graphics g, Font f, string text, int lineStart, int index)
        {
            if (index <= lineStart) return 0f;
            return g.MeasureString(text.Substring(lineStart, index - lineStart), f, PointF.Empty, TextShape.Typographic).Width;
        }

        private float FontPxFor(float w)
        {
            return Math.Max(12f * S, 10f + w * 4f);
        }

        private void BeginText(Point p)
        {
            pendingText = new TextShape();
            pendingText.Color = color;
            pendingText.Width = width;
            pendingText.FontPx = FontPxFor(width);
            pendingText.Location = new PointF(p.X, p.Y - pendingText.FontPx * 0.6f);

            // the TextBox only takes the keys (caret, selection, clipboard, IME); it sits off screen and
            // the text itself is painted by the overlay, so there is no background under it
            textBox = new TextBox();
            textBox.BorderStyle = BorderStyle.None;
            textBox.Multiline = true;
            textBox.WordWrap = false;
            textBox.AcceptsReturn = false;
            textBox.Font = TextShape.MakeFont(pendingText.FontPx);
            textBox.Bounds = new Rectangle(-30000, -30000, 4000, 400);
            textBox.TabStop = false;
            textBox.TextChanged += delegate { TextEdited(); };
            textBox.KeyDown += delegate { RestartCaret(); };
            textBox.KeyUp += delegate { RestartCaret(); };
            Controls.Add(textBox);
            lastShapeBounds = EditBounds(pendingText);
            textBox.Focus();
            RestartCaret();
            InvalidateDecor();
        }

        private void RestartCaret()
        {
            caretOn = true;
            caretTimer.Stop();
            caretTimer.Start();
            if (EditingText) Invalidate(EditBounds(pendingText));
        }

        private void TextEdited()
        {
            if (!EditingText) return;
            Rectangle before = EditBounds(pendingText);
            pendingText.SetContent(textBox.Text, pendingText.FontPx);
            Invalidate(Rectangle.Union(before, EditBounds(pendingText)));
            RestartCaret();
        }

        /// <summary>Font size changed by the mouse wheel while typing.</summary>
        private void ResizeTextBox()
        {
            if (!EditingText) return;
            Font old = textBox.Font;
            textBox.Font = TextShape.MakeFont(pendingText.FontPx);
            old.Dispose();
            InvalidateDecor();
            Invalidate(EditBounds(pendingText));
        }

        private void EndTextBox()
        {
            TextBox tb = textBox;
            textBox = null;
            caretTimer.Stop();
            Controls.Remove(tb);
            tb.Dispose();
        }

        private void CommitText()
        {
            if (!EditingText) return;
            string t = textBox.Text;
            Rectangle r = EditBounds(pendingText);
            EndTextBox();
            Invalidate(r);
            if (!string.IsNullOrEmpty(t) && t.Trim().Length > 0)
            {
                pendingText.Text = t;
                PushHistory();
                shapes.Add(pendingText);
                Invalidate(EditBounds(pendingText));
            }
            pendingText = null;
            Focus();
            InvalidateDecor();
        }

        private void CancelText()
        {
            if (!EditingText) return;
            Invalidate(EditBounds(pendingText));
            EndTextBox();
            pendingText = null;
            Focus();
            InvalidateDecor();
        }

        // ------------------------------------------------------------------ results

        private Bitmap Crop(bool annotated)
        {
            Rectangle r = Rectangle.Intersect(sel, new Rectangle(0, 0, screen.Width, screen.Height));
            Bitmap bmp = new Bitmap(Math.Max(1, r.Width), Math.Max(1, r.Height), PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(screen, new Rectangle(0, 0, r.Width, r.Height), r, GraphicsUnit.Pixel);
                if (annotated && shapes.Count > 0)
                {
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TranslateTransform(-r.X, -r.Y);
                    foreach (Shape s in shapes) s.Draw(g);
                }
            }
            return bmp;
        }

        private void DoCopy()
        {
            if (textBox != null) CommitText();
            using (Bitmap bmp = Crop(true))
                host.CopyImage(bmp);
            Close();
        }

        private void DoSave()
        {
            if (textBox != null) CommitText();
            Bitmap bmp = Crop(true);
            try
            {
                Hide();
                bool saved = host.SaveImage(bmp);
                if (saved) { Close(); return; }
                Show();
                Activate();
                Native.SetForegroundWindow(Handle);
            }
            finally
            {
                bmp.Dispose();
            }
        }

        private void ShowSearchMenu()
        {
            if (textBox != null) CommitText();
            ContextMenuStrip menu = ThemedMenu.Create();
            foreach (SearchEngine se in settings.SearchEngines)
            {
                SearchEngine engine = se;
                menu.Items.Add(L.T("Search in ", "Искать в ") + engine.Name, null, delegate { DoSearch(engine); });
            }
            menu.Closed += delegate { BeginInvoke(new MethodInvoker(menu.Dispose)); };
            Rectangle br;
            Point at = buttons.TryGetValue(Btn.Search, out br) ? new Point(br.Left, actionsPanel.Bottom + (int)(6 * S)) : mouse;
            menu.Show(this, at);
        }

        private void DoSearch(SearchEngine engine)
        {
            Bitmap bmp = Crop(true);
            Hide();
            try { host.SearchImage(bmp, engine); }
            finally { bmp.Dispose(); }
            Close();
        }

        private void DoOcr()
        {
            StartOcr();
        }
    }
}

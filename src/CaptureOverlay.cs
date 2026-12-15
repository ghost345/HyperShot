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
        Marker,
        Text,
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

        private static readonly Color Accent = Color.FromArgb(61, 155, 255);
        private static readonly Color PanelBg = Color.FromArgb(240, 30, 31, 36);
        private static readonly Color PanelBorder = Color.FromArgb(255, 58, 60, 68);
        private static readonly Color IconFg = Color.FromArgb(232, 234, 240);
        private static readonly Color[] Palette = new Color[]
        {
            Color.FromArgb(255, 59, 48), Color.FromArgb(255, 149, 0), Color.FromArgb(255, 214, 10),
            Color.FromArgb(52, 199, 89), Color.FromArgb(0, 199, 190), Color.FromArgb(61, 155, 255),
            Color.FromArgb(175, 82, 222), Color.FromArgb(255, 45, 160), Color.White, Color.FromArgb(20, 20, 20)
        };

        private static readonly Btn[] ToolButtons = new Btn[] { Btn.Pen, Btn.Line, Btn.Arrow, Btn.Rect, Btn.Marker, Btn.Text, Btn.Color, Btn.Undo };
        private static readonly Btn[] ActionButtons = new Btn[] { Btn.Ocr, Btn.Search, Btn.Video, Btn.Copy, Btn.Save, Btn.Close };

        private readonly IOverlayHost host;
        private readonly Settings settings;
        private readonly Bitmap screen;   // frozen screenshot, PArgb, client coordinates
        private readonly Bitmap dimmed;
        private readonly Rectangle virtualBounds;
        private bool textMode;
        private bool videoMode;                     // selection for a screen recording

        /// <summary>Set before Show(): the selection is for a video, the toolbar is only «Запись».</summary>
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
        private Rectangle lastDecor = Rectangle.Empty;
        private Point mouse;

        private string flashText;
        private readonly Timer flashTimer = new Timer();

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
                using (SolidBrush b = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                    g.FillRectangle(b, 0, 0, screen.Width, screen.Height);
            }

            color = settings.PenColor;
            mouse = Cursor.Position;
            mouse.Offset(-virtualBounds.X, -virtualBounds.Y);
            S = Native.ScaleAt(Cursor.Position);
            width = settings.PenWidth > 0 ? settings.PenWidth : (float)Math.Max(2, Math.Round(3 * S));

            Text = "HyperShot";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            Bounds = virtualBounds;

            flashTimer.Interval = 900;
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
            dimmed.Dispose();
            screen.Dispose();
            base.OnFormClosed(e);
        }

        // ------------------------------------------------------------------ painting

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
                DrawHint(g);
                return;
            }

            if (InTextView)
            {
                RenderText(g);
                using (Pen fp = new Pen(Accent, Math.Max(1f, (float)Math.Round(S))))
                {
                    g.SmoothingMode = SmoothingMode.None;
                    g.DrawRectangle(fp, sel.X, sel.Y, sel.Width - 1, sel.Height - 1);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                }
                DrawToolbars(g);
                DrawTooltip(g);
                if (!string.IsNullOrEmpty(flashText))
                    DrawPill(g, flashText, new Point(mouse.X + (int)(18 * S), mouse.Y + (int)(18 * S)), false);
                return;
            }

            if (shapes.Count > 0 || current != null)
            {
                Region oldClip = g.Clip;
                g.SetClip(sel);
                foreach (Shape s in shapes) s.Draw(g);
                if (current != null) current.Draw(g);
                g.Clip = oldClip;
            }
            if (selShape != null && drag != Drag.NewSel) DrawShapeSelection(g, selShape);

            // selection frame
            using (Pen p = new Pen(Accent, Math.Max(1f, (float)Math.Round(S))))
            {
                g.SmoothingMode = SmoothingMode.None;
                g.DrawRectangle(p, sel.X, sel.Y, sel.Width - 1, sel.Height - 1);
                g.SmoothingMode = SmoothingMode.AntiAlias;
            }

            if (!textMode && tool == Tool.None && drag != Drag.Draw)
            {
                foreach (Rectangle h in HandleRects())
                {
                    g.FillRectangle(Brushes.White, h);
                    using (Pen p = new Pen(Accent, Math.Max(1f, S)))
                        g.DrawRectangle(p, h);
                }
            }

            DrawSizeLabel(g);
            if (!textMode && drag != Drag.NewSel)
            {
                DrawToolbars(g);
                DrawTooltip(g);
            }
            if (!string.IsNullOrEmpty(flashText))
                DrawPill(g, flashText, new Point(mouse.X + (int)(18 * S), mouse.Y + (int)(18 * S)), false);
        }

        private void DrawHint(Graphics g)
        {
            string hint = textMode
                ? L.T("Select an area with text — it will be recognised and copied  ·  Esc — cancel", "Выделите область с текстом — он будет распознан и скопирован  ·  Esc — отмена")
                : videoMode
                ? L.T("Select an area to record  ·  Esc — cancel", "Выделите область для записи видео  ·  Esc — отмена")
                : L.T("Select an area  ·  Esc — cancel", "Выделите область  ·  Esc — отмена");
            Point screenPt = new Point(mouse.X + virtualBounds.X, mouse.Y + virtualBounds.Y);
            Rectangle mon = Screen.FromPoint(screenPt).Bounds;
            mon.Offset(-virtualBounds.X, -virtualBounds.Y);
            Rectangle r = PillRect(g, hint);
            r.X = mon.X + (mon.Width - r.Width) / 2;
            r.Y = mon.Y + (int)(40 * S);
            DrawPillAt(g, hint, r, textMode || videoMode);
        }

        private Font UiFont(float pt)
        {
            return new Font("Segoe UI", pt * S, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        private Rectangle PillRect(Graphics g, string text)
        {
            using (Font f = UiFont(13))
            {
                Size sz = Size.Ceiling(g.MeasureString(text, f));
                int padX = (int)(10 * S), padY = (int)(5 * S);
                return new Rectangle(0, 0, sz.Width + padX * 2, sz.Height + padY * 2);
            }
        }

        private void DrawPill(Graphics g, string text, Point at, bool accent)
        {
            Rectangle r = PillRect(g, text);
            r.Location = at;
            DrawPillAt(g, text, r, accent);
        }

        private void DrawPillAt(Graphics g, string text, Rectangle r, bool accent)
        {
            using (GraphicsPath path = RoundRect(r, 6 * S))
            using (SolidBrush bg = new SolidBrush(accent ? Color.FromArgb(235, 30, 90, 170) : PanelBg))
            using (Pen border = new Pen(accent ? Accent : PanelBorder, 1))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }
            using (Font f = UiFont(13))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(text, f, Brushes.White, r, sf);
            }
        }

        private void DrawSizeLabel(Graphics g)
        {
            string text = sel.Width + " × " + sel.Height;
            Rectangle r = PillRect(g, text);
            int gap = (int)(6 * S);
            r.X = sel.X;
            r.Y = sel.Y - r.Height - gap;
            if (r.Y < MonitorOf(sel).Top) r.Y = sel.Y + gap;
            if (r.Y < MonitorOf(sel).Top) r.Y = MonitorOf(sel).Top + gap;
            if (sel.Y - r.Height - gap < MonitorOf(sel).Top) r.X = sel.X + gap;
            DrawPillAt(g, text, r, false);
        }

        private Rectangle MonitorOf(Rectangle r)
        {
            Rectangle sr = r;
            sr.Offset(virtualBounds.X, virtualBounds.Y);
            Rectangle mon = Screen.FromRectangle(sr).Bounds;
            mon.Offset(-virtualBounds.X, -virtualBounds.Y);
            return mon;
        }

        private static GraphicsPath RoundRect(Rectangle r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Max(1f, radius * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ------------------------------------------------------------------ toolbar

        private int BtnSize { get { return (int)Math.Round(34 * S); } }
        private int Pad { get { return (int)Math.Round(4 * S); } }
        private int OcrBtnWidth { get { return (int)Math.Round(98 * S); } }

        private void LayoutToolbars()
        {
            buttons.Clear();
            swatches.Clear();
            toolsPanel = actionsPanel = palettePanel = Rectangle.Empty;
            if (!hasSel) return;
            if (InTextView) { LayoutTextToolbar(); return; }
            if (textMode) return;
            if (videoMode) { LayoutVideoToolbar(); return; }

            S = Native.ScaleAt(new Point(sel.X + sel.Width / 2 + virtualBounds.X, sel.Y + sel.Height / 2 + virtualBounds.Y));
            Rectangle mon = MonitorOf(sel);
            int b = BtnSize, pad = Pad, gap = (int)(8 * S);

            // vertical tools panel: right of the selection, or left, or inside
            int tw = b + pad * 2;
            int th = ToolButtons.Length * b + pad * 2 + pad; // + separator before Undo
            int tx = sel.Right + gap;
            if (tx + tw > mon.Right) tx = sel.Left - gap - tw;
            if (tx < mon.Left) tx = sel.Right - tw - gap;
            int ty = Math.Max(mon.Top + gap, Math.Min(sel.Top, mon.Bottom - th - gap));
            toolsPanel = new Rectangle(tx, ty, tw, th);
            int y = ty + pad;
            for (int i = 0; i < ToolButtons.Length; i++)
            {
                if (ToolButtons[i] == Btn.Undo) y += pad;
                buttons[ToolButtons[i]] = new Rectangle(tx + pad, y, b, b);
                y += b;
            }

            // horizontal actions panel: under the selection (right aligned), or above, or inside
            int aw = OcrBtnWidth + (ActionButtons.Length - 1) * b + pad * 2 + pad;
            int ah = b + pad * 2;
            int ax = sel.Right - aw;
            int ay = sel.Bottom + gap;
            if (ay + ah > mon.Bottom) ay = sel.Top - gap - ah;
            if (ay < mon.Top) ay = sel.Bottom - ah - gap;
            if (toolsPanel.IntersectsWith(new Rectangle(ax, ay, aw, ah))) ax = toolsPanel.Left - gap - aw;
            ax = Math.Max(mon.Left + gap, Math.Min(ax, mon.Right - aw - gap));
            actionsPanel = new Rectangle(ax, ay, aw, ah);
            int x = ax + pad;
            buttons[Btn.Ocr] = new Rectangle(x, ay + pad, OcrBtnWidth, b);
            x += OcrBtnWidth + pad;
            for (int i = 1; i < ActionButtons.Length; i++)
            {
                buttons[ActionButtons[i]] = new Rectangle(x, ay + pad, b, b);
                x += b;
            }

            if (paletteOpen)
            {
                Rectangle cb = buttons[Btn.Color];
                int sw = (int)Math.Round(24 * S);
                int cols = 5;
                int rows = (Palette.Length + cols - 1) / cols;
                int pw = cols * sw + (cols + 1) * pad;
                int ph = rows * sw + (rows + 1) * pad;
                int px = toolsPanel.Left - gap - pw;
                if (px < mon.Left) px = toolsPanel.Right + gap;
                int py = Math.Max(mon.Top, Math.Min(cb.Top + cb.Height / 2 - ph / 2, mon.Bottom - ph));
                palettePanel = new Rectangle(px, py, pw, ph);
                for (int i = 0; i < Palette.Length; i++)
                {
                    int cx = px + pad + (i % cols) * (sw + pad);
                    int cy = py + pad + (i / cols) * (sw + pad);
                    swatches.Add(new Rectangle(cx, cy, sw, sw));
                }
            }
        }

        private int RecordBtnWidth { get { return (int)Math.Round(112 * S); } }

        private void LayoutVideoToolbar()
        {
            S = Native.ScaleAt(new Point(sel.X + sel.Width / 2 + virtualBounds.X, sel.Y + sel.Height / 2 + virtualBounds.Y));
            Rectangle mon = MonitorOf(sel);
            int b = BtnSize, pad = Pad, gap = (int)(8 * S);
            int aw = b * 2 + pad + RecordBtnWidth + b + pad * 4;
            int ah = b + pad * 2;
            int ax = sel.Right - aw;
            int ay = sel.Bottom + gap;
            if (ay + ah > mon.Bottom) ay = sel.Top - gap - ah;
            if (ay < mon.Top) ay = sel.Bottom - ah - gap;
            ax = Math.Max(mon.Left + gap, Math.Min(ax, mon.Right - aw - gap));
            actionsPanel = new Rectangle(ax, ay, aw, ah);
            int x = ax + pad;
            buttons[Btn.Sound] = new Rectangle(x, ay + pad, b, b); x += b;
            buttons[Btn.Mic] = new Rectangle(x, ay + pad, b, b); x += b + pad * 2;
            buttons[Btn.Record] = new Rectangle(x, ay + pad, RecordBtnWidth, b); x += RecordBtnWidth + pad;
            buttons[Btn.Close] = new Rectangle(x, ay + pad, b, b);
        }

        private void LayoutTextToolbar()
        {
            S = Native.ScaleAt(new Point(sel.X + sel.Width / 2 + virtualBounds.X, sel.Y + sel.Height / 2 + virtualBounds.Y));
            Rectangle mon = MonitorOf(sel);
            int b = BtnSize, pad = Pad, gap = (int)(8 * S);
            int wide = (int)Math.Round(128 * S);
            int aw = wide + (TextButtons.Length - 1) * b + pad * 3;
            int ah = b + pad * 2;
            int ax = sel.Right - aw;
            int ay = sel.Bottom + gap;
            if (ay + ah > mon.Bottom) ay = sel.Top - gap - ah;
            if (ay < mon.Top) ay = sel.Bottom - ah - gap;
            ax = Math.Max(mon.Left + gap, Math.Min(ax, mon.Right - aw - gap));
            actionsPanel = new Rectangle(ax, ay, aw, ah);
            int x = ax + pad;
            buttons[Btn.TCopy] = new Rectangle(x, ay + pad, wide, b);
            x += wide + pad;
            for (int i = 1; i < TextButtons.Length; i++)
            {
                buttons[TextButtons[i]] = new Rectangle(x, ay + pad, b, b);
                x += b;
            }
        }

        private void DrawToolbars(Graphics g)
        {
            if (actionsPanel.IsEmpty) return;
            if (!toolsPanel.IsEmpty) DrawPanel(g, toolsPanel);
            DrawPanel(g, actionsPanel);

            foreach (KeyValuePair<Btn, Rectangle> kv in buttons)
            {
                Btn btn = kv.Key;
                Rectangle r = kv.Value;
                bool active = (ToolOf(btn) != Tool.None && ToolOf(btn) == tool)
                    || (btn == Btn.TJoin && settings.OcrJoinLines) || (btn == Btn.TOrig && showOriginal)
                    || (btn == Btn.Sound && settings.VideoSystemAudio) || (btn == Btn.Mic && settings.VideoMicrophone);
                bool hot = btn == hover;
                Rectangle inner = Rectangle.Inflate(r, -(int)(2 * S), -(int)(2 * S));
                if (btn == Btn.Ocr || btn == Btn.TCopy)
                {
                    using (GraphicsPath p = RoundRect(inner, 5 * S))
                    using (SolidBrush bg = new SolidBrush(hot ? Color.FromArgb(90, 175, 255) : Accent))
                        g.FillPath(bg, p);
                }
                else if (btn == Btn.Record)
                {
                    using (GraphicsPath p = RoundRect(inner, 5 * S))
                    using (SolidBrush bg = new SolidBrush(hot ? Color.FromArgb(255, 80, 80) : Color.FromArgb(235, 45, 45)))
                        g.FillPath(bg, p);
                }
                else if (active || hot)
                {
                    using (GraphicsPath p = RoundRect(inner, 5 * S))
                    using (SolidBrush bg = new SolidBrush(active ? Color.FromArgb(200, 61, 155, 255) : Color.FromArgb(60, 255, 255, 255)))
                        g.FillPath(bg, p);
                }
                if (btn == Btn.Undo && history.Count == 0)
                    DrawIcon(g, btn, r, Color.FromArgb(110, IconFg));
                else
                    DrawIcon(g, btn, r, IconFg);
            }

            // separator above Undo
            Rectangle u;
            if (buttons.TryGetValue(Btn.Undo, out u))
                using (Pen sep = new Pen(PanelBorder, Math.Max(1f, S)))
                    g.DrawLine(sep, u.Left + 4 * S, u.Top - Pad / 2f, u.Right - 4 * S, u.Top - Pad / 2f);

            if (paletteOpen && !palettePanel.IsEmpty)
            {
                DrawPanel(g, palettePanel);
                for (int i = 0; i < swatches.Count; i++)
                {
                    Rectangle sr = swatches[i];
                    using (SolidBrush b = new SolidBrush(Palette[i]))
                        g.FillEllipse(b, sr);
                    bool selected = Palette[i].ToArgb() == color.ToArgb();
                    using (Pen p = new Pen(selected ? Color.White : Color.FromArgb(90, 255, 255, 255), selected ? 2.5f * S : 1f))
                        g.DrawEllipse(p, Rectangle.Inflate(sr, -1, -1));
                }
            }
        }

        private void DrawPanel(Graphics g, Rectangle r)
        {
            using (GraphicsPath p = RoundRect(r, 7 * S))
            using (SolidBrush bg = new SolidBrush(PanelBg))
            using (Pen border = new Pen(PanelBorder, 1))
            {
                g.FillPath(bg, p);
                g.DrawPath(border, p);
            }
        }

        private void DrawTooltip(Graphics g)
        {
            if (hover == Btn.None || !buttons.ContainsKey(hover)) return;
            string tip = TooltipOf(hover);
            Rectangle br = buttons[hover];
            Rectangle r = PillRect(g, tip);
            Rectangle mon = MonitorOf(sel);
            if (Array.IndexOf(ToolButtons, hover) >= 0)
            {
                r.X = toolsPanel.Right + (int)(6 * S);
                if (r.Right > mon.Right) r.X = toolsPanel.Left - (int)(6 * S) - r.Width;
                r.Y = br.Top + (br.Height - r.Height) / 2;
            }
            else
            {
                r.X = br.Left + (br.Width - r.Width) / 2;
                r.Y = actionsPanel.Bottom + (int)(6 * S);
                if (r.Bottom > mon.Bottom) r.Y = actionsPanel.Top - (int)(6 * S) - r.Height;
                r.X = Math.Max(mon.Left, Math.Min(r.X, mon.Right - r.Width));
            }
            DrawPillAt(g, tip, r, false);
        }

        private string TooltipOf(Btn b)
        {
            switch (b)
            {
                case Btn.Pen: return L.T("Pen (P) · Shift — straight line", "Карандаш (P) · Shift — ровная линия");
                case Btn.Line: return L.T("Line (L)", "Линия (L)");
                case Btn.Arrow: return L.T("Arrow (A)", "Стрелка (A)");
                case Btn.Rect: return L.T("Rectangle (R)", "Прямоугольник (R)");
                case Btn.Marker: return L.T("Highlighter (M) · Shift — straight line", "Маркер (M) · Shift — ровная линия");
                case Btn.Text: return L.T("Text (T)", "Текст (T)");
                case Btn.Color: return L.T("Colour (C) · mouse wheel — thickness", "Цвет (C) · колесо мыши — толщина");
                case Btn.Undo: return L.T("Undo (Ctrl+Z)", "Отменить (Ctrl+Z)");
                case Btn.Ocr: return L.T("Recognise text offline (Ctrl+T)", "Распознать текст офлайн (Ctrl+T)");
                case Btn.Search: return L.T("Search similar images (Ctrl+F)", "Найти похожие картинки (Ctrl+F)");
                case Btn.Copy: return L.T("Copy (Ctrl+C, double-click)", "Копировать (Ctrl+C, двойной клик)");
                case Btn.Save: return L.T("Save (Ctrl+S)", "Сохранить (Ctrl+S)");
                case Btn.Close: return L.T("Close (Esc)", "Закрыть (Esc)");
                case Btn.TCopy: return L.T("Copy the selection or all text (Ctrl+C)", "Копировать выделенное или весь текст (Ctrl+C)");
                case Btn.TJoin: return L.T("Join lines into paragraphs when copying (J)", "Склеивать строки в абзацы при копировании (J)");
                case Btn.TLang: return L.T("Recognition language (L)", "Язык распознавания (L)");
                case Btn.TOrig: return L.T("Show the original (hold Space)", "Показать оригинал (удерживайте пробел)");
                case Btn.TBack: return L.T("Back to drawing (Backspace)", "Назад к рисованию (Backspace)");
                case Btn.Video: return L.T("Record video of this area (Ctrl+R)", "Записать видео этой области (Ctrl+R)");
                case Btn.Record: return L.T("Start recording (Enter)", "Начать запись (Enter)");
                case Btn.Sound: return settings.VideoSystemAudio ? L.T("System sound: on (S)", "Системный звук: записывается (S)") : L.T("System sound: off (S)", "Системный звук: выключен (S)");
                case Btn.Mic: return settings.VideoMicrophone ? L.T("Microphone: on (M)", "Микрофон: записывается (M)") : L.T("Microphone: off (M)", "Микрофон: выключен (M)");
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
                case Btn.Marker: return Tool.Marker;
                case Btn.Text: return Tool.Text;
            }
            return Tool.None;
        }

        private void DrawIcon(Graphics g, Btn btn, Rectangle r, Color fg)
        {
            float s = Math.Min(r.Width, r.Height);
            float cx = r.Left + r.Width / 2f, cy = r.Top + r.Height / 2f;
            float u = s / 24f; // icon grid 24x24 centred in the button
            float ox = cx - 12 * u, oy = cy - 12 * u;
            if (btn == Btn.Ocr || btn == Btn.TCopy || btn == Btn.Record) { ox = r.Left + 10 * S - 1 * u; }
            float lw = 1.8f * u;
            using (Pen p = new Pen(fg, lw))
            using (SolidBrush br = new SolidBrush(fg))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                switch (btn)
                {
                    case Btn.Pen:
                        g.DrawBezier(p, P(ox, oy, u, 5, 17), P(ox, oy, u, 9, 5), P(ox, oy, u, 13, 21), P(ox, oy, u, 19, 7));
                        break;
                    case Btn.Line:
                        g.DrawLine(p, P(ox, oy, u, 6, 18), P(ox, oy, u, 18, 6));
                        break;
                    case Btn.Arrow:
                        g.DrawLine(p, P(ox, oy, u, 6, 18), P(ox, oy, u, 16.5f, 7.5f));
                        g.FillPolygon(br, new PointF[] { P(ox, oy, u, 19, 5), P(ox, oy, u, 10.5f, 7), P(ox, oy, u, 17, 13.5f) });
                        break;
                    case Btn.Rect:
                        g.DrawRectangle(p, ox + 5 * u, oy + 7 * u, 14 * u, 10 * u);
                        break;
                    case Btn.Marker:
                        using (Pen hp = new Pen(Color.FromArgb(150, color), 6 * u))
                            g.DrawLine(hp, P(ox, oy, u, 4, 15), P(ox, oy, u, 20, 15));
                        g.DrawLine(p, P(ox, oy, u, 8, 11), P(ox, oy, u, 13, 6));
                        g.DrawLine(p, P(ox, oy, u, 13, 6), P(ox, oy, u, 16, 9));
                        g.DrawLine(p, P(ox, oy, u, 16, 9), P(ox, oy, u, 11, 14));
                        g.DrawLine(p, P(ox, oy, u, 11, 14), P(ox, oy, u, 8, 11));
                        break;
                    case Btn.Text:
                        g.DrawLine(p, P(ox, oy, u, 6, 6), P(ox, oy, u, 18, 6));
                        g.DrawLine(p, P(ox, oy, u, 12, 6), P(ox, oy, u, 12, 19));
                        g.DrawLine(p, P(ox, oy, u, 9.5f, 19), P(ox, oy, u, 14.5f, 19));
                        break;
                    case Btn.Color:
                        using (SolidBrush cb = new SolidBrush(color))
                            g.FillEllipse(cb, ox + 6 * u, oy + 6 * u, 12 * u, 12 * u);
                        using (Pen ring = new Pen(fg, 1.5f * u))
                            g.DrawEllipse(ring, ox + 4 * u, oy + 4 * u, 16 * u, 16 * u);
                        break;
                    case Btn.Undo:
                        g.DrawArc(p, ox + 6 * u, oy + 7 * u, 13 * u, 11 * u, 200, 250);
                        g.FillPolygon(br, new PointF[] { P(ox, oy, u, 3.5f, 9.5f), P(ox, oy, u, 9.5f, 7.5f), P(ox, oy, u, 6.5f, 13.5f) });
                        break;
                    case Btn.Ocr:
                        float k = 4.5f;
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 3, 3 + k), P(ox, oy, u, 3, 3), P(ox, oy, u, 3 + k, 3) });
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 21 - k, 3), P(ox, oy, u, 21, 3), P(ox, oy, u, 21, 3 + k) });
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 21, 21 - k), P(ox, oy, u, 21, 21), P(ox, oy, u, 21 - k, 21) });
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 3 + k, 21), P(ox, oy, u, 3, 21), P(ox, oy, u, 3, 21 - k) });
                        g.DrawLine(p, P(ox, oy, u, 8, 9), P(ox, oy, u, 16, 9));
                        g.DrawLine(p, P(ox, oy, u, 12, 9), P(ox, oy, u, 12, 16));
                        using (Font f = new Font("Segoe UI Semibold", 13 * S, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (StringFormat sf = new StringFormat())
                        {
                            sf.LineAlignment = StringAlignment.Center;
                            RectangleF tr = new RectangleF(ox + 27 * u, r.Top, r.Right - (ox + 27 * u), r.Height);
                            g.DrawString(L.T("Text", "Текст"), f, br, tr, sf);
                        }
                        break;
                    case Btn.Search:
                        g.DrawEllipse(p, ox + 4.5f * u, oy + 4.5f * u, 11 * u, 11 * u);
                        g.DrawLine(p, P(ox, oy, u, 14, 14), P(ox, oy, u, 19.5f, 19.5f));
                        break;
                    case Btn.Copy:
                        g.DrawRectangle(p, ox + 8 * u, oy + 8 * u, 11 * u, 11 * u);
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 5, 15), P(ox, oy, u, 5, 5), P(ox, oy, u, 15, 5) });
                        break;
                    case Btn.Save:
                        g.DrawLine(p, P(ox, oy, u, 12, 4), P(ox, oy, u, 12, 15));
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 7.5f, 10.5f), P(ox, oy, u, 12, 15), P(ox, oy, u, 16.5f, 10.5f) });
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 5, 15), P(ox, oy, u, 5, 19.5f), P(ox, oy, u, 19, 19.5f), P(ox, oy, u, 19, 15) });
                        break;
                    case Btn.TCopy:
                        g.DrawRectangle(p, ox + 8 * u, oy + 8 * u, 11 * u, 11 * u);
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 5, 15), P(ox, oy, u, 5, 5), P(ox, oy, u, 15, 5) });
                        using (Font f = new Font("Segoe UI Semibold", 13 * S, FontStyle.Regular, GraphicsUnit.Pixel))
                        using (StringFormat sf = new StringFormat())
                        {
                            sf.LineAlignment = StringAlignment.Center;
                            RectangleF tr = new RectangleF(ox + 27 * u, r.Top, r.Right - (ox + 27 * u), r.Height);
                            g.DrawString(L.T("Copy", "Копировать"), f, br, tr, sf);
                        }
                        break;
                    case Btn.TJoin:
                        // three short lines merging into one long
                        g.DrawLine(p, P(ox, oy, u, 4, 6), P(ox, oy, u, 13, 6));
                        g.DrawLine(p, P(ox, oy, u, 4, 10.5f), P(ox, oy, u, 11, 10.5f));
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 15, 6), P(ox, oy, u, 19, 6), P(ox, oy, u, 19, 13) });
                        g.DrawLine(p, P(ox, oy, u, 4, 18), P(ox, oy, u, 20, 18));
                        g.FillPolygon(br, new PointF[] { P(ox, oy, u, 16.5f, 12.5f), P(ox, oy, u, 21.5f, 12.5f), P(ox, oy, u, 19, 15.5f) });
                        break;
                    case Btn.TLang:
                        g.DrawEllipse(p, ox + 4 * u, oy + 4 * u, 16 * u, 16 * u);
                        g.DrawEllipse(p, ox + 8.5f * u, oy + 4 * u, 7 * u, 16 * u);
                        g.DrawLine(p, P(ox, oy, u, 4, 12), P(ox, oy, u, 20, 12));
                        break;
                    case Btn.TOrig:
                        using (GraphicsPath eye = new GraphicsPath())
                        {
                            eye.AddBezier(P(ox, oy, u, 3, 12), P(ox, oy, u, 7, 5.5f), P(ox, oy, u, 17, 5.5f), P(ox, oy, u, 21, 12));
                            eye.AddBezier(P(ox, oy, u, 21, 12), P(ox, oy, u, 17, 18.5f), P(ox, oy, u, 7, 18.5f), P(ox, oy, u, 3, 12));
                            g.DrawPath(p, eye);
                        }
                        g.FillEllipse(br, ox + 9.5f * u, oy + 9.5f * u, 5 * u, 5 * u);
                        break;
                    case Btn.TBack:
                        g.DrawLine(p, P(ox, oy, u, 5, 12), P(ox, oy, u, 19, 12));
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 11, 6), P(ox, oy, u, 5, 12), P(ox, oy, u, 11, 18) });
                        break;
                    case Btn.Video:
                        // video camera
                        using (GraphicsPath cam = RoundRect(Rectangle.Round(new RectangleF(ox + 3 * u, oy + 7 * u, 12.5f * u, 10 * u)), 2 * u))
                            g.DrawPath(p, cam);
                        g.DrawLines(p, new PointF[] { P(ox, oy, u, 15.5f, 10.5f), P(ox, oy, u, 21, 7.5f), P(ox, oy, u, 21, 16.5f), P(ox, oy, u, 15.5f, 13.5f) });
                        break;
                    case Btn.Sound:
                        g.FillPolygon(br, new PointF[] { P(ox, oy, u, 4, 9.5f), P(ox, oy, u, 7.5f, 9.5f), P(ox, oy, u, 12, 5.5f), P(ox, oy, u, 12, 18.5f), P(ox, oy, u, 7.5f, 14.5f), P(ox, oy, u, 4, 14.5f) });
                        if (settings.VideoSystemAudio)
                        {
                            g.DrawArc(p, ox + 10 * u, oy + 8.5f * u, 6 * u, 7 * u, -50, 100);
                            g.DrawArc(p, ox + 10 * u, oy + 5.5f * u, 10 * u, 13 * u, -50, 100);
                        }
                        else
                        {
                            g.DrawLine(p, P(ox, oy, u, 15, 9.5f), P(ox, oy, u, 20, 14.5f));
                            g.DrawLine(p, P(ox, oy, u, 20, 9.5f), P(ox, oy, u, 15, 14.5f));
                        }
                        break;
                    case Btn.Mic:
                        using (GraphicsPath cap = RoundRect(Rectangle.Round(new RectangleF(ox + 9 * u, oy + 3.5f * u, 6 * u, 11 * u)), 3 * u))
                            g.DrawPath(p, cap);
                        g.DrawArc(p, ox + 6 * u, oy + 7 * u, 12 * u, 10.5f * u, 0, 180);
                        g.DrawLine(p, P(ox, oy, u, 12, 17.5f), P(ox, oy, u, 12, 20.5f));
                        g.DrawLine(p, P(ox, oy, u, 9, 20.5f), P(ox, oy, u, 15, 20.5f));
                        if (!settings.VideoMicrophone)
                            g.DrawLine(p, P(ox, oy, u, 4.5f, 4), P(ox, oy, u, 19.5f, 20));
                        break;
                    case Btn.Record:
                        using (SolidBrush wb = new SolidBrush(Color.White))
                        {
                            g.FillEllipse(wb, ox + 6 * u, oy + 6 * u, 12 * u, 12 * u);
                            using (Font f = new Font("Segoe UI Semibold", 13 * S, FontStyle.Regular, GraphicsUnit.Pixel))
                            using (StringFormat sf = new StringFormat())
                            {
                                sf.LineAlignment = StringAlignment.Center;
                                RectangleF tr = new RectangleF(ox + 27 * u, r.Top, r.Right - (ox + 27 * u), r.Height);
                                g.DrawString(L.T("Record", "Запись"), f, wb, tr, sf);
                            }
                        }
                        break;
                    case Btn.Close:
                        g.DrawLine(p, P(ox, oy, u, 7, 7), P(ox, oy, u, 17, 17));
                        g.DrawLine(p, P(ox, oy, u, 17, 7), P(ox, oy, u, 7, 17));
                        break;
                }
            }
        }

        private static PointF P(float ox, float oy, float u, float x, float y)
        {
            return new PointF(ox + x * u, oy + y * u);
        }

        private Rectangle[] HandleRects()
        {
            int h = Math.Max(6, (int)Math.Round(7 * S));
            int x0 = sel.Left - h / 2, x1 = sel.Left + sel.Width / 2 - h / 2, x2 = sel.Right - 1 - h / 2;
            int y0 = sel.Top - h / 2, y1 = sel.Top + sel.Height / 2 - h / 2, y2 = sel.Bottom - 1 - h / 2;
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
                return new Rectangle(mon.X, mon.Y, mon.Width, (int)(120 * S));
            }
            r = Rectangle.Inflate(sel, (int)(48 * S), (int)(48 * S));
            if (!toolsPanel.IsEmpty) r = Rectangle.Union(r, Rectangle.Inflate(toolsPanel, (int)(400 * S), (int)(10 * S)));
            if (!actionsPanel.IsEmpty) r = Rectangle.Union(r, Rectangle.Inflate(actionsPanel, (int)(120 * S), (int)(60 * S)));
            if (!palettePanel.IsEmpty) r = Rectangle.Union(r, Rectangle.Inflate(palettePanel, 4, 4));
            if (!string.IsNullOrEmpty(flashText)) r = Rectangle.Union(r, new Rectangle(mouse.X, mouse.Y, (int)(560 * S), (int)(70 * S)));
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

            if (textBox != null) CommitText();

            if (hasSel && !textMode)
            {
                Btn b = HitButton(p);
                if (b != Btn.None) { ClickButton(b); return; }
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
                if (!string.IsNullOrEmpty(flashText))
                {
                    Invalidate(new Rectangle(prevMouse.X, prevMouse.Y, (int)(560 * S), (int)(70 * S)));
                    Invalidate(new Rectangle(p.X, p.Y, (int)(560 * S), (int)(70 * S)));
                }
                TextMouseMove(p);
                return;
            }
            switch (drag)
            {
                case Drag.NewSel:
                    {
                        Rectangle old = sel;
                        sel = Normalize(dragStart, p);
                        InvalidateSelChange(old);
                        return;
                    }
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
                case Drag.Resize:
                    {
                        Rectangle old = sel;
                        sel = ResizeSel(selAtDragStart, resizeHandle, p.X - dragStart.X, p.Y - dragStart.Y);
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

            if (!string.IsNullOrEmpty(flashText))
            {
                Invalidate(new Rectangle(prevMouse.X, prevMouse.Y, (int)(260 * S), (int)(70 * S)));
                Invalidate(new Rectangle(p.X, p.Y, (int)(260 * S), (int)(70 * S)));
            }

            if (!hasSel)
            {
                // hint follows the monitor under the cursor
                Point a = new Point(prevMouse.X + virtualBounds.X, prevMouse.Y + virtualBounds.Y);
                Point b2 = new Point(p.X + virtualBounds.X, p.Y + virtualBounds.Y);
                if (Screen.FromPoint(a).DeviceName != Screen.FromPoint(b2).DeviceName) InvalidateDecor();
                return;
            }

            Btn hb = textMode ? Btn.None : HitButton(p);
            if (hb != hover)
            {
                hover = hb;
                InvalidateDecor();
            }
            UpdateCursor(p);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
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
            float step = Math.Max(1f, (float)Math.Round(S));
            width = Math.Max(1f, Math.Min(60f, width + (e.Delta > 0 ? step : -step)));
            settings.PenWidth = (int)width;
            if (selShape != null) RestyleSelected(false, true);
            if (textBox != null && pendingText != null)
            {
                pendingText.FontPx = FontPxFor(width);
                Font old = textBox.Font;
                textBox.Font = TextShape.MakeFont(pendingText.FontPx);
                old.Dispose();
                ResizeTextBox();
            }
            Flash(L.T("Thickness: ", "Толщина: ") + (int)width + " px");
        }

        private void UpdateCursor(Point p)
        {
            if (!hasSel || textMode) { Cursor = Cursors.Cross; return; }
            if (HitButton(p) != Btn.None || palettePanel.Contains(p)) { Cursor = Cursors.Hand; return; }
            if (selShape != null && HitShapeHandle(selShape, p) >= 0) { Cursor = Cursors.Hand; return; }
            if (tool == Tool.None && HitShape(p) != null) { Cursor = Cursors.SizeAll; return; }
            if (tool != Tool.None)
            {
                Cursor = sel.Contains(p) ? (tool == Tool.Text ? Cursors.IBeam : Cursors.Cross) : Cursors.Default;
                return;
            }
            int h = HitHandle(p);
            if (h == 0 || h == 4) Cursor = Cursors.SizeNWSE;
            else if (h == 2 || h == 6) Cursor = Cursors.SizeNESW;
            else if (h == 1 || h == 5) Cursor = Cursors.SizeNS;
            else if (h == 3 || h == 7) Cursor = Cursors.SizeWE;
            else if (sel.Contains(p)) Cursor = Cursors.SizeAll;
            else Cursor = Cursors.Cross;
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
                case Keys.Enter: DoCopy(); return true;
                case Keys.P: ClickButton(Btn.Pen); return true;
                case Keys.L: ClickButton(Btn.Line); return true;
                case Keys.A: ClickButton(Btn.Arrow); return true;
                case Keys.R: ClickButton(Btn.Rect); return true;
                case Keys.M: ClickButton(Btn.Marker); return true;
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
                default:
                    {
                        LineShape s = new LineShape();
                        s.A = pf;
                        s.B = pf;
                        s.IsArrow = tool == Tool.Arrow;
                        s.IsRect = tool == Tool.Rect;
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
            if (st != null)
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
                if ((ModifierKeys & Keys.Shift) != 0) pf = Shape.Snap(ls.A, pf, ls.IsRect);
                ls.B = pf;
                Rectangle nb = current.Bounds;
                dirty = Rectangle.Union(lastShapeBounds, nb);
                lastShapeBounds = nb;
            }
            Invalidate(Rectangle.Intersect(dirty, Rectangle.Inflate(sel, 2, 2)));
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

        private float HandleRadius { get { return Math.Max(4f, 5f * S); } }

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

        private void BeginEdit(int handle, Point p)
        {
            drag = Drag.Edit;
            editHandle = handle;
            editStart = p;
            editOrig = selShape.Clone();
            editChanged = false;
            lastShapeBounds = EditBounds(selShape);
            PushHistory();
        }

        private void UpdateEdit(Point p)
        {
            if (selShape == null || editOrig == null) return;
            int dx = p.X - editStart.X, dy = p.Y - editStart.Y;
            if (!editChanged && dx == 0 && dy == 0) return;
            editChanged = true;
            selShape.EditFrom(editOrig, editHandle, dx, dy, (ModifierKeys & Keys.Shift) != 0);
            Rectangle nb = EditBounds(selShape);
            Invalidate(Rectangle.Union(lastShapeBounds, nb));
            lastShapeBounds = nb;
        }

        private void EndEdit()
        {
            if (!editChanged && history.Count > 0) history.RemoveAt(history.Count - 1);
            editOrig = null;
            editHandle = -1;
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
                if (ts != null) ts.FontPx = FontPxFor(width);
            }
            Invalidate(Rectangle.Union(before, EditBounds(selShape)));
            InvalidateDecor();
        }

        private void DrawShapeSelection(Graphics g, Shape s)
        {
            float lw = Math.Max(1f, 1.5f * S);
            if (s is TextShape)
            {
                using (Pen dp = new Pen(Accent, lw))
                {
                    dp.DashStyle = DashStyle.Dash;
                    Rectangle b = s.Bounds;
                    g.DrawRectangle(dp, b.X, b.Y, b.Width - 1, b.Height - 1);
                }
                return;
            }
            float r = HandleRadius;
            if (s is StrokeShape) r = Math.Max(3.5f, 4f * S);
            using (Pen hp = new Pen(Accent, lw))
            {
                foreach (PointF h in s.Handles())
                {
                    g.FillEllipse(Brushes.White, h.X - r, h.Y - r, 2 * r, 2 * r);
                    g.DrawEllipse(hp, h.X - r, h.Y - r, 2 * r, 2 * r);
                }
            }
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

            textBox = new TextBox();
            textBox.BorderStyle = BorderStyle.None;
            textBox.Multiline = true;
            textBox.WordWrap = false;
            textBox.AcceptsReturn = false;
            textBox.Font = TextShape.MakeFont(pendingText.FontPx);
            textBox.ForeColor = color;
            textBox.BackColor = (color.GetBrightness() > 0.6f) ? Color.FromArgb(40, 40, 46) : Color.FromArgb(245, 245, 245);
            textBox.Location = Point.Round(pendingText.Location);
            textBox.TextChanged += delegate { ResizeTextBox(); };
            Controls.Add(textBox);
            ResizeTextBox();
            textBox.Focus();
        }

        private void ResizeTextBox()
        {
            if (textBox == null) return;
            string t = textBox.Text.Length == 0 ? "Wg" : textBox.Text + "W";
            Size sz = TextRenderer.MeasureText(t, textBox.Font);
            textBox.Size = new Size(Math.Max(sz.Width, (int)(40 * S)), sz.Height + 4);
        }

        private void CommitText()
        {
            if (textBox == null) return;
            string t = textBox.Text;
            TextBox tb = textBox;
            textBox = null;
            Controls.Remove(tb);
            tb.Dispose();
            if (!string.IsNullOrEmpty(t) && t.Trim().Length > 0)
            {
                pendingText.Text = t;
                PushHistory();
                shapes.Add(pendingText);
                Invalidate(pendingText.Bounds);
            }
            pendingText = null;
            Focus();
            InvalidateDecor();
        }

        private void CancelText()
        {
            if (textBox == null) return;
            TextBox tb = textBox;
            textBox = null;
            Controls.Remove(tb);
            tb.Dispose();
            pendingText = null;
            Focus();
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
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Font = new Font("Segoe UI", 9f);
            foreach (SearchEngine se in settings.SearchEngines)
            {
                SearchEngine engine = se;
                menu.Items.Add(L.T("Search in ", "Искать в ") + engine.Name, null, delegate { DoSearch(engine); });
            }
            menu.Closed += delegate { BeginInvoke(new MethodInvoker(menu.Dispose)); };
            Rectangle br;
            Point at = buttons.TryGetValue(Btn.Search, out br) ? new Point(br.Left, br.Bottom + 2) : mouse;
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

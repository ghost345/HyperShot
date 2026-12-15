using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace HyperShot
{
    /// <summary>
    /// One video recording: a frame around the region, a small control bar (timer, pause, stop, discard),
    /// optional countdown, and the recorder thread. Lives on the UI thread.
    /// </summary>
    internal sealed class RecordingSession
    {
        public enum State { Countdown, Recording, Paused, Finishing, Done }

        /// <summary>UI thread. path = saved file, or null if cancelled / failed (error set when failed).</summary>
        public event Action<RecordingSession, string, Exception> Completed;

        public readonly Rectangle Region;
        public readonly string FilePath;
        private readonly Settings settings;
        private readonly RecordingFrame frame;
        private readonly RecordingBar bar;
        private readonly Timer timer = new Timer();
        private ScreenRecorder recorder;
        private int countdown;
        private DateTime countdownEnd;
        public State Current { get; private set; }

        /// <summary>Non-fatal problems of the last recording (e.g. no microphone), empty if none.</summary>
        public string Warnings
        {
            get { return recorder == null || recorder.Warnings.Count == 0 ? "" : string.Join("; ", recorder.Warnings.ToArray()); }
        }

        public RecordingSession(Rectangle region, string filePath, Settings settings)
        {
            Region = region;
            FilePath = filePath;
            this.settings = settings;
            frame = new RecordingFrame(region);
            bar = new RecordingBar(this, region);
            timer.Interval = 200;
            timer.Tick += delegate { Tick(); };
        }

        public void Start()
        {
            frame.Show();
            bar.Show();
            // even without a countdown wait a moment, so the frozen selection screen has surely disappeared
            countdown = Math.Max(0, Math.Min(10, settings.VideoCountdown));
            Current = State.Countdown;
            countdownEnd = DateTime.UtcNow.AddSeconds(countdown > 0 ? countdown : 0.3);
            timer.Start();
            Tick();
        }

        private void BeginRecording()
        {
            Current = State.Recording;
            frame.SetRecording(true);
            recorder = new ScreenRecorder(Region, FilePath, settings.VideoFps, settings.VideoCursor, settings.VideoSystemAudio, settings.VideoMicrophone);
            recorder.Finished += OnRecorderFinished;
            recorder.Start();
            timer.Start();
            bar.Invalidate();
        }

        private void Tick()
        {
            if (Current == State.Countdown)
            {
                double left = (countdownEnd - DateTime.UtcNow).TotalSeconds;
                if (left <= 0) { BeginRecording(); return; }
                bar.Status = L.T("Recording in ", "Запись через ") + (int)Math.Ceiling(left) + "…";
            }
            else if (recorder != null && (Current == State.Recording || Current == State.Paused))
            {
                TimeSpan e = recorder.Elapsed;
                bar.Status = string.Format("{0:00}:{1:00}:{2:00}", (int)e.TotalHours, e.Minutes, e.Seconds);
                bar.Blink = Current == State.Recording && DateTime.UtcNow.Millisecond < 600;
            }
            bar.Invalidate();
        }

        public void TogglePause()
        {
            if (recorder == null) return;
            if (Current == State.Recording) { recorder.Paused = true; Current = State.Paused; frame.SetRecording(false); }
            else if (Current == State.Paused) { recorder.Paused = false; Current = State.Recording; frame.SetRecording(true); }
            Tick();
        }

        /// <summary>Stop and save (during the countdown: cancel).</summary>
        public void Stop()
        {
            if (Current == State.Countdown) { Cancel(); return; }
            if (Current != State.Recording && Current != State.Paused) return;
            Current = State.Finishing;
            bar.Status = L.T("Saving…", "Сохранение…");
            bar.Invalidate();
            frame.Hide();
            recorder.Stop();
        }

        /// <summary>Stop and delete the file.</summary>
        public void Cancel()
        {
            if (Current == State.Done || Current == State.Finishing) return;
            if (recorder == null)
            {
                Finish(null, null);
                return;
            }
            Current = State.Finishing;
            frame.Hide();
            recorder.Cancel();
        }

        /// <summary>Used on exit: stop and wait until the MP4 is closed properly.</summary>
        public void StopAndWait()
        {
            if (recorder == null) { Cancel(); return; }
            if (Current == State.Recording || Current == State.Paused) Stop();
            recorder.WaitFinished(8000);
        }

        private void OnRecorderFinished(ScreenRecorder r, Exception error)
        {
            // recorder thread -> UI thread
            try
            {
                if (bar.IsHandleCreated && !bar.IsDisposed)
                    bar.BeginInvoke((MethodInvoker)delegate { Finish(r.WasCancelled || error != null ? null : r.FilePath, error); });
            }
            catch (InvalidOperationException) { }
        }

        private void Finish(string path, Exception error)
        {
            if (Current == State.Done) return;
            Current = State.Done;
            timer.Stop();
            timer.Dispose();
            frame.Close();
            bar.Close();
            Action<RecordingSession, string, Exception> c = Completed;
            if (c != null) c(this, path, error);
        }
    }

    /// <summary>Helpers shared by the recording windows.</summary>
    internal static class RecWin
    {
        public const int WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20;

        /// <summary>WDA_EXCLUDEFROMCAPTURE (Windows 10 2004+): the window is visible but never captured, not even by HyperShot itself.</summary>
        public static void ExcludeFromCapture(IntPtr hwnd)
        {
            try
            {
                if (!Gdi.SetWindowDisplayAffinity(hwnd, 0x11))
                    Gdi.SetWindowDisplayAffinity(hwnd, 0x1 /* WDA_MONITOR: older Windows, at least not captured as content */);
            }
            catch (Exception) { }
        }
    }

    /// <summary>Thin red frame drawn just outside the recorded region (so it is not in the video).</summary>
    internal sealed class RecordingFrame : Form
    {
        private readonly int t;

        public RecordingFrame(Rectangle region)
        {
            float s = Native.ScaleAt(new Point(region.X + region.Width / 2, region.Y + region.Height / 2));
            t = Math.Max(2, (int)Math.Round(2 * s));
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(61, 155, 255);
            Rectangle outer = Rectangle.Inflate(region, t, t);
            Bounds = outer;
            using (GraphicsPath p = new GraphicsPath())
            {
                p.FillMode = FillMode.Alternate;
                p.AddRectangle(new Rectangle(0, 0, outer.Width, outer.Height));
                p.AddRectangle(new Rectangle(t, t, region.Width, region.Height));
                base.Region = new Region(p);
            }
        }

        public void SetRecording(bool on)
        {
            BackColor = on ? Color.FromArgb(235, 45, 45) : Color.FromArgb(61, 155, 255);
            Invalidate();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= RecWin.WS_EX_TOOLWINDOW | RecWin.WS_EX_TOPMOST | RecWin.WS_EX_NOACTIVATE | RecWin.WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RecWin.ExcludeFromCapture(Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0 /* WM_DPICHANGED */) { m.Result = IntPtr.Zero; return; }
            if (m.Msg == 0x0084 /* WM_NCHITTEST */) { m.Result = new IntPtr(-1) /* HTTRANSPARENT */; return; }
            base.WndProc(ref m);
        }
    }

    /// <summary>Control bar: ● timer | pause | stop | discard. Does not take focus, can be dragged.</summary>
    internal sealed class RecordingBar : Form
    {
        private enum Hit { None, Pause, Stop, Discard }

        private readonly RecordingSession session;
        private readonly float S;
        private Rectangle rPause, rStop, rDiscard;
        private Hit hover = Hit.None;
        private Point dragFrom;
        private bool dragging;
        private readonly ToolTip tip = new ToolTip();
        public string Status = "";

        public bool Blink = true;

        private static readonly Color Bg = Color.FromArgb(30, 31, 36);
        private static readonly Color Border = Color.FromArgb(58, 60, 68);
        private static readonly Color Fg = Color.FromArgb(232, 234, 240);
        private static readonly Color Red = Color.FromArgb(235, 45, 45);

        public RecordingBar(RecordingSession session, Rectangle region)
        {
            this.session = session;
            S = Native.ScaleAt(new Point(region.X + region.Width / 2, region.Y + region.Height / 2));
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Bg;
            DoubleBuffered = true;
            Text = L.T("HyperShot — recording", "HyperShot — запись");
            tip.ShowAlways = true;

            int b = (int)Math.Round(32 * S), pad = (int)Math.Round(5 * S);
            int statusW = (int)Math.Round(150 * S);
            int stopW = (int)Math.Round(88 * S);
            int w = pad + statusW + b + pad + stopW + pad + b + pad;
            int h = b + pad * 2;
            int x = pad + statusW;
            rPause = new Rectangle(x, pad, b, b); x += b + pad;
            rStop = new Rectangle(x, pad, stopW, b); x += stopW + pad;
            rDiscard = new Rectangle(x, pad, b, b);

            Rectangle mon = Screen.FromRectangle(region).Bounds;
            int gap = (int)Math.Round(10 * S);
            int bx = region.X + region.Width / 2 - w / 2;
            int by = region.Bottom + gap;
            if (by + h > mon.Bottom) by = region.Top - gap - h;
            if (by < mon.Top) by = region.Bottom - h - gap; // full-screen region: inside, hidden from capture by display affinity
            bx = Math.Max(mon.Left + gap, Math.Min(bx, mon.Right - w - gap));
            Bounds = new Rectangle(bx, by, w, h);
            using (GraphicsPath p = RoundRect(new Rectangle(0, 0, w, h), 8 * S))
                base.Region = new Region(p);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= RecWin.WS_EX_TOOLWINDOW | RecWin.WS_EX_TOPMOST | RecWin.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RecWin.ExcludeFromCapture(Handle);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0 /* WM_DPICHANGED */) { m.Result = IntPtr.Zero; return; }
            if (m.Msg == 0x0021 /* WM_MOUSEACTIVATE */) { m.Result = new IntPtr(3) /* MA_NOACTIVATE */; return; }
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tip.Dispose();
            base.OnFormClosed(e);
        }

        private Hit HitTest(Point p)
        {
            if (rPause.Contains(p) && session.Current != RecordingSession.State.Countdown) return Hit.Pause;
            if (rStop.Contains(p)) return Hit.Stop;
            if (rDiscard.Contains(p)) return Hit.Discard;
            return Hit.None;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Hit h = HitTest(e.Location);
            if (h == Hit.None) { dragging = true; dragFrom = e.Location; return; }
            if (session.Current == RecordingSession.State.Finishing) return;
            if (h == Hit.Pause) session.TogglePause();
            else if (h == Hit.Stop) session.Stop();
            else if (h == Hit.Discard) session.Cancel();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
            {
                Location = new Point(Location.X + e.X - dragFrom.X, Location.Y + e.Y - dragFrom.Y);
                return;
            }
            Hit h = HitTest(e.Location);
            if (h != hover)
            {
                hover = h;
                Cursor = h == Hit.None ? Cursors.SizeAll : Cursors.Hand;
                string t = null;
                bool countdown = session.Current == RecordingSession.State.Countdown;
                if (h == Hit.Pause) t = session.Current == RecordingSession.State.Paused ? L.T("Resume recording", "Продолжить запись") : L.T("Pause", "Пауза");
                else if (h == Hit.Stop) t = countdown ? L.T("Cancel recording", "Отменить запись") : L.T("Stop and save (the same key that started recording)", "Остановить и сохранить (та же клавиша, что и для начала записи)");
                else if (h == Hit.Discard) t = L.T("Delete recording", "Удалить запись");
                if (t != null) tip.Show(t, this, e.X, Height + (int)(4 * S), 3000);
                else tip.Hide(this);
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = Hit.None;
            tip.Hide(this);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (Pen bp = new Pen(Border, 1))
            using (GraphicsPath p = RoundRect(new Rectangle(0, 0, Width - 1, Height - 1), 8 * S))
                g.DrawPath(bp, p);

            RecordingSession.State st = session.Current;
            int pad = (int)Math.Round(5 * S);
            // status: dot + time
            float d = 10 * S;
            float cy = Height / 2f;
            Color dot = st == RecordingSession.State.Recording ? (Blink ? Red : Color.FromArgb(120, Red))
                : st == RecordingSession.State.Countdown ? Color.FromArgb(61, 155, 255) : Color.FromArgb(150, 150, 150);
            using (SolidBrush db = new SolidBrush(dot))
                g.FillEllipse(db, pad + 6 * S, cy - d / 2, d, d);
            using (Font f = new Font("Segoe UI Semibold", 13 * S, FontStyle.Regular, GraphicsUnit.Pixel))
            using (SolidBrush fb = new SolidBrush(Fg))
            using (StringFormat sf = new StringFormat())
            {
                sf.LineAlignment = StringAlignment.Center;
                sf.Trimming = StringTrimming.EllipsisCharacter;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                string s = st == RecordingSession.State.Paused ? Status + L.T("  paused", "  пауза") : Status;
                g.DrawString(s, f, fb, new RectangleF(pad + 6 * S + d + 7 * S, 0, rPause.Left - (pad + 6 * S + d + 7 * S), Height), sf);

                // pause / resume
                bool pauseEnabled = st == RecordingSession.State.Recording || st == RecordingSession.State.Paused;
                DrawButtonBg(g, rPause, hover == Hit.Pause && pauseEnabled, false);
                Color pc = pauseEnabled ? Fg : Color.FromArgb(90, Fg);
                using (SolidBrush pb = new SolidBrush(pc))
                {
                    float u = rPause.Height / 24f, ox = rPause.Left + rPause.Width / 2f - 12 * u, oy = rPause.Top + rPause.Height / 2f - 12 * u;
                    if (st == RecordingSession.State.Paused)
                        g.FillPolygon(pb, new PointF[] { new PointF(ox + 8 * u, oy + 6 * u), new PointF(ox + 18 * u, oy + 12 * u), new PointF(ox + 8 * u, oy + 18 * u) });
                    else
                    {
                        g.FillRectangle(pb, ox + 7.5f * u, oy + 6 * u, 3 * u, 12 * u);
                        g.FillRectangle(pb, ox + 13.5f * u, oy + 6 * u, 3 * u, 12 * u);
                    }
                }

                // stop
                DrawButtonBg(g, rStop, hover == Hit.Stop, true);
                float su = rStop.Height / 24f;
                using (SolidBrush wb = new SolidBrush(Color.White))
                {
                    g.FillRectangle(wb, rStop.Left + 9 * su, rStop.Top + 7.5f * su, 9 * su, 9 * su);
                    RectangleF tr = new RectangleF(rStop.Left + 22 * su, rStop.Top, rStop.Right - (rStop.Left + 22 * su), rStop.Height);
                    g.DrawString(st == RecordingSession.State.Countdown ? L.T("Cancel", "Отмена") : L.T("Stop", "Стоп"), f, wb, tr, sf);
                }

                // discard
                DrawButtonBg(g, rDiscard, hover == Hit.Discard, false);
                float u2 = rDiscard.Height / 24f, x0 = rDiscard.Left + rDiscard.Width / 2f - 12 * u2, y0 = rDiscard.Top + rDiscard.Height / 2f - 12 * u2;
                using (Pen xp = new Pen(Fg, 1.8f * u2))
                {
                    xp.StartCap = xp.EndCap = LineCap.Round;
                    // trash can
                    g.DrawLine(xp, x0 + 6 * u2, y0 + 7 * u2, x0 + 18 * u2, y0 + 7 * u2);
                    g.DrawLine(xp, x0 + 10 * u2, y0 + 5 * u2, x0 + 14 * u2, y0 + 5 * u2);
                    g.DrawLines(xp, new PointF[] { new PointF(x0 + 7.5f * u2, y0 + 7 * u2), new PointF(x0 + 8.5f * u2, y0 + 19 * u2), new PointF(x0 + 15.5f * u2, y0 + 19 * u2), new PointF(x0 + 16.5f * u2, y0 + 7 * u2) });
                }
            }
        }

        private void DrawButtonBg(Graphics g, Rectangle r, bool hot, bool red)
        {
            if (!hot && !red) return;
            Rectangle inner = Rectangle.Inflate(r, -(int)(1 * S), -(int)(1 * S));
            using (GraphicsPath p = RoundRect(inner, 5 * S))
            using (SolidBrush b = new SolidBrush(red ? (hot ? Color.FromArgb(255, 80, 80) : Red) : Color.FromArgb(60, 255, 255, 255)))
                g.FillPath(b, p);
        }

        private static GraphicsPath RoundRect(Rectangle r, float radius)
        {
            float d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }
}

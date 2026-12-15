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

        /// <summary>Length of the recorded video so far.</summary>
        public TimeSpan Duration { get { return recorder == null ? TimeSpan.Zero : recorder.Elapsed; } }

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
            timer.Interval = 100;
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
            recorder.BitrateMbps = settings.VideoBitrate;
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
                bar.Blink = Current == State.Recording && DateTime.UtcNow.Millisecond < 500;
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
            timer.Interval = 33; // spinner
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

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        /// <summary>Windows 11 rounded corners (DWMWA_WINDOW_CORNER_PREFERENCE). Returns false where unsupported.</summary>
        public static bool RoundCorners(IntPtr hwnd, bool small)
        {
            try
            {
                int v = small ? 3 : 2;
                return DwmSetWindowAttribute(hwnd, 33, ref v, 4) == 0;
            }
            catch (Exception) { return false; }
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
            BackColor = Theme.Accent;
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
            BackColor = on ? Theme.Record : Theme.Accent;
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

    /// <summary>Small themed tooltip window (spec «Tooltip») for the windows that are not the overlay.</summary>
    internal sealed class TipWindow : Form
    {
        private Ui.Rich rich;
        private float S = 1f;

        public TipWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            DoubleBuffered = true;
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
            RecWin.RoundCorners(Handle, true);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0 /* WM_DPICHANGED */) { m.Result = IntPtr.Zero; return; }
            if (m.Msg == 0x0084 /* WM_NCHITTEST */) { m.Result = new IntPtr(-1); return; }
            base.WndProc(ref m);
        }

        /// <summary>Shows the markup below <paramref name="anchor"/> (screen coords), or above it if there is no room.</summary>
        public void ShowAt(string markup, Rectangle anchor, Rectangle panel, float scale)
        {
            S = scale;
            rich = new Ui.Rich(markup, 12);
            SizeF sz;
            using (Bitmap b = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(b))
                sz = Ui.BoxSize(g, rich, 28, 10, S, Theme.Current);
            Rectangle mon = Screen.FromRectangle(panel).WorkingArea;
            int gap = (int)Math.Round(6 * S);
            Rectangle r = new Rectangle(anchor.Left, panel.Bottom + gap, (int)sz.Width, (int)sz.Height);
            if (r.Bottom > mon.Bottom) r.Y = panel.Top - gap - r.Height;
            r.X = Math.Max(mon.Left, Math.Min(r.X, mon.Right - r.Width));
            Bounds = r;
            BackColor = Theme.Current.TooltipFill;
            if (!Visible) Show();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (rich == null) return;
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            Ui.SetQuality(g);
            using (Pen p = new Pen(t.TooltipBorder))
                g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            rich.Layout(g, 10 * S, Height / 2f, S, t, t.Text, t.TextSecondary, false, true);
        }
    }

    /// <summary>
    /// Control bar (spec 5.6): indicator slot | pause | Stop | separator | delete. Same width in every state.
    /// Does not take focus, can be dragged.
    /// </summary>
    internal sealed class RecordingBar : Form
    {
        private enum Hit { None, Pause, Stop, Discard }

        private readonly RecordingSession session;
        private readonly float S;
        private Rectangle rPause, rStop, rDiscard, rSep;
        private Hit hover = Hit.None;
        private Hit pressed = Hit.None;
        private Point dragFrom;
        private bool dragging;
        private readonly TipWindow tip = new TipWindow();
        private readonly Timer tipTimer = new Timer();
        public string Status = "";

        public bool Blink = true;

        public RecordingBar(RecordingSession session, Rectangle region)
        {
            this.session = session;
            S = Native.ScaleAt(new Point(region.X + region.Width / 2, region.Y + region.Height / 2));
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Current.PanelOpaque;
            DoubleBuffered = true;
            Text = L.T("HyperShot — recording", "HyperShot — запись");
            tipTimer.Interval = 400;
            tipTimer.Tick += delegate { tipTimer.Stop(); ShowTip(); };

            int b = (int)Math.Round(32 * S), pad = (int)Math.Round(4 * S), gap2 = (int)Math.Round(2 * S);
            int statusW = (int)Math.Round(148 * S);
            int stopW = (int)Math.Round(96 * S);
            int line = Math.Max(1, (int)Math.Floor(S)), m = (int)Math.Round(3 * S);
            int x = pad + statusW;
            rPause = new Rectangle(x, pad, b, b); x += b + gap2;
            rStop = new Rectangle(x, pad, stopW, b); x += stopW;
            rSep = new Rectangle(x + m, pad + (b - (int)Math.Round(20 * S)) / 2, line, (int)Math.Round(20 * S)); x += line + 2 * m;
            rDiscard = new Rectangle(x, pad, b, b); x += b;
            int w = x + pad;
            int h = b + pad * 2;

            Rectangle mon = Screen.FromRectangle(region).Bounds;
            int gap = (int)Math.Round(10 * S);
            int bx = region.X + region.Width / 2 - w / 2;
            int by = region.Bottom + gap;
            if (by + h > mon.Bottom) by = region.Top - gap - h;
            if (by < mon.Top) by = region.Bottom - h - gap; // full-screen region: inside, hidden from capture by display affinity
            bx = Math.Max(mon.Left + gap, Math.Min(bx, mon.Right - w - gap));
            Bounds = new Rectangle(bx, by, w, h);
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
            // Windows 11 rounds the window (with its own soft shadow); older Windows get a clipped region
            if (!RecWin.RoundCorners(Handle, false))
                using (GraphicsPath p = Ui.Round(new RectangleF(0, 0, Width, Height), 8 * S))
                    base.Region = new Region(p);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0 /* WM_DPICHANGED */) { m.Result = IntPtr.Zero; return; }
            if (m.Msg == 0x0021 /* WM_MOUSEACTIVATE */) { m.Result = new IntPtr(3) /* MA_NOACTIVATE */; return; }
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tipTimer.Dispose();
            tip.Close();
            tip.Dispose();
            base.OnFormClosed(e);
        }

        private RecordingSession.State St { get { return session.Current; } }
        private bool PauseEnabled { get { return St == RecordingSession.State.Recording || St == RecordingSession.State.Paused; } }
        private bool StopEnabled { get { return St != RecordingSession.State.Finishing && St != RecordingSession.State.Done; } }

        private Hit HitTest(Point p)
        {
            if (rPause.Contains(p)) return Hit.Pause;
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
            if (!StopEnabled) return;
            pressed = h;
            Invalidate();
            if (h == Hit.Pause) { if (PauseEnabled) session.TogglePause(); }
            else if (h == Hit.Stop) session.Stop();
            else if (h == Hit.Discard) session.Cancel();
        }

        private string TipText(Hit h)
        {
            bool countdown = St == RecordingSession.State.Countdown;
            if (h == Hit.Pause) return St == RecordingSession.State.Paused ? L.T("Resume", "Продолжить") : L.T("Pause", "Пауза");
            if (h == Hit.Stop) return countdown ? L.T("Cancel", "Отмена") : L.T("Stop", "Стоп") + " [" + HotkeyName() + "]";
            if (h == Hit.Discard) return L.T("Stop and delete the file", "Остановить и удалить файл");
            return null;
        }

        /// <summary>Video hotkey for the Stop tooltip; set by the tray app.</summary>
        public static string VideoHotkey = "Shift+PrintScreen";

        private static string HotkeyName()
        {
            return VideoHotkey.Replace("PrintScreen", "PrtScr");
        }

        private void ShowTip()
        {
            string t = TipText(hover);
            if (t == null) { tip.Hide(); return; }
            Rectangle a = hover == Hit.Pause ? rPause : hover == Hit.Stop ? rStop : rDiscard;
            a.Offset(Location);
            tip.ShowAt(t, a, Bounds, S);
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
                tip.Hide();
                tipTimer.Stop();
                if (h != Hit.None) tipTimer.Start();
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            if (pressed != Hit.None) { pressed = Hit.None; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = Hit.None;
            tipTimer.Stop();
            tip.Hide();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme t = Theme.Current;
            Ui.SetQuality(g);
            using (Pen bp = new Pen(t.PanelBorder, 1))
            using (GraphicsPath p = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), 8 * S))
                g.DrawPath(bp, p);

            RecordingSession.State st = St;
            float cy = Height / 2f;
            float x = (int)Math.Round(4 * S) + 10 * S;

            // indicator
            using (Font f = Ui.Font(13 * S, true))
            using (Font fr = Ui.Font(13 * S, false))
            {
                if (st == RecordingSession.State.Finishing || st == RecordingSession.State.Done)
                {
                    Ui.Spinner(g, new RectangleF(x - 3 * S, cy - 7 * S, 14 * S, 14 * S), t.TextSecondary);
                    Ui.Text(g, Status, f, t.Text, x + 16 * S, cy);
                }
                else
                {
                    float d = 8 * S;
                    Color dot = st == RecordingSession.State.Countdown ? Theme.Accent : st == RecordingSession.State.Paused ? Theme.PausedDot : t.RecDot;
                    bool on = st != RecordingSession.State.Recording || Blink;
                    if (on)
                    {
                        if (st == RecordingSession.State.Recording)
                            using (SolidBrush hb = new SolidBrush(Theme.Alpha(dot, 0.25)))
                                g.FillEllipse(hb, x - 3 * S, cy - d / 2 - 3 * S, d + 6 * S, d + 6 * S);
                        using (SolidBrush db = new SolidBrush(dot))
                            g.FillEllipse(db, x, cy - d / 2, d, d);
                    }
                    float tx = x + d + 8 * S;
                    if (st == RecordingSession.State.Countdown) Ui.Text(g, Status, f, t.Text, tx, cy);
                    else
                    {
                        tx += Ui.MonoDigits(g, Status, f, t.Text, tx, cy, true);
                        if (st == RecordingSession.State.Paused) Ui.Text(g, " " + L.T("paused", "пауза"), fr, t.TextSecondary, tx, cy);
                    }
                }

                // pause / resume
                bool pauseOk = PauseEnabled;
                if (pauseOk && hover == Hit.Pause) Ui.Fill(g, rPause, 6 * S, pressed == Hit.Pause ? t.Pressed : t.Hover);
                Color pc = pauseOk ? t.Icon : Theme.Alpha(t.Icon, 0.35);
                Icons.Draw(g, st == RecordingSession.State.Paused ? "resume" : "pause", IconBox(rPause), pc, pc);

                // stop (cancel during the countdown)
                bool stopOk = StopEnabled;
                Color sc = !stopOk ? Theme.Alpha(Theme.Record, 0.4) : pressed == Hit.Stop ? Theme.RecordPressed : hover == Hit.Stop ? Theme.RecordHover : Theme.Record;
                Ui.Fill(g, rStop, 6 * S, sc);
                Color wc = stopOk ? Color.White : Color.FromArgb(102, 255, 255, 255);
                Icons.Draw(g, "stop", new RectangleF(rStop.X + 9 * S, rStop.Y + (rStop.Height - 20 * S) / 2f, 20 * S, 20 * S), wc, wc);
                Ui.Text(g, st == RecordingSession.State.Countdown ? L.T("Cancel", "Отмена") : L.T("Stop", "Стоп"), f, wc, rStop.X + 35 * S, cy);
            }

            using (SolidBrush sb = new SolidBrush(t.Separator))
                g.FillRectangle(sb, rSep);

            // delete
            bool delOk = StopEnabled;
            if (delOk && hover == Hit.Discard) Ui.Fill(g, rDiscard, 6 * S, pressed == Hit.Discard ? t.Pressed : t.Hover);
            Color dc = delOk ? t.Icon : Theme.Alpha(t.Icon, 0.35);
            Icons.Draw(g, "delete", IconBox(rDiscard), dc, dc);
        }

        private RectangleF IconBox(Rectangle r)
        {
            return new RectangleF(r.X + (r.Width - 20 * S) / 2f, r.Y + (r.Height - 20 * S) / 2f, 20 * S, 20 * S);
        }
    }
}

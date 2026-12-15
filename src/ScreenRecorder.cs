using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace HyperShot
{
    /// <summary>
    /// Records a screen rectangle into an H.264 MP4 file with the Media Foundation Sink Writer that ships
    /// with Windows 10/11 (mfplat.dll + mfreadwrite.dll). No SDK, NuGet or ffmpeg: COM objects are called
    /// through their vtables, slot numbers taken from mfobjects.h / mfreadwrite.h.
    /// Capture: GDI BitBlt of the live screen at a fixed frame rate, cursor drawn on top.
    /// </summary>
    internal sealed class ScreenRecorder
    {
        public readonly Rectangle Source;      // screen coordinates (physical pixels)
        public readonly string FilePath;
        public readonly int Fps;
        public readonly bool DrawCursor;
        public readonly bool SystemAudio;
        public readonly bool Microphone;
        /// <summary>Problems that did not stop the recording (e.g. no microphone). Read after Finished.</summary>
        public readonly List<string> Warnings = new List<string>();
        /// <summary>Video bitrate in Mbit/s; 0 = automatic (about 0.1 bit per pixel per frame, 1–40 Mbit/s). Set before Start.</summary>
        public int BitrateMbps;
        public int OutWidth { get; private set; }
        public int OutHeight { get; private set; }

        /// <summary>Raised on the recording thread when the file is closed (error = null) or recording failed.</summary>
        public event Action<ScreenRecorder, Exception> Finished;

        private Thread thread;
        private volatile bool stopRequested;
        private volatile bool cancelRequested;
        private readonly object clockLock = new object();
        private readonly Stopwatch clock = new Stopwatch();
        private long pausedTicks;      // Stopwatch ticks spent in pause
        private long pauseStart = -1;  // Stopwatch ticks when the current pause began, -1 = running
        private readonly ManualResetEvent done = new ManualResetEvent(false);

        public ScreenRecorder(Rectangle source, string filePath, int fps, bool drawCursor, bool systemAudio, bool microphone)
        {
            SystemAudio = systemAudio;
            Microphone = microphone;
            Source = source;
            FilePath = filePath;
            Fps = Math.Max(5, Math.Min(60, fps));
            DrawCursor = drawCursor;
        }

        public void Start()
        {
            thread = new Thread(Run);
            thread.Name = "HyperShot recorder";
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Priority = ThreadPriority.AboveNormal;
            thread.Start();
        }

        /// <summary>Finish the file and close it.</summary>
        public void Stop() { stopRequested = true; }

        /// <summary>Stop and delete the file.</summary>
        public void Cancel() { cancelRequested = true; stopRequested = true; }

        public bool WaitFinished(int ms) { return done.WaitOne(ms); }

        public bool Paused
        {
            get { lock (clockLock) return pauseStart >= 0; }
            set
            {
                lock (clockLock)
                {
                    if (value && pauseStart < 0) pauseStart = clock.ElapsedTicks;
                    else if (!value && pauseStart >= 0) { pausedTicks += clock.ElapsedTicks - pauseStart; pauseStart = -1; }
                }
            }
        }

        /// <summary>Length of the recorded video so far (pauses excluded).</summary>
        public TimeSpan Elapsed
        {
            get { return TimeSpan.FromTicks(RecordedTime()); }
        }

        /// <summary>Recorded time in 100 ns units.</summary>
        private long RecordedTime()
        {
            lock (clockLock)
            {
                long now = pauseStart >= 0 ? pauseStart : clock.ElapsedTicks;
                long t = now - pausedTicks;
                return (long)(t * (10000000.0 / Stopwatch.Frequency));
            }
        }

        // ------------------------------------------------------------------ worker

        private void Run()
        {
            Exception error = null;
            Capture cap = null;
            MfWriter writer = null;
            List<WasapiSource> sources = new List<WasapiSource>();
            bool comInit = false, mfInit = false, timer = false;
            try
            {
                comInit = Mf.CoInitializeEx(IntPtr.Zero, 0 /* COINIT_MULTITHREADED */) >= 0;
                try { Mf.Check(Mf.MFStartup(0x20070 /* MF_VERSION */, 1 /* MFSTARTUP_LITE */), "MFStartup"); }
                catch (DllNotFoundException) { throw new Exception(Mf.NoMediaFoundation); }
                catch (EntryPointNotFoundException) { throw new Exception(Mf.NoMediaFoundation); }
                mfInit = true;
                timer = Mf.timeBeginPeriod(1) == 0;

                // output size: even numbers (H.264 4:2:0), at most 4096x2304 (Microsoft H.264 encoder limit)
                int w = Source.Width, h = Source.Height;
                double scale = Math.Min(1.0, Math.Min(4096.0 / w, 2304.0 / h));
                int ow = Math.Max(2, (int)(w * scale) & ~1);
                int oh = Math.Max(2, (int)(h * scale) & ~1);
                OutWidth = ow;
                OutHeight = oh;
                Rectangle src = scale < 1.0 ? Source : new Rectangle(Source.X, Source.Y, ow, oh);

                cap = new Capture(src, ow, oh, DrawCursor);

                // sound: each source is optional, a failure only becomes a warning
                if (SystemAudio) OpenSource(sources, true);
                if (Microphone) OpenSource(sources, false);
                // The file always gets a sound track, silent when no sound is recorded: Telegram and some other apps
                // show an MP4 without sound as a GIF animation (looped, muted, no player controls).
                bool audio = true;
                try { writer = new MfWriter(FilePath, ow, oh, Fps, true, BitrateMbps); }
                catch (AudioSetupException ex)
                {
                    if (sources.Count > 0) Warnings.Add(L.T("AAC encoder (", "кодировщик AAC (") + ex.Message + ")");
                    foreach (WasapiSource ws in sources) ws.Dispose();
                    sources.Clear();
                    audio = false;
                }
                if (writer == null) writer = new MfWriter(FilePath, ow, oh, Fps, false, BitrateMbps);
                AudioMixer mixer = new AudioMixer(Math.Max(1, sources.Count), AudioLag, AudioLag * 3, AudioLag / 2);
                long audioWritten = 0;
                foreach (WasapiSource ws in sources) ws.Start();

                long frame = 10000000L / Fps;
                long next = 0;
                lock (clockLock) clock.Start();
                while (!stopRequested)
                {
                    if (audio) PumpAudio(sources, mixer, writer, ref audioWritten, false);
                    if (Paused) { Thread.Sleep(15); continue; }
                    long t = RecordedTime();
                    if (t < next)
                    {
                        int ms = (int)((next - t) / 10000);
                        Thread.Sleep(Math.Max(1, Math.Min(ms, 20)));
                        continue;
                    }
                    cap.Grab();
                    if (stopRequested) break;
                    writer.WriteFrame(cap.Bits, t, frame);
                    // if capture or encoding is slower than the frame rate, skip the missed slots
                    next = Math.Max(next + frame, t + frame / 2);
                }
                if (audio) PumpAudio(sources, mixer, writer, ref audioWritten, true);
                writer.Finish(); // writes the MP4 index (moov)
            }
            catch (Exception ex)
            {
                error = ex;
            }
            finally
            {
                foreach (WasapiSource ws in sources) ws.Dispose();
                if (writer != null) writer.Dispose();
                if (cap != null) cap.Dispose();
                if (timer) Mf.timeEndPeriod(1);
                if (mfInit) Mf.MFShutdown();
                if (comInit) Mf.CoUninitialize();
            }
            if (cancelRequested || error != null)
            {
                try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch (Exception) { }
            }
            done.Set();
            Action<ScreenRecorder, Exception> f = Finished;
            if (f != null) f(this, error);
        }

        public bool WasCancelled { get { return cancelRequested; } }

        private const int AudioLag = WasapiSource.Rate / 10; // audio is written 100 ms behind the clock to absorb packet jitter

        private void OpenSource(List<WasapiSource> list, bool loopback)
        {
            try { list.Add(new WasapiSource(loopback)); }
            catch (Exception ex) { Warnings.Add((loopback ? L.T("system sound", "системный звук") : L.T("microphone", "микрофон")) + " (" + ex.Message + ")"); }
        }

        private void PumpAudio(List<WasapiSource> sources, AudioMixer mixer, MfWriter writer, ref long written, bool final)
        {
            bool paused = Paused && !final;
            for (int i = 0; i < sources.Count; i++)
            {
                float[] f = sources[i].Read(paused);
                if (!paused) mixer.Push(i, f);
            }
            if (paused) return;
            long target = (long)(RecordedTime() * (WasapiSource.Rate / 10000000.0)) - (final ? 0 : AudioLag);
            long n = target - written;
            if (n < (final ? 1 : WasapiSource.Rate / 50)) return; // 20 ms chunks
            while (n > 0)
            {
                int chunk = (int)Math.Min(n, WasapiSource.Rate);
                byte[] pcm = mixer.Take(chunk, final);
                long t0 = written * 10000000L / WasapiSource.Rate;
                long t1 = (written + chunk) * 10000000L / WasapiSource.Rate;
                writer.WriteAudio(pcm, chunk, t0, t1 - t0);
                written += chunk;
                n -= chunk;
            }
        }

        private sealed class AudioSetupException : Exception
        {
            public AudioSetupException(string m) : base(m) { }
        }

        // ------------------------------------------------------------------ screen capture (GDI)

        private sealed class Capture : IDisposable
        {
            private readonly Rectangle src;
            private readonly int w, h;
            private readonly bool cursor;
            private readonly IntPtr screenDc, memDc, dib, oldBmp;
            public readonly IntPtr Bits;
            private readonly Dictionary<IntPtr, Point> hotspots = new Dictionary<IntPtr, Point>();

            public Capture(Rectangle src, int w, int h, bool cursor)
            {
                this.src = src;
                this.w = w;
                this.h = h;
                this.cursor = cursor;
                screenDc = Gdi.GetDC(IntPtr.Zero);
                memDc = Gdi.CreateCompatibleDC(screenDc);
                Gdi.BITMAPINFOHEADER bi = new Gdi.BITMAPINFOHEADER();
                bi.biSize = Marshal.SizeOf(typeof(Gdi.BITMAPINFOHEADER));
                bi.biWidth = w;
                bi.biHeight = -h; // top-down rows, the same order Media Foundation expects with a positive stride
                bi.biPlanes = 1;
                bi.biBitCount = 32;
                IntPtr bits;
                dib = Gdi.CreateDIBSection(screenDc, ref bi, 0, out bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero) throw new Exception("CreateDIBSection " + w + "x" + h + L.T(" failed", " не удался"));
                Bits = bits;
                oldBmp = Gdi.SelectObject(memDc, dib);
                if (src.Width != w || src.Height != h)
                {
                    Gdi.SetStretchBltMode(memDc, 4 /* HALFTONE */);
                    Gdi.SetBrushOrgEx(memDc, 0, 0, IntPtr.Zero);
                }
            }

            public void Grab()
            {
                if (src.Width == w && src.Height == h)
                    Gdi.BitBlt(memDc, 0, 0, w, h, screenDc, src.X, src.Y, 0x00CC0020 /* SRCCOPY */);
                else
                    Gdi.StretchBlt(memDc, 0, 0, w, h, screenDc, src.X, src.Y, src.Width, src.Height, 0x00CC0020);
                if (cursor) DrawCursor();
                Gdi.GdiFlush();
            }

            private void DrawCursor()
            {
                Gdi.CURSORINFO ci = new Gdi.CURSORINFO();
                ci.cbSize = Marshal.SizeOf(typeof(Gdi.CURSORINFO));
                if (!Gdi.GetCursorInfo(ref ci) || (ci.flags & 1 /* CURSOR_SHOWING */) == 0 || ci.hCursor == IntPtr.Zero) return;
                Point hs;
                if (!hotspots.TryGetValue(ci.hCursor, out hs))
                {
                    Gdi.ICONINFO ii;
                    hs = Point.Empty;
                    if (Gdi.GetIconInfo(ci.hCursor, out ii))
                    {
                        hs = new Point(ii.xHotspot, ii.yHotspot);
                        if (ii.hbmMask != IntPtr.Zero) Gdi.DeleteObject(ii.hbmMask);
                        if (ii.hbmColor != IntPtr.Zero) Gdi.DeleteObject(ii.hbmColor);
                    }
                    if (hotspots.Count > 64) hotspots.Clear();
                    hotspots[ci.hCursor] = hs;
                }
                double sx = (double)w / src.Width, sy = (double)h / src.Height;
                int x = (int)Math.Round((ci.x - src.X) * sx) - hs.X;
                int y = (int)Math.Round((ci.y - src.Y) * sy) - hs.Y;
                if (x > w || y > h || x < -128 || y < -128) return;
                Gdi.DrawIconEx(memDc, x, y, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3 /* DI_NORMAL */);
            }

            public void Dispose()
            {
                if (oldBmp != IntPtr.Zero) Gdi.SelectObject(memDc, oldBmp);
                if (dib != IntPtr.Zero) Gdi.DeleteObject(dib);
                if (memDc != IntPtr.Zero) Gdi.DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) Gdi.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        // ------------------------------------------------------------------ Media Foundation sink writer

        private sealed class MfWriter : IDisposable
        {
            private IntPtr writer;
            private readonly int stream;
            private readonly int audioStream = -1;
            private readonly int w, h;
            private readonly bool nv12;          // false = RGB32 in, converted by the sink writer itself
            private readonly int frameBytes;
            private byte[] bgra, yuv;
            private bool finished;

            public MfWriter(string path, int w, int h, int fps, bool audio, int mbps)
            {
                this.w = w;
                this.h = h;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (File.Exists(path)) File.Delete(path);

                IntPtr attrs;
                Mf.Check(Mf.MFCreateAttributes(out attrs, 2), "MFCreateAttributes");
                try
                {
                    // software H.264 encoder: no D3D device needed, works with any frame size
                    Mf.SetUINT32(attrs, Mf.MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, 0);
                    Mf.Check(Mf.MFCreateSinkWriterFromURL(path, IntPtr.Zero, attrs, out writer), "MFCreateSinkWriterFromURL");
                }
                finally { Mf.Release(attrs); }

                long bitrate = (long)(w * (double)h * fps * 0.10);
                bitrate = Math.Max(1000000, Math.Min(40000000, bitrate));
                if (mbps > 0) bitrate = Math.Min(100, mbps) * 1000000L;

                int hr = 0;
                int[] profiles = new int[] { 100 /* High */, 77 /* Main */, 0 /* encoder default */ };
                int idx = -1;
                foreach (int profile in profiles)
                {
                    IntPtr outType = Mf.VideoType(Mf.MFVideoFormat_H264, w, h, fps);
                    try
                    {
                        Mf.SetUINT32(outType, Mf.MF_MT_AVG_BITRATE, (int)bitrate);
                        if (profile != 0) Mf.SetUINT32(outType, Mf.MF_MT_MPEG2_PROFILE, profile);
                        hr = Mf.SinkWriter_AddStream(writer, outType, out idx);
                    }
                    finally { Mf.Release(outType); }
                    if (hr >= 0) break;
                }
                Mf.Check(hr, "AddStream (H.264 " + w + "x" + h + ")");
                stream = idx;

                // input: RGB32 straight from GDI; Windows 8+ inserts the colour converter itself.
                // If that is refused, convert to NV12 here.
                IntPtr inType = Mf.VideoType(Mf.MFVideoFormat_RGB32, w, h, fps);
                try
                {
                    Mf.SetUINT32(inType, Mf.MF_MT_DEFAULT_STRIDE, w * 4); // positive = top-down
                    hr = Mf.SinkWriter_SetInputMediaType(writer, stream, inType, IntPtr.Zero);
                }
                finally { Mf.Release(inType); }
                if (hr < 0)
                {
                    nv12 = true;
                    inType = Mf.VideoType(Mf.MFVideoFormat_NV12, w, h, fps);
                    try
                    {
                        Mf.SetUINT32(inType, Mf.MF_MT_DEFAULT_STRIDE, w);
                        Mf.SetUINT32(inType, Mf.MF_MT_YUV_MATRIX, 1 /* BT.709 */);
                        Mf.Check(Mf.SinkWriter_SetInputMediaType(writer, stream, inType, IntPtr.Zero), "SetInputMediaType (NV12)");
                    }
                    finally { Mf.Release(inType); }
                }
                frameBytes = nv12 ? w * h * 3 / 2 : w * h * 4;

                if (audio)
                {
                    // AAC 48 kHz stereo 192 kbit/s, fed with 16-bit PCM
                    try
                    {
                        IntPtr aout = Mf.AudioType(Mf.MFAudioFormat_AAC);
                        try
                        {
                            Mf.Check(Mf.SetUINT32(aout, Mf.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, 24000), "AAC bitrate");
                            Mf.Check(Mf.SinkWriter_AddStream(writer, aout, out audioStream), "AddStream (AAC)");
                        }
                        finally { Mf.Release(aout); }
                        IntPtr ain = Mf.AudioType(Mf.MFAudioFormat_PCM);
                        try
                        {
                            Mf.Check(Mf.SetUINT32(ain, Mf.MF_MT_AUDIO_BLOCK_ALIGNMENT, 4), "PCM block");
                            Mf.Check(Mf.SetUINT32(ain, Mf.MF_MT_AUDIO_AVG_BYTES_PER_SECOND, WasapiSource.Rate * 4), "PCM bytes");
                            Mf.Check(Mf.SinkWriter_SetInputMediaType(writer, audioStream, ain, IntPtr.Zero), "SetInputMediaType (PCM)");
                        }
                        finally { Mf.Release(ain); }
                    }
                    catch (Exception ex)
                    {
                        Dispose();
                        try { File.Delete(path); } catch (Exception) { }
                        throw new AudioSetupException(ex.Message);
                    }
                }
                Mf.Check(Mf.SinkWriter_NoArg(writer, 5 /* BeginWriting */), "BeginWriting");
            }

            public void WriteFrame(IntPtr bits, long time, long duration)
            {
                IntPtr buf = IntPtr.Zero, sample = IntPtr.Zero;
                try
                {
                    Mf.Check(Mf.MFCreateMemoryBuffer(frameBytes, out buf), "MFCreateMemoryBuffer");
                    IntPtr p;
                    int max, cur;
                    Mf.Check(Mf.Buffer_Lock(buf, out p, out max, out cur), "Lock");
                    try
                    {
                        if (!nv12) Mf.CopyMemory(p, bits, new UIntPtr((uint)frameBytes));
                        else
                        {
                            if (bgra == null) { bgra = new byte[w * h * 4]; yuv = new byte[frameBytes]; }
                            Marshal.Copy(bits, bgra, 0, bgra.Length);
                            BgraToNv12(bgra, yuv, w, h);
                            Marshal.Copy(yuv, 0, p, yuv.Length);
                        }
                    }
                    finally { Mf.Buffer_NoArg(buf, 4 /* Unlock */); }
                    Mf.Check(Mf.Buffer_SetCurrentLength(buf, frameBytes), "SetCurrentLength");
                    Mf.Check(Mf.MFCreateSample(out sample), "MFCreateSample");
                    Mf.Check(Mf.Sample_AddBuffer(sample, buf), "AddBuffer");
                    Mf.Check(Mf.Sample_SetLong(sample, 36 /* SetSampleTime */, time), "SetSampleTime");
                    Mf.Check(Mf.Sample_SetLong(sample, 38 /* SetSampleDuration */, duration), "SetSampleDuration");
                    Mf.Check(Mf.SinkWriter_WriteSample(writer, stream, sample), "WriteSample");
                }
                finally
                {
                    Mf.Release(sample);
                    Mf.Release(buf);
                }
            }

            public void WriteAudio(byte[] pcm, int frames, long time, long duration)
            {
                IntPtr buf = IntPtr.Zero, sample = IntPtr.Zero;
                try
                {
                    Mf.Check(Mf.MFCreateMemoryBuffer(pcm.Length, out buf), "MFCreateMemoryBuffer (audio)");
                    IntPtr p;
                    int max, cur;
                    Mf.Check(Mf.Buffer_Lock(buf, out p, out max, out cur), "Lock (audio)");
                    try { Marshal.Copy(pcm, 0, p, pcm.Length); }
                    finally { Mf.Buffer_NoArg(buf, 4 /* Unlock */); }
                    Mf.Check(Mf.Buffer_SetCurrentLength(buf, pcm.Length), "SetCurrentLength (audio)");
                    Mf.Check(Mf.MFCreateSample(out sample), "MFCreateSample (audio)");
                    Mf.Check(Mf.Sample_AddBuffer(sample, buf), "AddBuffer (audio)");
                    Mf.Check(Mf.Sample_SetLong(sample, 36 /* SetSampleTime */, time), "SetSampleTime (audio)");
                    Mf.Check(Mf.Sample_SetLong(sample, 38 /* SetSampleDuration */, duration), "SetSampleDuration (audio)");
                    Mf.Check(Mf.SinkWriter_WriteSample(writer, audioStream, sample), "WriteSample (audio)");
                }
                finally
                {
                    Mf.Release(sample);
                    Mf.Release(buf);
                }
            }

            public void Finish()
            {
                if (finished) return;
                finished = true;
                Mf.Check(Mf.SinkWriter_NoArg(writer, 11 /* Finalize */), "Finalize");
            }

            public void Dispose()
            {
                Mf.Release(writer);
                writer = IntPtr.Zero;
            }
        }

        /// <summary>BGRA (top-down) to NV12, BT.709 limited range.</summary>
        internal static void BgraToNv12(byte[] src, byte[] dst, int w, int h)
        {
            int uvBase = w * h;
            for (int y = 0; y < h; y++)
            {
                int si = y * w * 4, di = y * w;
                for (int x = 0; x < w; x++, si += 4)
                {
                    int b = src[si], g = src[si + 1], r = src[si + 2];
                    dst[di + x] = (byte)(((47 * r + 157 * g + 16 * b + 128) >> 8) + 16);
                }
            }
            for (int y = 0; y < h; y += 2)
            {
                int ui = uvBase + (y / 2) * w;
                for (int x = 0; x < w; x += 2)
                {
                    int s0 = (y * w + x) * 4, s1 = s0 + w * 4;
                    int b = src[s0] + src[s0 + 4] + src[s1] + src[s1 + 4];
                    int g = src[s0 + 1] + src[s0 + 5] + src[s1 + 1] + src[s1 + 5];
                    int r = src[s0 + 2] + src[s0 + 6] + src[s1 + 2] + src[s1 + 6];
                    // sums of 4 pixels: divide by 4 inside the shift
                    int u = ((-26 * r - 87 * g + 112 * b + 512) >> 10) + 128;
                    int v = ((112 * r - 102 * g - 10 * b + 512) >> 10) + 128;
                    dst[ui + x] = (byte)Math.Max(16, Math.Min(240, u));
                    dst[ui + x + 1] = (byte)Math.Max(16, Math.Min(240, v));
                }
            }
        }
    }

    /// <summary>Media Foundation entry points and raw vtable calls.</summary>
    internal static class Mf
    {
        public static string NoMediaFoundation
        {
            get { return L.T("This Windows has no Media Foundation (usually an N/KN edition). Install the Media Feature Pack: Settings → Apps → Optional features.", "В этой Windows нет Media Foundation (обычно это редакция N/KN). Установите «Пакет компонентов мультимедиа» (Media Feature Pack): Параметры → Приложения → Дополнительные компоненты."); }
        }

        public static readonly Guid MF_MT_MAJOR_TYPE = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
        public static readonly Guid MF_MT_SUBTYPE = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
        public static readonly Guid MF_MT_AVG_BITRATE = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
        public static readonly Guid MF_MT_INTERLACE_MODE = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
        public static readonly Guid MF_MT_FRAME_SIZE = new Guid("1652c33d-d6b2-4012-b834-72030849a37d");
        public static readonly Guid MF_MT_FRAME_RATE = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
        public static readonly Guid MF_MT_PIXEL_ASPECT_RATIO = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
        public static readonly Guid MF_MT_DEFAULT_STRIDE = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
        public static readonly Guid MF_MT_MPEG2_PROFILE = new Guid("ad76a80b-2d5c-4e0b-b375-64e520137036");
        public static readonly Guid MF_MT_YUV_MATRIX = new Guid("3e23d450-2c75-4d25-a00e-b91670d12327");
        public static readonly Guid MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS = new Guid("a634a91c-822b-41b9-a494-4de4643612b0");
        public static readonly Guid MFMediaType_Video = new Guid("73646976-0000-0010-8000-00aa00389b71");
        public static readonly Guid MFVideoFormat_H264 = new Guid("34363248-0000-0010-8000-00aa00389b71");
        public static readonly Guid MFVideoFormat_RGB32 = new Guid("00000016-0000-0010-8000-00aa00389b71");
        public static readonly Guid MFMediaType_Audio = new Guid("73647561-0000-0010-8000-00aa00389b71");
        public static readonly Guid MFAudioFormat_AAC = new Guid("00001610-0000-0010-8000-00aa00389b71");
        public static readonly Guid MFAudioFormat_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");
        public static readonly Guid MF_MT_AUDIO_NUM_CHANNELS = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a");
        public static readonly Guid MF_MT_AUDIO_SAMPLES_PER_SECOND = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
        public static readonly Guid MF_MT_AUDIO_AVG_BYTES_PER_SECOND = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731");
        public static readonly Guid MF_MT_AUDIO_BLOCK_ALIGNMENT = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d");
        public static readonly Guid MF_MT_AUDIO_BITS_PER_SAMPLE = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
        public static readonly Guid MFVideoFormat_NV12 = new Guid("3231564e-0000-0010-8000-00aa00389b71");

        [DllImport("ole32.dll")] public static extern int CoInitializeEx(IntPtr reserved, int coInit);
        [DllImport("ole32.dll")] public static extern void CoUninitialize();
        [DllImport("winmm.dll")] public static extern int timeBeginPeriod(int ms);
        [DllImport("winmm.dll")] public static extern int timeEndPeriod(int ms);
        [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] public static extern void CopyMemory(IntPtr dst, IntPtr src, UIntPtr count);

        [DllImport("mfplat.dll")] public static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] public static extern int MFShutdown();
        [DllImport("mfplat.dll")] public static extern int MFCreateAttributes(out IntPtr attributes, int initialSize);
        [DllImport("mfplat.dll")] public static extern int MFCreateMediaType(out IntPtr type);
        [DllImport("mfplat.dll")] public static extern int MFCreateSample(out IntPtr sample);
        [DllImport("mfplat.dll")] public static extern int MFCreateMemoryBuffer(int maxLength, out IntPtr buffer);
        [DllImport("mfreadwrite.dll")]
        public static extern int MFCreateSinkWriterFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, IntPtr byteStream, IntPtr attributes, out IntPtr sinkWriter);

        public static void Check(int hr, string what)
        {
            if (hr < 0) throw new Exception(what + L.T(": error 0x", ": ошибка 0x") + hr.ToString("X8"));
        }

        public static void Release(IntPtr unk)
        {
            if (unk != IntPtr.Zero) Marshal.Release(unk);
        }

        public static IntPtr VideoType(Guid subtype, int w, int h, int fps)
        {
            IntPtr t;
            Check(MFCreateMediaType(out t), "MFCreateMediaType");
            Guid video = MFMediaType_Video;
            Check(SetGUID(t, MF_MT_MAJOR_TYPE, video), "MF_MT_MAJOR_TYPE");
            Check(SetGUID(t, MF_MT_SUBTYPE, subtype), "MF_MT_SUBTYPE");
            Check(SetUINT32(t, MF_MT_INTERLACE_MODE, 2 /* progressive */), "MF_MT_INTERLACE_MODE");
            Check(SetUINT64(t, MF_MT_FRAME_SIZE, Pack(w, h)), "MF_MT_FRAME_SIZE");
            Check(SetUINT64(t, MF_MT_FRAME_RATE, Pack(fps, 1)), "MF_MT_FRAME_RATE");
            Check(SetUINT64(t, MF_MT_PIXEL_ASPECT_RATIO, Pack(1, 1)), "MF_MT_PIXEL_ASPECT_RATIO");
            return t;
        }

        /// <summary>Audio type: 48 kHz, stereo, 16 bits per sample.</summary>
        public static IntPtr AudioType(Guid subtype)
        {
            IntPtr t;
            Check(MFCreateMediaType(out t), "MFCreateMediaType");
            Check(SetGUID(t, MF_MT_MAJOR_TYPE, MFMediaType_Audio), "MF_MT_MAJOR_TYPE");
            Check(SetGUID(t, MF_MT_SUBTYPE, subtype), "MF_MT_SUBTYPE");
            Check(SetUINT32(t, MF_MT_AUDIO_BITS_PER_SAMPLE, 16), "MF_MT_AUDIO_BITS_PER_SAMPLE");
            Check(SetUINT32(t, MF_MT_AUDIO_SAMPLES_PER_SECOND, WasapiSource.Rate), "MF_MT_AUDIO_SAMPLES_PER_SECOND");
            Check(SetUINT32(t, MF_MT_AUDIO_NUM_CHANNELS, 2), "MF_MT_AUDIO_NUM_CHANNELS");
            return t;
        }

        private static long Pack(int hi, int lo)
        {
            return ((long)(uint)hi << 32) | (uint)lo;
        }

        // ---- vtable plumbing: slot numbers count IUnknown (0..2) first

        private static class FnCache<T>
        {
            public static readonly Dictionary<IntPtr, T> Map = new Dictionary<IntPtr, T>();
        }

        private static T Fn<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr vtbl = Marshal.ReadIntPtr(obj);
            IntPtr fp = Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size);
            Dictionary<IntPtr, T> map = FnCache<T>.Map;
            T d;
            lock (map)
            {
                if (!map.TryGetValue(fp, out d))
                {
                    d = (T)(object)Marshal.GetDelegateForFunctionPointer(fp, typeof(T));
                    map[fp] = d;
                }
            }
            return d;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetU32D(IntPtr self, ref Guid key, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetU64D(IntPtr self, ref Guid key, long value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetGuidD(IntPtr self, ref Guid key, ref Guid value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int AddStreamD(IntPtr self, IntPtr type, out int index);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetInputD(IntPtr self, int index, IntPtr type, IntPtr encodingParams);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int NoArgD(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int WriteSampleD(IntPtr self, int index, IntPtr sample);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int LockD(IntPtr self, out IntPtr buf, out int max, out int cur);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetIntD(IntPtr self, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int SetLongD(IntPtr self, long value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int PtrArgD(IntPtr self, IntPtr arg);

        // IMFAttributes: SetUINT32 = 21, SetUINT64 = 22, SetGUID = 24
        public static int SetUINT32(IntPtr attrs, Guid key, int value) { return Fn<SetU32D>(attrs, 21)(attrs, ref key, value); }
        public static int SetUINT64(IntPtr attrs, Guid key, long value) { return Fn<SetU64D>(attrs, 22)(attrs, ref key, value); }
        public static int SetGUID(IntPtr attrs, Guid key, Guid value) { return Fn<SetGuidD>(attrs, 24)(attrs, ref key, ref value); }

        // IMFSinkWriter: AddStream 3, SetInputMediaType 4, BeginWriting 5, WriteSample 6, Flush 10, Finalize 11
        public static int SinkWriter_AddStream(IntPtr w, IntPtr type, out int index) { return Fn<AddStreamD>(w, 3)(w, type, out index); }
        public static int SinkWriter_SetInputMediaType(IntPtr w, int index, IntPtr type, IntPtr p) { return Fn<SetInputD>(w, 4)(w, index, type, p); }
        public static int SinkWriter_WriteSample(IntPtr w, int index, IntPtr sample) { return Fn<WriteSampleD>(w, 6)(w, index, sample); }
        public static int SinkWriter_NoArg(IntPtr w, int slot) { return Fn<NoArgD>(w, slot)(w); }

        // IMFMediaBuffer: Lock 3, Unlock 4, SetCurrentLength 6
        public static int Buffer_Lock(IntPtr b, out IntPtr p, out int max, out int cur) { return Fn<LockD>(b, 3)(b, out p, out max, out cur); }
        public static int Buffer_NoArg(IntPtr b, int slot) { return Fn<NoArgD>(b, slot)(b); }
        public static int Buffer_SetCurrentLength(IntPtr b, int len) { return Fn<SetIntD>(b, 6)(b, len); }

        // IMFSample (after the 30 IMFAttributes methods): SetSampleTime 36, SetSampleDuration 38, AddBuffer 42
        public static int Sample_SetLong(IntPtr s, int slot, long v) { return Fn<SetLongD>(s, slot)(s, v); }
        public static int Sample_AddBuffer(IntPtr s, IntPtr buf) { return Fn<PtrArgD>(s, 42)(s, buf); }
    }

    internal static class Gdi
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ICONINFO
        {
            public bool fIcon;
            public int xHotspot;
            public int yHotspot;
            public IntPtr hbmMask;
            public IntPtr hbmColor;
        }

        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bmi, int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
        [DllImport("gdi32.dll")] public static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, int rop);
        [DllImport("gdi32.dll")] public static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] public static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr prev);
        [DllImport("gdi32.dll")] public static extern bool GdiFlush();
        [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO ci);
        [DllImport("user32.dll")] public static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);
        [DllImport("user32.dll")] public static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
        [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, int affinity);
    }
}

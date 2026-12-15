using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace HyperShot
{
    /// <summary>
    /// One WASAPI shared-mode capture stream: system sound (loopback of the default output device)
    /// or the default microphone. Polled from the recorder thread; returns stereo float frames at 48 kHz.
    /// COM is called through vtables (slots from mmdeviceapi.h / audioclient.h).
    /// </summary>
    internal sealed class WasapiSource : IDisposable
    {
        public const int Rate = 48000;

        public readonly string Name;
        private IntPtr enumerator, device, client, capture;
        private readonly int channels, srcRate, bits;
        private readonly bool isFloat;
        private readonly Resampler resampler;
        private bool started;

        private static readonly Guid CLSID_MMDeviceEnumerator = new Guid("bcde0395-e52f-467c-8e3d-c4579291692e");
        private static readonly Guid IID_IMMDeviceEnumerator = new Guid("a95664d2-9614-4f35-a746-de8db63617e6");
        private static readonly Guid IID_IAudioClient = new Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2");
        private static readonly Guid IID_IAudioCaptureClient = new Guid("c8adbd64-e71e-48a0-a4de-185c395cd317");
        private static readonly Guid SUBTYPE_FLOAT = new Guid("00000003-0000-0010-8000-00aa00389b71");
        private static readonly Guid SUBTYPE_PCM = new Guid("00000001-0000-0010-8000-00aa00389b71");

        /// <param name="loopback">true = what the speakers play, false = default microphone</param>
        public WasapiSource(bool loopback)
        {
            Name = loopback ? L.T("system sound", "системный звук") : L.T("microphone", "микрофон");
            IntPtr fmt = IntPtr.Zero;
            try
            {
                Guid clsid = CLSID_MMDeviceEnumerator, iid = IID_IMMDeviceEnumerator;
                Check(CoCreateInstance(ref clsid, IntPtr.Zero, 0x17 /* CLSCTX_ALL */, ref iid, out enumerator), "MMDeviceEnumerator");
                int hr = Fn<GetDefaultD>(enumerator, 4)(enumerator, loopback ? 0 /* eRender */ : 1 /* eCapture */, 0 /* eConsole */, out device);
                if (hr == unchecked((int)0x80070490)) throw new Exception(loopback ? L.T("no audio output device", "нет устройства вывода звука") : L.T("no microphone found", "микрофон не найден"));
                Check(hr, "GetDefaultAudioEndpoint");
                Guid iac = IID_IAudioClient;
                Check(Fn<ActivateD>(device, 3)(device, ref iac, 0x17, IntPtr.Zero, out client), "Activate");
                Check(Fn<OutPtrD>(client, 8)(client, out fmt), "GetMixFormat");

                // WAVEFORMATEX / WAVEFORMATEXTENSIBLE
                int tag = (ushort)Marshal.ReadInt16(fmt, 0);
                channels = (ushort)Marshal.ReadInt16(fmt, 2);
                srcRate = Marshal.ReadInt32(fmt, 4);
                bits = (ushort)Marshal.ReadInt16(fmt, 14);
                if (tag == 0xFFFE)
                {
                    byte[] g = new byte[16];
                    Marshal.Copy(new IntPtr(fmt.ToInt64() + 24), g, 0, 16);
                    Guid sub = new Guid(g);
                    if (sub == SUBTYPE_FLOAT) isFloat = true;
                    else if (sub != SUBTYPE_PCM) throw new Exception(L.T("unknown audio format", "неизвестный формат звука"));
                }
                else if (tag == 3) isFloat = true;
                else if (tag != 1) throw new Exception(L.T("unknown audio format ", "неизвестный формат звука ") + tag);
                if (channels < 1 || srcRate < 8000 || (isFloat && bits != 32) || (!isFloat && bits != 16 && bits != 24 && bits != 32))
                    throw new Exception(L.T("audio format ", "формат звука ") + channels + "×" + srcRate + "×" + bits + L.T(" is not supported", " не поддерживается"));

                Check(Fn<InitializeD>(client, 3)(client, 0 /* shared */, loopback ? 0x00020000 /* LOOPBACK */ : 0,
                    10000000 /* 1 s buffer */, 0, fmt, IntPtr.Zero), "IAudioClient.Initialize");
                Guid icc = IID_IAudioCaptureClient;
                Check(Fn<GetServiceD>(client, 14)(client, ref icc, out capture), "GetService");
                resampler = new Resampler(srcRate);
            }
            catch
            {
                if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt);
                fmt = IntPtr.Zero;
                Dispose();
                throw;
            }
            finally
            {
                if (fmt != IntPtr.Zero) Marshal.FreeCoTaskMem(fmt);
            }
        }

        public void Start()
        {
            Check(Fn<NoArgD>(client, 10)(client), "IAudioClient.Start");
            started = true;
        }

        /// <summary>Reads everything that is waiting. Returns stereo frames (L,R interleaved) at 48 kHz, or null.
        /// discard = true just empties the device buffer (pause).</summary>
        public float[] Read(bool discard)
        {
            List<float> outFrames = null;
            for (int guard = 0; guard < 200; guard++)
            {
                int packet;
                if (Fn<OutIntD>(capture, 5)(capture, out packet) < 0 || packet <= 0) break;
                IntPtr data;
                int frames, flags;
                long devPos, qpc;
                int hr = Fn<GetBufferD>(capture, 3)(capture, out data, out frames, out flags, out devPos, out qpc);
                if (hr < 0) break;
                if (hr == 0x08890001 /* AUDCLNT_S_BUFFER_EMPTY */ || frames == 0) { Fn<IntArgD>(capture, 4)(capture, frames); break; }
                if (!discard)
                {
                    float[] stereo = ToStereo(data, frames, (flags & 0x2) != 0 /* SILENT */);
                    float[] res = resampler.Process(stereo);
                    if (outFrames == null) outFrames = new List<float>(res.Length * 2);
                    outFrames.AddRange(res);
                }
                Fn<IntArgD>(capture, 4)(capture, frames);
            }
            return outFrames == null ? null : outFrames.ToArray();
        }

        private float[] ToStereo(IntPtr data, int frames, bool silent)
        {
            float[] st = new float[frames * 2];
            if (silent) return st;
            int bytesPerSample = bits / 8;
            int n = frames * channels;
            if (isFloat)
            {
                float[] raw = new float[n];
                Marshal.Copy(data, raw, 0, n);
                for (int i = 0; i < frames; i++)
                {
                    float l = raw[i * channels], r = channels > 1 ? raw[i * channels + 1] : l;
                    st[i * 2] = l;
                    st[i * 2 + 1] = r;
                }
            }
            else
            {
                byte[] raw = new byte[n * bytesPerSample];
                Marshal.Copy(data, raw, 0, raw.Length);
                for (int i = 0; i < frames; i++)
                {
                    float l = PcmSample(raw, (i * channels) * bytesPerSample, bytesPerSample);
                    float r = channels > 1 ? PcmSample(raw, (i * channels + 1) * bytesPerSample, bytesPerSample) : l;
                    st[i * 2] = l;
                    st[i * 2 + 1] = r;
                }
            }
            return st;
        }

        internal static float PcmSample(byte[] b, int o, int bytes)
        {
            if (bytes == 2) return (short)(b[o] | (b[o + 1] << 8)) / 32768f;
            if (bytes == 3) return ((b[o] << 8 | b[o + 1] << 16 | b[o + 2] << 24) >> 8) / 8388608f;
            return (b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24)) / 2147483648f;
        }

        public void Dispose()
        {
            if (started && client != IntPtr.Zero) { try { Fn<NoArgD>(client, 11)(client); } catch (Exception) { } started = false; }
            Mf.Release(capture); capture = IntPtr.Zero;
            Mf.Release(client); client = IntPtr.Zero;
            Mf.Release(device); device = IntPtr.Zero;
            Mf.Release(enumerator); enumerator = IntPtr.Zero;
        }

        private static void Check(int hr, string what)
        {
            if (hr < 0) throw new Exception(what + L.T(": error 0x", ": ошибка 0x") + hr.ToString("X8"));
        }

        // ---- vtable plumbing

        private static class FnCache<T>
        {
            public static readonly Dictionary<IntPtr, T> Map = new Dictionary<IntPtr, T>();
        }

        private static T Fn<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr fp = Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size);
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

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, int ctx, ref Guid iid, out IntPtr obj);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetDefaultD(IntPtr self, int flow, int role, out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ActivateD(IntPtr self, ref Guid iid, int ctx, IntPtr p, out IntPtr obj);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OutPtrD(IntPtr self, out IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int InitializeD(IntPtr self, int share, int flags, long buffer, long period, IntPtr fmt, IntPtr session);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetServiceD(IntPtr self, ref Guid iid, out IntPtr obj);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int NoArgD(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int OutIntD(IntPtr self, out int v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int IntArgD(IntPtr self, int v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int GetBufferD(IntPtr self, out IntPtr data, out int frames, out int flags, out long devPos, out long qpcPos);
    }

    /// <summary>Linear-interpolation resampler for stereo float frames to 48 kHz; keeps state between packets.</summary>
    internal sealed class Resampler
    {
        private readonly double step;   // source frames per output frame
        private double pos;             // position of the next output frame, relative to prevL/prevR (index -1 = prev)
        private float prevL, prevR;
        private bool havePrev;

        public Resampler(int srcRate)
        {
            step = srcRate / (double)WasapiSource.Rate;
        }

        public float[] Process(float[] st)
        {
            int n = st.Length / 2;
            if (Math.Abs(step - 1.0) < 1e-9) return st;
            if (n == 0) return st;
            List<float> o = new List<float>((int)(n / step) * 2 + 4);
            if (!havePrev) { prevL = st[0]; prevR = st[1]; havePrev = true; pos = 0; }
            // virtual input: index -1 = prev, 0..n-1 = st
            while (pos < n - 1 + 1e-9)
            {
                int i0 = (int)Math.Floor(pos);
                double f = pos - i0;
                float l0, r0, l1, r1;
                if (i0 < 0) { l0 = prevL; r0 = prevR; } else { l0 = st[i0 * 2]; r0 = st[i0 * 2 + 1]; }
                int i1 = i0 + 1;
                if (i1 > n - 1) i1 = n - 1;
                l1 = st[i1 * 2]; r1 = st[i1 * 2 + 1];
                o.Add((float)(l0 + (l1 - l0) * f));
                o.Add((float)(r0 + (r1 - r0) * f));
                pos += step;
            }
            prevL = st[(n - 1) * 2];
            prevR = st[(n - 1) * 2 + 1];
            pos -= n; // last input frame becomes index -1
            return o.ToArray();
        }
    }

    /// <summary>
    /// Keeps the audio timeline locked to the video clock: each source has a queue; Take(n) returns exactly n mixed
    /// frames, filling gaps with silence (loopback sends nothing while nothing plays) and dropping backlog.
    /// </summary>
    internal sealed class AudioMixer
    {
        private readonly List<float>[] queues;
        private readonly bool[] starving;
        private readonly int keep, maxBacklog, prime;

        /// <param name="keepFrames">backlog kept after trimming a source that runs ahead</param>
        /// <param name="maxBacklogFrames">backlog above which a source is trimmed</param>
        /// <param name="primeFrames">after running dry, a source restarts only once this much is queued (avoids crackle)</param>
        public AudioMixer(int sources, int keepFrames, int maxBacklogFrames, int primeFrames)
        {
            queues = new List<float>[sources];
            starving = new bool[sources];
            for (int i = 0; i < sources; i++) { queues[i] = new List<float>(); starving[i] = true; }
            keep = keepFrames;
            maxBacklog = maxBacklogFrames;
            prime = primeFrames;
        }

        public void Push(int source, float[] stereo)
        {
            if (stereo != null) queues[source].AddRange(stereo);
        }

        public void Clear()
        {
            for (int i = 0; i < queues.Length; i++) { queues[i].Clear(); starving[i] = true; }
        }

        /// <summary>Exactly n stereo frames of mixed audio as 16-bit PCM bytes.</summary>
        public byte[] Take(int n, bool flush)
        {
            float[] mix = new float[n * 2];
            for (int k = 0; k < queues.Length; k++)
            {
                List<float> q = queues[k];
                int have = q.Count / 2;
                if (starving[k] && have < prime && !flush) continue; // silence until enough is buffered
                starving[k] = false;
                // a source that runs ahead (clock drift, start-up burst) is trimmed from the front
                if (have > n + maxBacklog)
                {
                    int drop = have - n - keep;
                    q.RemoveRange(0, drop * 2);
                    have -= drop;
                }
                int take = Math.Min(have, n);
                for (int i = 0; i < take * 2; i++) mix[i] += q[i];
                q.RemoveRange(0, take * 2);
                if (take < n) starving[k] = true;
            }
            byte[] pcm = new byte[n * 4];
            for (int i = 0; i < mix.Length; i++)
            {
                float v = mix[i];
                if (v > 1f) v = 1f; else if (v < -1f) v = -1f;
                short s = (short)Math.Round(v * 32767f);
                pcm[i * 2] = (byte)s;
                pcm[i * 2 + 1] = (byte)(s >> 8);
            }
            return pcm;
        }
    }
}

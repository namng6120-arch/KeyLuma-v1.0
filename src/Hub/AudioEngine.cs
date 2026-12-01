using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace AulaRgbStudio
{
    public enum AudioVisualMode
    {
        Spectrum,
        Mirror,
        Ripple,
        Pulse
    }

    public class AudioSettings
    {
        public AudioVisualMode Mode { get; set; }
        public float Gain { get; set; }         // 0.2 .. 4.0
        public float Smoothness { get; set; }   // 1 .. 10
        public float Brightness { get; set; }   // 0.0 .. 1.0
        public bool Colorful { get; set; }
        public List<RgbColor> Colors { get; set; }

        public AudioSettings()
        {
            Mode = AudioVisualMode.Spectrum;
            Gain = 1.4f;
            Smoothness = 4.0f;
            Brightness = 1.0f;
            Colorful = true;
            Colors = new List<RgbColor>
            {
                new RgbColor(255, 20, 147),
                new RgbColor(255, 0, 0),
                new RgbColor(255, 110, 0)
            };
        }
    }

    /// <summary>
    /// Pure C# Windows WASAPI Loopback audio capture + Radix-2 FFT (no external DLLs).
    /// Captures whatever PC audio is playing (music, games, browser) without needing a microphone.
    /// </summary>
    public sealed class WasapiLoopbackEngine : IDisposable
    {
        private const int FFT_SIZE = 512;
        private const int BANDS = 16;

        private Thread _thread;
        private volatile bool _running;
        private readonly object _lock = new object();
        private readonly float[] _bands = new float[BANDS];
        private readonly float[] _smoothed = new float[BANDS];
        private float _bassLevel;
        private float _overallLevel;
        private float _ripplePhase;
        private volatile string _deviceName = "Default Output (WASAPI Loopback)";
        private volatile string _status = "Idle";

        public string DeviceName { get { return _deviceName; } }
        public string Status { get { return _status; } }
        public bool IsRunning { get { return _running; } }

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(CaptureLoop) { IsBackground = true, Name = "WasapiLoopbackThread" };
            _thread.SetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        public void Stop()
        {
            _running = false;
            if (_thread != null)
            {
                try { _thread.Join(500); } catch { }
                _thread = null;
            }
            lock (_lock)
            {
                Array.Clear(_bands, 0, _bands.Length);
                Array.Clear(_smoothed, 0, _smoothed.Length);
                _bassLevel = 0;
                _overallLevel = 0;
            }
            _status = "Stopped";
        }

        public void GetSpectrum(float[] dest16, out float bass, out float overall)
        {
            lock (_lock)
            {
                int len = Math.Min(dest16.Length, BANDS);
                Array.Copy(_smoothed, dest16, len);
                bass = _bassLevel;
                overall = _overallLevel;
            }
        }

        public void RenderAudioFrame(KeyboardModel model, AudioSettings cfg, RenderSettings globalCfg, RgbColor[] previewOut, RgbColor[] hwOut)
        {
            float[] spec = new float[BANDS];
            float bass, overall;
            GetSpectrum(spec, out bass, out overall);

            float gain = Math.Max(0.2f, cfg.Gain);
            float alpha = 1f / Math.Max(1f, cfg.Smoothness * 0.65f);
            lock (_lock)
            {
                for (int i = 0; i < BANDS; i++)
                {
                    float target = Math.Max(0f, Math.Min(1f, _bands[i] * gain));
                    _smoothed[i] = _smoothed[i] + (target - _smoothed[i]) * alpha;
                    spec[i] = _smoothed[i];
                }
                bass = Math.Max(0f, Math.Min(1f, (spec[0] + spec[1] + spec[2]) / 2.4f));
                float sum = 0;
                for (int i = 0; i < BANDS; i++) sum += spec[i];
                overall = Math.Max(0f, Math.Min(1f, sum / (BANDS * 0.65f)));
                _bassLevel = bass;
                _overallLevel = overall;
                _ripplePhase = (_ripplePhase + 0.045f + bass * 0.14f) % 100f;
            }

            float bw = Math.Max(1f, model.MaxX - model.MinX);
            float bh = Math.Max(1f, model.MaxY - model.MinY);
            float br = Math.Max(0f, Math.Min(1f, cfg.Brightness * globalCfg.Brightness));

            for (int i = 0; i < model.Keys.Count; i++)
            {
                var k = model.Keys[i];
                float cx = ((k.X + k.W * 0.5f) - model.MinX) / bw;
                float cy = ((k.Y + k.H * 0.5f) - model.MinY) / bh;
                float fromBottom = 1f - cy; // 0 at bottom row, 1 at top row

                RgbColor col = RgbColor.Black;

                if (cfg.Mode == AudioVisualMode.Spectrum)
                {
                    int bIdx = Math.Max(0, Math.Min(BANDS - 1, (int)(cx * BANDS)));
                    float level = spec[bIdx];
                    if (level > fromBottom * 0.92f)
                    {
                        float intensity = Math.Min(1f, (level - fromBottom * 0.65f) * 2.2f);
                        RgbColor baseCol = PickAudioColor(cfg, cx, fromBottom);
                        col = Scale(baseCol, Math.Max(0.2f, intensity) * br);
                    }
                    else
                    {
                        // Subtle floor glow
                        RgbColor baseCol = PickAudioColor(cfg, cx, fromBottom);
                        col = Scale(baseCol, 0.04f * br);
                    }
                }
                else if (cfg.Mode == AudioVisualMode.Mirror)
                {
                    float distFromCenter = Math.Abs(cx - 0.5f) * 2f; // 0 at center, 1 at edges
                    int bIdx = Math.Max(0, Math.Min(BANDS - 1, (int)(distFromCenter * (BANDS - 1))));
                    float level = spec[bIdx];
                    if (level > fromBottom * 0.90f)
                    {
                        RgbColor baseCol = PickAudioColor(cfg, distFromCenter, fromBottom);
                        col = Scale(baseCol, Math.Min(1f, level + 0.25f) * br);
                    }
                    else
                    {
                        col = Scale(PickAudioColor(cfg, distFromCenter, fromBottom), 0.04f * br);
                    }
                }
                else if (cfg.Mode == AudioVisualMode.Ripple)
                {
                    float dx = (cx - 0.5f) * 1.6f;
                    float dy = (cy - 0.5f);
                    float dist = (float)Math.Sqrt(dx * dx + dy * dy);
                    float wave = (float)(0.5 + 0.5 * Math.Sin((dist * 7.5f - _ripplePhase * 2.4f) * Math.PI));
                    float energy = Math.Max(0.05f, Math.Min(1f, (bass * 0.7f + overall * 0.5f) * (0.35f + 0.65f * wave)));
                    RgbColor baseCol = PickAudioColor(cfg, (dist + _ripplePhase * 0.15f) % 1f, energy);
                    col = Scale(baseCol, energy * br);
                }
                else // Pulse
                {
                    float energy = Math.Max(0.04f, Math.Min(1f, bass * 0.85f + overall * 0.35f));
                    RgbColor baseCol = PickAudioColor(cfg, (cx * 0.5f + _ripplePhase * 0.08f) % 1f, energy);
                    col = Scale(baseCol, energy * br);
                }

                previewOut[i] = col;
                hwOut[i] = RgbEngine.ApplyCalibration(col, globalCfg.CalibR, globalCfg.CalibG, globalCfg.CalibB);
            }
        }

        private static RgbColor PickAudioColor(AudioSettings cfg, float pos, float energy)
        {
            if (cfg.Colorful)
            {
                float hue = ((pos * 300f) + energy * 40f) % 360f;
                return RgbEngine.HsvToRgb(hue, 1f, 1f);
            }
            return RgbEngine.SamplePalette(cfg.Colors, pos);
        }

        private static RgbColor Scale(RgbColor c, float s)
        {
            s = Math.Max(0f, Math.Min(1f, s));
            return new RgbColor((byte)(c.R * s), (byte)(c.G * s), (byte)(c.B * s));
        }

        // ===== WASAPI COM INTEROP (LOOPBACK CAPTURE) =====

        private void CaptureLoop()
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioClient audioClient = null;
            IAudioCaptureClient captureClient = null;
            IntPtr mixFormatPtr = IntPtr.Zero;

            try
            {
                _status = "Step 1: Creating MMDeviceEnumerator";
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                _status = "Step 2: GetDefaultAudioEndpoint";
                int hr = enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out device);
                if (hr != 0 || device == null)
                {
                    _status = "No default audio output found (0x" + hr.ToString("X") + ")";
                    return;
                }

                _status = "Step 3: Activate IAudioClient";
                Guid iidAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
                object acObj;
                hr = device.Activate(ref iidAudioClient, 23 /* CLSCTX_ALL */, IntPtr.Zero, out acObj);
                if (hr != 0 || acObj == null)
                {
                    _status = "WASAPI Activate failed (0x" + hr.ToString("X") + ")";
                    return;
                }
                audioClient = (IAudioClient)acObj;

                _status = "Step 4: GetMixFormat";
                hr = audioClient.GetMixFormat(out mixFormatPtr);
                if (hr != 0 || mixFormatPtr == IntPtr.Zero)
                {
                    _status = "WASAPI GetMixFormat failed (0x" + hr.ToString("X") + ")";
                    return;
                }

                var wfx = (WAVEFORMATEX)Marshal.PtrToStructure(mixFormatPtr, typeof(WAVEFORMATEX));
                int channels = Math.Max(1, (int)wfx.nChannels);
                int bits = wfx.wBitsPerSample;
                bool isFloat = (wfx.wFormatTag == 3) || (wfx.wFormatTag == 0xFFFE && bits == 32);
                int blockAlign = Math.Max(1, (int)wfx.nBlockAlign);
                _deviceName = string.Format("System Audio ({0} Hz, {1}ch)", wfx.nSamplesPerSec, channels);

                // AUDCLNT_SHAREMODE_SHARED = 0, AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000
                _status = "Step 5: Initialize Loopback";
                long bufferDuration = 1000000; // 100 ms in 100-ns units
                hr = audioClient.Initialize(0, 0x00020000, bufferDuration, 0, mixFormatPtr, IntPtr.Zero);
                if (hr != 0)
                {
                    _status = "WASAPI Init failed (0x" + hr.ToString("X") + ")";
                    return;
                }

                _status = "Step 6: GetService CaptureClient";
                Guid iidCapture = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
                object capObj;
                hr = audioClient.GetService(ref iidCapture, out capObj);
                if (hr != 0 || capObj == null)
                {
                    _status = "WASAPI CaptureClient failed (0x" + hr.ToString("X") + ")";
                    return;
                }
                captureClient = (IAudioCaptureClient)capObj;

                _status = "Step 7: Start";
                hr = audioClient.Start();
                if (hr != 0)
                {
                    _status = "WASAPI Start failed (0x" + hr.ToString("X") + ")";
                    return;
                }

                _status = "Listening (" + _deviceName + ")";

                float[] ring = new float[FFT_SIZE];
                int ringPos = 0;
                double[] real = new double[FFT_SIZE];
                double[] imag = new double[FFT_SIZE];
                double[] window = new double[FFT_SIZE];
                for (int i = 0; i < FFT_SIZE; i++)
                    window[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (FFT_SIZE - 1)));

                while (_running)
                {
                    uint packetLen = 0;
                    captureClient.GetNextPacketSize(out packetLen);
                    bool gotData = false;

                    while (packetLen > 0 && _running)
                    {
                        IntPtr dataPtr;
                        uint framesAvailable;
                        uint flags;
                        ulong devPos, qpcPos;
                        int ghr = captureClient.GetBuffer(out dataPtr, out framesAvailable, out flags, out devPos, out qpcPos);
                        if (ghr != 0) break;

                        bool silent = (flags & 0x2) != 0; // AUDCLNT_BUFFERFLAGS_SILENT
                        int totalBytes = (int)(framesAvailable * blockAlign);
                        if (!silent && dataPtr != IntPtr.Zero && totalBytes > 0)
                        {
                            byte[] raw = new byte[totalBytes];
                            Marshal.Copy(dataPtr, raw, 0, totalBytes);
                            for (int f = 0; f < framesAvailable; f++)
                            {
                                float mono = 0f;
                                int fOff = f * blockAlign;
                                if (isFloat && fOff + 4 <= raw.Length)
                                {
                                    for (int c = 0; c < channels && fOff + c * 4 + 4 <= raw.Length; c++)
                                        mono += BitConverter.ToSingle(raw, fOff + c * 4);
                                    mono /= channels;
                                }
                                else if (bits == 16 && fOff + 2 <= raw.Length)
                                {
                                    for (int c = 0; c < channels && fOff + c * 2 + 2 <= raw.Length; c++)
                                        mono += BitConverter.ToInt16(raw, fOff + c * 2) / 32768f;
                                    mono /= channels;
                                }
                                ring[ringPos] = mono;
                                ringPos = (ringPos + 1) & (FFT_SIZE - 1);
                            }
                            gotData = true;
                        }
                        else if (silent)
                        {
                            for (int f = 0; f < Math.Min((int)framesAvailable, FFT_SIZE); f++)
                            {
                                ring[ringPos] = 0f;
                                ringPos = (ringPos + 1) & (FFT_SIZE - 1);
                            }
                            gotData = true;
                        }

                        captureClient.ReleaseBuffer(framesAvailable);
                        captureClient.GetNextPacketSize(out packetLen);
                    }

                    if (gotData)
                    {
                        for (int i = 0; i < FFT_SIZE; i++)
                        {
                            real[i] = ring[(ringPos + i) & (FFT_SIZE - 1)] * window[i];
                            imag[i] = 0.0;
                        }
                        FftInPlace(real, imag);

                        // Map bins 1..255 logarithmically into 16 perceptual frequency bands
                        float[] tmpBands = new float[BANDS];
                        int half = FFT_SIZE / 2;
                        for (int b = 0; b < BANDS; b++)
                        {
                            int lo = (int)Math.Floor(Math.Pow(half, (double)b / BANDS));
                            int hi = (int)Math.Ceiling(Math.Pow(half, (double)(b + 1) / BANDS));
                            lo = Math.Max(1, Math.Min(half - 1, lo));
                            hi = Math.Max(lo + 1, Math.Min(half, hi));
                            double peak = 0;
                            for (int k = lo; k < hi; k++)
                            {
                                double mag = Math.Sqrt(real[k] * real[k] + imag[k] * imag[k]) / (FFT_SIZE * 0.25);
                                if (mag > peak) peak = mag;
                            }
                            // Mild treble compensation + perceptual log curve
                            double boost = 1.0 + b * 0.14;
                            double val = Math.Log10(1.0 + peak * boost * 18.0) / 1.15;
                            tmpBands[b] = (float)Math.Max(0.0, Math.Min(1.0, val));
                        }

                        lock (_lock)
                        {
                            Array.Copy(tmpBands, _bands, BANDS);
                        }
                    }
                    else
                    {
                        // Gentle decay when no audio packets arrive (system silent)
                        lock (_lock)
                        {
                            for (int i = 0; i < BANDS; i++) _bands[i] *= 0.82f;
                        }
                    }

                    Thread.Sleep(15);
                }

                audioClient.Stop();
            }
            catch (Exception ex)
            {
                _status = "Audio error: " + ex.Message;
            }
            finally
            {
                if (mixFormatPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(mixFormatPtr);
                if (captureClient != null) Marshal.ReleaseComObject(captureClient);
                if (audioClient != null) Marshal.ReleaseComObject(audioClient);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }

        private static void FftInPlace(double[] re, double[] im)
        {
            int n = re.Length;
            int j = 0;
            for (int i = 0; i < n; i++)
            {
                if (i < j)
                {
                    double tr = re[i]; re[i] = re[j]; re[j] = tr;
                    double ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
                int m = n >> 1;
                while (m >= 1 && j >= m) { j -= m; m >>= 1; }
                j += m;
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len;
                double wlenR = Math.Cos(ang);
                double wlenI = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double wr = 1.0, wi = 0.0;
                    int half = len >> 1;
                    for (int k = 0; k < half; k++)
                    {
                        int u = i + k;
                        int v = u + half;
                        double vr = re[v] * wr - im[v] * wi;
                        double vi = re[v] * wi + im[v] * wr;
                        re[v] = re[u] - vr;
                        im[v] = im[u] - vi;
                        re[u] += vr;
                        im[u] += vi;
                        double nextWr = wr * wlenR - wi * wlenI;
                        wi = wr * wlenI + wi * wlenR;
                        wr = nextWr;
                    }
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioClient
        {
            [PreserveSig] int Initialize(int shareMode, int streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr audioSessionGuid);
            [PreserveSig] int GetBufferSize(out uint pNumBufferFrames);
            [PreserveSig] int GetStreamLatency(out long phnsLatency);
            [PreserveSig] int GetCurrentPadding(out uint pNumPaddingFrames);
            [PreserveSig] int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
            [PreserveSig] int GetMixFormat(out IntPtr ppDeviceFormat);
            [PreserveSig] int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr eventHandle);
            [PreserveSig] int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
            [PreserveSig] int ReleaseBuffer(uint numFramesRead);
            [PreserveSig] int GetNextPacketSize(out uint pNumFramesInNextPacket);
        }
    }
}

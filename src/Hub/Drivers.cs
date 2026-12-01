using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace AulaRgbStudio
{
    public class DiscoveredDevice
    {
        public KeyboardModel Model { get; set; }
        public KeyboardProtocol EffectiveProtocol { get; set; }
        public ConnectionLink Link { get; set; }
        public string DisplayName { get; set; }
        public string Detail { get; set; }
        public HidDeviceInfo PrimaryHid { get; set; }
        public List<HidDeviceInfo> AllMatchingHids { get; set; }

        public override string ToString()
        {
            return DisplayName;
        }
    }

    public interface IKeyboardDriver : IDisposable
    {
        KeyboardModel Model { get; }
        ConnectionLink Link { get; }
        KeyboardProtocol Protocol { get; }
        string StatusText { get; }
        int RecommendedMaxFps { get; }
        int MinFrameIntervalMs { get; }
        bool SupportsLiveStreaming { get; }
        bool SupportsScreenUpload { get; }
        bool SupportsClockSync { get; }
        bool SupportsSideBar { get; }
        bool TurboWireless { get; set; }

        bool SendLiveFrame(RgbColor[] keyColors, bool forceSend = false);
        bool ApplyStaticPerKey(RgbColor[] keyColors, int brightness);
        bool SetBuiltInMode(int mode, RgbColor color, bool colorful, int brightness, int speed, int direction);
        bool SetSideBar(int mode);
        bool SyncClock(int slot = 1);
        int? ReadBattery();
        bool UploadScreenFrames(List<ScreenFrameData> frames, int slot, Action<int, int> onProgress);
        void ResetStreamState();
    }

    public class ScreenFrameData
    {
        public byte[] Rgb565Le { get; set; }
        public int DelayMs { get; set; }
    }

    // =========================================================================
    // AULA04 DRIVER: S75 Pro, Nova 75 (Sonix), F75 Max, L99
    // Supports BOTH USB-C (21 FPS Live 0x20) AND 2.4GHz Wireless Dongle
    // (low-latency echo-driven 0x14 USER_LIGHT streaming ~12-16 FPS without cable!)
    // =========================================================================
    public sealed class Aula04Driver : IKeyboardDriver
    {
        private const byte OP_BEGIN = 0x18;
        private const byte OP_END = 0x02;
        private const byte OP_APPLY = 0xF0;
        private const byte OP_LIGHT = 0x13;
        private const byte OP_USER_LIGHT = 0x23;
        private const byte OP_LIVE_LIGHT = 0x20;
        private const byte OP_TIME = 0x28;
        private const byte OP_SCREEN = 0x72;

        private const byte USER_LIGHT_MODE = 0x80;
        private const int BLOCK_SIZE = 576;
        private const int LIVE_PACKETS = 8;
        private const int CMD_DELAY_MS = 35;

        private const byte DONGLE_LIGHT = 5;
        private const byte DONGLE_TIME = 12;
        private const byte DONGLE_USER_LIGHT = 20;
        private const byte DONGLE_BATTERY = 32;

        public KeyboardModel Model { get; private set; }
        public ConnectionLink Link { get; private set; }
        public KeyboardProtocol Protocol { get { return KeyboardProtocol.Aula04; } }
        public string StatusText { get; private set; }
        public bool TurboWireless { get; set; }
        public int RecommendedMaxFps { get { return Link == ConnectionLink.Usb ? 21 : (TurboWireless ? 14 : 7); } }
        public int MinFrameIntervalMs { get { return Link == ConnectionLink.Usb ? 47 : (TurboWireless ? 65 : 140); } }
        public bool SupportsLiveStreaming { get { return true; } }
        public bool SupportsScreenUpload { get { return Link == ConnectionLink.Usb && Model.Screen != null; } }
        public bool SupportsClockSync { get { return Model.HasClock; } }
        public bool SupportsSideBar { get { return Model.HasSideBar; } }

        private HidHandle _mainPort;
        private HidHandle _donglePort;
        private HidHandle _screenPort;
        private List<HidDeviceInfo> _screenCandidates;
        private readonly object _opLock = new object();
        private readonly Stopwatch _paceWatch = Stopwatch.StartNew();
        private long _lastFrameMs = -10000;
        private long _lastSendMs = -10000;
        private RgbColor[] _lastColors;
        private bool _donglePerKeyModeActive;

        public Aula04Driver(KeyboardModel model, HidHandle mainPort, HidHandle donglePort, List<HidDeviceInfo> screenCandidates)
        {
            Model = model;
            _mainPort = mainPort;
            _donglePort = donglePort;
            _screenCandidates = screenCandidates ?? new List<HidDeviceInfo>();
            TurboWireless = true;
            Link = mainPort != null ? ConnectionLink.Usb : ConnectionLink.Dongle24G;
            StatusText = string.Format("{0} · {1} (Aula04)", model.Name,
                Link == ConnectionLink.Usb ? "USB-C 21 FPS" : "2.4G Dongle Live");
        }

        public static Aula04Driver TryAttach(KeyboardModel model, List<HidDeviceInfo> allHids, UsbIdSpec customUsb = null, bool preferDongle = false)
        {
            var specs = customUsb != null ? new List<UsbIdSpec> { customUsb } : model.UsbIds;

            Func<Aula04Driver> tryUsb = () =>
            {
                var usbSpecs = specs.Where(s => s.Role == "usb").ToList();
                var usbCands = allHids.Where(h => usbSpecs.Any(s => s.VendorId == h.VendorId && s.ProductId == h.ProductId)).ToList();
                if (usbCands.Count == 0) return null;

                usbCands.Sort((a, b) => ScoreHid(a, usbSpecs).CompareTo(ScoreHid(b, usbSpecs)));
                var featCands = usbCands.Where(h => h.FeatureReportByteLength == 65 && h.UsagePage >= 0xff00).ToList();
                foreach (var d in featCands)
                {
                    HidHandle port = null;
                    try
                    {
                        port = NativeHid.Open(d, true);
                        byte[] probe = port.GetFeature(0, 65);
                        if (probe != null && probe.Length >= 65)
                        {
                            var others = usbCands.Where(x => x.DevicePath != d.DevicePath)
                                .OrderByDescending(x => x.OutputReportByteLength >= 4097 ? 1 : 0)
                                .ThenByDescending(x => x.UsagePage == 0xFF68 ? 1 : 0)
                                .ToList();
                            return new Aula04Driver(model, port, null, others);
                        }
                        port.Dispose();
                    }
                    catch { if (port != null) port.Dispose(); }
                }
                return null;
            };

            Func<Aula04Driver> tryDongle = () =>
            {
                var dongleSpecs = specs.Where(s => s.Role == "dongle").ToList();
                var dongleCands = allHids.Where(h => dongleSpecs.Any(s => s.VendorId == h.VendorId && s.ProductId == h.ProductId)).ToList();
                if (dongleCands.Count == 0) return null;

                dongleCands.Sort((a, b) => ScoreHid(a, dongleSpecs).CompareTo(ScoreHid(b, dongleSpecs)));
                foreach (var d in dongleCands)
                {
                    if (d.InputReportByteLength != 33 || d.OutputReportByteLength != 33 || d.UsagePage < 0xff00) continue;
                    HidHandle port = null;
                    try
                    {
                        port = NativeHid.Open(d, true);
                        byte[] reply = RadioOnceStatic(port, BuildDongleFrame(DONGLE_BATTERY, 1, 0, null), 260);
                        if (reply != null) return new Aula04Driver(model, null, port, null);
                        // Even if keyboard is asleep, if MI_03 vendor interface opened cleanly with 32/33B report, allow attaching so waking it works immediately!
                        if (d.InterfaceNumber == 3 && d.UsagePage >= 0xFF00 && d.OutputReportByteLength >= 32)
                            return new Aula04Driver(model, null, port, null);
                        port.Dispose();
                    }
                    catch { if (port != null) port.Dispose(); }
                }
                return null;
            };

            if (preferDongle)
            {
                var d = tryDongle();
                if (d != null) return d;
                return tryUsb();
            }
            else
            {
                var u = tryUsb();
                if (u != null) return u;
                return tryDongle();
            }
        }

        private static int ScoreHid(HidDeviceInfo d, List<UsbIdSpec> specs)
        {
            int s = 10;
            if (d.UsagePage >= 0xFF00) s -= 5;
            var spec = specs.FirstOrDefault(u => u.VendorId == d.VendorId && u.ProductId == d.ProductId);
            if (spec != null && spec.PreferredInterface >= 0 && d.InterfaceNumber == spec.PreferredInterface) s -= 3;
            return s;
        }

        private static byte[] BuildCmd(byte op, byte b2 = 0, int count = 0)
        {
            byte[] b = new byte[64];
            b[0] = 0x04; b[1] = op; b[2] = b2;
            b[8] = (byte)(count & 0xFF);
            b[9] = (byte)((count >> 8) & 0xFF);
            return b;
        }

        private static void PutTag(byte[] buf, int off) { buf[off] = 0xAA; buf[off + 1] = 0x55; }

        private static byte[] BuildLightPayload(int mode, RgbColor c, bool colorful, int brightness, int speed, int direction)
        {
            byte[] p = new byte[64];
            p[0] = (byte)(mode & 0xFF);
            p[1] = c.R; p[2] = c.G; p[3] = c.B;
            p[8] = colorful ? (byte)1 : (byte)0;
            p[9] = (byte)Math.Max(0, Math.Min(5, brightness));
            p[10] = (byte)Math.Max(0, Math.Min(5, speed));
            p[11] = (byte)Math.Max(0, Math.Min(3, direction));
            PutTag(p, 62);
            return p;
        }

        private static byte[] BuildBarPayload(int mode)
        {
            byte[] p = new byte[64];
            p[0] = (byte)(mode & 0xFF);
            PutTag(p, 62);
            return p;
        }

        private static byte[] BuildTimePayload(DateTime dt, int slot)
        {
            byte[] p = new byte[64];
            p[0] = 0; p[1] = (byte)slot; p[2] = 90;
            p[3] = (byte)(dt.Year % 100); p[4] = (byte)dt.Month; p[5] = (byte)dt.Day;
            p[6] = (byte)dt.Hour; p[7] = (byte)dt.Minute; p[8] = (byte)dt.Second;
            p[9] = 0; p[10] = (byte)dt.DayOfWeek;
            PutTag(p, 62);
            return p;
        }

        private byte[] BuildLiveLightBlock(RgbColor[] keyColors)
        {
            byte[] buf = new byte[LIVE_PACKETS * 64];
            int count = Math.Min(Model.Keys.Count, buf.Length / 4);
            for (int i = 0; i < count; i++)
            {
                var k = Model.Keys[i];
                RgbColor c = (keyColors != null && i < keyColors.Length) ? keyColors[i] : RgbColor.Black;
                int off = i * 4;
                buf[off] = (byte)(k.LightIndex & 0xFF);
                buf[off + 1] = c.R; buf[off + 2] = c.G; buf[off + 3] = c.B;
            }
            return buf;
        }

        private byte[] BuildUserLightBlock(RgbColor[] keyColors)
        {
            byte[] buf = new byte[BLOCK_SIZE];
            for (int i = 0; i < Model.Keys.Count; i++)
            {
                var k = Model.Keys[i];
                int off = k.LightIndex * 4;
                if (off < 0 || off + 3 >= BLOCK_SIZE - 2) continue;
                RgbColor c = (keyColors != null && i < keyColors.Length) ? keyColors[i] : RgbColor.Black;
                buf[off] = (byte)(k.LightIndex & 0xFF);
                buf[off + 1] = c.R; buf[off + 2] = c.G; buf[off + 3] = c.B;
            }
            PutTag(buf, BLOCK_SIZE - 2);
            return buf;
        }

        private static byte[] BuildDongleFrame(byte cmd, byte len, byte seq, byte[] data)
        {
            byte[] b = new byte[32];
            b[0] = cmd; b[1] = len; b[2] = seq;
            if (data != null) Array.Copy(data, 0, b, 3, Math.Min(28, data.Length));
            int sum = 0;
            for (int i = 0; i < 31; i++) sum += b[i];
            b[31] = (byte)(sum & 0xFF);
            return b;
        }

        private static byte[] BuildDongleShort(byte cmd, byte[] payload64)
        {
            byte[] d = new byte[28];
            Array.Copy(payload64, 0, d, 0, Math.Min(14, payload64.Length));
            PutTag(d, 14);
            return BuildDongleFrame(cmd, 16, 0, d);
        }

        private static List<byte[]> BuildDongleBlock(byte cmd, byte[] block576)
        {
            var list = new List<byte[]>(21);
            for (int i = 0; i < 21; i++)
            {
                int copyLen = Math.Min(28, block576.Length - i * 28);
                byte[] chunk = new byte[28];
                if (copyLen > 0) Array.Copy(block576, i * 28, chunk, 0, copyLen);
                list.Add(BuildDongleFrame(cmd, (byte)(i == 20 ? 16 : 28), (byte)i, chunk));
            }
            return list;
        }

        /// <summary>
        /// Zero-waste low-latency dongle exchange: writes immediately and awaits hardware echo without artificial sleep.
        /// Achieves ~12-16 FPS full-board LED streaming over S75 Pro / Nova 75 2.4GHz wireless dongle!
        /// </summary>
        private static byte[] RadioOnceStatic(HidHandle port, byte[] frame32, int timeoutMs = 65)
        {
            port.FlushInput();
            if (!port.WriteOutput(0, frame32, 180))
            {
                Thread.Sleep(5);
                if (!port.WriteOutput(0, frame32, 180)) return null;
            }
            long deadline = Environment.TickCount + timeoutMs;
            while (Environment.TickCount < deadline)
            {
                int rem = (int)(deadline - Environment.TickCount);
                if (rem <= 0) break;
                byte[] r = port.ReadInput(rem);
                if (r == null) break;
                int offset = (r.Length == 33 && r[0] == 0) ? 1 : 0;
                if (r.Length - offset >= 3 &&
                    r[offset] == frame32[0] &&
                    r[offset + 1] == frame32[1] &&
                    r[offset + 2] == frame32[2])
                {
                    byte[] body = new byte[Math.Min(32, r.Length - offset)];
                    Array.Copy(r, offset, body, 0, body.Length);
                    return body;
                }
            }
            return null;
        }

        private byte[] UsbFeature(byte[] payload64, bool readback)
        {
            Thread.Sleep(CMD_DELAY_MS);
            if (!_mainPort.SetFeature(0, payload64)) throw new System.IO.IOException("Bàn phím không nhận dữ liệu USB.");
            if (!readback) return null;
            Thread.Sleep(CMD_DELAY_MS);
            byte[] raw = _mainPort.GetFeature(0, 65);
            if (raw == null || raw.Length < 65) throw new System.IO.IOException("Bàn phím chưa phản hồi qua USB.");
            byte[] res = new byte[64];
            Array.Copy(raw, 1, res, 0, 64);
            if (res[1] == payload64[1] && res[3] == 0xFF)
            {
                Thread.Sleep(CMD_DELAY_MS);
                _mainPort.SetFeature(0, payload64);
                Thread.Sleep(CMD_DELAY_MS);
                raw = _mainPort.GetFeature(0, 65);
                if (raw == null || raw.Length < 65) throw new System.IO.IOException("Không nhận được phản hồi USB.");
                Array.Copy(raw, 1, res, 0, 64);
                if (res[1] == payload64[1] && res[3] == 0xff) throw new System.IO.IOException("Bàn phím đang bận.");
            }
            return res;
        }

        private byte[] UsbCmd(byte op, byte b2 = 0, int count = 0, bool readback = true) { return UsbFeature(BuildCmd(op, b2, count), readback); }

        private void UsbBlock(byte[] data)
        {
            Thread.Sleep(CMD_DELAY_MS);
            for (int i = 0; i < data.Length; i += 64)
            {
                byte[] chunk = new byte[64];
                Array.Copy(data, i, chunk, 0, Math.Min(64, data.Length - i));
                bool sent = false;
                for (int tries = 0; tries < 3 && !sent; tries++) { sent = _mainPort.SetFeature(0, chunk); if (!sent) Thread.Sleep(CMD_DELAY_MS); }
                if (!sent) throw new System.IO.IOException("Bàn phím ngừng nhận dữ liệu.");
                Thread.Sleep(CMD_DELAY_MS);
            }
        }

        private void UsbWrite(byte op, byte[] payload64, byte b2 = 0, bool apply = true)
        {
            UsbCmd(OP_BEGIN); UsbCmd(op, b2, 1); UsbFeature(payload64, false); UsbCmd(OP_END);
            if (apply) UsbCmd(OP_APPLY, 0, 0, false);
        }

        private void UsbWriteBlock(byte op, byte[] block576)
        {
            UsbCmd(OP_BEGIN); UsbCmd(op, 0, BLOCK_SIZE / 64); UsbBlock(block576); UsbCmd(OP_END); UsbCmd(OP_APPLY);
        }

        private static bool SameColors(RgbColor[] a, RgbColor[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!a[i].EqualsRgb(b[i])) return false;
            return true;
        }

        public void ResetStreamState() { _lastColors = null; _donglePerKeyModeActive = false; }

        public bool SendLiveFrame(RgbColor[] keyColors, bool forceSend = false)
        {
            lock (_opLock)
            {
                long now = _paceWatch.ElapsedMilliseconds;
                if (!forceSend && SameColors(_lastColors, keyColors) && (now - _lastSendMs) < 2500)
                    return true;

                long wait = MinFrameIntervalMs - (now - _lastFrameMs);
                if (wait > 0 && wait < 500) Thread.Sleep((int)wait);
                _lastFrameMs = _paceWatch.ElapsedMilliseconds;

                if (Link == ConnectionLink.Usb && _mainPort != null)
                {
                    byte[] ack = null;
                    for (int attempt = 0; attempt < 3; attempt++)
                    {
                        if (attempt > 0) Thread.Sleep(18);
                        if (!_mainPort.SetFeature(0, BuildCmd(OP_LIVE_LIGHT, 0, LIVE_PACKETS))) continue;
                        Thread.Sleep(5);
                        byte[] raw = _mainPort.GetFeature(0, 65);
                        if (raw == null || raw.Length < 65) continue;
                        ack = new byte[64];
                        Array.Copy(raw, 1, ack, 0, 64);
                        if (ack[1] != OP_LIVE_LIGHT || ack[3] != 0xFF) break;
                    }
                    if (ack == null || ack[1] != OP_LIVE_LIGHT || ack[3] != 0x01) return false;

                    byte[] block = BuildLiveLightBlock(keyColors);
                    byte[] chunk = new byte[64];
                    for (int i = 0; i < block.Length; i += 64)
                    {
                        Array.Copy(block, i, chunk, 0, 64);
                        if (!_mainPort.SetFeature(0, chunk)) return false;
                    }
                    Thread.Sleep(5);
                    if (!_mainPort.SetFeature(0, BuildCmd(OP_END))) return false;
                    Thread.Sleep(5);
                    if (_mainPort.GetFeature(0, 65) == null) return false;

                    _lastColors = (RgbColor[])keyColors.Clone();
                    _lastSendMs = _paceWatch.ElapsedMilliseconds;
                    return true;
                }
                else if (Link == ConnectionLink.Dongle24G && _donglePort != null)
                {
                    if (!_donglePerKeyModeActive)
                    {
                        byte[] p = BuildLightPayload(USER_LIGHT_MODE, RgbColor.White, false, 5, 0, 0);
                        byte[] ack = RadioOnceStatic(_donglePort, BuildDongleShort(DONGLE_LIGHT, p), 180);
                        if (ack != null) _donglePerKeyModeActive = true;
                        Thread.Sleep(6);
                    }
                    byte[] block = BuildUserLightBlock(keyColors);
                    var frames = BuildDongleBlock(DONGLE_USER_LIGHT, block);
                    int echoed = 0;
                    int timeout = TurboWireless ? 45 : 90;
                    int gap = TurboWireless ? 0 : 2;
                    for (int i = 0; i < frames.Count; i++)
                    {
                        if (RadioOnceStatic(_donglePort, frames[i], timeout) != null) echoed++;
                        if (gap > 0) Thread.Sleep(gap);
                    }
                    if (echoed == frames.Count)
                    {
                        _lastColors = (RgbColor[])keyColors.Clone();
                        _lastSendMs = _paceWatch.ElapsedMilliseconds;
                        return true;
                    }
                    _donglePerKeyModeActive = false;
                    return false;
                }
                return false;
            }
        }

        public bool ApplyStaticPerKey(RgbColor[] keyColors, int brightness)
        {
            lock (_opLock)
            {
                byte[] p = BuildLightPayload(USER_LIGHT_MODE, RgbColor.White, false, brightness, 0, 0);
                byte[] block = BuildUserLightBlock(keyColors);
                if (Link == ConnectionLink.Usb && _mainPort != null)
                {
                    UsbWrite(OP_LIGHT, p); UsbWriteBlock(OP_USER_LIGHT, block);
                    _lastColors = (RgbColor[])keyColors.Clone();
                    return true;
                }
                if (Link == ConnectionLink.Dongle24G && _donglePort != null)
                {
                    if (RadioOnceStatic(_donglePort, BuildDongleShort(DONGLE_LIGHT, p), 220) == null) return false;
                    _donglePerKeyModeActive = true;
                    foreach (var f in BuildDongleBlock(DONGLE_USER_LIGHT, block))
                    {
                        if (RadioOnceStatic(_donglePort, f, 120) == null) return false;
                        Thread.Sleep(2);
                    }
                    _lastColors = (RgbColor[])keyColors.Clone();
                    return true;
                }
                return false;
            }
        }

        public bool SetBuiltInMode(int mode, RgbColor color, bool colorful, int brightness, int speed, int direction)
        {
            lock (_opLock)
            {
                _donglePerKeyModeActive = false;
                byte[] p = BuildLightPayload(mode, color, colorful, brightness, speed, direction);
                if (Link == ConnectionLink.Usb && _mainPort != null) { UsbWrite(OP_LIGHT, p); return true; }
                if (Link == ConnectionLink.Dongle24G && _donglePort != null) return RadioOnceStatic(_donglePort, BuildDongleShort(DONGLE_LIGHT, p), 250) != null;
                return false;
            }
        }

        public bool SetSideBar(int mode)
        {
            lock (_opLock)
            {
                if (Link == ConnectionLink.Usb && _mainPort != null) { UsbWrite(OP_LIGHT, BuildBarPayload(mode)); return true; }
                if (Link == ConnectionLink.Dongle24G && _donglePort != null)
                {
                    byte[] d = new byte[28]; d[0] = (byte)(mode & 0xFF); PutTag(d, 14);
                    return RadioOnceStatic(_donglePort, BuildDongleFrame(DONGLE_LIGHT, 1, 0, d), 250) != null;
                }
                return false;
            }
        }

        public bool SyncClock(int slot = 1)
        {
            lock (_opLock)
            {
                byte[] p = BuildTimePayload(DateTime.Now, slot);
                if (Link == ConnectionLink.Usb && _mainPort != null)
                {
                    UsbCmd(OP_BEGIN); UsbCmd(OP_TIME, 0, 1); UsbFeature(p, true); UsbCmd(OP_END);
                    return true;
                }
                if (Link == ConnectionLink.Dongle24G && _donglePort != null)
                    return RadioOnceStatic(_donglePort, BuildDongleShort(DONGLE_TIME, p), 250) != null;
                return false;
            }
        }

        public int? ReadBattery()
        {
            if (Link != ConnectionLink.Dongle24G || _donglePort == null) return null;
            lock (_opLock)
            {
                byte[] r = RadioOnceStatic(_donglePort, BuildDongleFrame(DONGLE_BATTERY, 1, 0, null), 250);
                if (r != null && r.Length >= 4 && r[0] == DONGLE_BATTERY && r[3] <= 100)
                    return Math.Min(100, (int)r[3]);
                return null;
            }
        }

        private HidHandle EnsureScreenPort()
        {
            if (_screenPort != null && _screenPort.IsOpen) return _screenPort;
            if (Model.Screen == null) throw new InvalidOperationException("No TFT screen on this model");
            var candidates = _screenCandidates.Where(d => d.UsagePage >= 0xff00 && d.OutputReportByteLength == Model.Screen.ChunkSize + 1).ToList();
            if (candidates.Count == 1)
            {
                _screenPort = NativeHid.Open(candidates[0]);
                return _screenPort;
            }
            throw new InvalidOperationException("Screen HID interface not found. Reconnect keyboard via USB-C.");
        }

        public bool UploadScreenFrames(List<ScreenFrameData> frames, int slot, Action<int, int> onProgress)
        {
            if (!SupportsScreenUpload || frames == null || frames.Count == 0) return false;
            lock (_opLock)
            {
                var spec = Model.Screen;
                HidHandle scr = EnsureScreenPort();
                int count = Math.Min(frames.Count, spec.MaxFrames);
                int frameSize = spec.Width * spec.Height * 2;
                int totalBytes = spec.HeadLength + frameSize * count;
                int chunks = (totalBytes + spec.ChunkSize - 1) / spec.ChunkSize;
                byte[] buf = new byte[chunks * spec.ChunkSize];
                for (int i = 0; i < buf.Length; i++) buf[i] = 0xFF;
                buf[0] = (byte)count;
                for (int i = 0; i < count; i++)
                {
                    buf[1 + i] = (byte)Math.Max(1, Math.Min(255, (int)Math.Round(frames[i].DelayMs / 2.0)));
                    Array.Copy(frames[i].Rgb565Le, 0, buf, spec.HeadLength + i * frameSize, Math.Min(frameSize, frames[i].Rgb565Le.Length));
                }

                UsbCmd(OP_BEGIN); UsbCmd(OP_SCREEN, (byte)slot, chunks);
                byte[] chunkBuf = new byte[spec.ChunkSize];
                for (int i = 0; i < chunks; i++)
                {
                    if (onProgress != null) onProgress(i, chunks);
                    Array.Copy(buf, i * spec.ChunkSize, chunkBuf, 0, spec.ChunkSize);
                    scr.FlushInput();
                    if (!scr.WriteOutput(0, chunkBuf, 900)) return false;
                    if (scr.Info.InputReportByteLength > 0 && scr.ReadInput(400) == null) return false;
                }
                UsbCmd(OP_END);
                if (onProgress != null) onProgress(chunks, chunks);
                return true;
            }
        }

        public void Dispose()
        {
            lock (_opLock)
            {
                if (_mainPort != null) { _mainPort.Dispose(); _mainPort = null; }
                if (_donglePort != null) { _donglePort.Dispose(); _donglePort = null; }
                if (_screenPort != null) { _screenPort.Dispose(); _screenPort = null; }
            }
        }
    }

    // =========================================================================
    // G5KB / SINOWEALTH DRIVER: AULA F75, F99, Sinowealth Nova 75
    // Upgraded with Lumen 75's high-speed 2.4G wireless engine:
    //  - 126-byte (9-packet) complete-frame closest-color merging + 5ms gap -> ~18-20 FPS over 2.4G!
    //  - NEVER touches 0x04 config over radio (100% brick-safe).
    // =========================================================================
    public sealed class G5kbDriver : IKeyboardDriver
    {
        private const byte WIRED_REPORT_ID = 0x06;
        private const int WIRED_REPORT_SIZE = 520;
        private const byte CMD_CONFIG_WRITE = 0x04;
        private const byte CMD_CONFIG_READ = 0x84;
        private const byte CMD_STATIC_PERKEY = 0x06;
        private const byte CMD_LIVE_STREAM = 0x08;
        private const byte CMD_RGB_TAB_WRITE = 0x0A;
        private const byte CMD_RGB_TAB_READ = 0x8A;

        private const byte RADIO_REPORT_ID = 0x13;
        private const byte RADIO_CMD_LIGHT = 0x88;

        public KeyboardModel Model { get; private set; }
        public ConnectionLink Link { get; private set; }
        public KeyboardProtocol Protocol { get { return KeyboardProtocol.G5kb; } }
        public string StatusText { get; private set; }
        public bool TurboWireless { get; set; }
        public int RecommendedMaxFps { get { return Link == ConnectionLink.Usb ? 21 : (TurboWireless ? 18 : 8); } }
        public int MinFrameIntervalMs { get { return Link == ConnectionLink.Usb ? 46 : (TurboWireless ? 50 : 105); } }
        public bool SupportsLiveStreaming { get { return true; } }
        public bool SupportsScreenUpload { get { return false; } }
        public bool SupportsClockSync { get { return false; } }
        public bool SupportsSideBar { get { return false; } }

        private HidHandle _port;
        private readonly object _opLock = new object();
        private readonly Stopwatch _paceWatch = Stopwatch.StartNew();
        private long _lastFrameMs = -10000;
        private long _lastSendMs = -10000;
        private bool _wiredPerKeyReady;
        private RgbColor[] _lastColors;
        private long _lastRadioChunkMs = -10000;

        public G5kbDriver(KeyboardModel model, HidHandle port, ConnectionLink link)
        {
            Model = model;
            _port = port;
            Link = link;
            TurboWireless = true;
            StatusText = string.Format("{0} · {1} (Sinowealth G5kb)", model.Name,
                link == ConnectionLink.Usb ? "USB-C 21 FPS" : "2.4G Dongle Turbo");
        }

        public static G5kbDriver TryAttach(KeyboardModel model, List<HidDeviceInfo> allHids, UsbIdSpec customUsb = null, bool preferDongle = false)
        {
            var specs = customUsb != null ? new List<UsbIdSpec> { customUsb } : model.UsbIds;

            Func<G5kbDriver> tryUsb = () =>
            {
                var usbSpecs = specs.Where(s => s.Role == "usb").ToList();
                var usbCands = allHids.Where(h =>
                    h.UsagePage >= 0xFF00 && h.FeatureReportByteLength == 520 &&
                    !(h.VendorId == 0x1A2C && h.ProductId == 0x9407) &&
                    usbSpecs.Any(s => s.VendorId == h.VendorId && s.ProductId == h.ProductId)).ToList();

                foreach (var d in usbCands)
                {
                    HidHandle port = null;
                    try
                    {
                        port = NativeHid.Open(d, true);
                        byte[] cfg = ReadWiredConfigStatic(port);
                        if (cfg != null && cfg[126] == 0x5A && cfg[127] == 0xA5)
                            return new G5kbDriver(model, port, ConnectionLink.Usb);
                        port.Dispose();
                    }
                    catch { if (port != null) port.Dispose(); }
                }
                return null;
            };

            Func<G5kbDriver> tryDongle = () =>
            {
                var dongleSpecs = specs.Where(s => s.Role == "dongle").ToList();
                var dongleCands = allHids.Where(h =>
                    dongleSpecs.Any(s => s.VendorId == h.VendorId && s.ProductId == h.ProductId) &&
                    (h.UsagePage == 0xFF02 || (h.UsagePage >= 0xFF00 && h.OutputReportByteLength == 20))).ToList();

                foreach (var d in dongleCands)
                {
                    HidHandle port = null;
                    try
                    {
                        port = NativeHid.Open(d, true);
                        return new G5kbDriver(model, port, ConnectionLink.Dongle24G);
                    }
                    catch { if (port != null) port.Dispose(); }
                }
                return null;
            };

            if (preferDongle)
            {
                var d = tryDongle();
                if (d != null) return d;
                return tryUsb();
            }
            else
            {
                var u = tryUsb();
                if (u != null) return u;
                return tryDongle();
            }
        }

        private static byte[] MakeWiredPacket(byte cmd, byte sub, int payloadLen)
        {
            byte[] p = new byte[WIRED_REPORT_SIZE];
            p[0] = WIRED_REPORT_ID; p[1] = cmd; p[2] = sub; p[3] = 0x00; p[4] = 0x01; p[5] = 0x00;
            p[6] = (byte)(payloadLen & 0xFF); p[7] = (byte)((payloadLen >> 8) & 0xFF);
            return p;
        }

        private static byte[] ReadWiredConfigStatic(HidHandle port)
        {
            if (!port.SetFeature(MakeWiredPacket(CMD_CONFIG_READ, 0, 128))) return null;
            Thread.Sleep(22);
            byte[] resp = port.GetFeature(WIRED_REPORT_ID, WIRED_REPORT_SIZE);
            if (resp == null || resp.Length < 8 + 128 || resp[1] != CMD_CONFIG_READ) return null;
            byte[] cfg = new byte[128];
            Array.Copy(resp, 8, cfg, 0, 128);
            return cfg;
        }

        private bool EnsureWiredPerKeyMode()
        {
            if (_wiredPerKeyReady) return true;
            byte[] cfg = ReadWiredConfigStatic(_port);
            if (cfg == null || cfg[126] != 0x5A || cfg[127] != 0xA5) return false;
            if (cfg[9] == 0x01 && cfg[10] == 0x15 && cfg[59] == 0x47) { _wiredPerKeyReady = true; return true; }

            cfg[9] = 0x01; cfg[10] = 0x15; cfg[59] = 0x47;
            byte[] pkt = MakeWiredPacket(CMD_CONFIG_WRITE, 0, 128);
            Array.Copy(cfg, 0, pkt, 8, 128);
            if (!_port.SetFeature(pkt)) return false;
            Thread.Sleep(450);
            _wiredPerKeyReady = true;
            return true;
        }

        public void ResetStreamState() { _lastColors = null; _wiredPerKeyReady = false; }

        private static bool SameColors(RgbColor[] a, RgbColor[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!a[i].EqualsRgb(b[i])) return false;
            return true;
        }

        public bool SendLiveFrame(RgbColor[] keyColors, bool forceSend = false)
        {
            lock (_opLock)
            {
                if (_port == null || !_port.IsOpen) return false;

                long now = _paceWatch.ElapsedMilliseconds;
                if (!forceSend && SameColors(_lastColors, keyColors) && (now - _lastSendMs) < 2000)
                    return true;

                if (Link == ConnectionLink.Usb)
                {
                    if (!EnsureWiredPerKeyMode()) return false;
                    long wait = MinFrameIntervalMs - (_paceWatch.ElapsedMilliseconds - _lastFrameMs);
                    if (wait > 0 && wait < 500) Thread.Sleep((int)wait);
                    _lastFrameMs = _paceWatch.ElapsedMilliseconds;

                    byte[] pkt = MakeWiredPacket(CMD_LIVE_STREAM, 0, 378);
                    for (int i = 0; i < Model.Keys.Count; i++)
                    {
                        int led = Model.Keys[i].LightIndex;
                        if (led < 0 || led >= 126) continue;
                        RgbColor c = (keyColors != null && i < keyColors.Length) ? keyColors[i] : RgbColor.Black;
                        int off = 8 + led * 3;
                        pkt[off] = c.R; pkt[off + 1] = c.G; pkt[off + 2] = c.B;
                    }
                    bool ok = _port.SetFeature(pkt);
                    if (ok) { _lastColors = (RgbColor[])keyColors.Clone(); _lastSendMs = _paceWatch.ElapsedMilliseconds; }
                    return ok;
                }
                else
                {
                    bool ok = SendLumenFastRadioFrame(keyColors);
                    if (ok) { _lastColors = (RgbColor[])keyColors.Clone(); _lastSendMs = _paceWatch.ElapsedMilliseconds; }
                    return ok;
                }
            }
        }

        private class ColorCluster
        {
            public float R, G, B;
            public List<byte> Leds = new List<byte>();
            public int PayloadBytes { get { return 4 + Leds.Count; } }
        }

        /// <summary>
        /// Lumen 75's proven 2.4G full-frame streaming algorithm:
        /// Iteratively merges the closest RGB color clusters until the ENTIRE keyboard fits inside 126 bytes (9 packets),
        /// then transmits with 5ms inter-packet spacing (~18-20 FPS complete frames over 2.4G dongle!).
        /// </summary>
        private bool SendLumenFastRadioFrame(RgbColor[] keyColors)
        {
            int budget = TurboWireless ? 126 : Math.Max(84, Model.Keys.Count + 4);
            int gapMs = TurboWireless ? 5 : 13;

            // Initial grouping (quantize slightly to 16-step grid for fast initial reduction)
            var map = new Dictionary<int, ColorCluster>();
            for (int i = 0; i < Model.Keys.Count; i++)
            {
                int led = Model.Keys[i].LightIndex;
                if (led < 0 || led > 255) continue;
                RgbColor c = (keyColors != null && i < keyColors.Length) ? keyColors[i] : RgbColor.Black;
                byte qr = (byte)((c.R / 17) * 17);
                byte qg = (byte)((c.G / 17) * 17);
                byte qb = (byte)((c.B / 17) * 17);
                int key = (qr << 16) | (qg << 8) | qb;
                ColorCluster cl;
                if (!map.TryGetValue(key, out cl))
                {
                    cl = new ColorCluster { R = qr, G = qg, B = qb };
                    map[key] = cl;
                }
                cl.Leds.Add((byte)led);
            }

            var clusters = new List<ColorCluster>(map.Values);
            int totalBytes = clusters.Sum(c => c.PayloadBytes);

            // Iteratively merge the two closest colors until the entire frame fits in budget (<= 126 bytes = 9 packets)
            while (totalBytes > budget && clusters.Count > 1)
            {
                int bestA = 0, bestB = 1;
                float bestDist = float.MaxValue;
                for (int i = 0; i < clusters.Count; i++)
                {
                    for (int j = i + 1; j < clusters.Count; j++)
                    {
                        float dr = clusters[i].R - clusters[j].R;
                        float dg = clusters[i].G - clusters[j].G;
                        float db = clusters[i].B - clusters[j].B;
                        float dist = dr * dr + dg * dg + db * db;
                        if (dist < bestDist) { bestDist = dist; bestA = i; bestB = j; }
                    }
                }
                var a = clusters[bestA];
                var b = clusters[bestB];
                int na = a.Leds.Count, nb = b.Leds.Count;
                a.R = (a.R * na + b.R * nb) / (na + nb);
                a.G = (a.G * na + b.G * nb) / (na + nb);
                a.B = (a.B * na + b.B * nb) / (na + nb);
                a.Leds.AddRange(b.Leds);
                clusters.RemoveAt(bestB);
                totalBytes -= 4; // saved one 4-byte group header
            }

            var payload = new List<byte>(totalBytes);
            foreach (var cl in clusters)
            {
                if (payload.Count + 5 > budget) break;
                int cnt = Math.Min(cl.Leds.Count, budget - payload.Count - 4);
                payload.Add((byte)Math.Round(cl.R));
                payload.Add((byte)Math.Round(cl.G));
                payload.Add((byte)Math.Round(cl.B));
                payload.Add((byte)cnt);
                for (int k = 0; k < cnt; k++) payload.Add(cl.Leds[k]);
            }

            if (payload.Count == 0) return true;

            int totalChunks = (payload.Count + 13) / 14;
            for (int c = 0; c < totalChunks; c++)
            {
                long gap = gapMs - (_paceWatch.ElapsedMilliseconds - _lastRadioChunkMs);
                if (gap > 0 && gap < 100) Thread.Sleep((int)gap);

                int offset = c * 14;
                int len = Math.Min(14, payload.Count - offset);
                byte[] frame = new byte[20];
                frame[0] = RADIO_REPORT_ID;
                frame[1] = RADIO_CMD_LIGHT;
                frame[2] = (byte)totalChunks;
                frame[3] = (byte)c;
                frame[4] = (byte)(16 + len);
                for (int j = 0; j < len; j++) frame[5 + j] = payload[offset + j];
                int sum = 0;
                for (int j = 0; j < 19; j++) sum += frame[j];
                frame[19] = (byte)(sum & 0xFF);

                _lastRadioChunkMs = _paceWatch.ElapsedMilliseconds;
                if (!_port.WriteOutputRaw(frame, 180)) return false;
            }
            return true;
        }

        public bool ApplyStaticPerKey(RgbColor[] keyColors, int brightness)
        {
            lock (_opLock)
            {
                if (_port == null || !_port.IsOpen) return false;
                if (Link == ConnectionLink.Usb)
                {
                    if (!EnsureWiredPerKeyMode()) return false;
                    byte[] pkt = MakeWiredPacket(CMD_STATIC_PERKEY, 0, 384);
                    for (int i = 0; i < Model.Keys.Count; i++)
                    {
                        int led = Model.Keys[i].LightIndex;
                        if (led < 0 || led >= 128) continue;
                        RgbColor c = (keyColors != null && i < keyColors.Length) ? keyColors[i] : RgbColor.Black;
                        pkt[8 + led] = c.R; pkt[8 + 128 + led] = c.G; pkt[8 + 256 + led] = c.B;
                    }
                    Thread.Sleep(20);
                    return _port.SetFeature(pkt);
                }
                return SendLumenFastRadioFrame(keyColors);
            }
        }

        public bool SetBuiltInMode(int mode, RgbColor color, bool colorful, int brightness, int speed, int direction)
        {
            lock (_opLock)
            {
                if (Link != ConnectionLink.Usb || _port == null || !_port.IsOpen) return false;
                byte[] cfg = ReadWiredConfigStatic(_port);
                if (cfg == null || cfg[126] != 0x5A || cfg[127] != 0xA5) return false;
                int slot = Model.BuiltInModes.FindIndex(m => m.Mode == mode);
                if (slot < 0) return false;

                _wiredPerKeyReady = false;
                cfg[9] = 0x00; cfg[10] = (byte)Model.BuiltInModes[slot].HwValue;
                if (58 + slot * 2 + 1 < 126)
                {
                    cfg[58 + slot * 2] = (byte)Math.Max(0, Math.Min(9, brightness));
                    cfg[59 + slot * 2] = (byte)(((Math.Max(0, Math.Min(4, speed)) & 0x0F) << 4) | (colorful ? 7 : 0));
                }
                byte[] pkt = MakeWiredPacket(CMD_CONFIG_WRITE, 0, 128);
                Array.Copy(cfg, 0, pkt, 8, 128);
                if (!_port.SetFeature(pkt)) return false;

                if (!colorful)
                {
                    Thread.Sleep(25);
                    if (_port.SetFeature(MakeWiredPacket(CMD_RGB_TAB_READ, 0, 512)))
                    {
                        Thread.Sleep(25);
                        byte[] resp = _port.GetFeature(WIRED_REPORT_ID, WIRED_REPORT_SIZE);
                        if (resp != null && resp.Length >= 520 && resp[8 + 506] == 0x5A && resp[8 + 507] == 0xA5)
                        {
                            byte[] tabPkt = MakeWiredPacket(CMD_RGB_TAB_WRITE, 0, 512);
                            Array.Copy(resp, 8, tabPkt, 8, 512);
                            int off = 21 * (slot + 1);
                            if (off + 2 < 506)
                            {
                                tabPkt[8 + off] = color.R; tabPkt[8 + off + 1] = color.G; tabPkt[8 + off + 2] = color.B;
                                tabPkt[8 + 506] = 0x5A; tabPkt[8 + 507] = 0xA5;
                                _port.SetFeature(tabPkt);
                            }
                        }
                    }
                }
                return true;
            }
        }

        public bool SetSideBar(int mode) { return false; }
        public bool SyncClock(int slot = 1) { return false; }
        public int? ReadBattery() { return null; }
        public bool UploadScreenFrames(List<ScreenFrameData> frames, int slot, Action<int, int> onProgress) { return false; }
        public void Dispose() { lock (_opLock) { if (_port != null) { _port.Dispose(); _port = null; } } }
    }

    public sealed class SimulatedDriver : IKeyboardDriver
    {
        public KeyboardModel Model { get; private set; }
        public ConnectionLink Link { get { return ConnectionLink.Simulated; } }
        public KeyboardProtocol Protocol { get { return KeyboardProtocol.Simulated; } }
        public string StatusText { get { return Model.Name + " · Preview"; } }
        public bool TurboWireless { get; set; }
        public int RecommendedMaxFps { get { return 21; } }
        public int MinFrameIntervalMs { get { return 47; } }
        public bool SupportsLiveStreaming { get { return true; } }
        public bool SupportsScreenUpload { get { return false; } }
        public bool SupportsClockSync { get { return false; } }
        public bool SupportsSideBar { get { return false; } }

        public SimulatedDriver(KeyboardModel model) { Model = model; }
        public bool SendLiveFrame(RgbColor[] keyColors, bool forceSend = false) { return true; }
        public bool ApplyStaticPerKey(RgbColor[] keyColors, int brightness) { return false; }
        public bool SetBuiltInMode(int mode, RgbColor color, bool colorful, int brightness, int speed, int direction) { return false; }
        public bool SetSideBar(int mode) { return true; }
        public bool SyncClock(int slot = 1) { return true; }
        public int? ReadBattery() { return null; }
        public bool UploadScreenFrames(List<ScreenFrameData> frames, int slot, Action<int, int> onProgress) { return false; }
        public void ResetStreamState() { }
        public void Dispose() { }
    }

    public static class DeviceScanner
    {
        public static List<DiscoveredDevice> ScanConnected(AppSettings settings, out List<HidDeviceInfo> rawHids, out bool unsupportedF75WiredDetected)
        {
            rawHids = NativeHid.Enumerate();
            unsupportedF75WiredDetected = rawHids.Any(h => h.VendorId == 0x1A2C && h.ProductId == 0x9407);
            return FromInterfaces(rawHids, settings);
        }

        internal static List<DiscoveredDevice> FromInterfaces(List<HidDeviceInfo> rawHids, AppSettings settings)
        {
            var results = new List<DiscoveredDevice>();
            // If Windows cannot group collections, use separate paths. A control
            // collection still works, but a TFT from another keyboard cannot be paired.
            var groups = rawHids.GroupBy(h => h.VidPidHex + "/" + (h.ContainerId == Guid.Empty ? h.DevicePath : h.ContainerId.ToString()));
            foreach (var group in groups)
            {
                var ports = group.ToList();
                var first = ports[0];
                var id = first.VidPidHex;
                var bind = settings.CustomBindings.FirstOrDefault(b => b != null && string.Equals(b.VidHex + ":" + b.PidHex, id, StringComparison.OrdinalIgnoreCase));
                bool sonix = bind != null ? bind.ProtocolName == "Aula04" : id == "0C45:800A" || id == "05AC:024F" || id == "0C45:FEFE";
                if (bind == null && !sonix && id != "258A:010C" && id != "3554:FA09") continue;
                bool usb = bind != null ? bind.Role == "usb" : id == "0C45:800A" || id == "258A:010C";
                var control = ports.FirstOrDefault(h => h.UsagePage >= 0xff00 && (usb
                    ? h.FeatureReportByteLength == (sonix ? 65 : 520)
                    : sonix ? h.InterfaceNumber == 3 && h.InputReportByteLength == 33 && h.OutputReportByteLength == 33
                            : h.OutputReportByteLength == 20));
                if (control == null) continue;
                var known = KeyLuma.KeyboardModelInfo.All.FirstOrDefault(m => m.Matches(control.ProductString));
                string modelId = bind != null ? bind.ModelId : known != null ? known.Id : null;
                if (modelId == null && !usb) modelId = sonix ? "s75pro" : "f75";
                if (modelId == null && id == "258A:010C" && KeyLuma.NativeLighting.LegacyF75Product(control.ProductString)) modelId = "f75";
                var info = KeyLuma.KeyboardModelInfo.Find(modelId);
                if (info == null || bind == null && (sonix ? !info.Sonix : !info.G5kb)) continue;
                var model = CreateModelWithOverrides(modelId, settings);
                string link = usb ? "USB-C" : "2.4 GHz";
                results.Add(new DiscoveredDevice {
                    Model = model, EffectiveProtocol = sonix ? KeyboardProtocol.Aula04 : KeyboardProtocol.G5kb,
                    Link = usb ? ConnectionLink.Usb : ConnectionLink.Dongle24G,
                    DisplayName = model.Name + " · " + link, Detail = link + " · " + id,
                    PrimaryHid = control, AllMatchingHids = ports
                });
            }

            // 5. All 6 flagship AULA keyboard preview models
            foreach (var mdl in KeyboardCatalog.AllBuiltIn())
            {
                var ovModel = CreateModelWithOverrides(mdl.Id, settings);
                results.Add(new DiscoveredDevice
                {
                    Model = ovModel, EffectiveProtocol = KeyboardProtocol.Simulated, Link = ConnectionLink.Simulated,
                    DisplayName = "[Layout] " + ovModel.Name + " (" + ovModel.FormFactor + ")",
                    Detail = ovModel.Tagline,
                    AllMatchingHids = new List<HidDeviceInfo>()
                });
            }

            return results;
        }

        internal static DiscoveredDevice Pick(List<DiscoveredDevice> devices, string preferredModel, bool manual, string preference)
        {
            var candidates = devices.Where(d => !manual || d.Model.Id == preferredModel);
            var preferredLink = preference == "dongle" ? ConnectionLink.Dongle24G : ConnectionLink.Usb;
            return candidates.OrderBy(d => d.Link == ConnectionLink.Simulated ? 2 : d.Link == preferredLink ? 0 : 1)
                             .ThenBy(d => d.Model.Id != preferredModel).FirstOrDefault();
        }

        public static KeyboardModel CreateModelWithOverrides(string modelId, AppSettings settings)
        {
            KeyboardModel m = KeyboardCatalog.CreateById(modelId);
            if (settings != null && settings.ModelLightOverrides != null)
            {
                Dictionary<string, int> ov;
                if (settings.ModelLightOverrides.TryGetValue(m.Id, out ov) && ov != null)
                {
                    for (int i = 0; i < m.Keys.Count; i++)
                    {
                        int newLight;
                        if (ov.TryGetValue(m.Keys[i].Code.ToString(), out newLight))
                            m.Keys[i].LightIndex = newLight;
                    }
                }
            }
            return m;
        }

        public static IKeyboardDriver Connect(DiscoveredDevice dev, List<HidDeviceInfo> rawHids, AppSettings settings = null)
        {
            if (dev == null || dev.EffectiveProtocol == KeyboardProtocol.Simulated)
                return new SimulatedDriver(dev != null ? dev.Model : KeyboardCatalog.CreateS75Pro());

            bool preferDongle = dev.Link == ConnectionLink.Dongle24G;
            UsbIdSpec explicitSpec = null;
            if (dev.PrimaryHid != null)
            {
                explicitSpec = new UsbIdSpec(
                    dev.PrimaryHid.VendorId,
                    dev.PrimaryHid.ProductId,
                    preferDongle ? "dongle" : "usb",
                    preferDongle ? 3 : 3);
            }

            IKeyboardDriver drv = null;
            if (dev.EffectiveProtocol == KeyboardProtocol.Aula04)
                drv = Aula04Driver.TryAttach(dev.Model, dev.AllMatchingHids, explicitSpec, preferDongle);
            else if (dev.EffectiveProtocol == KeyboardProtocol.G5kb)
                drv = G5kbDriver.TryAttach(dev.Model, dev.AllMatchingHids, explicitSpec, preferDongle);

            if (drv != null && settings != null)
                drv.TurboWireless = settings.TurboWireless24G;
            return drv;
        }
    }

    public static class VendorConflictGuard
    {
        private static readonly string[] CompetingProcessNames = new[]
        {
            "DeviceDriver", "OemDrv", "AULA Toolkit", "Aula Hub", "AulaToolkitHub", "AulaRgbStudio",
            "keylux", "lumen75", "keyboard-studio", "OpenRGB"
        };

        public static List<Process> FindCompetingApps()
        {
            var list = new List<Process>();
            int myPid = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == myPid) continue;
                    string name = p.ProcessName;
                    for (int i = 0; i < CompetingProcessNames.Length; i++)
                    {
                        if (string.Equals(name, CompetingProcessNames[i], StringComparison.OrdinalIgnoreCase))
                        {
                            list.Add(p); break;
                        }
                    }
                }
                catch { }
            }
            return list;
        }

        public static int RequestCloseCompetingApps()
        {
            int killed = 0;
            foreach (var p in FindCompetingApps()) { using (p) { try { if (p.CloseMainWindow()) killed++; } catch (InvalidOperationException) { } } }
            return killed;
        }
    }
}

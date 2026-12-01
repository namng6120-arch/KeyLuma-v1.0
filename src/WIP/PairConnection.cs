using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using AulaRgbStudio;

namespace KeyLuma
{
    internal static class PairDevices
    {
        internal static string Key(DiscoveredDevice d)
        {
            if (d == null || d.PrimaryHid == null) return null;
            var h = d.PrimaryHid;
            return h.ContainerId != Guid.Empty ? h.ContainerId.ToString("D") : h.DevicePath;
        }

        internal static List<DiscoveredDevice> List(AppSettings settings)
        {
            List<HidDeviceInfo> ports;
            bool unsupported;
            return DeviceScanner.ScanConnected(settings, out ports, out unsupported)
                .Where(d => Key(d) != null)
                .OrderBy(d => d.Link != (settings.ConnectionPref == "dongle" ? ConnectionLink.Dongle24G : ConnectionLink.Usb))
                .ThenBy(d => d.Model.Id == "s75pro" ? 0 : 1)
                .ThenBy(d => Key(d), StringComparer.OrdinalIgnoreCase)
                .GroupBy(Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        }

        internal static DiscoveredDevice[] Pick(IList<DiscoveredDevice> devices, string[] keys)
        {
            var assigned = new DiscoveredDevice[2];
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < assigned.Length; i++)
            {
                string key = keys[i];
                if (!String.IsNullOrEmpty(key) && reserved.Add(key))
                    assigned[i] = devices.FirstOrDefault(d => String.Equals(Key(d), key, StringComparison.OrdinalIgnoreCase));
            }
            for (int i = 0; i < assigned.Length; i++)
            {
                if (!String.IsNullOrEmpty(keys[i])) continue;
                var peer = assigned[1 - i];
                // A receiver enumerates even when its keyboard is using the USB cable.
                // Prefer an unambiguous second board; two separate USB units may share a model.
                var next = devices.FirstOrDefault(d => !reserved.Contains(Key(d)) &&
                    (peer == null || peer.Model.Id != d.Model.Id || peer.Link == d.Link));
                if (next != null) { assigned[i] = next; reserved.Add(Key(next)); }
            }
            return assigned;
        }
    }

    // Published scenes are immutable. Two transports can sample the same clock and
    // GIF at their own report rates without queuing frames behind the slower port.
    internal sealed class PairScene
    {
        internal readonly RenderSettings Settings;
        internal readonly LoadedAnimation Gif;
        internal readonly Stopwatch Clock;

        internal PairScene(EffectSourceKind effect, LoadedAnimation gif, int brightness, Stopwatch clock)
        {
            Settings = new RenderSettings { Source = effect, Brightness = brightness / 100f };
            Gif = gif;
            Clock = clock ?? Stopwatch.StartNew();
        }
        internal void Render(KeyboardModel model, RgbColor[] preview, RgbColor[] colors)
        {
            int frame;
            RgbEngine.RenderFrame(model, Gif, Settings, null, Clock.Elapsed.TotalMilliseconds, -1, preview, colors, out frame);
        }
    }

    internal sealed class PairPort : IDisposable
    {
        internal readonly DiscoveredDevice Device;
        internal volatile bool Connected;
        internal volatile string Status = "Đang mở cổng…";
        internal volatile int Frames;
        private volatile bool closing;
        private volatile PairScene scene;
        private readonly Thread thread;
        private readonly AutoResetEvent changed = new AutoResetEvent(false);
        private readonly Func<IKeyboardDriver> open;

        internal PairPort(DiscoveredDevice device, AppSettings settings, Func<IKeyboardDriver> testOpen = null)
        {
            Device = device;
            open = testOpen ?? (() => DeviceScanner.Connect(device, device.AllMatchingHids, settings));
            thread = new Thread(Run) { IsBackground = true, Name = "KeyLuma · " + device.Model.Name };
            thread.Start();
        }

        internal void Play(PairScene value)
        {
            scene = value;
            changed.Set();
        }

        private void Run()
        {
            while (!closing)
            {
                try
                {
                    using (var driver = open())
                    {
                        if (driver == null || driver.Link == ConnectionLink.Simulated)
                            throw new IOException("Chưa mở được cổng. KeyLuma sẽ thử lại.");
                        var preview = new RgbColor[driver.Model.Keys.Count];
                        var colors = new RgbColor[preview.Length];
                        int failures = 0;
                        Status = "Đã kết nối"; Connected = true;
                        var timer = Stopwatch.StartNew();
                        while (!closing)
                        {
                            var current = scene;
                            if (current == null)
                            {
                                Status = "Đã kết nối"; changed.WaitOne(); continue;
                            }
                            long start = timer.ElapsedMilliseconds;
                            current.Render(driver.Model, preview, colors);
                            if (closing || current != scene) continue;
                            if (driver.SendLiveFrame(colors, false))
                            {
                                failures = 0; Frames++; Status = "Đang phát LED";
                            }
                            else if (++failures >= 3) throw new IOException("Mất phản hồi. Đang kết nối lại…");
                            int interval = Math.Max(driver.MinFrameIntervalMs, 1000 / Math.Max(1, Math.Min(20, driver.RecommendedMaxFps)));
                            changed.WaitOne(Math.Max(0, interval - (int)(timer.ElapsedMilliseconds - start)));
                        }
                    }
                }
                catch (Exception error)
                {
                    if (!(error is IOException || error is System.ComponentModel.Win32Exception || error is UnauthorizedAccessException ||
                          error is InvalidOperationException || error is OperationCanceledException)) throw;
                    Status = error.Message;
                }
                finally { Connected = false; }
                if (!closing) changed.WaitOne(1600);
            }
        }

        public void Dispose()
        {
            closing = true; changed.Set(); thread.Join(); changed.Dispose();
        }
    }
}

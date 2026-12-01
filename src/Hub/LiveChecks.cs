#if KEYLUMA_QA
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AulaRgbStudio
{
    internal partial class LivePanel
    {
        internal void LoadPreview(string path)
        {
            _gifPaths.Clear(); _lstGifs.Items.Clear();
            _gifPaths.Add(AuroraId); _lstGifs.Items.Add("Sóng cực quang · GIF mẫu");
            LoadGifFile(path, false);
            int index;
            var colors = new RgbColor[_activeModel.Keys.Count];
            var hardware = new RgbColor[colors.Length];
            lock (_stateLock) RgbEngine.RenderFrame(_activeModel, _loadedGif, _render, _keyOverrides, 0, 0, colors, hardware, out index);
            _kbCanvas.KeyColors = colors;
            UpdateMiniEffectCards();
        }

        internal void ValidatePlayback(string folder)
        {
            var original = _requestedModel;
            LoadGifFile(AuroraId, false);
            if (_loadedGif.Frames.Count != 36 || _loadedGif.Width != 96 || _loadedGif.TotalDurationMs != 2880)
                throw new Exception("Embedded GIF is incomplete.");
            const int width = 32, height = 12;
            var frames = new List<Tuple<byte[], int>>();
            for (int frame = 0; frame < 2; frame++)
            {
                var bytes = new byte[width * height * 3];
                for (int i = 0; i < width * height; i++)
                {
                    bool left = i % width < width / 2;
                    bytes[3 * i + (left == (frame == 0) ? 0 : 2)] = 255;
                }
                frames.Add(Tuple.Create(bytes, frame == 0 ? 80 : 160));
            }
            string gif = Path.Combine(folder, "studio-check.gif");
            AnimatedGifExporter.SaveGif(gif, width, height, frames);
            LoadGifFile(gif, false);
            if (_render.Source != EffectSourceKind.GifAnimation || _loadedGif.Frames.Count != 2 || _loadedGif.TotalDurationMs != 240 || _swLive.Checked)
                throw new Exception("GIF import/timing mismatch.");
            var m = KeyboardCatalog.CreateS75Pro();
            var paint = new RgbColor[m.Keys.Count]; var output = new RgbColor[paint.Length];
            var cfg = new RenderSettings { Source = EffectSourceKind.GifAnimation, Saturation = 1f, BlackFloor = 0 };
            var leftKey = m.Keys.FindIndex(k => k.Code == 41);
            var rightKey = m.Keys.FindIndex(k => k.Code == 76);
            int index;
            RgbEngine.RenderFrame(m, _loadedGif, cfg, null, 10, -1, paint, output, out index);
            if (index != 0 || output[leftKey].R < 240 || output[rightKey].B < 240) throw new Exception("First GIF colors misplaced.");
            cfg.Brightness = .5f;
            var mask = new Dictionary<int, KeyOverride> { { 76, new KeyOverride { Mode = KeyMaskMode.Off } } };
            RgbEngine.RenderFrame(m, _loadedGif, cfg, mask, 90, -1, paint, output, out index);
            if (index != 1 || output[leftKey].B < 123 || output[leftKey].B > 132 || !output[rightKey].EqualsRgb(RgbColor.Black))
                throw new Exception("Second GIF frame, mask or brightness mismatch.");
            // Exercise the same playback switch, frame clock and buffer that feed the
            // live transport. Keep this test off the user's physical LEDs.
            var attached = _driver;
            var preview = new SimulatedDriver(_activeModel);
            lock (_stateLock) _driver = preview;
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                bool red = false, blue = false;
                int esc = _activeModel.Keys.FindIndex(k => k.Code == 41);
                ToggleLive();
                while ((!red || !blue) && clock.ElapsedMilliseconds < 2500)
                {
                    System.Threading.Thread.Sleep(12);
                    lock (_stateLock)
                    {
                        red |= _currentGifFrameIndex == 0 && _hwBuffer[esc].R > 230 && _hwBuffer[esc].B < 20;
                        blue |= _currentGifFrameIndex == 1 && _hwBuffer[esc].B > 230 && _hwBuffer[esc].R < 20;
                    }
                }
                if (!red || !blue) throw new Exception("Playback switch did not feed both GIF frames into the LED buffer.");
            }
            finally
            {
                _swLive.Checked = false;
                lock (_stateLock) _driver = attached;
                preview.Dispose();
            }
            _makerFrames.Add(new MakerFrame(_activeModel.Keys.Count)); RefreshMakerList();
            int frameCount = _makerFrames.Count;
            SetTarget(original == "l99" ? "f75" : "l99", true);
            SetTarget(original, true);
            if (_makerFrames.Count != frameCount || _swLive.Checked) throw new Exception("Timeline or live switch changed on reconnect.");

            var sharedId = Guid.NewGuid();
            var usb = new HidDeviceInfo { VendorId = 0x0c45, ProductId = 0x800a, ProductString = "AULA-S75Pro", ContainerId = sharedId, FeatureReportByteLength = 65, UsagePage = 0xff13, DevicePath = "control1" };
            var screen = new HidDeviceInfo { VendorId = usb.VendorId, ProductId = usb.ProductId, ContainerId = sharedId, ProductString = usb.ProductString, OutputReportByteLength = 4097, UsagePage = 0xff68, DevicePath = "screen1" };
            var other = new HidDeviceInfo { VendorId = usb.VendorId, ProductId = usb.ProductId, ProductString = "AULA F75 MAX", ContainerId = Guid.NewGuid(), FeatureReportByteLength = 65, UsagePage = 0xff13, DevicePath = "control2" };
            var radio = new HidDeviceInfo { VendorId = 0x05ac, ProductId = 0x024f, InterfaceNumber = 3, ContainerId = Guid.NewGuid(), InputReportByteLength = 33, OutputReportByteLength = 33, UsagePage = 0xff01, DevicePath = "radio" };
            var devices = DeviceScanner.FromInterfaces(new List<HidDeviceInfo> { screen, other, usb, radio }, new AppSettings());
            var wired = DeviceScanner.Pick(devices, "s75pro", false, "auto");
            if (wired.PrimaryHid != usb || wired.AllMatchingHids.Count != 2 || !wired.AllMatchingHids.Contains(screen)
                || DeviceScanner.Pick(devices,"s75pro",true,"dongle").PrimaryHid != radio
                || DeviceScanner.Pick(devices,"f75max",true,"auto").PrimaryHid != other
                || DeviceScanner.Pick(devices,"nova75",true,"auto").Link != ConnectionLink.Simulated)
                throw new Exception("Connection selection mixed physical interfaces or ignored manual preview.");
        }
    }
}
#endif

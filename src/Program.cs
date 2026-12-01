using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("KeyLuma")]
[assembly: AssemblyProduct("KeyLuma")]
[assembly: AssemblyDescription("Ứng dụng chỉnh đèn bàn phím AULA")]
[assembly: AssemblyVersion("1.3.0.0")]

namespace KeyLuma
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
#if KEYLUMA_QA
            if (args.Length == 2 && args[0] == "--check") return Check(args[1]);
            if (args.Length == 6 && args[0] == "--preview")
            {
                try
                {
                    var app = new Application();
                    var window = new StudioWindow(null, Path.Combine(Path.GetDirectoryName(args[1]), "preview-settings.json"));
                    window.ExportPreview(args[1], Int32.Parse(args[2]), Int32.Parse(args[3]), Int32.Parse(args[4]), args[5] == "usb");
                    return 0;
                }
                catch (Exception error) { File.WriteAllText(args[1] + ".error.txt", error.ToString()); return 1; }
            }
#endif
            using (var mutex = new Mutex(false, @"Local\KeyLuma-Desktop"))
            {
                try { if (!mutex.WaitOne(0)) return 0; }
                catch (AbandonedMutexException) { }
                try
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                    var window = new StudioWindow(new KeyboardService(), Preferences.DefaultPath);
                    var work = SystemParameters.WorkArea;
                    window.Width = Math.Min(window.Width, work.Width - 24);
                    window.Height = Math.Min(window.Height, work.Height - 18);
                    return app.Run(window);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

#if KEYLUMA_QA
        private static int Check(string path)
        {
            var service = new KeyboardService();
            string temporary = Path.Combine(Path.GetDirectoryName(path), "self-test-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var preferences = Preferences.Load(temporary);
                preferences.Profiles.Add(Look.Presets[1].Copy());
                preferences.Draft = Look.Presets[3].Copy();
                preferences.Save(temporary);
                preferences.Save(temporary);
                var loaded = Preferences.Load(temporary);
                if (!loaded.Draft.Matches(Look.Presets[3]) || !loaded.Profiles.Last().Matches(Look.Presets[1])) throw new Exception("Profile round-trip failed.");
                var usb = NativeLighting.UsbPayload(Look.Presets[0], LightEffect.All[0]);
                if (usb.Length != 65 || usb[0] != 0 || usb[1] != 16 || usb[2] != 0xA7 || usb[3] != 0x8B || usb[4] != 0xFA ||
                    usb[10] != 4 || usb[11] != 3 || usb[63] != 0xAA || usb[64] != 0x55)
                    throw new Exception("USB lighting report mismatch.");
                Validate.Advanced(Path.GetDirectoryName(path));
                var radio = NativeLighting.RadioLighting(Look.Presets[0], LightEffect.All[0]);
                if (radio.Length != 33 || radio[0] != 0 || radio[1] != 5 || radio[2] != 16 || radio[4] != 16 ||
                    radio[5] != 0xA7 || radio[18] != 0xAA || radio[19] != 0x55 || radio[32] != 0x57)
                    throw new Exception("2.4 GHz RGB report mismatch.");
                var ui = new Application();
                var window = new StudioWindow(null, temporary);
                window.ValidateInteraction();
                window.ValidateLive(Path.GetDirectoryName(path));
                window.Close();
                var results = KeyboardModelInfo.All.Select(model =>
                {
                    var device = service.Check(model.Id).GetAwaiter().GetResult();
                    return model.Name + ": " + device.Link + " / " + device.CanApply + " / " + device.Detail;
                });
                File.WriteAllLines(path, new[] { "Profile storage and model-specific drafts passed", "F75 mode patch passed",
                    "S75 Pro USB payload passed", "S75 Pro 2.4 GHz payload passed",
                    "Per-key colors, Base/Fn mappings, stable macro slots and animated TFT encoding passed",
                    "Model names, shared-ID disambiguation and optional keyboard layouts passed",
                    "Preset, swatch, brightness, saved profile and key test passed",
                    "All nine Studio pages, GIF export/decode, animated per-key sampling, masks, brightness, timeline retention, port release, and connection selection passed" }.Concat(results));
                return 0;
            }
            catch (Exception error) { File.WriteAllText(path, error.ToString()); return 1; }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
#endif
    }
}





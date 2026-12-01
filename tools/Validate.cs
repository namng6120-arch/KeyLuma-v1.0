using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AulaRgbStudio;

namespace KeyLuma
{
    internal sealed partial class StudioWindow
    {
        internal void ValidateLive(string folder)
        {
            ShowPage(FirstLivePage);
            foreach (string route in LivePages)
            {
                ShowPage(FirstLivePage + Array.IndexOf(LivePages, route));
                if (liveHeading.Text != Pages[page] || liveHost.Child != live) throw new Exception("Live page not mounted: " + route);
            }
            live.ValidatePlayback(folder);
            ShowPage(0);
            if (live.ActiveLink != ConnectionLink.Simulated) throw new Exception("The configuration page did not release the live port.");
            ShowPage(FirstLivePage);
            ShowPage(0);
        }

        internal void ValidateInteraction()
        {
            ShowPage(0);
            presetButtons[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!Draft.Matches(Look.Presets[2])) throw new Exception("A selected preset did not update the draft.");
            swatchButtons[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            brightnessSlider.Value = 3;
            if (Draft.Hex != "#43DED1" || Draft.Brightness != 3) throw new Exception("Swatch or slider did not update the draft.");
            ShowPage(1);
            profileName.Text = "Cấu hình kiểm tra";
            SaveProfile();
            Look saved = state.Profiles.First();
            if (saved.Name != "Cấu hình kiểm tra" || saved.Brightness != 3 || saved.Hex != "#43DED1") throw new Exception("Profile action failed.");
            ShowPage(2);
            if (board.SetPressed(Key.A, true) != "A" || board.PressCount != 1) throw new Exception("Key tester did not record A.");
            board.Reset();
            if (board.PressCount != 0) throw new Exception("Key tester did not clear.");
        }

    }

    internal static class Validate
    {
        internal static void Advanced(string folder)
        {
            var descriptors = new[] { "AULA-S75Pro", "AULA-F75 5.0 KB", "AULA F75 MAX", "AULA NOVA 75", "AULA-L99", "AULA F99 Pro" };
            for (int index = 0; index < descriptors.Length; index++)
            {
                var matching = KeyboardModelInfo.All.Where(model => model.Matches(descriptors[index])).ToArray();
                if (matching.Length != 1 || matching[0] != KeyboardModelInfo.All[index]) throw new Exception("Ambiguous keyboard descriptor: " + descriptors[index]);
            }
            foreach (string other in new[] { "AULA F75 HE", "AULA F75 Pro", "EPOMAKER EA75 Max", "USB Keyboard", "2.4G Dongle" })
                if (KeyboardModelInfo.All.Any(model => model.Matches(other))) throw new Exception("Unsupported descriptor was accepted: " + other);
            if (OptionalLayouts.F99Pro.Length < 95 || OptionalLayouts.L99.Length < 80) throw new Exception("Extended keyboard layout incomplete.");
            string multi = Path.Combine(folder, "checks-multi.json");
            try
            {
                var prefs = Preferences.Load(multi);
                prefs.Model = "l99";
                prefs.OtherDrafts["l99"] = Look.Presets[1].Copy();
                prefs.S75.Fn["26"] = new S75Binding { Kind = "key", Shortcut = "Ctrl+C" };
                prefs.Save(multi);
                var restored = Preferences.Load(multi);
                if (restored.Model != "l99" || !restored.OtherDrafts["l99"].Matches(Look.Presets[1]) || restored.S75.Fn["26"].Value != 0)
                    throw new Exception("Combined settings did not round-trip.");
            }
            finally { if (File.Exists(multi)) File.Delete(multi); }
            var f75 = NativeLighting.F75Patch(new byte[520], Look.Presets[0], LightEffect.All[0]);
            if (f75[0] != 6 || f75[1] != 4 || f75[18] != 12 || f75[90] != 7 || f75[91] != 0x20) throw new Exception("F75 effect conversion failed.");
            if (S75Keys.All.Length != 80 || S75Keys.All.Select(key => key.Index).Distinct().Count() != 80)
                throw new Exception("Hub keyboard table mismatch.");
            var color = S75Job.Colors(new Dictionary<string, string> { { "26", "#43DED1" } }, 4);
            int w = 39 * 4;
            if (color.Data[w] != 39 || color.Data[w + 1] != 0x43 || color.Data[w + 2] != 0xDE ||
                color.Data[w + 3] != 0xD1 || color.Data[575] != 0x55 || color.PerKeyMode()[0] != 0x80)
                throw new Exception("Per-key lighting packet mismatch.");
            var bindings = new Dictionary<string, S75Binding> { { "26", new S75Binding { Kind = "key", Shortcut = "Ctrl+Shift+C" } },
                { "4", new S75Binding { Kind = "macro", Value = 7 } } };
            var map = S75Job.Keymap(true, bindings);
            if (map.Kind != S75JobKind.Fn || !S75Job.Keymap(false, bindings).Data.SequenceEqual(map.Data) ||
                !map.Data.Skip(w).Take(4).SequenceEqual(new byte[] { 2, 3, 6, 0 }) ||
                !map.Data.Skip(56 * 4).Take(4).SequenceEqual(new byte[] { 6, 7, 0, 1 }))
                throw new Exception("Onboard mapping mismatch.");
            var macro = S75Job.Macros(new[] { new S75Macro { Slot = 7, Name = "Fixture", Script = "Ctrl+C\nwait 150\ndown A\nup A" } });
            if (macro.Data[0] != 255 || macro.Data[28] != 144 || macro.Data[29] != 1 || macro.Data[400] != 7 || macro.Data[411] != 0xB0 ||
                macro.MacroPackets(64).Length % 64 != 0 || macro.MacroPackets(28).Last() != 0x55)
                throw new Exception("Macro slot or payload mismatch.");
            try { S75Macro.Events("down A"); throw new Exception("A held key was accepted."); }
            catch (FormatException) { }
            string media = Path.Combine(folder, "tft-check.gif");
            File.WriteAllBytes(media, new byte[] {
                71,73,70,56,57,97,1,0,1,0,128,0,0,255,0,0,0,0,255,
                33,249,4,4,4,0,0,0,44,0,0,0,0,1,0,1,0,0,2,2,68,1,0,
                33,249,4,4,12,0,0,0,44,0,0,0,0,1,0,1,0,0,2,2,76,1,0,59
            });
            var decoded = S75Animation.Load(media, true);
            int center = (120 * 135 + 67) * 2;
            if (decoded.Preview.Length != 2 || decoded.DeviceImage[0] != 2 || decoded.DeviceImage[1] != 20 || decoded.DeviceImage[2] != 60 ||
                decoded.DeviceImage[256 + center + 1] != 0xF8 || decoded.DeviceImage[256 + 64800 + center] != 31 || decoded.DeviceImage.Length % 4096 != 0)
                throw new Exception(String.Format("GIF mismatch frames={0} header={1},{2},{3} center={4},{5},{6},{7} size={8}.", decoded.Preview.Length, decoded.DeviceImage[0], decoded.DeviceImage[1], decoded.DeviceImage[2], decoded.DeviceImage[256 + center], decoded.DeviceImage[256 + center + 1], decoded.DeviceImage[256 + 64800 + center], decoded.DeviceImage[256 + 64800 + center + 1], decoded.DeviceImage.Length));
        }
    }
}



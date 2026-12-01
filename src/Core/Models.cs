using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace KeyLuma
{
    internal sealed class LightEffect
    {
        internal readonly string Id, Name, Description;
        internal readonly int S75, F75;
        internal readonly bool HasColor, HasSpeed;

        internal LightEffect(string id, string name, string description, int s75, int f75, bool color, bool speed)
        {
            Id = id; Name = name; Description = description; S75 = s75; F75 = f75; HasColor = color; HasSpeed = speed;
        }

        internal static readonly LightEffect[] All = {
            new LightEffect("flow", "Sóng chuyển động", "Dải sáng lướt qua các hàng phím.", 16, 13, true, true),
            new LightEffect("static", "Sáng tĩnh", "Một màu cố định trên toàn bàn phím.", 1, 1, true, false),
            new LightEffect("breath", "Nhịp thở", "Đèn sáng dần rồi dịu xuống theo nhịp.", 7, 2, true, true),
            new LightEffect("ripple", "Gợn sóng", "Sóng sáng lan ra khi bạn nhấn phím.", 15, 7, true, true),
            new LightEffect("twinkle", "Lấp lánh", "Các phím được chiếu sáng xen kẽ.", 4, 8, true, true),
            new LightEffect("reactive", "Theo phím bấm", "Đèn phản hồi theo từng lần gõ.", 2, 12, true, true),
            new LightEffect("spectrum", "Quang phổ", "Chuyển giữa các màu RGB của bàn phím.", 8, 3, false, true),
            new LightEffect("off", "Tắt đèn", "Tắt đèn nền của các phím.", 0, 0, false, false)
        };

        internal static LightEffect Find(string id) { return All.FirstOrDefault(effect => effect.Id == id) ?? All[0]; }
    }

    public sealed class Look
    {
        public string Name { get; set; }
        public string EffectId { get; set; }
        public string Hex { get; set; }
        public int Brightness { get; set; }
        public int Speed { get; set; }

        internal static readonly Look[] Presets = {
            Make("Tinh vân", "flow", "#A78BFA", 4, 3),
            Make("Thủy triều", "breath", "#43DED1", 4, 2),
            Make("Hoàng hôn", "static", "#FF946D", 4, 2),
            Make("Cực quang", "spectrum", "#81A8FF", 4, 3)
        };
        internal static Look Make(string name, string effect, string color, int brightness, int speed)
        {
            return new Look { Name = name, EffectId = effect, Hex = color, Brightness = brightness, Speed = speed };
        }
        internal Look Copy() { return Make(Name, EffectId, Hex, Brightness, Speed); }
        internal bool Matches(Look other) { return EffectId == other.EffectId && Hex == other.Hex && Brightness == other.Brightness && Speed == other.Speed; }
        internal static bool IsHex(string value) { return value != null && Regex.IsMatch(value, @"^#[0-9A-Fa-f]{6}\z"); }
        internal static int Level(int value) { return Math.Min(5, Math.Max(0, value)); }
        internal bool IsValid() { return !String.IsNullOrWhiteSpace(Name) && Name.Length <= 36 && IsHex(Hex) && LightEffect.All.Any(effect => effect.Id == EffectId) && Level(Brightness) == Brightness && Level(Speed) == Speed; }
        internal Color Color { get { return (Color)ColorConverter.ConvertFromString(IsHex(Hex) ? Hex : "#A78BFA"); } }
    }

    public sealed class Preferences
    {
        public string Model { get; set; }
        public bool ManualModel { get; set; }
        public Look Draft { get; set; }
        public Look F75Draft { get; set; }
        public Dictionary<string, Look> OtherDrafts { get; set; }
        public List<Look> Profiles { get; set; }
        public S75Settings S75 { get; set; }
        internal static readonly string DefaultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyLuma", "settings.json");

        internal static Preferences Load(string path)
        {
            Preferences state = null;
            try { if (File.Exists(path) && new FileInfo(path).Length < 1000000) state = new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(path)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            state = state ?? new Preferences();
            if (KeyboardModelInfo.Find(state.Model) == null) state.Model = "s75pro";
            if (state.Draft == null || !state.Draft.IsValid()) state.Draft = Look.Presets[0].Copy();
            if (state.F75Draft == null || !state.F75Draft.IsValid()) state.F75Draft = Look.Presets[0].Copy();
            state.Profiles = (state.Profiles ?? new List<Look>()).Where(item => item != null && item.IsValid()).Take(50).ToList();
            state.OtherDrafts = (state.OtherDrafts ?? new Dictionary<string, Look>())
                .Where(item => KeyboardModelInfo.Find(item.Key) != null && item.Value != null && item.Value.IsValid())
                .ToDictionary(item => item.Key, item => item.Value);
            state.S75 = S75Settings.Normalize(state.S75);
            return state;
        }

        internal void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, new JavaScriptSerializer().Serialize(this));
            const int replaceExisting = 1, writeThrough = 8;
            if (!MoveFileEx(temporary, path, replaceExisting | writeThrough))
                throw new IOException("Could not replace the settings file.", new Win32Exception(Marshal.GetLastWin32Error()));
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string source, string destination, int flags);
    }
}



using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace AulaRgbStudio
{
    public struct RgbColor
    {
        public byte R;
        public byte G;
        public byte B;

        public RgbColor(byte r, byte g, byte b)
        {
            R = r; G = g; B = b;
        }

        public static RgbColor Black { get { return new RgbColor(0, 0, 0); } }
        public static RgbColor White { get { return new RgbColor(255, 255, 255); } }

        public bool EqualsRgb(RgbColor other)
        {
            return R == other.R && G == other.G && B == other.B;
        }

        public System.Drawing.Color ToDrawingColor()
        {
            return System.Drawing.Color.FromArgb(255, R, G, B);
        }

        public static RgbColor FromDrawingColor(System.Drawing.Color c)
        {
            return new RgbColor(c.R, c.G, c.B);
        }
    }

    public enum KeyboardProtocol
    {
        Auto,
        Aula04,     // S75 Pro, Nova 75 (Sonix), F75 Max, L99
        G5kb,       // F75, F99, Nova 75 (Sinowealth)
        Simulated
    }

    public enum ConnectionLink
    {
        None,
        Usb,
        Dongle24G,
        Simulated
    }

    public enum ConnectionPreference
    {
        Auto,
        Dongle24G,
        UsbCable
    }

    public class UsbIdSpec
    {
        public ushort VendorId { get; set; }
        public ushort ProductId { get; set; }
        public string Role { get; set; } // "usb" or "dongle"
        public int PreferredInterface { get; set; }
        public ushort PreferredUsagePage { get; set; }

        public UsbIdSpec() { PreferredInterface = -1; }

        public UsbIdSpec(ushort vid, ushort pid, string role, int iface = -1, ushort usagePage = 0)
        {
            VendorId = vid;
            ProductId = pid;
            Role = role;
            PreferredInterface = iface;
            PreferredUsagePage = usagePage;
        }
    }

    public class KeyDef
    {
        public int Code { get; set; }
        public string Name { get; set; }
        public int KeyIndex { get; set; }
        public int LightIndex { get; set; }
        public float X { get; set; }
        public float Y { get; set; }
        public float W { get; set; }
        public float H { get; set; }

        public KeyDef() { }
        public KeyDef(int code, string name, int idx, int light, float x, float y, float w, float h)
        {
            Code = code; Name = name; KeyIndex = idx; LightIndex = light;
            X = x; Y = y; W = w; H = h;
        }
    }

    public class BuiltInModeDef
    {
        public int Mode { get; set; }
        public int HwValue { get; set; }
        public string Name { get; set; }
        public BuiltInModeDef(int mode, string name, int hw = -1)
        {
            Mode = mode; Name = name; HwValue = hw >= 0 ? hw : mode;
        }
        public override string ToString() { return Name; }
    }

    public class ScreenSpec
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public int HeadLength { get; set; }
        public int MaxFrames { get; set; }
        public int ChunkSize { get; set; }
    }

    public class KeyboardModel
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string FormFactor { get; set; }
        public string Tagline { get; set; }
        public KeyboardProtocol Protocol { get; set; }
        public List<UsbIdSpec> UsbIds { get; set; }
        public List<KeyDef> Keys { get; set; }
        public List<BuiltInModeDef> BuiltInModes { get; set; }
        public bool HasSideBar { get; set; }
        public bool HasClock { get; set; }
        public bool HasKnob { get; set; }
        public float KnobX { get; set; }
        public float KnobY { get; set; }
        public ScreenSpec Screen { get; set; }
        public float ScreenX { get; set; }
        public float ScreenY { get; set; }
        public float ScreenW { get; set; }
        public float ScreenH { get; set; }
        public int MaxBrightness { get; set; }
        public int MaxSpeed { get; set; }

        public float MinX { get; private set; }
        public float MinY { get; private set; }
        public float MaxX { get; private set; }
        public float MaxY { get; private set; }

        public void ComputeBounds()
        {
            if (Keys == null || Keys.Count == 0)
            {
                MinX = 0; MinY = 0; MaxX = 640; MaxY = 260;
                return;
            }
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < Keys.Count; i++)
            {
                var k = Keys[i];
                if (k.X < minX) minX = k.X;
                if (k.Y < minY) minY = k.Y;
                if (k.X + k.W > maxX) maxX = k.X + k.W;
                if (k.Y + k.H > maxY) maxY = k.Y + k.H;
            }
            if (HasKnob)
            {
                if (KnobX + 20 > maxX) maxX = KnobX + 20;
                if (KnobY - 20 < minY) minY = KnobY - 20;
            }
            if (Screen != null && ScreenW > 0)
            {
                if (ScreenX + ScreenW > maxX) maxX = ScreenX + ScreenW;
                if (ScreenY < minY) minY = ScreenY;
            }
            MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY;
        }
    }

    /// <summary>
    /// Crisp unit-grid layout generator (1u = 42px, gap = 4px) so NO two keycaps or badges ever overlap!
    /// Includes 6 flagship AULA keyboards: S75 Pro, F75, Nova 75, F75 Max, F99 Pro, L99.
    /// </summary>
    public static class KeyboardCatalog
    {
        private const float U = 42f;
        private const float GAP = 4f;

        private static KeyDef K(int code, string name, int lightIdx, float ux, float uy, float uw = 1f, float uh = 1f)
        {
            return new KeyDef(code, name, lightIdx, lightIdx, ux * U, uy * U, uw * U - GAP, uh * U - GAP);
        }

        public static List<KeyboardModel> AllBuiltIn()
        {
            return new List<KeyboardModel>
            {
                CreateS75Pro(),
                CreateF75(),
                CreateNova75(),
                CreateF75Max(),
                CreateF99Pro(),
                CreateL99()
            };
        }

        public static KeyboardModel CreateById(string id)
        {
            switch ((id ?? "").ToLowerInvariant())
            {
                case "f75": return CreateF75();
                case "nova75": return CreateNova75();
                case "f75max": return CreateF75Max();
                case "f99pro": return CreateF99Pro();
                case "l99": return CreateL99();
                default: return CreateS75Pro();
            }
        }

        public static KeyboardModel CreateS75Pro()
        {
            var m = new KeyboardModel
            {
                Id = "s75pro",
                Name = "AULA S75 Pro",
                FormFactor = "75% · 80 Phím",
                Tagline = "TFT 1.14\" + Núm xoay · USB-C & 2.4G Dongle",
                Protocol = KeyboardProtocol.Aula04,
                HasSideBar = true,
                HasClock = true,
                HasKnob = true,
                KnobX = 15.65f * U,
                KnobY = 0.45f * U,
                Screen = new ScreenSpec { Width = 135, Height = 240, HeadLength = 256, MaxFrames = 141, ChunkSize = 4096 },
                ScreenX = 15.18f * U,
                ScreenY = 3.25f * U,
                ScreenW = 1.0f * U - GAP,
                ScreenH = 1.95f * U - GAP,
                MaxBrightness = 5,
                MaxSpeed = 5,
                UsbIds = new List<UsbIdSpec>
                {
                    new UsbIdSpec(0x0C45, 0x800A, "usb", 3),
                    new UsbIdSpec(0x0C45, 0xFEFE, "dongle", 3),
                    new UsbIdSpec(0x05AC, 0x024F, "dongle", 3)
                },
                Keys = BuildS75GridKeys(),
                BuiltInModes = Aula04Modes()
            };
            m.ComputeBounds();
            return m;
        }

        public static KeyboardModel CreateF75()
        {
            var m = new KeyboardModel
            {
                Id = "f75",
                Name = "AULA F75",
                FormFactor = "75% · 80 Phím",
                Tagline = "Núm xoay kim loại · USB-C & 2.4G Turbo (~18 FPS)",
                Protocol = KeyboardProtocol.G5kb,
                HasSideBar = false,
                HasClock = false,
                HasKnob = true,
                KnobX = 15.65f * U,
                KnobY = 0.45f * U,
                Screen = null,
                MaxBrightness = 9,
                MaxSpeed = 4,
                UsbIds = new List<UsbIdSpec>
                {
                    new UsbIdSpec(0x258A, 0x010C, "usb", -1, 0xFF00),
                    new UsbIdSpec(0x3554, 0xFA09, "dongle", 1, 0xFF02)
                },
                Keys = BuildF75GridKeys(),
                BuiltInModes = G5kbModes()
            };
            m.ComputeBounds();
            return m;
        }

        public static KeyboardModel CreateNova75()
        {
            var m = CreateS75Pro();
            m.Id = "nova75";
            m.Name = "AULA Nova 75";
            m.FormFactor = "75% · 80 Phím";
            m.Tagline = "TFT 1.14\" + Núm xoay · Dual-Protocol USB & 2.4G";
            m.Protocol = KeyboardProtocol.Auto;
            m.UsbIds = new List<UsbIdSpec>
            {
                new UsbIdSpec(0x0C45, 0x800A, "usb", 3),
                new UsbIdSpec(0x0C45, 0xFEFE, "dongle", 3),
                new UsbIdSpec(0x05AC, 0x024F, "dongle", 3),
                new UsbIdSpec(0x258A, 0x010C, "usb", -1, 0xFF00),
                new UsbIdSpec(0x3554, 0xFA09, "dongle", 1, 0xFF02)
            };
            m.ComputeBounds();
            return m;
        }

        public static KeyboardModel CreateF75Max()
        {
            var m = CreateS75Pro();
            m.Id = "f75max";
            m.Name = "AULA F75 Max";
            m.FormFactor = "75% · 80 Phím";
            m.Tagline = "TFT Screen + Núm xoay · Bản nâng cấp F75 USB & 2.4G";
            m.Protocol = KeyboardProtocol.Auto;
            m.ScreenX = 14.05f * U;
            m.ScreenY = 0.0f * U;
            m.ScreenW = 1.05f * U - GAP;
            m.ScreenH = 1.0f * U - GAP;
            m.UsbIds = new List<UsbIdSpec>
            {
                new UsbIdSpec(0x0C45, 0x800A, "usb", 3),
                new UsbIdSpec(0x05AC, 0x024F, "dongle", 3),
                new UsbIdSpec(0x258A, 0x010C, "usb", -1, 0xFF00),
                new UsbIdSpec(0x3554, 0xFA09, "dongle", 1, 0xFF02)
            };
            m.ComputeBounds();
            return m;
        }

        public static KeyboardModel CreateF99Pro()
        {
            var m = new KeyboardModel
            {
                Id = "f99pro",
                Name = "AULA F99 Pro",
                FormFactor = "96% · 99 Phím",
                Tagline = "Full Numpad + Núm xoay · Gasket Tri-mode USB & 2.4G",
                Protocol = KeyboardProtocol.Auto,
                HasSideBar = false,
                HasClock = false,
                HasKnob = true,
                KnobX = 18.65f * U,
                KnobY = 0.45f * U,
                Screen = null,
                MaxBrightness = 9,
                MaxSpeed = 4,
                UsbIds = new List<UsbIdSpec>
                {
                    new UsbIdSpec(0x258A, 0x010C, "usb", -1, 0xFF00),
                    new UsbIdSpec(0x3554, 0xFA09, "dongle", 1, 0xFF02),
                    new UsbIdSpec(0x0C45, 0x800A, "usb", 3),
                    new UsbIdSpec(0x05AC, 0x024F, "dongle", 3)
                },
                Keys = BuildF99ProGridKeys(),
                BuiltInModes = G5kbModes()
            };
            m.ComputeBounds();
            return m;
        }

        public static KeyboardModel CreateL99()
        {
            var m = new KeyboardModel
            {
                Id = "l99",
                Name = "AULA L99",
                FormFactor = "80% · 84 Phím",
                Tagline = "Màn hình cảm ứng 3.5\" (320×480) · Aula04 USB & 2.4G",
                Protocol = KeyboardProtocol.Aula04,
                HasSideBar = false,
                HasClock = true,
                HasKnob = false,
                Screen = new ScreenSpec { Width = 320, Height = 480, HeadLength = 256, MaxFrames = 200, ChunkSize = 4096 },
                ScreenX = 16.35f * U,
                ScreenY = 0.0f * U,
                ScreenW = 2.6f * U,
                ScreenH = 6.2f * U - GAP,
                MaxBrightness = 5,
                MaxSpeed = 5,
                UsbIds = new List<UsbIdSpec>
                {
                    new UsbIdSpec(0x0C45, 0x800A, "usb", 3),
                    new UsbIdSpec(0x05AC, 0x024F, "dongle", 3)
                },
                Keys = BuildL99GridKeys(),
                BuiltInModes = Aula04Modes()
            };
            m.ComputeBounds();
            return m;
        }

        // ---- CLEAN UNIT-GRID LAYOUTS (ZERO OVERLAPPING KEYS!) ----

        private static List<KeyDef> BuildS75GridKeys()
        {
            return new List<KeyDef>
            {
                // Row 0: Esc, F1-F4, F5-F8, F9-F12, Del (gap for Knob on right!)
                K(41, "Esc", 1, 0f, 0f),
                K(58, "F1", 2, 1.25f, 0f), K(59, "F2", 3, 2.25f, 0f), K(60, "F3", 4, 3.25f, 0f), K(61, "F4", 5, 4.25f, 0f),
                K(62, "F5", 6, 5.5f, 0f), K(63, "F6", 7, 6.5f, 0f), K(64, "F7", 8, 7.5f, 0f), K(65, "F8", 9, 8.5f, 0f),
                K(66, "F9", 10, 9.75f, 0f), K(67, "F10", 11, 10.75f, 0f), K(68, "F11", 12, 11.75f, 0f), K(69, "F12", 13, 12.75f, 0f),
                K(76, "Del", 119, 14.0f, 0f),

                // Row 1: ` 1..0 - = Bksp | Home
                K(53, "`", 19, 0f, 1.25f), K(30, "1", 20, 1f, 1.25f), K(31, "2", 21, 2f, 1.25f), K(32, "3", 22, 3f, 1.25f),
                K(33, "4", 23, 4f, 1.25f), K(34, "5", 24, 5f, 1.25f), K(35, "6", 25, 6f, 1.25f), K(36, "7", 26, 7f, 1.25f),
                K(37, "8", 27, 8f, 1.25f), K(38, "9", 28, 9f, 1.25f), K(39, "0", 29, 10f, 1.25f), K(45, "-", 30, 11f, 1.25f),
                K(46, "=", 31, 12f, 1.25f), K(42, "Bksp", 103, 13f, 1.25f, 2f), K(74, "Home", 117, 15.2f, 1.25f),

                // Row 2: Tab Q..P [ ] \ | End
                K(43, "Tab", 37, 0f, 2.25f, 1.5f), K(20, "Q", 38, 1.5f, 2.25f), K(26, "W", 39, 2.5f, 2.25f), K(8, "E", 40, 3.5f, 2.25f),
                K(21, "R", 41, 4.5f, 2.25f), K(23, "T", 42, 5.5f, 2.25f), K(28, "Y", 43, 6.5f, 2.25f), K(24, "U", 44, 7.5f, 2.25f),
                K(12, "I", 45, 8.5f, 2.25f), K(18, "O", 46, 9.5f, 2.25f), K(19, "P", 47, 10.5f, 2.25f), K(47, "[", 48, 11.5f, 2.25f),
                K(48, "]", 49, 12.5f, 2.25f), K(49, "\\", 67, 13.5f, 2.25f, 1.5f), K(77, "End", 120, 15.2f, 2.25f),

                // Row 3: Caps A..L ; ' Enter (TFT screen badge sits cleanly at col 15.2!)
                K(57, "Caps", 55, 0f, 3.25f, 1.75f), K(4, "A", 56, 1.75f, 3.25f), K(22, "S", 57, 2.75f, 3.25f), K(7, "D", 58, 3.75f, 3.25f),
                K(9, "F", 59, 4.75f, 3.25f), K(10, "G", 60, 5.75f, 3.25f), K(11, "H", 61, 6.75f, 3.25f), K(13, "J", 62, 7.75f, 3.25f),
                K(14, "K", 63, 8.75f, 3.25f), K(15, "L", 64, 9.75f, 3.25f), K(51, ";", 65, 10.75f, 3.25f), K(52, "'", 66, 11.75f, 3.25f),
                K(40, "Enter", 85, 12.75f, 3.25f, 2.25f),

                // Row 4: LShift Z../ RShift | Up
                K(225, "Shift", 73, 0f, 4.25f, 2.25f), K(29, "Z", 74, 2.25f, 4.25f), K(27, "X", 75, 3.25f, 4.25f), K(6, "C", 76, 4.25f, 4.25f),
                K(25, "V", 77, 5.25f, 4.25f), K(5, "B", 78, 6.25f, 4.25f), K(17, "N", 79, 7.25f, 4.25f), K(16, "M", 80, 8.25f, 4.25f),
                K(54, ",", 81, 9.25f, 4.25f), K(55, ".", 82, 10.25f, 4.25f), K(56, "/", 83, 11.25f, 4.25f), K(229, "Shift", 84, 12.25f, 4.25f, 1.75f),
                K(82, "↑", 101, 14.15f, 4.4f),

                // Row 5: Ctrl Win Alt Space RAlt Fn RCtrl | Left Down Right
                K(224, "Ctrl", 91, 0f, 5.25f, 1.25f), K(227, "Win", 92, 1.25f, 5.25f, 1.25f), K(226, "Alt", 93, 2.5f, 5.25f, 1.25f),
                K(44, "Space", 94, 3.75f, 5.25f, 6.25f),
                K(230, "Alt", 95, 10.0f, 5.25f, 1f), K(175, "Fn", 96, 11.0f, 5.25f, 1f), K(228, "Ctrl", 98, 12.0f, 5.25f, 1f),
                K(80, "←", 99, 13.15f, 5.4f), K(81, "↓", 100, 14.15f, 5.4f), K(79, "→", 102, 15.15f, 5.4f)
            };
        }

        private static List<KeyDef> BuildF75GridKeys()
        {
            // Exact Sinowealth column-major light indices, placed on our crisp non-overlapping 75% unit grid!
            return new List<KeyDef>
            {
                K(41, "Esc", 0, 0f, 0f),
                K(58, "F1", 12, 1.25f, 0f), K(59, "F2", 18, 2.25f, 0f), K(60, "F3", 24, 3.25f, 0f), K(61, "F4", 30, 4.25f, 0f),
                K(62, "F5", 36, 5.5f, 0f), K(63, "F6", 42, 6.5f, 0f), K(64, "F7", 48, 7.5f, 0f), K(65, "F8", 54, 8.5f, 0f),
                K(66, "F9", 60, 9.75f, 0f), K(67, "F10", 66, 10.75f, 0f), K(68, "F11", 72, 11.75f, 0f), K(69, "F12", 78, 12.75f, 0f),

                K(53, "`", 1, 0f, 1.25f), K(30, "1", 7, 1f, 1.25f), K(31, "2", 13, 2f, 1.25f), K(32, "3", 19, 3f, 1.25f),
                K(33, "4", 25, 4f, 1.25f), K(34, "5", 31, 5f, 1.25f), K(35, "6", 37, 6f, 1.25f), K(36, "7", 43, 7f, 1.25f),
                K(37, "8", 49, 8f, 1.25f), K(38, "9", 55, 9f, 1.25f), K(39, "0", 61, 10f, 1.25f), K(45, "-", 67, 11f, 1.25f),
                K(46, "=", 73, 12f, 1.25f), K(42, "Bksp", 79, 13f, 1.25f, 2f), K(76, "Del", 85, 15.2f, 1.25f),

                K(43, "Tab", 2, 0f, 2.25f, 1.5f), K(20, "Q", 8, 1.5f, 2.25f), K(26, "W", 14, 2.5f, 2.25f), K(8, "E", 20, 3.5f, 2.25f),
                K(21, "R", 26, 4.5f, 2.25f), K(23, "T", 32, 5.5f, 2.25f), K(28, "Y", 38, 6.5f, 2.25f), K(24, "U", 44, 7.5f, 2.25f),
                K(12, "I", 50, 8.5f, 2.25f), K(18, "O", 56, 9.5f, 2.25f), K(19, "P", 62, 10.5f, 2.25f), K(47, "[", 68, 11.5f, 2.25f),
                K(48, "]", 74, 12.5f, 2.25f), K(49, "\\", 80, 13.5f, 2.25f, 1.5f), K(75, "PgUp", 86, 15.2f, 2.25f),

                K(57, "Caps", 3, 0f, 3.25f, 1.75f), K(4, "A", 9, 1.75f, 3.25f), K(22, "S", 15, 2.75f, 3.25f), K(7, "D", 21, 3.75f, 3.25f),
                K(9, "F", 27, 4.75f, 3.25f), K(10, "G", 33, 5.75f, 3.25f), K(11, "H", 39, 6.75f, 3.25f), K(13, "J", 45, 7.75f, 3.25f),
                K(14, "K", 51, 8.75f, 3.25f), K(15, "L", 57, 9.75f, 3.25f), K(51, ";", 63, 10.75f, 3.25f), K(52, "'", 69, 11.75f, 3.25f),
                K(40, "Enter", 81, 12.75f, 3.25f, 2.25f), K(78, "PgDn", 87, 15.2f, 3.25f),

                K(225, "Shift", 4, 0f, 4.25f, 2.25f), K(29, "Z", 10, 2.25f, 4.25f), K(27, "X", 16, 3.25f, 4.25f), K(6, "C", 22, 4.25f, 4.25f),
                K(25, "V", 28, 5.25f, 4.25f), K(5, "B", 34, 6.25f, 4.25f), K(17, "N", 40, 7.25f, 4.25f), K(16, "M", 46, 8.25f, 4.25f),
                K(54, ",", 52, 9.25f, 4.25f), K(55, ".", 58, 10.25f, 4.25f), K(56, "/", 64, 11.25f, 4.25f), K(229, "Shift", 70, 12.25f, 4.25f, 1.75f),
                K(82, "↑", 82, 14.15f, 4.4f), K(77, "End", 88, 15.2f, 4.25f),

                K(224, "Ctrl", 5, 0f, 5.25f, 1.25f), K(227, "Win", 11, 1.25f, 5.25f, 1.25f), K(226, "Alt", 17, 2.5f, 5.25f, 1.25f),
                K(44, "Space", 35, 3.75f, 5.25f, 6.25f),
                K(240, "Fn", 53, 10.0f, 5.25f, 1.5f), K(228, "Ctrl", 59, 11.5f, 5.25f, 1.5f),
                K(80, "←", 77, 13.15f, 5.4f), K(81, "↓", 83, 14.15f, 5.4f), K(79, "→", 89, 15.15f, 5.4f)
            };
        }

        private static List<KeyDef> BuildF99ProGridKeys()
        {
            // Compact 96% layout (99 keys: full alphas + arrows + numpad + knob)
            var keys = new List<KeyDef>
            {
                K(41, "Esc", 0, 0f, 0f),
                K(58, "F1", 12, 1.25f, 0f), K(59, "F2", 18, 2.25f, 0f), K(60, "F3", 24, 3.25f, 0f), K(61, "F4", 30, 4.25f, 0f),
                K(62, "F5", 36, 5.4f, 0f), K(63, "F6", 42, 6.4f, 0f), K(64, "F7", 48, 7.4f, 0f), K(65, "F8", 54, 8.4f, 0f),
                K(66, "F9", 60, 9.55f, 0f), K(67, "F10", 66, 10.55f, 0f), K(68, "F11", 72, 11.55f, 0f), K(69, "F12", 78, 12.55f, 0f),
                K(76, "Del", 84, 13.7f, 0f), K(74, "Home", 90, 14.7f, 0f), K(77, "End", 96, 15.7f, 0f), K(75, "PgUp", 102, 16.7f, 0f),

                K(53, "`", 1, 0f, 1.2f), K(30, "1", 7, 1f, 1.2f), K(31, "2", 13, 2f, 1.2f), K(32, "3", 19, 3f, 1.2f),
                K(33, "4", 25, 4f, 1.2f), K(34, "5", 31, 5f, 1.2f), K(35, "6", 37, 6f, 1.2f), K(36, "7", 43, 7f, 1.2f),
                K(37, "8", 49, 8f, 1.2f), K(38, "9", 55, 9f, 1.2f), K(39, "0", 61, 10f, 1.2f), K(45, "-", 67, 11f, 1.2f),
                K(46, "=", 73, 12f, 1.2f), K(42, "Bksp", 79, 13f, 1.2f, 2f),
                K(83, "Num", 91, 15.2f, 1.2f), K(84, "/", 97, 16.2f, 1.2f), K(85, "*", 103, 17.2f, 1.2f), K(86, "-", 109, 18.2f, 1.2f),

                K(43, "Tab", 2, 0f, 2.2f, 1.5f), K(20, "Q", 8, 1.5f, 2.2f), K(26, "W", 14, 2.5f, 2.2f), K(8, "E", 20, 3.5f, 2.2f),
                K(21, "R", 26, 4.5f, 2.2f), K(23, "T", 32, 5.5f, 2.2f), K(28, "Y", 38, 6.5f, 2.2f), K(24, "U", 44, 7.5f, 2.2f),
                K(12, "I", 50, 8.5f, 2.2f), K(18, "O", 56, 9.5f, 2.2f), K(19, "P", 62, 10.5f, 2.2f), K(47, "[", 68, 11.5f, 2.2f),
                K(48, "]", 74, 12.5f, 2.2f), K(49, "\\", 80, 13.5f, 2.2f, 1.5f),
                K(95, "7", 92, 15.2f, 2.2f), K(96, "8", 98, 16.2f, 2.2f), K(97, "9", 104, 17.2f, 2.2f), K(87, "+", 110, 18.2f, 2.2f, 1f, 2f),

                K(57, "Caps", 3, 0f, 3.2f, 1.75f), K(4, "A", 9, 1.75f, 3.2f), K(22, "S", 15, 2.75f, 3.2f), K(7, "D", 21, 3.75f, 3.2f),
                K(9, "F", 27, 4.75f, 3.2f), K(10, "G", 33, 5.75f, 3.2f), K(11, "H", 39, 6.75f, 3.2f), K(13, "J", 45, 7.75f, 3.2f),
                K(14, "K", 51, 8.75f, 3.2f), K(15, "L", 57, 9.75f, 3.2f), K(51, ";", 63, 10.75f, 3.2f), K(52, "'", 69, 11.75f, 3.2f),
                K(40, "Enter", 81, 12.75f, 3.2f, 2.25f),
                K(92, "4", 93, 15.2f, 3.2f), K(93, "5", 99, 16.2f, 3.2f), K(94, "6", 105, 17.2f, 3.2f),

                K(225, "Shift", 4, 0f, 4.2f, 2.25f), K(29, "Z", 10, 2.25f, 4.2f), K(27, "X", 16, 3.25f, 4.2f), K(6, "C", 22, 4.25f, 4.2f),
                K(25, "V", 28, 5.25f, 4.2f), K(5, "B", 34, 6.25f, 4.2f), K(17, "N", 40, 7.25f, 4.2f), K(16, "M", 46, 8.25f, 4.2f),
                K(54, ",", 52, 9.25f, 4.2f), K(55, ".", 58, 10.25f, 4.2f), K(56, "/", 64, 11.25f, 4.2f), K(229, "Shift", 70, 12.25f, 4.2f, 1.75f),
                K(82, "↑", 82, 14.1f, 4.2f),
                K(89, "1", 94, 15.2f, 4.2f), K(90, "2", 100, 16.2f, 4.2f), K(91, "3", 106, 17.2f, 4.2f), K(88, "Ent", 112, 18.2f, 4.2f, 1f, 2f),

                K(224, "Ctrl", 5, 0f, 5.2f, 1.25f), K(227, "Win", 11, 1.25f, 5.2f, 1.25f), K(226, "Alt", 17, 2.5f, 5.2f, 1.25f),
                K(44, "Space", 35, 3.75f, 5.2f, 6.25f),
                K(230, "Alt", 47, 10.0f, 5.2f), K(240, "Fn", 53, 11.0f, 5.2f), K(228, "Ctrl", 59, 12.0f, 5.2f),
                K(80, "←", 77, 13.1f, 5.2f), K(81, "↓", 83, 14.1f, 5.2f), K(79, "→", 89, 15.1f, 5.2f),
                K(98, "0", 101, 16.2f, 5.2f), K(99, ".", 107, 17.2f, 5.2f)
            };
            return keys;
        }

        private static List<KeyDef> BuildL99GridKeys()
        {
            var keys = BuildS75GridKeys();
            // Add L99 extra navigation keys (PrtSc, ScrLk, Pause, PgUp, PgDn) cleanly on right column
            keys.Add(K(70, "Prt", 112, 15.2f, 0f));
            keys.Add(K(75, "PgUp", 118, 15.2f, 3.25f));
            keys.Add(K(78, "PgDn", 121, 15.2f, 4.25f));
            return keys;
        }

        private static List<BuiltInModeDef> Aula04Modes()
        {
            return new List<BuiltInModeDef>
            {
                new BuiltInModeDef(1, "Static"), new BuiltInModeDef(2, "Single On"), new BuiltInModeDef(3, "Single Off"),
                new BuiltInModeDef(4, "Glittering"), new BuiltInModeDef(5, "Fluttering"), new BuiltInModeDef(6, "Colourful"),
                new BuiltInModeDef(7, "Breath"), new BuiltInModeDef(8, "Spectrum"), new BuiltInModeDef(9, "Outward"),
                new BuiltInModeDef(10, "Scrolling"), new BuiltInModeDef(11, "Rolling"), new BuiltInModeDef(12, "Rotating"),
                new BuiltInModeDef(13, "Explode"), new BuiltInModeDef(14, "Launch"), new BuiltInModeDef(15, "Ripples"),
                new BuiltInModeDef(16, "Flowing"), new BuiltInModeDef(17, "Pulsating"), new BuiltInModeDef(18, "Tilt"),
                new BuiltInModeDef(19, "Shuttle"), new BuiltInModeDef(0, "LED Off")
            };
        }

        private static List<BuiltInModeDef> G5kbModes()
        {
            return new List<BuiltInModeDef>
            {
                new BuiltInModeDef(1, "Fixed On", 1), new BuiltInModeDef(2, "Respire", 3), new BuiltInModeDef(3, "Rainbow", 2),
                new BuiltInModeDef(4, "Flash Away", 19), new BuiltInModeDef(5, "Raindrops", 15), new BuiltInModeDef(6, "Rainbow Wheel", 13),
                new BuiltInModeDef(7, "Ripples Shining", 20), new BuiltInModeDef(8, "Stars Twinkle", 16), new BuiltInModeDef(9, "Shadow Disappear", 18),
                new BuiltInModeDef(10, "Retro Snake", 5), new BuiltInModeDef(11, "Neon Stream", 7), new BuiltInModeDef(12, "Reaction", 17),
                new BuiltInModeDef(13, "Sine Wave", 12), new BuiltInModeDef(14, "Retinue Scanning", 8), new BuiltInModeDef(15, "Rotating Windmill", 28),
                new BuiltInModeDef(16, "Colorful Waterfall", 30), new BuiltInModeDef(17, "Blossoming", 14), new BuiltInModeDef(18, "Rotating Storm", 29),
                new BuiltInModeDef(0, "LED Off", 0)
            };
        }
    }

    public class CustomDeviceBinding
    {
        public string ModelId { get; set; }
        public string VidHex { get; set; }
        public string PidHex { get; set; }
        public string ProtocolName { get; set; }
        public string Role { get; set; }
        public Dictionary<int, int> LightIndexOverrides { get; set; }

        public CustomDeviceBinding()
        {
            LightIndexOverrides = new Dictionary<int, int>();
        }
    }

    public class AppSettings
    {
        public string Language { get; set; }
        public float CalibR { get; set; }
        public float CalibG { get; set; }
        public float CalibB { get; set; }
        public bool MinimizeToTray { get; set; }
        public bool TurboWireless24G { get; set; }
        public string ConnectionPref { get; set; } // "auto", "dongle", "usb"
        public string LastGifPath { get; set; }
        public string CustomGifFolder { get; set; }
        public List<CustomDeviceBinding> CustomBindings { get; set; }
        public Dictionary<string, Dictionary<string, int>> ModelLightOverrides { get; set; }

        public AppSettings()
        {
            Language = "vi";
            CalibR = 1.0f;
            CalibG = 1.0f;
            CalibB = 1.0f;
            MinimizeToTray = true;
            TurboWireless24G = true;
            ConnectionPref = "auto";
            CustomBindings = new List<CustomDeviceBinding>();
            ModelLightOverrides = new Dictionary<string, Dictionary<string, int>>();
        }

        public static string SettingsDir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeyLuma");
            }
        }

        public static string SettingsFile { get { return Path.Combine(SettingsDir, "studio.json"); } }

        public static AppSettings Load()
        {
            try
            {
                var path = File.Exists(SettingsFile) ? SettingsFile : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AulaToolkitHub", "settings.json");
                if (File.Exists(path))
                {
                    var js = new JavaScriptSerializer();
                    var s = js.Deserialize<AppSettings>(File.ReadAllText(path));
                    if (s != null)
                    {
                        if (s.CustomBindings == null) s.CustomBindings = new List<CustomDeviceBinding>();
                        if (s.ModelLightOverrides == null) s.ModelLightOverrides = new Dictionary<string, Dictionary<string, int>>();
                        if (s.CalibR <= 0) s.CalibR = 1f;
                        if (s.CalibG <= 0) s.CalibG = 1f;
                        if (s.CalibB <= 0) s.CalibB = 1f;
                        if (string.IsNullOrEmpty(s.ConnectionPref)) s.ConnectionPref = "auto";
                        return s;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                var js = new JavaScriptSerializer();
                Directory.CreateDirectory(SettingsDir);
                var temp = SettingsFile + ".tmp";
                File.WriteAllText(temp, js.Serialize(this));
                if (File.Exists(SettingsFile)) File.Replace(temp, SettingsFile, null);
                else File.Move(temp, SettingsFile);
            }
            catch { }
        }
    }
}

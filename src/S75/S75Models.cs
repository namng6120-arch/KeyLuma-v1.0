using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Input;

namespace KeyLuma
{
    internal sealed class S75Key
    {
        internal readonly int Code, Index;
        internal readonly string Label;
        internal S75Key(int code, int index, string label) { Code = code; Index = index; Label = label; }
        internal string Id { get { return Code.ToString(CultureInfo.InvariantCulture); } }
    }

    internal static class S75Keys
    {
        // HID usage and the distinct hardware table index from AULA Toolkit Hub's S75 grid.
        internal static readonly S75Key[] All = {
            new S75Key(41, 1, "Esc"),
            new S75Key(58, 2, "F1"),
            new S75Key(59, 3, "F2"),
            new S75Key(60, 4, "F3"),
            new S75Key(61, 5, "F4"),
            new S75Key(62, 6, "F5"),
            new S75Key(63, 7, "F6"),
            new S75Key(64, 8, "F7"),
            new S75Key(65, 9, "F8"),
            new S75Key(66, 10, "F9"),
            new S75Key(67, 11, "F10"),
            new S75Key(68, 12, "F11"),
            new S75Key(69, 13, "F12"),
            new S75Key(76, 119, "Del"),
            new S75Key(53, 19, "`"),
            new S75Key(30, 20, "1"),
            new S75Key(31, 21, "2"),
            new S75Key(32, 22, "3"),
            new S75Key(33, 23, "4"),
            new S75Key(34, 24, "5"),
            new S75Key(35, 25, "6"),
            new S75Key(36, 26, "7"),
            new S75Key(37, 27, "8"),
            new S75Key(38, 28, "9"),
            new S75Key(39, 29, "0"),
            new S75Key(45, 30, "-"),
            new S75Key(46, 31, "="),
            new S75Key(42, 103, "Bksp"),
            new S75Key(74, 117, "Home"),
            new S75Key(43, 37, "Tab"),
            new S75Key(20, 38, "Q"),
            new S75Key(26, 39, "W"),
            new S75Key(8, 40, "E"),
            new S75Key(21, 41, "R"),
            new S75Key(23, 42, "T"),
            new S75Key(28, 43, "Y"),
            new S75Key(24, 44, "U"),
            new S75Key(12, 45, "I"),
            new S75Key(18, 46, "O"),
            new S75Key(19, 47, "P"),
            new S75Key(47, 48, "["),
            new S75Key(48, 49, "]"),
            new S75Key(49, 67, "\\"),
            new S75Key(77, 120, "End"),
            new S75Key(57, 55, "Caps"),
            new S75Key(4, 56, "A"),
            new S75Key(22, 57, "S"),
            new S75Key(7, 58, "D"),
            new S75Key(9, 59, "F"),
            new S75Key(10, 60, "G"),
            new S75Key(11, 61, "H"),
            new S75Key(13, 62, "J"),
            new S75Key(14, 63, "K"),
            new S75Key(15, 64, "L"),
            new S75Key(51, 65, ";"),
            new S75Key(52, 66, "'"),
            new S75Key(40, 85, "Enter"),
            new S75Key(225, 73, "Shift"),
            new S75Key(29, 74, "Z"),
            new S75Key(27, 75, "X"),
            new S75Key(6, 76, "C"),
            new S75Key(25, 77, "V"),
            new S75Key(5, 78, "B"),
            new S75Key(17, 79, "N"),
            new S75Key(16, 80, "M"),
            new S75Key(54, 81, ","),
            new S75Key(55, 82, "."),
            new S75Key(56, 83, "/"),
            new S75Key(229, 84, "Shift"),
            new S75Key(82, 101, "↑"),
            new S75Key(224, 91, "Ctrl"),
            new S75Key(227, 92, "Win"),
            new S75Key(226, 93, "Alt"),
            new S75Key(44, 94, "Space"),
            new S75Key(230, 95, "Alt"),
            new S75Key(175, 96, "Fn"),
            new S75Key(228, 98, "Ctrl"),
            new S75Key(80, 99, "←"),
            new S75Key(81, 100, "↓"),
            new S75Key(79, 102, "→"),
        };

        internal static S75Key Find(int code) { return All.FirstOrDefault(item => item.Code == code); }

        private static readonly Dictionary<Key, int> Special = new Dictionary<Key, int> {
            { Key.Enter, 40 }, { Key.Escape, 41 }, { Key.Back, 42 }, { Key.Tab, 43 }, { Key.Space, 44 },
            { Key.OemMinus, 45 }, { Key.OemPlus, 46 }, { Key.OemOpenBrackets, 47 }, { Key.OemCloseBrackets, 48 },
            { Key.Oem5, 49 }, { Key.Oem1, 51 }, { Key.OemQuotes, 52 }, { Key.Oem3, 53 },
            { Key.OemComma, 54 }, { Key.OemPeriod, 55 }, { Key.OemQuestion, 56 }, { Key.Capital, 57 },
            { Key.PrintScreen, 70 }, { Key.Scroll, 71 }, { Key.Pause, 72 }, { Key.Insert, 73 },
            { Key.Home, 74 }, { Key.PageUp, 75 }, { Key.Delete, 76 }, { Key.End, 77 }, { Key.PageDown, 78 },
            { Key.Right, 79 }, { Key.Left, 80 }, { Key.Down, 81 }, { Key.Up, 82 }, { Key.NumLock, 83 },
            { Key.Divide, 84 }, { Key.Multiply, 85 }, { Key.Subtract, 86 }, { Key.Add, 87 }, { Key.Decimal, 99 },
            { Key.Apps, 101 }, { Key.LeftCtrl, 224 }, { Key.LeftShift, 225 }, { Key.LeftAlt, 226 }, { Key.LWin, 227 },
            { Key.RightCtrl, 228 }, { Key.RightShift, 229 }, { Key.RightAlt, 230 }, { Key.RWin, 231 }
        };

        internal static int Usage(Key key)
        {
            if (key >= Key.A && key <= Key.Z) return 4 + (key - Key.A);
            if (key >= Key.D1 && key <= Key.D9) return 30 + (key - Key.D1);
            if (key == Key.D0) return 39;
            if (key >= Key.F1 && key <= Key.F12) return 58 + (key - Key.F1);
            if (key >= Key.F13 && key <= Key.F24) return 104 + (key - Key.F13);
            if (key >= Key.NumPad1 && key <= Key.NumPad9) return 89 + (key - Key.NumPad1);
            if (key == Key.NumPad0) return 98;
            int code;
            return Special.TryGetValue(key, out code) ? code : 0;
        }

        internal static int Parse(string token)
        {
            token = token.Trim();
            if (token.Length == 1 && token[0] >= '0' && token[0] <= '9') return token[0] == '0' ? 39 : 29 + token[0] - '0';
            switch (token.ToUpperInvariant())
            {
                case "CTRL": return 224;
                case "SHIFT": return 225;
                case "ALT": return 226;
                case "WIN": return 227;
                case "ESC": return 41;
                case "BKSP":
                case "BACKSPACE": return 42;
                case "CAPS": return 57;
                case "DEL": return 76;
                case "PGUP": return 75;
                case "PGDN": return 78;
            }
            Key key;
            if (token.Length != 0 && Char.IsLetter(token[0]) && Enum.TryParse(token, true, out key) && Usage(key) != 0)
                return Usage(key);
            var physical = All.FirstOrDefault(item => item.Label.Equals(token, StringComparison.OrdinalIgnoreCase) && item.Code != 175);
            if (physical != null) return physical.Code;
            throw new FormatException("Không nhận ra phím “" + token + "”.");
        }

        internal static bool Modifier(int value) { return value >= 224 && value <= 231; }
    }

    public sealed class S75Binding
    {
        public string Kind { get; set; }
        public string Shortcut { get; set; }
        public int Value { get; set; }

        internal byte[] Encode()
        {
            if (Kind == "disabled") return new byte[] { 5, 3, 0, 0 };
            if (Kind == "macro" && Value >= 0 && Value < 100) return new byte[] { 6, (byte)Value, 0, 1 };
            if (Kind == "media" && Value > 0 && Value <= 65535) return new byte[] { 3, (byte)Value, (byte)(Value >> 8), 0 };
            if (Kind != "key") throw new FormatException("Hành động gán phím không hợp lệ.");
            int modifiers = 0, main = 0;
            foreach (int usage in ParseChord(Shortcut))
            {
                if (S75Keys.Modifier(usage)) modifiers |= 1 << (usage - 224);
                else
                {
                    if (main != 0) throw new FormatException("Mỗi tổ hợp chỉ có một phím chính.");
                    main = usage;
                }
            }
            return new byte[] { 2, (byte)modifiers, (byte)main, 0 };
        }

        internal static int[] ParseChord(string text)
        {
            if (String.IsNullOrWhiteSpace(text)) throw new FormatException("Nhập phím hoặc tổ hợp, ví dụ Ctrl+C.");
            var values = text.Split('+').Select(S75Keys.Parse).ToArray();
            if (values.Length > 8 || values.Distinct().Count() != values.Length)
                throw new FormatException("Tổ hợp bị trùng phím hoặc dài quá 8 phím.");
            return values;
        }
    }

    public sealed class S75Macro
    {
        public int Slot { get; set; }
        public string Name { get; set; }
        public string Script { get; set; }

        internal static List<byte[]> Events(string script)
        {
            if (String.IsNullOrWhiteSpace(script)) throw new FormatException("Thêm ít nhất một bước macro.");
            var result = new List<byte[]>();
            var held = new HashSet<int>();
            string[] lines = script.Replace("\r", "").Split('\n');
            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index].Trim();
                if (line.Length == 0) continue;
                try
                {
                    string[] parts = line.Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    string command = parts[0].ToLowerInvariant();
                    if (command == "wait" || (parts.Length == 2 && (command == "down" || command == "up")))
                    {
                        if (parts.Length != 2) throw new FormatException("Thiếu tham số.");
                        if (command == "wait")
                        {
                            int delay;
                            if (!Int32.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out delay) || delay < 10 || delay > 65535)
                                throw new FormatException("Thời gian chờ phải từ 10 đến 65535 ms.");
                            result.Add(new byte[] { (byte)delay, (byte)(delay >> 8), 0, 0x50 });
                        }
                        else
                        {
                            int usage = S75Keys.Parse(parts[1]);
                            bool down = command == "down";
                            if (down ? !held.Add(usage) : !held.Remove(usage)) throw new FormatException("Cặp down và up chưa khớp.");
                            result.Add(KeyEvent(usage, down));
                        }
                    }
                    else
                    {
                        var chord = S75Binding.ParseChord(line);
                        if (chord.Any(held.Contains)) throw new FormatException("Tổ hợp chứa phím đang giữ.");
                        chord = chord.OrderByDescending(S75Keys.Modifier).ToArray();
                        foreach (int usage in chord) result.Add(KeyEvent(usage, true));
                        for (int i = chord.Length - 1; i >= 0; i--) result.Add(KeyEvent(chord[i], false));
                    }
                    if (result.Count > 750) throw new FormatException("Macro vượt quá dung lượng.");
                }
                catch (FormatException error) { throw new FormatException("Dòng " + (index + 1) + " · " + error.Message); }
            }
            if (held.Count != 0) throw new FormatException("Thêm bước up cho các phím còn giữ.");
            return result;
        }

        private static byte[] KeyEvent(int usage, bool down)
        {
            return new byte[] { 0, 0, (byte)usage, (byte)(down ? 0xB0 : 0x30) };
        }
    }

    public sealed class S75Settings
    {
        public Dictionary<string, string> Colors { get; set; }
        public Dictionary<string, S75Binding> Base { get; set; }
        public Dictionary<string, S75Binding> Fn { get; set; }
        public List<S75Macro> Macros { get; set; }
        public int Brightness { get; set; }
        public string Brush { get; set; }

        internal static S75Settings Normalize(S75Settings value)
        {
            value = value ?? new S75Settings { Brightness = 4 };
            value.Brightness = Look.Level(value.Brightness);
            if (!Look.IsHex(value.Brush)) value.Brush = "#A78BFA";
            var ids = new HashSet<string>(S75Keys.All.Select(key => key.Id));
            value.Colors = (value.Colors ?? new Dictionary<string, string>()).Where(item => ids.Contains(item.Key) && Look.IsHex(item.Value)).ToDictionary(item => item.Key, item => item.Value);
            value.Macros = (value.Macros ?? new List<S75Macro>()).Where(item => item != null && item.Slot >= 0 && item.Slot < 100 &&
                !String.IsNullOrWhiteSpace(item.Name) && item.Name.Length <= 36 && item.Script != null && item.Script.Length <= 10000)
                .GroupBy(item => item.Slot).Select(group => group.First()).OrderBy(item => item.Slot).ToList();
            value.Base = CleanLayer(value.Base, value.Macros, ids);
            value.Fn = CleanLayer(value.Fn, value.Macros, ids);
            return value;
        }

        private static Dictionary<string, S75Binding> CleanLayer(Dictionary<string, S75Binding> layer, List<S75Macro> macros, HashSet<string> ids)
        {
            var clean = new Dictionary<string, S75Binding>();
            if (layer == null) return clean;
            foreach (var entry in layer)
            {
                if (!ids.Contains(entry.Key) || entry.Key == "175" || entry.Value == null) continue;
                try
                {
                    entry.Value.Encode();
                    if (entry.Value.Kind != "macro" || macros.Any(macro => macro.Slot == entry.Value.Value)) clean[entry.Key] = entry.Value;
                }
                catch (FormatException) { }
            }
            return clean;
        }
    }
}


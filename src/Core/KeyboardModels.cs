using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace KeyLuma
{
    internal sealed class KeyboardModelInfo
    {
        internal readonly string Id, Name, Layout, ProductPattern;
        internal readonly bool Sonix, G5kb, HasScreen;

        private KeyboardModelInfo(string id, string name, string layout, string pattern, bool sonix, bool g5kb, bool screen)
        {
            Id = id; Name = "AULA " + name; Layout = layout; ProductPattern = pattern;
            Sonix = sonix; G5kb = g5kb; HasScreen = screen;
        }

        internal static readonly KeyboardModelInfo[] All = {
            new KeyboardModelInfo("s75pro", "S75 Pro", "75% ANSI", "S75PRO", true, false, true),
            new KeyboardModelInfo("f75", "F75", "75% ANSI", "F75(?!MAX|PRO|HE)", false, true, false),
            new KeyboardModelInfo("f75max", "F75 Max", "75% ANSI", "(?<!EA)F75MAX", true, true, true),
            new KeyboardModelInfo("nova75", "Nova 75", "75% ANSI", "NOVA75", true, true, false),
            new KeyboardModelInfo("l99", "L99", "84 phím", "L99(?!PRO)", true, false, true),
            new KeyboardModelInfo("f99pro", "F99 Pro", "96% ANSI", "F99PRO", false, true, false)
        };

        internal static KeyboardModelInfo Find(string id) { return All.FirstOrDefault(item => item.Id == id); }

        internal bool Matches(string label)
        {
            if (String.IsNullOrWhiteSpace(label)) return false;
            string normalized = Regex.Replace(label.ToUpperInvariant(), "[^A-Z0-9]", "");
            return Regex.IsMatch(normalized, ProductPattern);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace KeyLuma
{
    internal enum S75JobKind { Colors, Base, Fn, Macros, Screen }

    internal sealed class S75Job
    {
        internal readonly S75JobKind Kind;
        internal readonly byte[] Data;
        internal readonly int Used;
        internal readonly int Brightness;

        private S75Job(S75JobKind kind, byte[] data, int used, int brightness = 0)
        {
            Kind = kind; Data = data; Used = used; Brightness = brightness;
        }

        internal static S75Job Colors(IDictionary<string, string> colors, int brightness)
        {
            var block = new byte[576];
            foreach (S75Key key in S75Keys.All)
            {
                string hex;
                if (!colors.TryGetValue(key.Id, out hex)) hex = "#000000";
                if (!Look.IsHex(hex)) throw new FormatException("Mã màu LED không hợp lệ.");
                int at = key.Index * 4;
                block[at] = (byte)key.Index;
                block[at + 1] = Convert.ToByte(hex.Substring(1, 2), 16);
                block[at + 2] = Convert.ToByte(hex.Substring(3, 2), 16);
                block[at + 3] = Convert.ToByte(hex.Substring(5, 2), 16);
            }
            Tag(block);
            return new S75Job(S75JobKind.Colors, block, block.Length, Look.Level(brightness));
        }

        internal static S75Job Keymap(bool fn, IDictionary<string, S75Binding> actions)
        {
            var block = new byte[576];
            foreach (S75Key key in S75Keys.All)
            {
                S75Binding binding;
                if (key.Code != 175 && actions.TryGetValue(key.Id, out binding))
                    Array.Copy(binding.Encode(), 0, block, key.Index * 4, 4);
            }
            Tag(block);
            return new S75Job(fn ? S75JobKind.Fn : S75JobKind.Base, block, block.Length);
        }

        internal static S75Job Macros(IEnumerable<S75Macro> macros)
        {
            var block = new byte[3584];
            for (int i = 0; i < 400; i++) block[i] = 255;
            int offset = 400;
            var slots = new HashSet<int>();
            foreach (S75Macro macro in macros)
            {
                if (macro.Slot < 0 || macro.Slot >= 100 || !slots.Add(macro.Slot)) throw new FormatException("Vị trí macro bị trùng hoặc không hợp lệ.");
                var steps = S75Macro.Events(macro.Script);
                if (offset + 8 + steps.Count * 4 > block.Length - 64) throw new FormatException("Bộ nhớ macro của bàn phím đã đầy.");
                int slot = macro.Slot * 4;
                block[slot] = (byte)offset; block[slot + 1] = (byte)(offset >> 8); block[slot + 2] = 0; block[slot + 3] = 0;
                block[offset] = (byte)steps.Count; block[offset + 1] = (byte)(steps.Count >> 8);
                offset += 8;
                foreach (byte[] step in steps) { Array.Copy(step, 0, block, offset, 4); offset += 4; }
            }
            return new S75Job(S75JobKind.Macros, block, offset);
        }

        internal static S75Job Screen(byte[] image) { return new S75Job(S75JobKind.Screen, image, image.Length); }

        internal byte[] MacroPackets(int reportBytes)
        {
            if (Kind != S75JobKind.Macros) throw new InvalidOperationException();
            int packets = Used / reportBytes + (Used % reportBytes == 0 ? 1 : 2);
            var block = new byte[packets * reportBytes];
            Array.Copy(Data, block, Used);
            Tag(block);
            return block;
        }

        internal byte[] PerKeyMode()
        {
            var block = new byte[64];
            block[0] = 0x80;
            block[1] = block[2] = block[3] = 0xFF;
            block[9] = (byte)Brightness;
            Tag(block);
            return block;
        }

        internal static void Tag(byte[] block)
        {
            block[block.Length - 2] = 0xAA;
            block[block.Length - 1] = 0x55;
        }
    }
}

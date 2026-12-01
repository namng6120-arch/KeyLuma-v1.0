using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace KeyLuma
{
    internal static partial class NativeLighting
    {
        // The Toolkit Hub's G5kb config-page read/modify/write, with signature validation
        // before either write so unrelated keyboard settings stay intact.
        private static readonly byte[] F75ModeValues = { 1, 3, 2, 19, 15, 13, 20, 16, 18, 5, 7, 17, 12, 8, 28, 30, 14, 29, 0 };

        internal static string FindG5kb(string model)
        {
            const string id = "vid_258a&pid_010c";
            var selected = KeyboardModelInfo.Find(model);
            foreach (string path in HidPaths().Where(item => item.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                using (var handle = Open(path, 0))
                {
                    HidCaps caps;
                    if (handle.IsInvalid || !ReadCaps(handle, out caps) || caps.FeatureReportBytes != 520 || caps.UsagePage < 0xFF00) continue;
                    string descriptor = ReadProduct(handle);
                    bool knownOther = KeyboardModelInfo.All.Any(item => item.Id != model && item.Matches(descriptor));
                    bool oldF75 = model == "f75" && !knownOther && LegacyF75Product(descriptor);
                    if (!selected.Matches(descriptor) && !oldF75) continue;
                    return path;
                }
            }
            return null;
        }

        internal static bool LegacyF75Product(string name)
        {
            return !Regex.IsMatch(name ?? "", "F87|F99|F75[ -]?(Pro|Max|HE)", RegexOptions.IgnoreCase);
        }

        internal static void ApplyG5kb(string model, Look look, LightEffect effect)
        {
            string path = FindG5kb(model);
            if (path == null) throw new IOException("Đã mất kết nối với bàn phím.");
            using (var handle = CreateFile(path, ReadWrite, 0, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw new IOException("Không mở được cổng cấu hình bàn phím.");
                byte[] page = F75Read(handle, 0x84, 128);
                if (page[8 + 126] != 0x5A || page[8 + 127] != 0xA5) throw new IOException("Bàn phím trả về bảng cấu hình không đúng định dạng.");
                byte[] palette = null;
                int slot = F75Slot(effect.F75);
                if (effect.HasColor)
                {
                    palette = F75Read(handle, 0x8A, 512);
                    if (palette[8 + 506] != 0x5A || palette[8 + 507] != 0xA5) throw new IOException("Bàn phím trả về bảng màu không đúng định dạng.");
                    var reply = palette;
                    palette = F75Packet(0x0A, 512);
                    Array.Copy(reply, 8, palette, 8, 512);
                    int offset = 8 + 21 * (slot + 1);
                    var color = look.Color;
                    palette[offset] = color.R; palette[offset + 1] = color.G; palette[offset + 2] = color.B;
                }
                byte[] patched = F75Patch(page, look, effect);
                if (palette != null) F75Send(handle, palette);
                F75Send(handle, patched);
            }
        }

        internal static byte[] F75Patch(byte[] source, Look look, LightEffect effect)
        {
            var packet = F75Packet(0x04, 128);
            Array.Copy(source, 8, packet, 8, 128);
            int slot = F75Slot(effect.F75);
            packet[8 + 9] = 0;
            packet[8 + 10] = F75ModeValues[slot];
            packet[8 + 58 + 2 * slot] = (byte)Math.Round(9 * Look.Level(look.Brightness) / 5.0);
            packet[8 + 59 + 2 * slot] = (byte)(((int)Math.Round(4 * Look.Level(look.Speed) / 5.0) << 4) | (effect.Id == "spectrum" ? 7 : 0));
            return packet;
        }

        private static int F75Slot(int effect) { return effect == 0 ? 18 : effect - 1; }

        private static byte[] F75Packet(byte opcode, int size)
        {
            var packet = new byte[520];
            packet[0] = 6; packet[1] = opcode; packet[4] = 1;
            packet[6] = (byte)size; packet[7] = (byte)(size >> 8);
            return packet;
        }

        private static byte[] F75Read(SafeFileHandle handle, byte opcode, int size)
        {
            F75Send(handle, F75Packet(opcode, size));
            Thread.Sleep(25);
            var response = new byte[520];
            response[0] = 6;
            if (!HidD_GetFeature(handle, response, response.Length) || response[1] != opcode)
                throw new IOException("Bàn phím chưa phản hồi. Kiểm tra cáp hoặc đánh thức bàn phím rồi thử lại.");
            return response;
        }

        private static void F75Send(SafeFileHandle handle, byte[] data)
        {
            Thread.Sleep(22);
            if (!HidD_SetFeature(handle, data, data.Length))
                throw new IOException("Không gửi được báo cáo cấu hình F75.");
        }
    }
}



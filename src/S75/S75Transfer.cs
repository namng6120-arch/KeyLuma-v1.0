using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace KeyLuma
{
    internal static partial class NativeLighting
    {
        internal static Task WriteS75(S75Job[] jobs, IProgress<int> progress)
        {
            return Task.Run(async delegate
            {
                string conflict = KeyboardService.RunningWriter();
                if (conflict != null) throw new IOException("Hãy thoát " + conflict + " đang chạy rồi thử lại.");
                string usb = FindS75();
                if (usb != null)
                {
                    using (var port = CreateFile(usb, ReadWrite, 0, IntPtr.Zero, 3, 0, IntPtr.Zero))
                    {
                        if (port.IsInvalid || !HasS75Descriptor(port)) throw new IOException("Không mở được cổng USB của S75 Pro.");
                        foreach (var job in jobs) await WriteS75Usb(port, job, progress).ConfigureAwait(false);
                    }
                    return;
                }
                if (jobs.Any(job => job.Kind == S75JobKind.Screen)) throw new IOException("Chuyển S75 Pro sang USB-C để tải GIF.");
                string radio = FindS75(true);
                if (radio == null) throw new IOException("Cắm USB-C hoặc dùng đầu thu 2.4 GHz của S75 Pro.");
                using (var handle = CreateFile(radio, ReadWrite, 0, IntPtr.Zero, 3, Overlapped, IntPtr.Zero))
                {
                    if (handle.IsInvalid) throw new IOException("Không mở được đầu thu của S75 Pro.");
                    using (var stream = new FileStream(handle, FileAccess.ReadWrite, 1, true))
                    {
                        var battery = await Exchange(stream, handle, RadioFrame(0x20, 1, null)).ConfigureAwait(false);
                        if (battery == null || battery[4] > 100) throw new IOException("S75 Pro chưa phản hồi. Nhấn phím để đánh thức rồi thử lại.");
                        foreach (var job in jobs) await WriteS75Radio(stream, handle, job).ConfigureAwait(false);
                    }
                }
            });
        }

        private static async Task WriteS75Usb(SafeFileHandle handle, S75Job job, IProgress<int> progress)
        {
            switch (job.Kind)
            {
                case S75JobKind.Colors:
                    WriteFeatureBlock(handle, LightCommand, job.PerKeyMode(), true);
                    WriteFeatureBlock(handle, 0x23, job.Data, true);
                    break;
                case S75JobKind.Base: WriteFeatureBlock(handle, 0x11, job.Data, true); break;
                case S75JobKind.Fn: WriteFeatureBlock(handle, 0x27, job.Data, true); break;
                case S75JobKind.Macros: WriteFeatureBlock(handle, 0x15, job.MacroPackets(64), false); break;
                case S75JobKind.Screen: await UploadScreen(handle, job.Data, progress).ConfigureAwait(false); break;
            }
        }

        private static void WriteFeatureBlock(SafeFileHandle handle, byte opcode, byte[] data, bool apply)
        {
            bool macro = opcode == 0x15;
            Command(handle, macro ? (byte)0x19 : OpenCommand, 0, true);
            Command(handle, opcode, data.Length / 64, true);
            for (int offset = 0; offset < data.Length; offset += 64)
            {
                var packet = new byte[65];
                Array.Copy(data, offset, packet, 1, 64);
                for (int attempt = 0; ; attempt++)
                {
                    try { Send(handle, packet); break; }
                    catch (IOException) { if (attempt == 2) throw; }
                }
            }
            Command(handle, EndCommand, 0, true);
            if (apply) Command(handle, ApplyCommand, 0, false);
        }

        private static async Task WriteS75Radio(FileStream stream, SafeFileHandle handle, S75Job job)
        {
            byte opcode;
            byte[] block = job.Data;
            int last = 16;
            switch (job.Kind)
            {
                case S75JobKind.Colors:
                    var mode = new byte[16];
                    Array.Copy(job.PerKeyMode(), mode, 14);
                    S75Job.Tag(mode);
                    await RadioPacket(stream, handle, RadioFrame(0x05, 16, mode)).ConfigureAwait(false);
                    opcode = 0x14;
                    break;
                case S75JobKind.Base: opcode = 0x10; break;
                case S75JobKind.Fn: opcode = 0x12; break;
                case S75JobKind.Macros:
                    opcode = 0x09; block = job.MacroPackets(28); last = job.Used % 28; break;
                default: throw new IOException("Tính năng này cần USB-C.");
            }
            for (int offset = 0, seq = 0; offset < block.Length; offset += 28, seq++)
            {
                var payload = new byte[28];
                int remaining = block.Length - offset;
                Array.Copy(block, offset, payload, 0, Math.Min(28, remaining));
                await RadioPacket(stream, handle, RadioFrame(opcode, (byte)(remaining <= 28 ? last : 28), payload, (byte)seq)).ConfigureAwait(false);
                await Task.Delay(2).ConfigureAwait(false);
            }
        }

        private static async Task RadioPacket(FileStream stream, SafeFileHandle handle, byte[] packet)
        {
            for (int attempt = 0; attempt < 2; attempt++)
                if (await Exchange(stream, handle, packet).ConfigureAwait(false) != null) return;
            throw new IOException("Đầu thu ngừng phản hồi giữa chừng. Đánh thức S75 Pro rồi ghi lại cấu hình.");
        }

        private static async Task UploadScreen(SafeFileHandle control, byte[] data, IProgress<int> progress)
        {
            int inputLength;
            string path = FindS75Screen(out inputLength);
            if (path == null) throw new IOException("Không xác định được một cổng màn hình S75 Pro. Cắm một bàn phím qua USB-C rồi thử lại.");
            using (var handle = CreateFile(path, ReadWrite, 0, IntPtr.Zero, 3, Overlapped, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw new IOException("Không mở được cổng màn hình TFT.");
                using (var stream = new FileStream(handle, FileAccess.ReadWrite, 1, true))
                {
                    int chunks = data.Length / S75Animation.ChunkSize, missingAck = 0;
                    var report = new byte[S75Animation.ChunkSize + 1];
                    var reply = new byte[inputLength];
                    Command(control, OpenCommand, 0, true);
                    Command(control, 0x72, chunks, true, 1);
                    for (int i = 0; i < chunks; i++)
                    {
                        HidD_FlushQueue(handle);
                        Array.Copy(data, i * S75Animation.ChunkSize, report, 1, S75Animation.ChunkSize);
                        if (!await Finish(stream.WriteAsync(report, 0, report.Length), 900, handle).ConfigureAwait(false))
                            throw new IOException("Gửi GIF bị gián đoạn. Kiểm tra cáp USB-C rồi thử lại.");
                        if (inputLength != 0)
                        {
                            var ack = stream.ReadAsync(reply, 0, reply.Length);
                            bool answered = await Finish(ack, 300, handle).ConfigureAwait(false) && ack.Result > 0;
                            missingAck = answered ? 0 : missingAck + 1;
                            if (missingAck >= 4) throw new IOException("Màn hình ngừng phản hồi. Kiểm tra cáp hoặc dùng cổng USB khác.");
                        }
                        else await Task.Delay(20).ConfigureAwait(false);
                        if (progress != null && (i == chunks - 1 || i * 100 / chunks < (i + 1) * 100 / chunks))
                            progress.Report((i + 1) * 99 / chunks);
                    }
                    Command(control, EndCommand, 0, true);
                    if (progress != null) progress.Report(100);
                }
            }
        }

        private static string FindS75Screen(out int input)
        {
            input = 0;
            string found = null;
            foreach (string path in HidPaths().Where(item => item.IndexOf("vid_0c45&pid_800a", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                using (var handle = Open(path, 0))
                {
                    HidCaps caps;
                    if (handle.IsInvalid || !HasS75Descriptor(handle) || !ReadCaps(handle, out caps) || caps.OutputReportBytes != 4097) continue;
                    if (found != null) return null;
                    found = path; input = caps.InputReportBytes;
                }
            }
            return found;
        }

        private static bool ReadCaps(SafeFileHandle handle, out HidCaps caps)
        {
            caps = new HidCaps { Reserved = new ushort[17] };
            IntPtr parsed;
            if (!HidD_GetPreparsedData(handle, out parsed)) return false;
            try { return HidP_GetCaps(parsed, ref caps) == 0x00110000; }
            finally { HidD_FreePreparsedData(parsed); }
        }
    }
}

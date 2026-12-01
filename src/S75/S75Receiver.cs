using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace KeyLuma
{
    internal static partial class NativeLighting
    {
        // The S75 Pro's original receiver exposes a 32-byte input/output collection.
        // Windows includes the report ID (zero for these reports) at the front.
        private const int RadioReportLength = 33;
        private const uint Overlapped = 0x40000000;

        internal static async Task ApplyRadio(Look look, LightEffect effect)
        {
            string path = FindS75(true);
            if (path == null) throw new InvalidOperationException("Đã mất kết nối với đầu thu S75 Pro.");
            using (var handle = CreateFile(path, ReadWrite, 0, IntPtr.Zero, 3, Overlapped, IntPtr.Zero))
            {
                if (handle.IsInvalid) throw new IOException("Không mở được đầu thu 2.4 GHz. Hãy thoát các app bàn phím khác.");
                using (var stream = new FileStream(handle, FileAccess.ReadWrite, 1, true))
                {
                    var status = await Exchange(stream, handle, RadioFrame(0x20, 1, null)).ConfigureAwait(false);
                    if (status == null || status[4] > 100) throw new IOException("S75 Pro chưa phản hồi. Chuyển sang chế độ 2.4 GHz và nhấn một phím để đánh thức bàn phím.");
                    var response = await Exchange(stream, handle, RadioLighting(look, effect)).ConfigureAwait(false);
                    if (response == null) throw new IOException("Chưa nhận được xác nhận RGB từ đầu thu. Kiểm tra đèn rồi thử lại.");
                }
            }
        }

        internal static byte[] RadioLighting(Look look, LightEffect effect)
        {
            var rgb = UsbPayload(look, effect);
            var payload = new byte[16];
            Array.Copy(rgb, 1, payload, 0, 14);
            payload[14] = 0xAA; payload[15] = 0x55;
            return RadioFrame(0x05, 0x10, payload);
        }

        private static byte[] RadioFrame(byte command, byte length, byte[] payload, byte sequence = 0)
        {
            var packet = new byte[RadioReportLength];
            packet[1] = command;
            packet[2] = length;
            packet[3] = sequence;
            if (payload != null) Array.Copy(payload, 0, packet, 4, payload.Length);
            packet[32] = (byte)(packet.Take(32).Sum(value => (int)value) & 0xFF);
            return packet;
        }

        private static async Task<byte[]> Exchange(FileStream stream, SafeFileHandle handle, byte[] report)
        {
            HidD_FlushQueue(handle);
            Task write = stream.WriteAsync(report, 0, report.Length);
            if (!await Finish(write, 450, handle).ConfigureAwait(false)) return null;
            var watch = Stopwatch.StartNew();
            var reply = new byte[RadioReportLength];
            while (watch.ElapsedMilliseconds < 350)
            {
                var read = stream.ReadAsync(reply, 0, reply.Length);
                if (!await Finish(read, Math.Max(1, 350 - (int)watch.ElapsedMilliseconds), handle).ConfigureAwait(false)) break;
                if (read.Result == reply.Length && reply[1] == report[1] && reply[2] == report[2] && reply[3] == report[3]) return reply;
            }
            return null;
        }

        internal static async Task<bool> Finish(Task operation, int timeout, SafeFileHandle handle)
        {
            if (await Task.WhenAny(operation, Task.Delay(timeout)).ConfigureAwait(false) == operation)
            {
                await operation.ConfigureAwait(false);
                return true;
            }
            CancelIoEx(handle, IntPtr.Zero);
            if (await Task.WhenAny(operation, Task.Delay(450)).ConfigureAwait(false) != operation)
            {
                WatchError(operation);
                throw new IOException("Windows không đóng kịp yêu cầu HID. Ngắt kết nối rồi thử lại.");
            }
            try { await operation.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            catch (IOException) { }
            return false;
        }

        private static void WatchError(Task operation)
        {
            operation.ContinueWith(task => { var error = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }

        [DllImport("kernel32.dll")] private static extern bool CancelIoEx(SafeFileHandle handle, IntPtr io);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_FlushQueue(SafeFileHandle handle);
    }
}


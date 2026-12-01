using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;

using System.IO;

using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Win32.SafeHandles;

namespace KeyLuma
{
    internal sealed class Device
    {
        internal string Link;
        internal string Backend;
        internal string Detail;
        internal string Model;
        internal bool CanApply { get { return Backend == "hid" || Backend == "radio" || Backend == "g5kb"; } }
    }

    internal interface IKeyboardService
    {
        Task<Device> Check(string model, bool automatic = false);
        Task<string> Apply(string model, Look look);
    }

    internal sealed class KeyboardService : IKeyboardService
    {
        public Task<Device> Check(string model, bool automatic = false)
        {
            return Task.Run(delegate
            {
                var current = Detect(model);
                if (automatic && current.Link != "usb" || !current.CanApply && current.Link == "receiver")
                {
                    var settings = AulaRgbStudio.AppSettings.Load();
                    List<AulaRgbStudio.HidDeviceInfo> ports;
                    bool unsupported;
                    var available = AulaRgbStudio.DeviceScanner.ScanConnected(settings, out ports, out unsupported);
                    var chosen = AulaRgbStudio.DeviceScanner.Pick(available, model, !automatic, settings.ConnectionPref);
                    if (chosen != null && chosen.Link != AulaRgbStudio.ConnectionLink.Simulated)
                    {
                        if (chosen.Model.Id != model) { model = chosen.Model.Id; current = Detect(model); }
                        if (!current.CanApply && current.Link != "usb" && RunningWriter() == null)
                        {
                            current.Link = chosen.Link == AulaRgbStudio.ConnectionLink.Usb ? "usb" : "2.4g";
                            current.Detail = "Mở LED theo GIF để dùng kết nối Studio.";
                        }
                    }
                }
                current.Model = model;
                return current;
            });
        }

        private static Device Detect(string model)
        {
            KeyboardModelInfo selectedModel = KeyboardModelInfo.Find(model);
            if (selectedModel == null) return new Device { Link = "offline", Detail = "Chọn mẫu bàn phím trong danh sách." };
            bool s75 = model == "s75pro";
            bool sonix = selectedModel.Sonix && NativeLighting.FindSonix(model) != null;
            bool g5kb = !sonix && selectedModel.G5kb && NativeLighting.FindG5kb(model) != null;
            bool usb = sonix || g5kb;
            bool radio = !usb && s75 && NativeLighting.FindS75(true) != null;
            if (usb || radio)
            {
                string conflict = RunningWriter();
                return new Device
                {
                    Link = usb ? "usb" : "receiver",
                    Backend = conflict == null ? (radio ? "radio" : sonix ? "hid" : "g5kb") : null,
                    Detail = conflict != null ? "Hãy thoát " + conflict + " rồi thử lại." :
                        usb ? "Đã nhận diện bàn phím qua USB-C." : "Đã nhận diện đầu thu. Bật chế độ 2.4 GHz trên bàn phím."
                };
            }
            bool receiver = model == "s75pro" ? NativeLighting.HasUsbId("vid_0c45&pid_fefe") || NativeLighting.HasUsbId("vid_05ac&pid_024f", true) :
                model == "f75" && NativeLighting.HasUsbId("vid_3554&pid_fa09");
            if (receiver) return new Device { Link = "receiver", Detail = "Cắm USB-C để xác định đúng mẫu bàn phím." };
            if (NativeLighting.HasBluetoothModel(model))
                return new Device { Link = "bluetooth", Detail = s75 ? "Cắm USB-C hoặc dùng đầu thu 2.4 GHz để ghi cấu hình." : "Cắm USB-C để ghi cấu hình cho mẫu này." };
            return new Device { Link = "offline", Detail = s75 ? "Cắm USB-C hoặc dùng đầu thu 2.4 GHz, rồi bấm Kết nối." : "Cắm USB-C cho " + selectedModel.Name + "." };
        }

        public Task<string> Apply(string model, Look look)
        {
            return Task.Run(async delegate
            {
                var selected = Detect(model);
                if (!selected.CanApply) throw new InvalidOperationException(selected.Detail);
                LightEffect effect = LightEffect.Find(look.EffectId);
                if (selected.Backend == "g5kb")
                {
                    NativeLighting.ApplyG5kb(model, look, effect);
                    return "Đã gửi cấu hình RGB cho " + KeyboardModelInfo.Find(model).Name + ".";
                }
                if (selected.Backend == "hid")
                {
                    NativeLighting.ApplySonix(model, look, effect);
                    return "Đã gửi cấu hình RGB qua USB.";
                }
                await NativeLighting.ApplyRadio(look, effect).ConfigureAwait(false);
                return "Đầu thu 2.4 GHz đã phản hồi lệnh RGB.";
            });
        }
        internal static string RunningWriter()
        {
            string[] processes = { "AULA Toolkit", "DeviceDriver", "OemDrv", "keyboard-studio", "lumen75", "AulaToolkitHub", "AulaRgbStudio", "OpenRGB", "keylux" };
            string[] names = { "AULA Toolkit", "driver S75 Pro", "driver AULA F75", "Keyboard Studio", "Lumen75", "AULA Toolkit Hub", "AULA Toolkit Hub", "OpenRGB", "Keylux" };
            for (int index = 0; index < processes.Length; index++)
                if (IsRunning(processes[index])) return names[index];
            return null;
        }

        private static bool IsRunning(string process)
        {
            Process[] matches = Process.GetProcessesByName(process);
            foreach (var match in matches) match.Dispose();
            return matches.Length != 0;
        }
    }

    internal static partial class NativeLighting
    {
        private const uint Present = 2, Interface = 16;
        private const uint ReadWrite = 0xC0000000, SharedReadWrite = 3;
        private static readonly IntPtr Invalid = new IntPtr(-1);
        private const byte OpenCommand = 0x18, LightCommand = 0x13, EndCommand = 0x02, ApplyCommand = 0xF0;

        internal static bool HasUsbId(string id, bool requireReceiverInterface = false)
        {
            return HidPaths().Any(path => path.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0 &&
                (!requireReceiverInterface || path.IndexOf("&mi_03", StringComparison.OrdinalIgnoreCase) >= 0));
        }

        internal static string Topology()
        {
            return string.Join("|", HidPaths().OrderBy(p => p, StringComparer.OrdinalIgnoreCase)) + "|" + KeyboardService.RunningWriter();
        }

        internal static string FindS75(bool radio = false) { return FindSonix("s75pro", radio); }

        internal static string FindSonix(string model, bool radio = false)
        {
            var selected = KeyboardModelInfo.Find(model);
            if (selected == null || !selected.Sonix || (radio && model != "s75pro")) return null;
            string id = radio ? "vid_05ac&pid_024f&mi_03" : "vid_0c45&pid_800a";
            var candidates = HidPaths().Where(path => path.IndexOf(id, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (radio && path.IndexOf("vid_0c45&pid_fefe&mi_03", StringComparison.OrdinalIgnoreCase) >= 0));
            foreach (string path in candidates.OrderByDescending(path => path.IndexOf("&mi_00", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                using (var handle = Open(path, 0))
                {
                    bool alternateReceiver = radio && path.IndexOf("vid_0c45", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (handle.IsInvalid) continue;
                    string descriptor = ReadProduct(handle);
                    bool namedOther = KeyboardModelInfo.All.Any(item => item.Id != model && item.Matches(descriptor));
                    if (namedOther || ((!radio || alternateReceiver) && !selected.Matches(descriptor))) continue;
                    IntPtr parsed;
                    if (!HidD_GetPreparsedData(handle, out parsed)) continue;
                    try
                    {
                        var caps = new HidCaps { Reserved = new ushort[17] };
                        if (HidP_GetCaps(parsed, ref caps) != 0x00110000) continue;
                        if (radio ? caps.InputReportBytes == 33 && caps.OutputReportBytes == 33 : caps.FeatureReportBytes == 65)
                            return path;
                    }
                    finally { HidD_FreePreparsedData(parsed); }
                }
            }
            return null;
        }

        private static string ReadProduct(SafeFileHandle handle)
        {
            var product = new StringBuilder(128);
            return HidD_GetProductString(handle, product, product.Capacity * 2) ? product.ToString() : "";
        }

        private static bool HasS75Descriptor(SafeFileHandle handle)
        {
            return KeyboardModelInfo.Find("s75pro").Matches(ReadProduct(handle));
        }

        internal static void ApplySonix(string model, Look look, LightEffect effect)
        {
            string path = FindSonix(model);
            if (path == null) throw new InvalidOperationException("Đã mất kết nối USB với " + KeyboardModelInfo.Find(model).Name + ".");
            using (var handle = CreateFile(path, ReadWrite, 0, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (handle.IsInvalid || !KeyboardModelInfo.Find(model).Matches(ReadProduct(handle)))
                    throw new InvalidOperationException("Không mở được cổng cấu hình. Kiểm tra cáp USB-C.");
                bool open = false;
                try
                {
                    open = true;
                    Command(handle, OpenCommand, 0, true);
                    Command(handle, LightCommand, 1, true);
                    Send(handle, UsbPayload(look, effect));
                    Command(handle, EndCommand, 0, true);
                    open = false;
                    Command(handle, ApplyCommand, 0, false);
                }
                finally
                {
                    if (open)
                        try { Command(handle, EndCommand, 0, true); }
                        catch (IOException) { }
                }
            }
        }

        internal static byte[] UsbPayload(Look look, LightEffect effect)
        {
            var color = look.Color;
            var report = new byte[65];
            report[1] = (byte)effect.S75;
            report[2] = color.R; report[3] = color.G; report[4] = color.B;
            report[9] = (byte)(effect.Id == "spectrum" ? 1 : 0);
            report[10] = (byte)Look.Level(look.Brightness);
            report[11] = (byte)Look.Level(look.Speed);
            report[63] = 0xAA; report[64] = 0x55;
            return report;
        }

        private static void Command(SafeFileHandle handle, byte operation, int blocks, bool response, byte parameter = 0)
        {
            var report = new byte[65];
            report[1] = 0x04; report[2] = operation; report[3] = parameter; report[9] = (byte)blocks; report[10] = (byte)(blocks >> 8);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                Send(handle, report);
                if (!response) return;
                Thread.Sleep(35);
                var reply = new byte[65];
                if (!HidD_GetFeature(handle, reply, reply.Length)) continue;
                if (reply[2] != operation || reply[4] != 0xFF) return;
            }
            throw new IOException("S75 Pro không xác nhận thao tác. Kiểm tra cáp và thử lại.");
        }

        private static void Send(SafeFileHandle handle, byte[] report)
        {
            Thread.Sleep(35);
            if (!HidD_SetFeature(handle, report, report.Length)) throw new IOException("Gửi cấu hình RGB thất bại. Kiểm tra cáp USB.");
        }

        private static SafeFileHandle Open(string path, uint access)
        {
            return CreateFile(path, access, SharedReadWrite, IntPtr.Zero, 3, 0, IntPtr.Zero);
        }

        private static IEnumerable<string> HidPaths()
        {
            Guid guid;
            HidD_GetHidGuid(out guid);
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, Present | Interface);
            if (set == Invalid) yield break;
            try
            {
                for (uint index = 0; ; index++)
                {
                    var data = new DeviceInterface { Size = (uint)Marshal.SizeOf(typeof(DeviceInterface)) };
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data)) yield break;
                    uint size;
                    SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out size, IntPtr.Zero);
                    if (size < 8 || size > 65536) continue;
                    IntPtr buffer = Marshal.AllocHGlobal((int)size);
                    try
                    {
                        Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, size, out size, IntPtr.Zero))
                            yield return Marshal.PtrToStringUni(IntPtr.Add(buffer, 4));
                    }
                    finally { Marshal.FreeHGlobal(buffer); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        internal static bool HasBluetoothModel(string model)
        {
            var guid = new Guid("e0cbf06c-cd8b-4647-bb8a-263b43f0f974");
            IntPtr set = SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, Present);
            if (set == Invalid) return false;
            try
            {
                var expected = KeyboardModelInfo.Find(model);
                for (uint index = 0; ; index++)
                {
                    var data = new DeviceInterface { Size = (uint)Marshal.SizeOf(typeof(DeviceInterface)) };
                    if (!SetupDiEnumDeviceInfo(set, index, ref data)) return false;
                    var value = new byte[512];
                    uint type, length;
                    foreach (uint property in new uint[] { 12, 0 })
                    {
                        if (SetupDiGetDeviceRegistryProperty(set, ref data, property, out type, value, (uint)value.Length, out length) &&
                            expected.Matches(Encoding.Unicode.GetString(value, 0, (int)length))) return true;
                    }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceInterface { public uint Size; public Guid Class; public uint Flags; public IntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential)]
        private struct HidCaps
        {
            public ushort Usage, UsagePage, InputReportBytes, OutputReportBytes, FeatureReportBytes;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort LinkNodes, InputButtons, InputValues, InputIndexes, OutputButtons, OutputValues, OutputIndexes,
                FeatureButtons, FeatureValues, FeatureIndexes;
        }

        [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr data, ref HidCaps caps);
        [DllImport("hid.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetProductString(SafeFileHandle handle, [Out] StringBuilder value, int length);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] report, int length);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] private static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int length);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string enumerator, IntPtr parent, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, uint index, ref DeviceInterface result);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref DeviceInterface data, IntPtr detail, uint size, out uint required, IntPtr info);
        [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DeviceInterface data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set, ref DeviceInterface data, uint property, out uint type, byte[] buffer, uint size, out uint required);
        [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    }
}













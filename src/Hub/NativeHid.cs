using System;
using System.Collections.Generic;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace AulaRgbStudio
{
    public class HidDeviceInfo
    {
        public string DevicePath { get; set; }
        public Guid ContainerId { get; set; }
        public ushort VendorId { get; set; }
        public ushort ProductId { get; set; }
        public ushort VersionNumber { get; set; }
        public ushort UsagePage { get; set; }
        public ushort Usage { get; set; }
        public short InputReportByteLength { get; set; }
        public short OutputReportByteLength { get; set; }
        public short FeatureReportByteLength { get; set; }
        public string ProductString { get; set; }
        public string ManufacturerString { get; set; }
        public int InterfaceNumber { get; set; }

        public string VidPidHex
        {
            get { return string.Format("{0:X4}:{1:X4}", VendorId, ProductId); }
        }

        public override string ToString()
        {
            return string.Format("{0} MI_{1:D2} UP=0x{2:X4} U=0x{3:X4} In={4} Out={5} Feat={6} ({7})",
                VidPidHex, InterfaceNumber, UsagePage, Usage,
                InputReportByteLength, OutputReportByteLength, FeatureReportByteLength,
                ProductString ?? "");
        }
    }

    public static class NativeHid
    {
        private const uint DIGCF_PRESENT = 0x00000002;
        private const uint DIGCF_DEVICEINTERFACE = 0x00000010;

        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        private const int ERROR_IO_PENDING = 997;
        private const uint WAIT_OBJECT_0 = 0x00000000;

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey { public Guid Format; public uint Index; }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, EntryPoint = "SetupDiGetDeviceInterfaceDetailW", ExactSpelling = true)]
        private static extern bool GetInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA iface, IntPtr detail, uint size, out uint required, ref SP_DEVICE_INTERFACE_DATA devnode);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref SP_DEVICE_INTERFACE_DATA devnode, ref PropertyKey key, out uint type, out Guid value, uint size, out uint needed, uint flags);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SP_DEVICE_INTERFACE_DETAIL_DATA
        {
            public int cbSize;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 1024)]
            public string DevicePath;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public short InputReportByteLength;
            public short OutputReportByteLength;
            public short FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [DllImport("hid.dll", SetLastError = true)]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetAttributes(SafeFileHandle hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

        [DllImport("hid.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetProductString(SafeFileHandle hidDeviceObject, [Out] StringBuilder buffer, int bufferLength);

        [DllImport("hid.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool HidD_GetManufacturerString(SafeFileHandle hidDeviceObject, [Out] StringBuilder buffer, int bufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool HidD_SetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool HidD_GetFeature(SafeFileHandle hidDeviceObject, [In, Out] byte[] reportBuffer, int reportBufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool HidD_FlushQueue(SafeFileHandle hidDeviceObject);

        [DllImport("hid.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        internal static extern bool HidD_SetNumInputBuffers(SafeFileHandle hidDeviceObject, int numberBuffers);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool WriteFile(SafeFileHandle hFile, byte[] lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, ref NativeOverlapped lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool ReadFile(SafeFileHandle hFile, byte[] lpBuffer, uint nNumberOfBytesToRead, out uint lpNumberOfBytesRead, ref NativeOverlapped lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetOverlappedResult(SafeFileHandle hFile, ref NativeOverlapped lpOverlapped, out uint lpNumberOfBytesTransferred, bool bWait);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool CancelIoEx(SafeFileHandle hFile, ref NativeOverlapped lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("winmm.dll")]
        public static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll")]
        public static extern uint timeEndPeriod(uint uPeriod);

        private static readonly Regex MiRegex = new Regex(@"mi_(\d\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static int ParseInterfaceNumber(string path)
        {
            if (string.IsNullOrEmpty(path)) return -1;
            Match m = MiRegex.Match(path);
            int v;
            if (m.Success && int.TryParse(m.Groups[1].Value, out v)) return v;
            return -1;
        }

        /// <summary>
        /// Read-only enumeration of all present HID device interfaces.
        /// Opens with access=0 first so OS-exclusive keyboards/mice still report metadata cleanly.
        /// </summary>
        public static List<HidDeviceInfo> Enumerate()
        {
            var list = new List<HidDeviceInfo>();
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);

            IntPtr devInfo = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (devInfo == IntPtr.Zero || devInfo.ToInt64() == -1) return list;

            try
            {
                uint index = 0;
                while (true)
                {
                    var ifData = new SP_DEVICE_INTERFACE_DATA();
                    ifData.cbSize = Marshal.SizeOf(ifData);
                    if (!SetupDiEnumDeviceInterfaces(devInfo, IntPtr.Zero, ref hidGuid, index, ref ifData))
                        break;
                    index++;

                    uint requiredSize = 0;
                    SetupDiGetDeviceInterfaceDetail(devInfo, ref ifData, IntPtr.Zero, 0, out requiredSize, IntPtr.Zero);
                    if (requiredSize == 0 || requiredSize > 4096) continue;

                    IntPtr detailBuf = Marshal.AllocHGlobal((int)requiredSize);
                    try
                    {
                        // cbSize for Unicode SP_DEVICE_INTERFACE_DETAIL_DATA is 8 on x64, 6 on x86
                        Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                        uint dummy;
                        var node = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf(ifData) };
                        if (!GetInterfaceDetail(devInfo, ref ifData, detailBuf, requiredSize, out dummy, ref node))
                            continue;

                        string path = Marshal.PtrToStringUni(new IntPtr(detailBuf.ToInt64() + 4));
                        if (string.IsNullOrEmpty(path)) continue;

                        using (SafeFileHandle h = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
                        {
                            if (h.IsInvalid) continue;

                            var attrs = new HIDD_ATTRIBUTES();
                            attrs.Size = Marshal.SizeOf(attrs);
                            if (!HidD_GetAttributes(h, ref attrs)) continue;

                            var info = new HidDeviceInfo
                            {
                                DevicePath = path,
                                VendorId = attrs.VendorID,
                                ProductId = attrs.ProductID,
                                VersionNumber = attrs.VersionNumber,
                                InterfaceNumber = ParseInterfaceNumber(path)
                            };
                            var key = new PropertyKey { Format = new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), Index = 2 };
                            Guid container;
                            uint type;
                            if (SetupDiGetDevicePropertyW(devInfo, ref node, ref key, out type, out container, 16, out dummy, 0) && type == 13 && dummy == 16)
                                info.ContainerId = container;

                            IntPtr preparsed;
                            if (HidD_GetPreparsedData(h, out preparsed))
                            {
                                try
                                {
                                    HIDP_CAPS caps;
                                    if (HidP_GetCaps(preparsed, out caps) == 0x00110000) // HIDP_STATUS_SUCCESS
                                    {
                                        info.UsagePage = caps.UsagePage;
                                        info.Usage = caps.Usage;
                                        info.InputReportByteLength = caps.InputReportByteLength;
                                        info.OutputReportByteLength = caps.OutputReportByteLength;
                                        info.FeatureReportByteLength = caps.FeatureReportByteLength;
                                    }
                                }
                                finally
                                {
                                    HidD_FreePreparsedData(preparsed);
                                }
                            }

                            var sb = new StringBuilder(256);
                            if (HidD_GetProductString(h, sb, sb.Capacity * 2))
                                info.ProductString = sb.ToString().Trim('\0', ' ');
                            sb.Clear();
                            if (HidD_GetManufacturerString(h, sb, sb.Capacity * 2))
                                info.ManufacturerString = sb.ToString().Trim('\0', ' ');

                            list.Add(info);
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailBuf);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(devInfo);
            }
            return list;
        }

        public static HidHandle Open(HidDeviceInfo info, bool readWrite = true)
        {
            uint access = readWrite ? (GENERIC_READ | GENERIC_WRITE) : 0;
            SafeFileHandle h = CreateFile(
                info.DevicePath,
                access,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                FILE_FLAG_OVERLAPPED,
                IntPtr.Zero);

            if (h.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                throw new Win32Exception(err, "Cannot open HID device " + info.VidPidHex + " (" + err + ")");
            }
            try { HidD_SetNumInputBuffers(h, 64); } catch { }
            return new HidHandle(h, info);
        }
    }

    public sealed class HidHandle : IDisposable
    {
        private SafeFileHandle _handle;
        private FileStream _stream;
        public HidDeviceInfo Info { get; private set; }
        private readonly object _ioLock = new object();

        public HidHandle(SafeFileHandle handle, HidDeviceInfo info)
        {
            _handle = handle;
            Info = info;
        }

        public bool IsOpen
        {
            get { return _handle != null && !_handle.IsInvalid && !_handle.IsClosed; }
        }

        public void FlushInput()
        {
            if (!IsOpen) return;
            lock (_ioLock)
            {
                NativeHid.HidD_FlushQueue(_handle);
            }
        }

        public bool SetFeature(byte[] report)
        {
            if (!IsOpen) throw new ObjectDisposedException("HidHandle");
            lock (_ioLock)
            {
                return NativeHid.HidD_SetFeature(_handle, report, report.Length);
            }
        }

        public bool SetFeature(byte reportId, byte[] payload)
        {
            int len = Info.FeatureReportByteLength > 0 ? Math.Max(Info.FeatureReportByteLength, payload.Length + 1) : (payload.Length + 1);
            byte[] buf = new byte[len];
            buf[0] = reportId;
            Array.Copy(payload, 0, buf, 1, Math.Min(payload.Length, len - 1));
            return SetFeature(buf);
        }

        public byte[] GetFeature(byte reportId, int length)
        {
            if (!IsOpen) throw new ObjectDisposedException("HidHandle");
            int len = Info.FeatureReportByteLength > 0 ? Math.Max(Info.FeatureReportByteLength, length) : length;
            byte[] buf = new byte[len];
            buf[0] = reportId;
            lock (_ioLock)
            {
                if (!NativeHid.HidD_GetFeature(_handle, buf, buf.Length))
                    return null;
            }
            return buf;
        }

        public bool WriteOutput(byte reportId, byte[] payload, int timeoutMs = 400)
        {
            if (!IsOpen) throw new ObjectDisposedException("HidHandle");
            int len = Info.OutputReportByteLength > 0 ? Math.Max(Info.OutputReportByteLength, payload.Length + 1) : (payload.Length + 1);
            byte[] buf = new byte[len];
            buf[0] = reportId;
            Array.Copy(payload, 0, buf, 1, Math.Min(payload.Length, len - 1));
            return WriteOutputRaw(buf, timeoutMs);
        }

        public bool WriteOutputRaw(byte[] rawReport, int timeoutMs = 400)
        {
            if (!IsOpen) throw new ObjectDisposedException("HidHandle");
            int len = Info.OutputReportByteLength > 0 ? Math.Max(Info.OutputReportByteLength, rawReport.Length) : rawReport.Length;
            byte[] buf = rawReport;
            if (rawReport.Length < len)
            {
                buf = new byte[len];
                Array.Copy(rawReport, buf, rawReport.Length);
            }

            lock (_ioLock)
            {
                if (!IsOpen) return false;
                if (_stream == null) _stream = new FileStream(_handle, FileAccess.ReadWrite, 1, true);
                var write = _stream.WriteAsync(buf, 0, buf.Length);
                return KeyLuma.NativeLighting.Finish(write, timeoutMs, _handle).GetAwaiter().GetResult();
            }
        }

        public byte[] ReadInput(int timeoutMs = 300)
        {
            int length = Info.InputReportByteLength;
            if (length <= 0) return null;
            var buffer = new byte[length];
            lock (_ioLock)
            {
                if (!IsOpen) return null;
                if (_stream == null) _stream = new FileStream(_handle, FileAccess.ReadWrite, 1, true);
                var read = _stream.ReadAsync(buffer, 0, length);
                if (!KeyLuma.NativeLighting.Finish(read, timeoutMs, _handle).GetAwaiter().GetResult() || read.Result <= 0) return null;
                if (read.Result != length) Array.Resize(ref buffer, read.Result);
                return buffer;
            }
        }

        public void Dispose()
        {
            lock (_ioLock)
            {
                if (_handle != null)
                {
                    if (_stream != null) { _stream.Dispose(); _stream = null; }
                    _handle.Dispose();
                    _handle = null;
                }
            }
        }
    }
}

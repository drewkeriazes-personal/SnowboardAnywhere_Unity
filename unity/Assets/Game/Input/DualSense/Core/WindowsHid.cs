using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>
    /// U-79: a DualSense through Windows' own HID stack (hid.dll, setupapi.dll, kernel32.dll; no plugin binary). Works over
    /// USB and Bluetooth alike, where Unity's Input System gives only USB rumble and lightbar. Find walks the present HID
    /// interfaces, opening each with no access rights (enough to read its vendor and product ids) and opens for reading and
    /// writing only a Sony DualSense (054C:0CE6) or DualSense Edge (054C:0DF2). Two handles: a blocking read handle for the
    /// reader thread and a write handle for output and feature reports, so a write never waits behind a read.
    /// </summary>
    public sealed class WindowsHid : IHidDevice
    {
        readonly SafeFileHandle read, write;
        readonly int inputLength, featureLength;

        public ushort ProductId { get; }
        public bool Bluetooth { get; }
        public int OutputLength { get; }

        WindowsHid(ushort product, HIDP_CAPS caps, SafeFileHandle read, SafeFileHandle write)
        {
            ProductId = product; this.read = read; this.write = write;
            inputLength = caps.InputReportByteLength; featureLength = caps.FeatureReportByteLength; OutputLength = caps.OutputReportByteLength;
            Bluetooth = inputLength >= 78; // USB input is 64 bytes with the id, Bluetooth 78
        }

        /// <summary>The first DualSense present, opened; null when there is none (or another program holds it exclusively).</summary>
        public static WindowsHid Find()
        {
            HidD_GetHidGuid(out var guid);
            var set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == new IntPtr(-1)) return null;
            try
            {
                var ifc = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                for (int i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref ifc); i++)
                {
                    var path = InterfacePath(set, ref ifc);
                    if (path == null) continue;
                    var dev = TryOpen(path);
                    if (dev != null) return dev;
                }
                return null;
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        static string InterfacePath(IntPtr set, ref SP_DEVICE_INTERFACE_DATA ifc)
        {
            SetupDiGetDeviceInterfaceDetail(set, ref ifc, IntPtr.Zero, 0, out int size, IntPtr.Zero);
            if (size <= 0) return null;
            var buf = Marshal.AllocHGlobal(size);
            try
            {
                // SP_DEVICE_INTERFACE_DETAIL_DATA_W: cbSize is the struct's own size (8 on 64-bit, 6 on 32-bit), then the path
                Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                if (!SetupDiGetDeviceInterfaceDetail(set, ref ifc, buf, size, out _, IntPtr.Zero)) return null;
                return Marshal.PtrToStringUni(buf + 4);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        static WindowsHid TryOpen(string path)
        {
            HIDP_CAPS caps;
            ushort product;
            // no access rights: attributes and caps only, so no other device is ever opened for reading or writing
            using (var probe = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (probe.IsInvalid) return null;
                var attr = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf<HIDD_ATTRIBUTES>() };
                if (!HidD_GetAttributes(probe, ref attr) || !DualSenseReports.IsDualSense(attr.VendorID, attr.ProductID)) return null;
                product = attr.ProductID;
                if (!HidD_GetPreparsedData(probe, out var pre)) return null;
                try { if (HidP_GetCaps(pre, out caps) != HIDP_STATUS_SUCCESS) return null; }
                finally { HidD_FreePreparsedData(pre); }
            }
            var r = CreateFile(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            var w = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (r.IsInvalid || w.IsInvalid) { r.Dispose(); w.Dispose(); return null; }
            return new WindowsHid(product, caps, r, w);
        }

        public int Read(byte[] buffer)
        {
            if (read.IsClosed) return -1;
            var buf = buffer.Length >= inputLength ? buffer : new byte[inputLength];
            if (!ReadFile(read, buf, inputLength, out int n, IntPtr.Zero)) return -1;
            if (buf != buffer) Array.Copy(buf, buffer, Math.Min(n, buffer.Length));
            return n;
        }

        public bool Write(byte[] report) => !write.IsClosed && WriteFile(write, report, report.Length, out _, IntPtr.Zero);

        public byte[] GetFeature(byte id)
        {
            if (featureLength <= 0 || write.IsClosed) return null;
            var buf = new byte[featureLength];
            buf[0] = id;
            return HidD_GetFeature(write, buf, buf.Length) ? buf : null;
        }

        /// <summary>Cancels a blocked Read (CancelIoEx: closing the handle waits for ReadFile to return), then closes both handles.</summary>
        public void Dispose()
        {
            if (!read.IsClosed) CancelIoEx(read, IntPtr.Zero);
            read.Dispose(); write.Dispose();
        }

        // ---- Win32
        const int DIGCF_PRESENT = 0x2, DIGCF_DEVICEINTERFACE = 0x10;
        const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
        const int FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3;
        const int HIDP_STATUS_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)]
        struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, VersionNumber; }
        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
                NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
                NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out HIDP_CAPS caps);
        [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr enumerator, IntPtr parent, int flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid g, int index, ref SP_DEVICE_INTERFACE_DATA d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, int size, out int required, IntPtr info);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string path, uint access, int share, IntPtr security, int disposition, int flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, byte[] buf, int len, out int read, IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, byte[] buf, int len, out int written, IntPtr overlapped);
    }
}

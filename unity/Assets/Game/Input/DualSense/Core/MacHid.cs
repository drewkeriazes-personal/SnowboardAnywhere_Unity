using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>
    /// A DualSense through macOS IOKit HID (IOKit and CoreFoundation by P/Invoke; no plugin binary), the macOS twin of
    /// <see cref="WindowsHid"/>, so <see cref="DualSenseDevice"/> sends the same reports on both. Follows hidapi's macOS
    /// backend (SDL's src/hidapi/mac/hid.c): report ids travel in byte 0, input reports arrive through a callback on the
    /// reading thread's run loop, and the device opens non-exclusive so Unity's Input System keeps reading its buttons.
    /// </summary>
    public sealed class MacHid : IHidDevice
    {
        /// <summary>hidapi's queue length: past it the oldest report is dropped</summary>
        const int MaxQueued = 30;
        const double RunSliceS = 0.1;
        const int TeardownWaitMs = 500;

        readonly IntPtr _manager, _device, _reportBuffer, _mode;
        readonly int _inputLength, _featureLength;
        readonly object _gate = new object();
        readonly Queue<byte[]> _queue = new Queue<byte[]>();
        readonly ManualResetEventSlim _readerOut = new ManualResetEventSlim(true);
        GCHandle _self;
        volatile IntPtr _runLoop;
        volatile bool _closed, _removed;
        bool _scheduled;

        public ushort ProductId { get; }
        public bool Bluetooth { get; }
        /// <summary>0: macOS takes each report at its own size (USB 48, Bluetooth 78), as hidapi sends them</summary>
        public int OutputLength => 0;

        MacHid(IntPtr manager, IntPtr device, ushort product, string transport, int inputLength, int featureLength)
        {
            _manager = manager; _device = device; ProductId = product; Bluetooth = IsBluetooth(transport);
            _inputLength = inputLength; _featureLength = featureLength;
            _reportBuffer = Marshal.AllocHGlobal(inputLength);
            _mode = CfString("SnowboardAnywhere.DualSense");
            _self = GCHandle.Alloc(this);
        }

        /// <summary>IOKit's Transport: "USB", or "Bluetooth" and "Bluetooth Low Energy" (hidapi matches the prefix).</summary>
        public static bool IsBluetooth(string transport) => transport != null && transport.StartsWith("Bluetooth", StringComparison.Ordinal);

        /// <summary>The first DualSense present, opened; null when there is none. Throws when macOS refuses the open.</summary>
        public static MacHid Find()
        {
            var manager = IOHIDManagerCreate(IntPtr.Zero, OptionsNone);
            if (manager == IntPtr.Zero) return null;
            MacHid found = null;
            try
            {
                IOHIDManagerSetDeviceMatching(manager, IntPtr.Zero); // every HID device; only their id properties are read
                var set = IOHIDManagerCopyDevices(manager);
                if (set == IntPtr.Zero) return null;
                try
                {
                    var devices = new IntPtr[CFSetGetCount(set)];
                    CFSetGetValues(set, devices);
                    foreach (var device in devices)
                        if ((found = TryOpen(manager, device)) != null) return found;
                    return null;
                }
                finally { CFRelease(set); }
            }
            finally { if (found == null) CFRelease(manager); }
        }

        static MacHid TryOpen(IntPtr manager, IntPtr device)
        {
            int vendor = IntProperty(device, "VendorID"), product = IntProperty(device, "ProductID");
            if (!DualSenseReports.IsDualSense((ushort)vendor, (ushort)product)) return null;
            int opened = IOHIDDeviceOpen(device, OptionsNone);
            // thrown, not null, so the test panel shows the refusal rather than "Looking for a DualSense"
            if (opened != 0) throw new InvalidOperationException($"macOS refused to open it (IOReturn 0x{opened:X8})");
            CFRetain(device); // the set that lent it is released by Find
            int input = IntProperty(device, "MaxInputReportSize"), feature = IntProperty(device, "MaxFeatureReportSize");
            // fallbacks: the Bluetooth input report with its id, and the firmware feature report (0x20)
            return new MacHid(manager, device, (ushort)product, StringProperty(device, "Transport"),
                input > 0 ? input : 78, feature > 0 ? feature : 64);
        }

        /// <summary>Runs this thread's run loop until a report arrives; -1 once the device is gone or closed.</summary>
        public int Read(byte[] buffer)
        {
            if (!Schedule()) return -1;
            while (true)
            {
                lock (_queue)
                    if (_queue.Count > 0)
                    {
                        var report = _queue.Dequeue();
                        int n = Math.Min(report.Length, buffer.Length);
                        Array.Copy(report, buffer, n);
                        return n;
                    }
                if (_closed || _removed) { Unschedule(); return -1; }
                CFRunLoopRunInMode(_mode, RunSliceS, true);
            }
        }

        /// <summary>The callbacks run on the reading thread's loop, so the reading thread schedules and unschedules.</summary>
        bool Schedule()
        {
            if (_scheduled) return true;
            lock (_gate)
            {
                if (_closed) return false;
                _readerOut.Reset();
            }
            var context = GCHandle.ToIntPtr(_self);
            IOHIDDeviceRegisterInputReportCallback(_device, _reportBuffer, _inputLength, OnReportCallback, context);
            IOHIDDeviceRegisterRemovalCallback(_device, OnRemovedCallback, context);
            _runLoop = CFRunLoopGetCurrent();
            IOHIDDeviceScheduleWithRunLoop(_device, _runLoop, _mode);
            _scheduled = true;
            return true;
        }

        void Unschedule()
        {
            IOHIDDeviceRegisterInputReportCallback(_device, _reportBuffer, _inputLength, null, IntPtr.Zero);
            IOHIDDeviceRegisterRemovalCallback(_device, null, IntPtr.Zero);
            IOHIDDeviceUnscheduleFromRunLoop(_device, _runLoop, _mode);
            _runLoop = IntPtr.Zero;
            _scheduled = false;
            _readerOut.Set();
        }

        public bool Write(byte[] report)
        {
            lock (_gate)
                return !_closed && !_removed
                    && IOHIDDeviceSetReport(_device, ReportOutput, report[0], report, report.Length) == 0;
        }

        public byte[] GetFeature(byte id)
        {
            lock (_gate)
            {
                if (_closed || _removed) return null;
                var buf = new byte[_featureLength];
                buf[0] = id;
                long length = buf.Length;
                if (IOHIDDeviceGetReport(_device, ReportFeature, id, buf, ref length) != 0) return null;
                if (length < buf.Length) Array.Resize(ref buf, (int)length);
                return buf;
            }
        }

        /// <summary>
        /// Stops the reader's run loop and waits for it to let the device go, then closes. A reader that does not come out
        /// in time keeps the handle and its buffer: a leak, never a callback into freed memory.
        /// </summary>
        public void Dispose()
        {
            lock (_gate)
            {
                if (_closed) return;
                _closed = true;
            }
            var loop = _runLoop;
            if (loop != IntPtr.Zero) CFRunLoopStop(loop);
            if (!_readerOut.Wait(TeardownWaitMs)) return;
            lock (_gate)
            {
                IOHIDDeviceClose(_device, OptionsNone);
                CFRelease(_device); CFRelease(_manager); CFRelease(_mode);
                Marshal.FreeHGlobal(_reportBuffer);
                _self.Free();
            }
        }

        void OnReport(IntPtr report, long length)
        {
            var copy = new byte[length];
            Marshal.Copy(report, copy, 0, copy.Length);
            lock (_queue)
            {
                if (_queue.Count >= MaxQueued) _queue.Dequeue();
                _queue.Enqueue(copy);
            }
        }

        // Static fields keep the delegates alive for as long as IOKit may call them. Mono backend: under IL2CPP these
        // would need static methods marked [AOT.MonoPInvokeCallback].
        static readonly ReportCallback OnReportCallback = (context, result, sender, type, id, report, length) =>
            ((MacHid)GCHandle.FromIntPtr(context).Target).OnReport(report, length);
        static readonly DeviceCallback OnRemovedCallback = (context, result, sender) =>
            ((MacHid)GCHandle.FromIntPtr(context).Target)._removed = true;

        static int IntProperty(IntPtr device, string key)
        {
            var name = CfString(key);
            try
            {
                var value = IOHIDDeviceGetProperty(device, name);
                return value != IntPtr.Zero && CFGetTypeID(value) == CFNumberGetTypeID()
                    && CFNumberGetValue(value, NumberSInt32, out int n) ? n : 0;
            }
            finally { CFRelease(name); }
        }

        static string StringProperty(IntPtr device, string key)
        {
            var name = CfString(key);
            try
            {
                var value = IOHIDDeviceGetProperty(device, name);
                if (value == IntPtr.Zero || CFGetTypeID(value) != CFStringGetTypeID()) return null;
                var buf = new byte[256];
                if (!CFStringGetCString(value, buf, buf.Length, EncodingUtf8)) return null;
                int end = Array.IndexOf(buf, (byte)0);
                return System.Text.Encoding.UTF8.GetString(buf, 0, end < 0 ? buf.Length : end);
            }
            finally { CFRelease(name); }
        }

        static IntPtr CfString(string s) => CFStringCreateWithCString(IntPtr.Zero, s, EncodingUtf8);

        // ---- IOKit and CoreFoundation (CFIndex is long; Boolean is one byte)
        const string IOKit = "/System/Library/Frameworks/IOKit.framework/IOKit";
        const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
        const uint OptionsNone = 0, EncodingUtf8 = 0x08000100;
        const int ReportOutput = 1, ReportFeature = 2;
        const long NumberSInt32 = 3;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void ReportCallback(IntPtr context, int result, IntPtr sender, int type, uint id, IntPtr report, long length);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void DeviceCallback(IntPtr context, int result, IntPtr sender);

        [DllImport(IOKit)] static extern IntPtr IOHIDManagerCreate(IntPtr allocator, uint options);
        [DllImport(IOKit)] static extern void IOHIDManagerSetDeviceMatching(IntPtr manager, IntPtr matching);
        [DllImport(IOKit)] static extern IntPtr IOHIDManagerCopyDevices(IntPtr manager);
        [DllImport(IOKit)] static extern IntPtr IOHIDDeviceGetProperty(IntPtr device, IntPtr key);
        [DllImport(IOKit)] static extern int IOHIDDeviceOpen(IntPtr device, uint options);
        [DllImport(IOKit)] static extern int IOHIDDeviceClose(IntPtr device, uint options);
        [DllImport(IOKit)]
        static extern void IOHIDDeviceRegisterInputReportCallback(
            IntPtr device, IntPtr report, long length, ReportCallback callback, IntPtr context);
        [DllImport(IOKit)] static extern void IOHIDDeviceRegisterRemovalCallback(IntPtr device, DeviceCallback callback, IntPtr context);
        [DllImport(IOKit)] static extern void IOHIDDeviceScheduleWithRunLoop(IntPtr device, IntPtr runLoop, IntPtr mode);
        [DllImport(IOKit)] static extern void IOHIDDeviceUnscheduleFromRunLoop(IntPtr device, IntPtr runLoop, IntPtr mode);
        [DllImport(IOKit)] static extern int IOHIDDeviceSetReport(IntPtr device, int type, long id, byte[] report, long length);
        [DllImport(IOKit)] static extern int IOHIDDeviceGetReport(IntPtr device, int type, long id, byte[] report, ref long length);
        [DllImport(CoreFoundation)] static extern long CFSetGetCount(IntPtr set);
        [DllImport(CoreFoundation)] static extern void CFSetGetValues(IntPtr set, IntPtr[] values);
        [DllImport(CoreFoundation)] static extern IntPtr CFRetain(IntPtr cf);
        [DllImport(CoreFoundation)] static extern void CFRelease(IntPtr cf);
        [DllImport(CoreFoundation)] static extern ulong CFGetTypeID(IntPtr cf);
        [DllImport(CoreFoundation)] static extern ulong CFNumberGetTypeID();
        [DllImport(CoreFoundation)] static extern ulong CFStringGetTypeID();
        [DllImport(CoreFoundation)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool CFNumberGetValue(IntPtr number, long type, out int value);
        [DllImport(CoreFoundation)] static extern IntPtr CFStringCreateWithCString(IntPtr allocator, string s, uint encoding);
        [DllImport(CoreFoundation)]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool CFStringGetCString(IntPtr s, byte[] buffer, long size, uint encoding);
        [DllImport(CoreFoundation)] static extern IntPtr CFRunLoopGetCurrent();
        [DllImport(CoreFoundation)]
        static extern int CFRunLoopRunInMode(IntPtr mode, double seconds, [MarshalAs(UnmanagedType.U1)] bool returnAfterSourceHandled);
        [DllImport(CoreFoundation)] static extern void CFRunLoopStop(IntPtr runLoop);
    }
}

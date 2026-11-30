using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace SnowboardAnywhere.Game.DualSense
{
    /// <summary>An open DualSense HID handle (WindowsHid on Windows; a fake in the tests). Reports carry the id in byte 0.</summary>
    public interface IHidDevice : IDisposable
    {
        ushort ProductId { get; }
        bool Bluetooth { get; }
        /// <summary>the size the OS wants for an output report, id included</summary>
        int OutputLength { get; }
        /// <summary>blocks until an input report arrives; its length, or -1 when the device is gone</summary>
        int Read(byte[] buffer);
        bool Write(byte[] report);
        /// <summary>a feature report, id in byte 0, or null</summary>
        byte[] GetFeature(byte id);
    }

    /// <summary>What PadFeedback drives: the DualSense extras (or the macOS stub).</summary>
    public interface IPadOutput
    {
        /// <summary>open (the lightbar and the triggers go out)</summary>
        bool Connected { get; }
        /// <summary>open and reporting (rumble goes through it, not the Input System)</summary>
        bool Live { get; }
        void SetRumble(double strong, double weak);
        /// <summary>RGB 0..255 (copied), or null to leave it alone</summary>
        void SetLight(byte[] rgb);
        void SetTriggers(byte[] left, byte[] right);
        /// <summary>sends what changed, at most every 25 ms</summary>
        void Flush();
    }

    /// <summary>
    /// U-79: TS DualSenseHID on an IHidDevice: the set-then-flush output (a report at most every 25 ms, only when something
    /// changed, the lightbar reset on its own first), the firmware check for the rumble style, Bluetooth's switch to the full
    /// report (feature 0x05), and a reader thread that parses each input report.
    /// </summary>
    public sealed class DualSenseDevice : IPadOutput, IDisposable
    {
        const double SEND_MS = 25, LIVE_MS = 500;

        readonly IHidDevice hid;
        readonly Func<double> clock;
        readonly bool background;
        readonly object gate = new object();
        readonly DsInput input = new DsInput();
        readonly DsOutput output = new DsOutput();
        Thread reader;
        volatile bool open;
        double lastReport = double.NegativeInfinity, lastSend = double.NegativeInfinity;
        volatile bool dirty;
        bool needSetup;
        volatile bool sending;
        int seq;

        public bool Bluetooth => hid.Bluetooth;
        public bool VibrationV2 => output.vibrationV2;
        /// <summary>input reports parsed since opening</summary>
        public int Reports { get; private set; }
        /// <summary>the last write's error ("" when it went out)</summary>
        public string SendError { get; private set; } = "";
        public bool Connected => open;
        public bool Live { get { lock (gate) return open && clock() - lastReport < LIVE_MS; } }

        /// <summary>`clock` in ms (a Stopwatch by default); `background` false sends and reads on the caller's thread (the tests)</summary>
        public DualSenseDevice(IHidDevice hid, Func<double> clock = null, bool background = true)
        {
            this.hid = hid;
            var sw = Stopwatch.StartNew();
            this.clock = clock ?? (() => sw.Elapsed.TotalMilliseconds);
            this.background = background;
        }

        /// <summary>Reads the calibration (Bluetooth then sends full reports) and the firmware, then starts reading.</summary>
        public void Open()
        {
            hid.GetFeature(0x05);
            var fw = hid.GetFeature(0x20);
            // firmware 2.21 and later take rumble through valid_flag2 (the Edge always does); version at byte 44, id included
            output.vibrationV2 = hid.ProductId == DualSenseReports.DUALSENSE_EDGE || fw == null || fw.Length < 46 || (fw[44] | fw[45] << 8) >= 0x0215;
            needSetup = true; dirty = true; open = true;
            if (background) { reader = new Thread(ReadLoop) { IsBackground = true, Name = "DualSense input" }; reader.Start(); }
        }

        void ReadLoop()
        {
            var buf = new byte[128];
            try
            {
                while (open)
                {
                    int n = hid.Read(buf);
                    if (n < 0) break;
                    OnReport(buf, n);
                }
            }
            catch (ObjectDisposedException) { } // closed under a read
            open = false;
        }

        /// <summary>One input report, id in byte 0: USB 0x01, or Bluetooth 0x31 (the short Bluetooth 0x01 is ignored).</summary>
        public bool OnReport(byte[] buf, int n)
        {
            int o = buf[0] == 0x01 && !hid.Bluetooth ? 0 : buf[0] == 0x31 ? 1 : -1;
            if (o < 0) return false;
            lock (gate)
            {
                if (!DualSenseReports.ParseInput(buf, 1, n - 1, o, input)) return false;
                lastReport = clock();
                Reports++;
            }
            return true;
        }

        /// <summary>the latest input, copied</summary>
        public void ReadInput(DsInput into) { lock (gate) input.CopyTo(into); }

        public void SetRumble(double strong, double weak)
        {
            double s = DualSenseReports.JsRound(strong * 255) / 255, w = DualSenseReports.JsRound(weak * 255) / 255;
            lock (gate) if (s != output.strong || w != output.weak) { output.strong = s; output.weak = w; dirty = true; }
        }

        public void SetLight(byte[] rgb)
        {
            lock (gate)
            {
                var a = output.light;
                if (rgb == null ? a != null : a == null || a[0] != rgb[0] || a[1] != rgb[1] || a[2] != rgb[2])
                { output.light = rgb == null ? null : new[] { rgb[0], rgb[1], rgb[2] }; dirty = true; }
            }
        }

        public void SetTriggers(byte[] left, byte[] right)
        {
            lock (gate)
                if (!Same(left, output.left) || !Same(right, output.right)) { output.left = (byte[])left.Clone(); output.right = (byte[])right.Clone(); dirty = true; }
        }
        static bool Same(byte[] a, byte[] b) { for (int i = 0; i < 11; i++) if (a[i] != b[i]) return false; return true; }

        public void Flush()
        {
            if (!dirty || sending || !open || clock() - lastSend < SEND_MS) return;
            Send();
        }

        void Send()
        {
            byte[] report;
            lock (gate)
            {
                sending = true; dirty = false; lastSend = clock();
                // the lightbar reset goes out on its own (as the Linux driver does it), the colour in the next report
                var o = output;
                if (needSetup) { o = output.Clone(); o.light = null; o.setupLightbar = true; needSetup = false; dirty = true; }
                var body = DualSenseReports.OutputReport(o, hid.Bluetooth, seq, out byte id);
                seq = (seq + 1) & 0x0f;
                // Windows wants exactly OutputLength bytes, id first, zero padded (USB 48, Bluetooth up to 547)
                report = new byte[Math.Max(hid.OutputLength, body.Length + 1)];
                report[0] = id;
                Array.Copy(body, 0, report, 1, body.Length);
            }
            if (background) Task.Run(() => Write(report)); else Write(report);
        }

        void Write(byte[] report)
        {
            bool ok = false;
            try { ok = hid.Write(report); SendError = ok ? "" : "write failed"; }
            catch (Exception e) { SendError = e.Message; }
            finally { if (!ok) dirty = true; sending = false; }
        }

        /// <summary>Motors and triggers off (blocking), then close.</summary>
        public void Dispose()
        {
            if (!open) { hid.Dispose(); return; }
            SetRumble(0, 0);
            SetTriggers(DualSenseReports.TriggerOff(), DualSenseReports.TriggerOff());
            for (int i = 0; i < 20 && sending; i++) Thread.Sleep(5);
            if (dirty) Send();
            for (int i = 0; i < 20 && sending; i++) Thread.Sleep(5);
            open = false;
            hid.Dispose(); // cancels a blocked Read
            reader?.Join(200);
        }
    }
}

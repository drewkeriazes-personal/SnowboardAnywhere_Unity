using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.DualSense.Tests
{
    /// <summary>U-79: DualSenseDevice's output pacing and input routing on a fake HID handle (TS DualSenseHID's send and onReport).</summary>
    public class DeviceTests
    {
        sealed class FakeHid : IHidDevice
        {
            public bool bt; public ushort product = DualSenseReports.DUALSENSE; public byte[] firmware; public int? outputLength;
            public readonly List<byte[]> writes = new List<byte[]>();
            public readonly List<byte> features = new List<byte>();
            public bool disposed;
            public ushort ProductId => product;
            public bool Bluetooth => bt;
            public int OutputLength => outputLength ?? (bt ? 547 : 48);
            public int Read(byte[] buffer) => -1;
            public bool Write(byte[] report) { writes.Add(report); return true; }
            public byte[] GetFeature(byte id) { features.Add(id); return id == 0x20 ? firmware : null; }
            public void Dispose() => disposed = true;
        }

        double now;
        [SetUp] public void Reset() => now = 0;
        DualSenseDevice Open(FakeHid hid) { var d = new DualSenseDevice(hid, () => now, background: false); d.Open(); return d; }

        [Test]
        public void OnlySonysDualSenseAndEdgeAreOpened()
        {
            Assert.That(DualSenseReports.IsDualSense(0x054c, 0x0ce6), Is.True);
            Assert.That(DualSenseReports.IsDualSense(0x054c, 0x0df2), Is.True);
            Assert.That(DualSenseReports.IsDualSense(0x054c, 0x09cc), Is.False); // DualShock 4
            Assert.That(DualSenseReports.IsDualSense(0x045e, 0x0ce6), Is.False);
        }

        [Test]
        public void FirstReportResetsTheLightbarThenTheColourFollowsAndSendsArePaced()
        {
            var hid = new FakeHid();
            var d = Open(hid);
            Assert.That(hid.features, Is.EqualTo(new byte[] { 0x05, 0x20 }));
            d.SetLight(new byte[] { 1, 2, 3 });
            d.Flush();
            Assert.That(hid.writes.Count, Is.EqualTo(1));
            var setup = hid.writes[0];
            Assert.That(setup.Length, Is.EqualTo(48));
            Assert.That(setup[0], Is.EqualTo(0x02));
            Assert.That(setup[1 + 38] & 0x02, Is.EqualTo(0x02), "lightbar setup flag");
            Assert.That(setup[1 + 1] & 0x04, Is.EqualTo(0), "no colour in the setup report");
            d.Flush();
            Assert.That(hid.writes.Count, Is.EqualTo(1), "25 ms between reports");
            now = 30; d.Flush();
            Assert.That(hid.writes.Count, Is.EqualTo(2));
            Assert.That(new[] { hid.writes[1][45], hid.writes[1][46], hid.writes[1][47] }, Is.EqualTo(new byte[] { 1, 2, 3 }));
            now = 60; d.Flush();
            Assert.That(hid.writes.Count, Is.EqualTo(2), "nothing changed, nothing sent");
            d.SetLight(new byte[] { 1, 2, 3 }); d.SetRumble(0, 0); d.SetTriggers(DualSenseReports.TriggerOff(), DualSenseReports.TriggerOff());
            d.Flush();
            Assert.That(hid.writes.Count, Is.EqualTo(2), "the same values are no change");
            d.SetRumble(1, 0.5); d.Flush();
            Assert.That(hid.writes.Count, Is.EqualTo(3));
            Assert.That(new[] { hid.writes[2][3], hid.writes[2][4] }, Is.EqualTo(new byte[] { 128, 255 }), "motor_right weak, motor_left strong");
        }

        [Test]
        public void BluetoothReportsArePaddedWithASequenceAndAValidCrc()
        {
            var hid = new FakeHid { bt = true };
            var d = Open(hid);
            d.Flush(); now = 30; d.SetRumble(1, 1); d.Flush();
            Assert.That(hid.writes.Count, Is.EqualTo(2));
            for (int i = 0; i < 2; i++)
            {
                var w = hid.writes[i];
                Assert.That(w.Length, Is.EqualTo(547));
                Assert.That(w[0], Is.EqualTo(0x31));
                Assert.That(w[1], Is.EqualTo(i << 4), "sequence");
                Assert.That(w[2], Is.EqualTo(0x10));
                var head = new byte[75]; head[0] = 0xa2; System.Array.Copy(w, 0, head, 1, 74);
                uint crc = DualSenseReports.Crc32(head, 0, 75);
                Assert.That(System.BitConverter.ToUInt32(w, 74), Is.EqualTo(crc), "CRC after id + 73 bytes");
            }
        }

        [Test]
        public void WithNoOutputLengthReportsGoOutAtTheirOwnSizeAndTheCrcIsTheSame()
        {
            // macOS (MacHid) takes each report at its own size; the CRC covers the same bytes as the padded Windows report
            var padded = new FakeHid { bt = true };
            var natural = new FakeHid { bt = true, outputLength = 0 };
            foreach (var hid in new[] { padded, natural })
            {
                var d = Open(hid);
                d.Flush(); now = 30; d.SetRumble(1, 1); d.Flush(); now = 0;
            }
            Assert.That(natural.writes.Count, Is.EqualTo(2));
            for (int i = 0; i < 2; i++)
            {
                Assert.That(natural.writes[i].Length, Is.EqualTo(78));
                Assert.That(natural.writes[i][0], Is.EqualTo(0x31));
                Assert.That(natural.writes[i], Is.EqualTo(padded.writes[i].Take(78).ToArray()));
            }
            var usb = new FakeHid { outputLength = 0 };
            Open(usb).Flush();
            Assert.That(usb.writes[0].Length, Is.EqualTo(48));
            Assert.That(usb.writes[0][0], Is.EqualTo(0x02));
        }

        [Test]
        public void MacTransportBluetoothIsAPrefix()
        {
            Assert.That(MacHid.IsBluetooth("Bluetooth"), Is.True);
            Assert.That(MacHid.IsBluetooth("Bluetooth Low Energy"), Is.True);
            Assert.That(MacHid.IsBluetooth("USB"), Is.False);
            Assert.That(MacHid.IsBluetooth(null), Is.False);
        }

        [Test]
        public void FirmwareBefore221UsesCompatibleVibration()
        {
            var fw = new byte[64]; fw[0] = 0x20; fw[44] = 0x14; fw[45] = 0x02; // 2.14
            Assert.That(Open(new FakeHid { firmware = fw }).VibrationV2, Is.False);
            fw[44] = 0x15;
            Assert.That(Open(new FakeHid { firmware = fw }).VibrationV2, Is.True);
            fw[44] = 0x00;
            Assert.That(Open(new FakeHid { firmware = fw, product = DualSenseReports.DUALSENSE_EDGE }).VibrationV2, Is.True);
            Assert.That(Open(new FakeHid()).VibrationV2, Is.True, "no firmware report");
        }

        [Test]
        public void InputReportsRouteByTransport()
        {
            var usb = Open(new FakeHid());
            var r = new byte[64]; r[0] = 0x01; r[1 + 7] = 0x28; // Cross, hat 8 (centred)
            Assert.That(usb.OnReport(r, 64), Is.True);
            Assert.That(usb.Live, Is.True);
            var st = new DsInput(); usb.ReadInput(st);
            Assert.That(st.pressed[Pad.A], Is.True);

            var bt = Open(new FakeHid { bt = true });
            Assert.That(bt.OnReport(r, 78), Is.False, "the short Bluetooth 0x01 report is ignored");
            var b = new byte[78]; b[0] = 0x31; b[2 + 7] = 0x08; b[2 + 15] = 0x10; b[2 + 21] = 0x00; b[2 + 22] = 0x20; // gyro x 16 units, accel x 1 g
            Assert.That(bt.OnReport(b, 78), Is.True);
            bt.ReadInput(st);
            Assert.That(st.gyro[0], Is.EqualTo(16 * DualSenseReports.GYRO_DEG_PER_UNIT));
            Assert.That(st.accel[0], Is.EqualTo(1.0));
            now = 600;
            Assert.That(bt.Live, Is.False, "half a second of silence");
        }

        [Test]
        public void DisposeTurnsTheMotorsAndTriggersOff()
        {
            var hid = new FakeHid();
            var d = Open(hid);
            d.Flush(); now = 30; d.SetRumble(1, 1); d.SetTriggers(DualSenseReports.TriggerFeedback(1, 8), DualSenseReports.TriggerWeapon(2, 4, 3)); d.Flush();
            now = 31; d.Dispose();
            var last = hid.writes[hid.writes.Count - 1];
            Assert.That(new[] { last[3], last[4] }, Is.EqualTo(new byte[] { 0, 0 }));
            Assert.That(last[1 + 10], Is.EqualTo(0x05)); Assert.That(last[1 + 21], Is.EqualTo(0x05));
            Assert.That(hid.disposed, Is.True);
        }
    }
}

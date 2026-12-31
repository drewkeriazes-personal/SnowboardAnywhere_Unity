using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Tests;

namespace SnowboardAnywhere.Game.DualSense.Tests
{
    /// <summary>
    /// U-79: the C# DualSense port against TS sim/DualSense.ts and sim/PadFeedback.ts. fixtures/dualsense/ts-vectors.json was
    /// printed by tools/dualsense_vectors.mjs from the TS functions in Node: CRCs, trigger effects, output reports (USB and
    /// Bluetooth, with the CRC), parsed input reports, and 600 frames of a scripted ride through PadFeedback.
    /// </summary>
    public class TsVectorTests
    {
        static Dictionary<string, object> fx;
        static List<object> L(object o) => (List<object>)o;
        static Dictionary<string, object> M(object o) => (Dictionary<string, object>)o;
        static double D(object o) => Convert.ToDouble(o);
        static byte[] B(object o) => o == null ? null : L(o).Select(v => (byte)D(v)).ToArray();

        [OneTimeSetUp]
        public void Load()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                var p = Path.Combine(d.FullName, "fixtures", "dualsense", "ts-vectors.json");
                if (File.Exists(p)) { fx = M(FixtureJson.Parse(File.ReadAllText(p))); return; }
            }
            throw new FileNotFoundException("no fixtures/dualsense/ts-vectors.json above the test directory");
        }

        [Test]
        public void Crc32MatchesTs()
        {
            foreach (var v in L(fx["crc"]).Select(M))
            {
                var b = B(v["bytes"]);
                Assert.That(DualSenseReports.Crc32(b, 0, b.Length), Is.EqualTo((uint)D(v["crc"])), $"{b.Length} bytes");
            }
        }

        [Test]
        public void TriggerEffectsMatchTs()
        {
            foreach (var v in L(fx["triggers"]).Select(M))
            {
                double a = D(v["a"]), b = D(v["b"]), c = D(v["c"]);
                var got = (string)v["kind"] == "feedback" ? DualSenseReports.TriggerFeedback(a, b) : DualSenseReports.TriggerWeapon((int)a, (int)b, c);
                Assert.That(got, Is.EqualTo(B(v["bytes"])), $"{v["kind"]} {a} {b} {c}");
            }
        }

        [Test]
        public void OutputReportsMatchTs()
        {
            foreach (var v in L(fx["outputs"]).Select(M))
            {
                var o = new DsOutput
                {
                    strong = D(v["strong"]), weak = D(v["weak"]), light = B(v["light"]), left = B(v["left"]), right = B(v["right"]),
                    vibrationV2 = (bool)v["vibrationV2"], setupLightbar = (bool)v["setupLightbar"],
                };
                bool bt = (bool)v["bt"];
                var data = DualSenseReports.OutputReport(o, bt, (int)D(v["seq"]), out byte id);
                Assert.That(id, Is.EqualTo((byte)D(v["id"])));
                Assert.That(data, Is.EqualTo(B(v["data"])), $"bt {bt} seq {v["seq"]}");
            }
        }

        [Test]
        public void InputParsingMatchesTs()
        {
            foreach (var v in L(fx["inputs"]).Select(M))
            {
                var data = B(v["data"]);
                var st = new DsInput();
                bool ok = DualSenseReports.ParseInput(data, 0, data.Length, (int)D(v["o"]), st);
                Assert.That(ok, Is.EqualTo((bool)v["ok"]));
                if (!ok) continue;
                var buttons = L(v["buttons"]).Select(L).ToList();
                for (int i = 0; i < Pad.COUNT; i++)
                {
                    Assert.That(st.pressed[i], Is.EqualTo((bool)buttons[i][0]), $"button {i}");
                    Assert.That(st.value[i], Is.EqualTo(D(buttons[i][1])), $"value {i}");
                }
                Assert.That(st.axes, Is.EqualTo(L(v["axes"]).Select(D).ToArray()));
                Assert.That(st.gyro, Is.EqualTo(L(v["gyro"]).Select(D).ToArray()));
                var touch = L(v["touch"]);
                Assert.That(new object[] { st.touchActive, (double)st.touchX, (double)st.touchY }, Is.EqualTo(new object[] { (bool)touch[0], D(touch[1]), D(touch[2]) }));
                Assert.That(st.battery, Is.EqualTo((int)D(v["battery"])));
            }
        }

        sealed class Recorder : IPadOutput
        {
            public double[] rumble; public byte[] light, left, right;
            public bool Connected => true;
            public bool Live => true;
            public void SetRumble(double s, double w) => rumble = new[] { s, w };
            public void SetLight(byte[] rgb) => light = rgb == null ? null : (byte[])rgb.Clone();
            public void SetTriggers(byte[] l, byte[] r) { left = l; right = r; }
            public void Flush() { }
        }

        [Test]
        public void WhereTheTriggersSwingBothStiffenWhereTheBiteStartsAndNotOnARail(
            [Values(SnowTriggers.Swing, SnowTriggers.Dig)] SnowTriggers how, [Values] bool rail)
        {
            var rec = new Recorder();
            var r = new Rider(null, null) { SnowTriggers = how, JumpMode = JumpMode.Real, OnGround = true };
            if (rail) r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Down, 10, 0, 0, 0, 0, 0);
            new PadFeedback { pad = rec, triggers = true }.Update(1 / 60.0, new PadFxFrame { rider = r, riding = true, monsterDist = double.PositiveInfinity });
            Assert.That(rec.left, Is.EqualTo(rec.right));
            var free = Enumerable.Range(0, 11).Select(_ => (byte)0).ToArray(); free[0] = 0x05;
            // zones 8 and 9 on, three bits of strength each, 4 then 7
            Assert.That(rec.left, Is.EqualTo(rail ? free : new byte[] { 0x21, 0, 3, 0, 0, 0, 3 | 6 << 3, 0, 0, 0, 0 }));
        }

        [Test]
        public void PadFeedbackMatchesTs()
        {
            var pf = M(fx["padFeedback"]);
            int k = 0;
            var rec = new Recorder();
            var fb = new PadFeedback { pad = rec, triggers = true, strength = D(pf["strength"]), random = () => (k++ * 7919 % 1000) / 1000.0 };
            var r = new Rider(null, null) { JumpMode = JumpMode.Arcade }; // Realistic's balance has its own beat
            int n = 0;
            foreach (var f in L(pf["frames"]).Select(M))
            {
                var tr = M(f["rider"]);
                r.LandingShock = D(tr["landingShock"]); r.Crashed = D(tr["crashed"]); r.OnGround = (bool)tr["onGround"]; r.IsOnFoot = (bool)tr["onFoot"];
                r.Speed = D(tr["speed"]); r.Vz = D(tr["vz"]); r.Chop = D(tr["chop"]); r.Pressing = (bool)tr["pressing"];
                r.PressBalance = D(tr["pressBalance"]); r.PressDir = D(tr["pressDir"]); r.Scrape = D(tr["scrape"]); r.BrakeAmt = D(tr["brakeAmt"]);
                var s = M(tr["surface"]);
                r.Surface.Rock = D(s["rock"]); r.Surface.Scree = D(s["scree"]); r.Surface.Groomed = D(s["groomed"]);
                fb.lightbar = (bool)f["lightbar"];
                var ev = (string)f["event"];
                if (ev == "start" || ev == "split") fb.TrialEvent(false);
                else if (ev == "finish") fb.TrialEvent(true, true);
                else if (ev.StartsWith("footfall:")) fb.Footfall(double.Parse(ev.Substring(9), System.Globalization.CultureInfo.InvariantCulture));
                rec.rumble = null; rec.light = rec.left = rec.right = null;
                double md = D(f["monsterDist"]);
                if ((bool)f["idle"]) fb.Idle();
                else fb.Update(D(f["dt"]), new PadFxFrame { rider = r, riding = (bool)f["riding"], monsterDist = md < 0 ? double.PositiveInfinity : md, lens = (int)D(f["lens"]) });
                var want = f["rumble"] == null ? null : L(f["rumble"]).Select(D).ToArray();
                Assert.That(rec.rumble, Is.EqualTo(want).Within(1e-12), $"frame {n} rumble");
                Assert.That(rec.light, Is.EqualTo(B(f["light"])), $"frame {n} light");
                Assert.That(rec.left, Is.EqualTo(B(f["left"])), $"frame {n} L2");
                Assert.That(rec.right, Is.EqualTo(B(f["right"])), $"frame {n} R2");
                n++;
            }
            Assert.That(n, Is.EqualTo(600));
        }
    }
}

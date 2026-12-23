using System;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>`-inputLog`: a row a step, bounded, and never in the ride's way.</summary>
    public class InputLogTests
    {
        static (string head, short[] rows) Parts(byte[] all)
        {
            int cut = Array.IndexOf(all, (byte)'\n');
            var rows = new short[(all.Length - cut - 1) / 2];
            Buffer.BlockCopy(all, cut + 1, rows, 0, 2 * rows.Length);
            return (Encoding.ASCII.GetString(all, 0, cut), rows);
        }

        [Test]
        public void EachStepIsARowOfTheHandsAndTheBoard()
        {
            var h = new SwingHands(15, SnowTriggers.Dig); var to = new MemoryStream();
            using (new InputLog(h.R, () => h.Now, to)) { h.Ride(0.6, s => { s.R2 = 0.8; s.X = -0.5; }); h.R.Crash(1, why: FallReason.Catch); h.Ride(0.1); }
            h.Ride(0.1);
            var (head, rows) = Parts(to.ToArray());
            int wide = head.Split("[\"").Length - 1;
            Assert.That((wide, rows.Length), Is.EqualTo((16, 16 * 84)), "0.7 s, and none once closed");
            var last = rows.Skip(16 * 71).Take(16).ToArray();
            Assert.That((last[0], last[2], last[3]), Is.EqualTo(((short)-500, (short)0, (short)800)));
            Assert.That(last[6] / 10.0, Is.EqualTo(84).Within(3), "the board");
            Assert.That((last[11], last[14]), Is.EqualTo(((short)0, (short)2)));
            Assert.That(rows.Where((_, i) => i % 16 == 13).Count(f => f == 1 + (int)FallReason.Catch), Is.EqualTo(1), "a fall, once");
        }

        [Test]
        public void ItStopsAtItsSizeAndSaysSo()
        {
            var h = new SwingHands(15, SnowTriggers.Dig); var to = new MemoryStream(); string said = "";
            _ = new InputLog(h.R, () => h.Now, to, w => said += w, 2000);
            h.Ride(2);
            Assert.That(to.ToArray().Length, Is.InRange(1900, 2000));
            Assert.That(said, Does.StartWith("-inputLog stopped at"));
        }

        [Test]
        public void ItChangesNothingInTheRideAndAFullDiskOnlyEndsIt()
        {
            double Ends(Stream to)
            {
                var h = new SwingHands(15, SnowTriggers.Dig);
                if (to != null) _ = new InputLog(h.R, () => h.Now, to);
                h.Ride(1, s => s.L2 = 0.9);
                return h.R.X + h.R.Y + h.R.BoardYaw;
            }
            Assert.That(Ends(new Full()), Is.EqualTo(Ends(null)));
            Assert.That(Ends(new MemoryStream()), Is.EqualTo(Ends(null)));
        }

        sealed class Full : MemoryStream
        {
            int _n;
            public override void Write(byte[] b, int o, int c) { if (_n++ > 5) throw new IOException("full"); }
        }

        [Test]
        public void AFolderGetsAFileAndABadOneAWarning()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sba-log-" + Guid.NewGuid().ToString("N")), said = "";
            try
            {
                var h = new SwingHands(15, SnowTriggers.Dig);
                using (InputLog.Open(h.R, () => h.Now, dir, w => said += w)) h.Ride(0.1);
                Assert.That(said, Is.Empty);
                string file = Directory.GetFiles(dir).Single();
                Assert.That(new FileInfo(file).Length, Is.GreaterThan(12 * 32));
                Assert.That(InputLog.Open(h.R, () => h.Now, file, w => said += w), Is.Null);
                Assert.That(said, Does.StartWith("-inputLog: "));
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}

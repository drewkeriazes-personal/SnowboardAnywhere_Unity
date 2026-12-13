using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The practice rewind (TS states/RewindState.ts, Session.ts rewindTo) on a 20 degree plane.</summary>
    public sealed class RewindTests
    {
        static readonly PlaneGround Ground = new PlaneGround(20);

        /// <summary>
        /// 10 s of samples down the fall line, mid-air from <paramref name="airFrom"/> s on; even samples switch, odd ones on foot
        /// </summary>
        static Replay Recording(double airFrom = double.PositiveInfinity, bool allCrashed = false)
        {
            var r = new Replay();
            for (int i = 0; i <= 200; i++)
            {
                double t = i * 0.05;
                bool air = t >= airFrom - 1e-9;
                int f = (air ? 0 : 1) | (allCrashed ? 4 : 0) | (i % 2 == 0 ? 8 : 0);
                r.samples.Add(new ReplaySample
                {
                    t = t, x = 1, y = -t * 10, z = 3, h = 0.2, hd = 0.3, vx = 0.5, vy = -10, vz = -2, f = f, fl = air ? 1 : 0, on = i % 2,
                });
            }
            r.t = 10;
            return r;
        }

        static Rider Rider()
        {
            var r = new Rider(Ground, null);
            r.Reset(0, -150, 0);
            return r;
        }

        [Test]
        public void Wanted()
        {
            var rp = Recording();
            var r = Rider();
            Assert.True(Rewind.Wanted(true, false, false, rp, r));
            Assert.False(Rewind.Wanted(false, false, false, rp, r), "not held");
            Assert.False(Rewind.Wanted(true, true, false, rp, r), "Outrun");
            Assert.False(Rewind.Wanted(true, false, true, rp, r), "on a lift");
            r.StrapState = StrapState.Off;
            Assert.False(Rewind.Wanted(true, false, false, rp, r), "strapping");
            r.StrapState = StrapState.None;
            rp.samples.RemoveRange(1, rp.samples.Count - 1);
            Assert.False(Rewind.Wanted(true, false, false, rp, r), "one sample is no recording to go back along");
        }

        [Test]
        public void GoesBackTwiceAsFastAndStopsAtTheStart()
        {
            var rp = Recording();
            var w = new Rewind();
            var s = w.Frame(rp, 1);
            Assert.AreEqual(2, w.Back, 1e-9);
            Assert.AreEqual(8, s.t, 1e-9);
            w.Frame(rp, 10);
            Assert.AreEqual(10, w.Back, 1e-9, "no further back than the recording");
        }

        [TestCase(6.0, 5.95, false, true)]
        [TestCase(5.95, 5.9, true, false)]
        public void LandsOnTheLastGoodGround(double airFrom, double landAt, bool @switch, bool onFoot)
        {
            var rp = Recording(airFrom);
            var r = Rider();
            r.Flip = 2; r.FlipRate = 1; r.Spin = 3; r.AirTime = 1; r.JumpCharge = 0.5;
            r.LandingShock = 0.7; r.Washout = 0.2; r.CrashSide = 1; r.Crashed = 1;
            r.Switch = !@switch; r.IsOnFoot = !onFoot;
            var w = new Rewind();
            rp.overlay(r, w.Frame(rp, 1.5), Ground); // 3 s back: 7 s, mid-air
            Assert.True(w.Land(rp, r, Ground));
            Assert.AreEqual(landAt, rp.end, 1e-9, "cut after the last sample on the snow");
            Assert.AreEqual(landAt, rp.t, 1e-9, "the recording carries on from there");
            Assert.AreEqual(-landAt * 10, r.Y, 1e-9);
            Assert.AreEqual(1, r.X, 1e-9);
            Assert.AreEqual(Ground.groundHeight(1, -landAt * 10), r.Z, 1e-9, "on the snow, not at the recorded height");
            Assert.AreEqual(0.5, r.Vx, 1e-9);
            Assert.AreEqual(-10, r.Vy, 1e-9);
            Assert.AreEqual(0, r.Vz);
            Assert.AreEqual(0.3, r.Heading, 1e-9);
            Assert.AreEqual(0.2, r.BoardYaw, 1e-9);
            Assert.True(r.OnGround);
            Assert.AreEqual(@switch, r.Switch, "ridden the way round it was");
            Assert.AreEqual(onFoot, r.IsOnFoot);
            Assert.AreEqual(0, r.Flip + r.FlipRate + r.Spin + r.AirTime + r.JumpCharge, "the air cleared");
            Assert.AreEqual(0, r.LandingShock + r.Washout + r.CrashSide + r.Crashed, "the crash cleared");
            Assert.AreEqual(0, w.Back);
        }

        [Test]
        public void NoGoodGroundLeavesTheRider()
        {
            var rp = Recording(allCrashed: true);
            var r = Rider();
            double y = r.Y, z = r.Z;
            var w = new Rewind();
            rp.overlay(r, w.Frame(rp, 1), Ground);
            Assert.False(w.Land(rp, r, Ground));
            Assert.AreEqual(y, r.Y, "the sim's rider put back");
            Assert.AreEqual(z, r.Z);
            Assert.AreEqual(201, rp.samples.Count, "nothing cut");
        }
    }
}

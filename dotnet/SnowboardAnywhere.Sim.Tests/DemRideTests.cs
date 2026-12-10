using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The rider on a real pack's DEM through DemGround: a straight run and a linked-turn run down Ridge Run on the
    /// synthetic mountain stay on the snow and keep going. A smoke test of the adapter, not a parity check (the synth
    /// traces wait on BUG-185 and U-26). Needs packs/synth (or SBA_SYNTH_PACK), as the pack tests do.
    /// </summary>
    public class DemRideTests
    {
        static DemGround ground;

        [OneTimeSetUp]
        public void Load()
        {
            ground = Synth.World.ground;
        }

        [TestCase(0.0)]
        [TestCase(0.8)]
        public void RidesRidgeRun(double steer)
        {
            var r = new Rider(ground, null);
            r.Surface.Groomed = 1;
            r.Reset(781, -400, 0); // trace_record.mjs's synth start on Ridge Run
            var inp = new Input();
            double z0 = r.Z, maxGap = 0, t = 0;
            while (t < 6)
            {
                inp.Steer = steer * Math.Sign(Math.Sin(Math.PI * t / 1.2));
                r.Update(1.0 / 60, inp); t += 1.0 / 60;
                Assert.That(double.IsNaN(r.X + r.Y + r.Z + r.Vx + r.Vy + r.Vz), Is.False, $"NaN at {t:F2} s");
                if (r.OnGround) maxGap = Math.Max(maxGap, Math.Abs(r.Z - ground.groundHeight(r.X, r.Y)));
            }
            TestContext.WriteLine($"steer {steer}: {r.Distance:F0} m in 6 s, down {z0 - r.Z:F1} m, {r.Speed:F1} m/s, crashed {r.Crashed > 0}, worst gap to the snow {maxGap:E1} m");
            Assert.That(r.Distance, Is.GreaterThan(20), "rode off down the hill");
            Assert.That(z0 - r.Z, Is.GreaterThan(2), "went downhill");
            Assert.That(maxGap, Is.LessThan(1e-6), "on the snow while onGround");
        }
    }
}

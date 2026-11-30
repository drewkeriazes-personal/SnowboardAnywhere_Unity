using System;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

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

        /// <summary>packs/synth (or SBA_SYNTH_PACK); ignores the test when it is not there</summary>
        internal static string SynthDir()
        {
            string dir = Environment.GetEnvironmentVariable("SBA_SYNTH_PACK");
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); dir == null && d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "fixtures"))) dir = Path.Combine(d.FullName, "packs", "synth");
            if (dir == null || !File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no synth pack at {dir} (or set SBA_SYNTH_PACK)");
            return dir;
        }

        [OneTimeSetUp]
        public void Load()
        {
            string dir = SynthDir();
            var pack = PackReader.Load(dir);
            pack.LoadAllTiles();
            ground = new DemGround(pack);
        }

        [TestCase(0.0)]
        [TestCase(0.8)]
        public void RidesRidgeRun(double steer)
        {
            var r = new Rider(ground, null);
            r.surface.groomed = 1;
            r.reset(781, -400, 0); // trace_record.mjs's synth start on Ridge Run
            var inp = new Input();
            double z0 = r.z, maxGap = 0, t = 0;
            while (t < 6)
            {
                inp.steer = steer * Math.Sign(Math.Sin(Math.PI * t / 1.2));
                r.update(1.0 / 60, inp); t += 1.0 / 60;
                Assert.That(double.IsNaN(r.x + r.y + r.z + r.vx + r.vy + r.vz), Is.False, $"NaN at {t:F2} s");
                if (r.onGround) maxGap = Math.Max(maxGap, Math.Abs(r.z - ground.groundHeight(r.x, r.y)));
            }
            TestContext.WriteLine($"steer {steer}: {r.distance:F0} m in 6 s, down {z0 - r.z:F1} m, {r.speed:F1} m/s, crashed {r.crashed > 0}, worst gap to the snow {maxGap:E1} m");
            Assert.That(r.distance, Is.GreaterThan(20), "rode off down the hill");
            Assert.That(z0 - r.z, Is.GreaterThan(2), "went downhill");
            Assert.That(maxGap, Is.LessThan(1e-6), "on the snow while onGround");
        }
    }
}

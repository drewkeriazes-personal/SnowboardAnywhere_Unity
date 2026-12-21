using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// Port of the TS rock grip check (game/tools/rockgripcheck.mjs): the terrain draws rock on faces steeper than about
    /// 45 deg, on wind-scoured ridges and on talus aprons even where the pack's mask has none (RockCover over the exposure),
    /// and the rider must ride what is drawn. A 6 m scan 700 m round Vail's start finds the steepest face with no mask rock
    /// and an open gentle spot; the rider dropped on each for one frame reads the face as rock (surface rock, snow kind
    /// rock, less edge grip) and the gentle spot as snow with no rock at all. Needs packs/vail, so it runs on the PC
    /// (synth's slopes stay under 30 deg).
    /// </summary>
    public class RockGripCheckTests
    {
        const double ScanRadius = 700, ScanStep = 6;
        const double D2Deg = 57.2958;

        sealed class Spot
        {
            public double X, Y, Deg, Heading;

            public override string ToString() => $"({X:F0}, {Y:F0}) {Deg:F0} deg, heading {Heading * D2Deg:F0}";
        }

        sealed class Probe
        {
            public double Rock, Scree, SnowRock, Grip, Slope;
            public SnowKind Kind;

            public override string ToString() =>
                $"rock {Rock:F2} scree {Scree:F2} snow {Kind} (rock {SnowRock:F2}) grip x{Grip:F2} at {Slope:F0} deg";
        }

        static double SlopeDeg(double[] n) => Math.Acos(Math.Min(1, n[2])) * D2Deg;

        /// <summary>the downhill heading of a ground normal (radians, clockwise from north)</summary>
        static double Downhill(double[] n) => Math.Atan2(-n[0], -n[1]);

        [Test]
        public void VailFaceRidesAsRockAndOpenSlopeAsSnow()
        {
            var v = VailRide.Get(MogulShape.Default);
            double cx = v.Pack.Meta.StartX, cy = v.Pack.Meta.StartY;
            v.LoadAround(cx, cy, ScanRadius);
            var (face, gentle, maxDeg) = Scan(v, cx, cy);
            TestContext.WriteLine($"scan round ({cx:F0}, {cy:F0}) +-{ScanRadius} m, "
                + $"steepest open ground without mask rock {maxDeg:F0} deg");
            Assert.That(face, Is.Not.Null, "a steep face with no mask rock in the scan");
            Assert.That(gentle, Is.Not.Null, "a gentle open slope in the scan");

            var f = Drop(v, face);
            var g = Drop(v, gentle);
            TestContext.WriteLine($"face {face}: {f}");
            TestContext.WriteLine($"gentle {gentle}: {g}");
            Assert.Multiple(() =>
            {
                Assert.That(f.Rock + f.Scree > 0.5 && f.SnowRock > 0.5 && f.Kind == SnowKind.rock, "the steep face rides as rock: " + f);
                Assert.That(g.Rock == 0 && g.Scree == 0 && g.SnowRock == 0, "the gentle open slope rides as snow: " + g);
                Assert.That(f.Grip, Is.LessThan(g.Grip), "the rock face grips less than the snow");
            });
        }

        /// <summary>
        /// TS's scan, y rows then x: ground with no mask rock or scree (over 0.02) and little canopy (0.1); the steepest face
        /// over 52 deg whose four neighbours 2 m off are all 48 deg or more (so it is a face, not a spike), and the open
        /// spot of 12 to 25 deg nearest 18 deg below 3200 m
        /// </summary>
        static (Spot face, Spot gentle, double maxDeg) Scan(VailRide v, double cx, double cy)
        {
            var mask = v.Pack.Mask;
            var ground = v.Ground;
            var m = new double[4];
            var n = new double[3];
            Spot face = null, gentle = null;
            double maxDeg = 0;
            for (double y = cy - ScanRadius; y <= cy + ScanRadius; y += ScanStep)
                for (double x = cx - ScanRadius; x <= cx + ScanRadius; x += ScanStep)
                {
                    if (!mask.Has(x, y)) continue;
                    mask.Sample(x, y, m);
                    if (m[0] > 0.02 || m[1] > 0.02 || m[3] > 0.1) continue;
                    ground.groundNormal(x, y, n);
                    double deg = SlopeDeg(n);
                    maxDeg = Math.Max(maxDeg, deg);
                    if (deg > 52 && (face == null || deg > face.Deg) && IsFace(ground, x, y, out double faceHeading))
                        face = new Spot { X = x, Y = y, Deg = deg, Heading = faceHeading };
                    bool open = deg > 12 && deg < 25 && ground.height(x, y, 1) < 3200;
                    if (open && (gentle == null || Math.Abs(deg - 18) < Math.Abs(gentle.Deg - 18)))
                        gentle = new Spot { X = x, Y = y, Deg = deg, Heading = Downhill(n) };
                }
            return (face, gentle, maxDeg);
        }

        /// <summary>
        /// all four neighbours 2 m off at 48 deg or more; <paramref name="heading"/> is the downhill of the last one read
        /// (2 m south), as TS reads it from the normal buffer the neighbour loop left behind
        /// </summary>
        static bool IsFace(DemGround ground, double x, double y, out double heading)
        {
            var n = new double[3];
            bool face = true;
            foreach (var (dx, dy) in new[] { (2, 0), (-2, 0), (0, 2), (0, -2) })
                if (SlopeDeg(ground.groundNormal(x + dx, y + dy, n)) < 48) face = false;
            heading = Downhill(n);
            return face;
        }

        /// <summary>the rider dropped facing downhill and stepped one frame, idle: the surface and snow it read</summary>
        static Probe Drop(VailRide v, Spot sp)
        {
            var r = v.NewRider();
            v.SetDay(r, new SnowWorld().hour, SnowDay.mid);
            r.Reset(sp.X, sp.Y, sp.Heading);
            r.Update(1.0 / 60, new Input());
            var s = r.Surface;
            // the edge grip before the groomer bonus and the stance terms (Ride.cs gripBase)
            return new Probe
            {
                Rock = s.Rock, Scree = s.Scree, Kind = r.Snow.kind, SnowRock = r.Snow.rock, Grip = (1 - 0.5 * s.Rock) * r.Snow.grip,
                Slope = r.SlopeDeg,
            };
        }
    }
}

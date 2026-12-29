using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The park jumps as a terrain edit: the built shape (exact, flush with the hill, packed-snow sides), the edits' sum and
    /// tilt, a rider clearing each size at its clear speed onto the landing, casing and knuckling landing harder, and the
    /// test line laid down a run.
    /// </summary>
    public partial class JumpTests
    {
        static readonly JumpSize[] Sizes = { JumpSize.Small, JumpSize.Medium, JumpSize.Large };
        const double Hill = 15;

        static JumpShape Jump(JumpSize size, double hill = Hill) => JumpShape.Build(size, 0, 0, 0, hill);

        static ParkPlane On(JumpShape j, double hill = Hill)
        {
            var g = ParkPlane.Falling(hill);
            g.Edits = new TerrainEdits();
            g.Edits.Add(j);
            return g;
        }

        [Test]
        public void TheShapeIsExactAndEndsFlushWithTheHill([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            var spec = JumpSpec.For(size);
            double tanHill = Math.Tan(Hill * D);
            Assert.That(j, Is.Not.Null);
            for (double s = -5; s <= j.EndS + 5; s += 0.05)
                Assert.That(j.Profile(s, out _), Is.GreaterThanOrEqualTo(0), $"fill only at {s}");
            Assert.That(j.Profile(j.EndS - 1e-6, out _), Is.LessThan(1e-4), "the run-out meets the hill");
            Assert.That(j.Profile(j.LipS - 1e-6, out double lip) - tanHill * (j.LipS - 1e-6), Is.GreaterThan(0));
            Assert.That(Math.Atan(lip - tanHill) / D, Is.EqualTo(spec.LipDeg).Within(1e-6), "the lip leaves at its angle");
            j.Profile((j.LandingS + j.RunOutS) / 2, out double landing);
            Assert.That(Math.Atan(tanHill - landing) / D, Is.EqualTo(spec.LandingDeg).Within(1e-6), "the landing's angle");
            Assert.That(j.Profile(j.KnuckleS, out double crown), Is.GreaterThan(j.LipHeight / 2), "the landing stands up from the hill");
            Assert.That(Math.Atan(tanHill - crown) / D, Is.EqualTo(0).Within(1e-6), "level at its crown");
            Assert.That(j.KnuckleS - j.LipS, Is.EqualTo(spec.Table).Within(1e-9), "the table");
            Assert.That(j.LandingLength, Is.InRange(spec.MinLanding - 1e-9, spec.Landing + 1e-9));
            Assert.That(j.LipSpeedTo(j.LandingS), Is.LessThan(j.ClearSpeed), "the sweet spot is past the knuckle");
            TestContext.WriteLine($"{size}: lip {j.LipHeight:F2} m, deck {j.Profile(j.FloorS, out _):F2}, " +
                $"crown {j.Profile(j.KnuckleS, out _):F2}, landing {j.LandingLength:F1} m, " +
                $"{j.EndS:F0} m long, knuckle at {j.LipSpeedTo(j.LandingS):F1} m/s, sweet at {j.ClearSpeed:F1} m/s");
        }

        [Test]
        public void TheOffsetsSlopeIsItsGradient([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = JumpShape.Build(size, 10, -5, 0.6, Hill);
            var rng = new Random(7);
            const double e = 1e-5;
            int n = 0;
            while (n < 400)
            {
                double s = rng.NextDouble() * j.EndS, t = (rng.NextDouble() - 0.5) * (j.Spec.LandingWidth + 16);
                if (new[] { j.LipS, j.FloorS, j.KnuckleS, j.LandingS, j.RunOutS }.Any(k => Math.Abs(s - k) < 0.01)) continue; // creases
                double ux = Math.Sin(j.Heading), uy = Math.Cos(j.Heading), x = j.X + ux * s + uy * t, y = j.Y + uy * s - ux * t;
                double h = j.Offset(x, y, out double gx, out double gy);
                if (h < 0.01) continue; // the foot of a side wall
                double nx = (j.Offset(x + e, y, out _, out _) - j.Offset(x - e, y, out _, out _)) / (2 * e);
                double ny = (j.Offset(x, y + e, out _, out _) - j.Offset(x, y - e, out _, out _)) / (2 * e);
                Assert.That(gx, Is.EqualTo(nx).Within(1e-5), $"x slope at s {s:F2}, t {t:F2}");
                Assert.That(gy, Is.EqualTo(ny).Within(1e-5), $"y slope at s {s:F2}, t {t:F2}");
                n++;
            }
        }

        [Test]
        public void TheSidesRollOverAShoulderIntoPackedWallsAndNeverDigIn()
        {
            var j = Jump(JumpSize.Medium);
            var spec = j.Spec;
            double s = j.KnuckleS + 1, top = j.Profile(s, out _), r = JumpShape.DeckShoulder;
            double half = spec.LandingWidth / 2 + JumpShape.LandingFan * 1;
            double tan = Math.Tan(JumpShape.DeckSideDeg * D), roll = r * tan; // the shoulder's width across
            Assert.That(j.Offset(half - 0.5, s, out _, out _), Is.EqualTo(top).Within(1e-12), "the flat top, the deck's width");
            Assert.That(j.Offset(half + roll / 2, s, out double gx, out _), Is.EqualTo(top - roll * roll / 8 / r).Within(1e-12),
                "half way over the shoulder");
            Assert.That(gx, Is.EqualTo(-roll / 2 / r).Within(1e-12), "the shoulder steepens as it rolls");
            double d = roll + 1, wall = d * tan - r * tan * tan / 2;
            Assert.That(j.Offset(half + d, s, out gx, out _), Is.EqualTo(top - wall).Within(1e-12), "a metre down the wall");
            Assert.That(gx, Is.EqualTo(-tan).Within(1e-12), "the wall's slope across the line");
            Assert.That(j.Offset(-(half + d), s, out double gx2, out _), Is.EqualTo(top - wall).Within(1e-12));
            Assert.That(gx2, Is.EqualTo(tan).Within(1e-12));
            Assert.That(j.Offset(half + top / tan + r * tan / 2 + 0.01, s, out gx, out double gy), Is.EqualTo(0),
                "past the foot: the hill's own snow");
            Assert.That((gx, gy), Is.EqualTo((0.0, 0.0)));
        }

        [Test]
        public void TheKickerIsNarrowerAndSteeperSidedThanTheDeckAndLanding([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            var spec = j.Spec;
            Assert.That(spec.LandingWidth, Is.GreaterThan(spec.Width), "the landing is wider than the takeoff");
            double s = j.LipS - 0.5 * spec.Face, top = j.Profile(s, out _), kick = Math.Tan(JumpShape.KickerSideDeg * D);
            double r = JumpShape.KickerShoulder, d = r * kick + 0.3, x = spec.Width / 2 + d;
            Assert.That(j.Offset(x, s, out double gx, out _), Is.EqualTo(top - (d * kick - r * kick * kick / 2)).Within(1e-9),
                "the kicker's wall rises from its own width");
            Assert.That(gx, Is.EqualTo(-kick).Within(1e-9), "cut steep");
            double land = j.LandingS + 2, wide = spec.LandingWidth / 2 + JumpShape.LandingFan * (land - j.KnuckleS);
            Assert.That(j.Offset(wide - 0.1, land, out _, out _), Is.EqualTo(j.Profile(land, out _)).Within(1e-12),
                "the landing is flat across its width, fanned out past the knuckle");
            Assert.That(j.Offset(wide + 0.5, land, out _, out _), Is.LessThan(j.Profile(land, out _)), "and rolls off past it");
        }

        [Test]
        public void AHillTooFlatOrTooSteepGetsNoJump()
        {
            foreach (var size in Sizes)
            {
                double landing = JumpSpec.For(size).LandingDeg;
                Assert.That(Jump(size, 2), Is.Null, "2 deg: no kicker tall enough to stand a landing on");
                Assert.That(Jump(size, 8), Is.Not.Null, "8 deg: built up");
                Assert.That(Jump(size, landing - JumpProfile.SteepMargin - 0.5), Is.Not.Null, "steep, and still something to build");
                Assert.That(Jump(size, landing - 1), Is.Null, "as steep as the landing");
            }
            Assert.That(Jump(JumpSize.Small, double.NaN), Is.Null);
        }

        [Test]
        public void EditsSumOnlyInsideTheirBoxAndReadNaNAsOff()
        {
            var edits = new TerrainEdits();
            Assert.That(edits.At(0, 0, out double gx, out double gy), Is.EqualTo(0), "empty");
            var j = Jump(JumpSize.Small);
            edits.Add(j);
            Assert.That(edits.At(double.NaN, 5, out gx, out gy), Is.EqualTo(0));
            Assert.That((gx, gy), Is.EqualTo((0.0, 0.0)));
            Assert.That(edits.At(j.MaxX + 1, 5), Is.EqualTo(0), "outside the box");
            double s = j.LipS - 0.5;
            Assert.That(edits.At(0, s, out _, out gy), Is.EqualTo(j.Profile(s, out double slope)));
            Assert.That(gy, Is.EqualTo(slope), "the line runs north here");
            edits.Add(Jump(JumpSize.Small));
            Assert.That(edits.At(0, s), Is.EqualTo(2 * j.Profile(s, out _)).Within(1e-12), "two edits add");
        }

        [Test]
        public void TiltIsTheNormalOfTheEditedSurface()
        {
            var j = Jump(JumpSize.Medium);
            var g = On(j);
            double tanHill = Math.Tan(Hill * D);
            foreach (double s in new[] { -2, 3, j.LipS - 0.2, j.LipS + 0.2, j.FloorS + 1, j.KnuckleS + 1,
                (j.LandingS + j.RunOutS) / 2, j.EndS + 1 })
            {
                var n = g.groundNormal(0, s);
                j.Profile(s, out double slope);
                double gy = slope - tanHill, l = Geom2D.Length(gy, 1);
                Assert.That(n[0], Is.EqualTo(0).Within(1e-12));
                Assert.That(n[1], Is.EqualTo(-gy / l).Within(1e-12), $"at s {s}");
                Assert.That(n[2], Is.EqualTo(1 / l).Within(1e-12), $"at s {s}");
            }
        }

        /// <summary>
        /// A pack's ground: no edits and an empty set ride the same numbers, bit for bit (every trace's ground has none);
        /// a jump adds its offset to the height and tilts the natural normal by its slope. Needs packs/synth.
        /// </summary>
        [Test]
        public void APacksGroundAddsTheEditsAndTiltsItsNormal()
        {
            var pack = SnowboardAnywhere.Pack.PackReader.Load(Synth.Dir());
            pack.LoadAllTiles();
            var g = new DemGround(pack);
            double x0 = pack.Meta.StartX, y0 = pack.Meta.StartY;
            var j = JumpShape.Build(JumpSize.Medium, x0, y0, 0.3, Hill);
            var pts = Enumerable.Range(0, 60).Select(i =>
            {
                j.PointAt((i + 0.5) * 0.9 * j.EndS / 60, out double x, out double y); // short of the flush end
                double side = (i % 3 - 1) * 1.5; // the middle and either half of the top
                return (x: x + Math.Cos(j.Heading) * side, y: y - Math.Sin(j.Heading) * side);
            }).ToArray();
            var plain = pts.Select(p => (h: g.groundHeight(p.x, p.y), n: g.groundNormal(p.x, p.y))).ToArray();
            g.edits = new TerrainEdits();
            for (int i = 0; i < pts.Length; i++)
            {
                Assert.That(g.groundHeight(pts[i].x, pts[i].y), Is.EqualTo(plain[i].h), "an empty set");
                Assert.That(g.groundNormal(pts[i].x, pts[i].y), Is.EqualTo(plain[i].n), "an empty set");
            }
            g.edits.Add(j);
            int on = 0;
            for (int i = 0; i < pts.Length; i++)
            {
                double off = j.Offset(pts[i].x, pts[i].y, out _, out _);
                if (off > 0) on++;
                Assert.That(g.groundHeight(pts[i].x, pts[i].y), Is.EqualTo(plain[i].h + off).Within(1e-9));
                Assert.That(g.groundNormal(pts[i].x, pts[i].y), Is.EqualTo(g.edits.Tilt(pts[i].x, pts[i].y, (double[])plain[i].n.Clone())));
            }
            Assert.That(on, Is.EqualTo(pts.Length), "every point is on the jump");
        }

        /// <summary>a lane grooms the mask where it is weaker, leaves its other channels and stronger grooming, and costs no garbage</summary>
        [Test]
        public void APacksMaskIsGroomedInTheLanes()
        {
            var pack = SnowboardAnywhere.Pack.PackReader.Load(Synth.Dir());
            pack.LoadAllTiles();
            var g = new DemGround(pack);
            double[] was = new double[4], now = new double[4];
            bool Groomed(double x, double y) => g.maskSample(x, y, was)[2] > 0.5;
            // a run's edge, so its own grooming and bare snow both lie round the lane
            double x0 = pack.Mask.Meta.MinX, y0 = 0;
            int look = 0;
            while (look < 2000 && Groomed(x0 + look, y0) == Groomed(x0 + look + 1, y0)) look++;
            var j = JumpShape.Build(JumpSize.Medium, x0 + look, y0, 0.3, Hill);
            var edits = new TerrainEdits();
            edits.Add(j);
            int raised = 0, kept = 0;
            for (double s = -j.LaneLead - 60; s < j.EndS + 60; s += 1)
                for (double t = -60; t <= 60; t += 1)
                {
                    j.Point(s, t, out double x, out double y);
                    g.edits = null;
                    g.maskSample(x, y, was);
                    g.edits = edits;
                    Assert.That(g.maskSample(x, y, now), Is.SameAs(now));
                    double lane = edits.Groomed(x, y);
                    Assert.That(now[2], Is.EqualTo(Math.Max(was[2], lane)));
                    Assert.That(g.groomedAt(x, y), Is.EqualTo(now[2]), "the tree wells' own");
                    Assert.That((now[0], now[1], now[3]), Is.EqualTo((was[0], was[1], was[3])));
                    if (lane > was[2]) raised++; else if (was[2] > lane) kept++;
                }
            Assert.That(raised, Is.GreaterThan(100), "bare snow in the lane");
            Assert.That(kept, Is.GreaterThan(100), "the run beside it");

            j.PointAt(5, out double ox, out double oy);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) g.maskSample(ox, oy, now);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero, "read every step");
        }

        sealed class JumpRun
        {
            public double TakeoffS = double.NaN, LandS = double.NaN, LipSpeed = double.NaN, Shock;
            public LandingQuality? Quality;
            public bool Crashed;
        }

        /// <summary>ride from `from` m along the line at `v0` (m/s along it, groomed, no input but, with `soaks`, bent legs in the air) until the run-out ends</summary>
        static JumpRun Ride(JumpShape j, IGround g, double v0, double from = -10, bool soaks = false)
        {
            j.PointAt(from, out double x, out double y);
            var r = new Rider(g, null) { PressMode = PressMode.Off };
            r.Surface.Groomed = 1;
            r.Reset(x, y, j.Heading);
            r.Z = g.groundHeight(x, y);
            r.Vx = Math.Sin(j.Heading) * v0; r.Vy = Math.Cos(j.Heading) * v0;
            var n = g.groundNormal(x, y);
            r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            var run = new JumpRun();
            r.Landed += l => run.Quality ??= l.Quality;
            var inp = input();
            bool wasOn = true;
            for (double t = 0; t < 10; t += DT)
            {
                inp.Squat = soaks && !r.OnGround;
                r.Update(DT, inp);
                double s = (r.X - j.X) * Math.Sin(j.Heading) + (r.Y - j.Y) * Math.Cos(j.Heading);
                if (r.OnGround && s < j.LipS && double.IsNaN(run.TakeoffS)) run.LipSpeed = Geom2D.Length(r.Vx, r.Vy);
                if (wasOn && !r.OnGround && double.IsNaN(run.TakeoffS)) run.TakeoffS = s;
                if (!wasOn && r.OnGround && double.IsNaN(run.LandS)) { run.LandS = s; run.Shock = r.LandingShock; }
                run.Crashed |= r.Crashed > 0;
                wasOn = r.OnGround;
                if (s > j.EndS + 5) break;
            }
            return run;
        }

        /// <summary>the run-in speed that reaches the lip at `lip` m/s (friction and drag on the ramp found by riding it)</summary>
        static JumpRun RideAt(JumpShape j, IGround g, double lip, double from = -10, double within = 0.02, bool soaks = false)
        {
            double v0 = Math.Sqrt(lip * lip + 2 * 9.81 * j.LipHeight);
            JumpRun run = null;
            for (int i = 0; i < 8; i++)
            {
                run = Ride(j, g, v0, from, soaks);
                if (Math.Abs(run.LipSpeed - lip) < within * lip) break;
                v0 *= lip / run.LipSpeed;
            }
            return run;
        }

        [Test]
        public void ACleanRunClearsEachJumpOntoItsLanding([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            var run = RideAt(j, On(j), j.ClearSpeed);
            TestContext.WriteLine($"{size}: lip {run.LipSpeed:F2} m/s (clear {j.ClearSpeed:F2}), " +
                $"off at {run.TakeoffS:F2} (lip {j.LipS:F2}), " +
                $"down at {run.LandS:F2} (landing {j.LandingS:F2} to {j.RunOutS:F2}), shock {run.Shock:F2}, {run.Quality}");
            Assert.That(run.TakeoffS, Is.InRange(j.LipS - 0.5, j.LipS + 0.5), "leaves at the lip, not before");
            Assert.That(run.LandS, Is.InRange(j.LandingS, j.RunOutS), "down on the landing");
            Assert.That(run.Quality, Is.EqualTo(LandingQuality.Clean));
            Assert.That(run.Crashed, Is.False);
        }

        /// <summary>
        /// Short of the crown a rider comes down on the landing's back, and shorter still on the deck: both face him or lie
        /// flat, so far more of the fall goes into the snow than on the landing. A Small's lip sends him up only about 3 m/s
        /// and its deck is half a metre down, so the difference is small.
        /// </summary>
        [Test]
        public void ComingUpShortLandsHarderThanTheLanding([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            var g = On(j);
            double deck = j.KnuckleS - j.FloorS, onBack = j.KnuckleS - deck / 8, onDeck = j.FloorS + deck / 2;
            JumpRun clean = RideAt(j, g, j.ClearSpeed), back = RideAt(j, g, j.LipSpeedTo(onBack));
            JumpRun flat = RideAt(j, g, j.LipSpeedTo(onDeck));
            TestContext.WriteLine($"{size}: clean {clean.Shock:F2} at {clean.LandS:F1}, back {back.Shock:F2} at {back.LandS:F1}, " +
                $"deck {flat.Shock:F2} at {flat.LandS:F1} (deck {j.FloorS:F1} to {j.KnuckleS:F1}, landing from {j.LandingS:F1})");
            Assert.That(back.LandS, Is.InRange(j.FloorS, j.KnuckleS), "just short comes down on the landing's back");
            Assert.That(flat.LandS, Is.InRange(j.FloorS, j.KnuckleS), "short comes down on the deck");
            double margin = size == JumpSize.Small ? 0 : 0.2;
            Assert.That(back.Shock, Is.GreaterThan(clean.Shock + margin), "the back of the landing is a hard landing");
            Assert.That(flat.Shock, Is.GreaterThan(clean.Shock + margin), "the deck is a hard landing");
        }

        static readonly double[][] StraightRun = Enumerable.Range(0, 61).Select(i => new[] { 0.0, i * 10.0 }).ToArray();

        [Test]
        public void TheTestLineLaysSmallMediumLargeDownARun()
        {
            var g = ParkPlane.Falling(Hill);
            var jumps = JumpLine.Along(g, StraightRun, Sizes);
            Assert.That(jumps.Select(j => j.Size), Is.EqualTo(Sizes));
            Assert.That(jumps[0].Y, Is.EqualTo(JumpLine.FirstRunIn).Within(1e-9));
            for (int i = 1; i < jumps.Count; i++)
                Assert.That(jumps[i].Y, Is.EqualTo(jumps[i - 1].Y + jumps[i - 1].EndS + JumpLine.Gap).Within(1e-9), "a gap between jumps");
            foreach (var j in jumps)
            {
                Assert.That(j.HillDeg, Is.EqualTo(Hill).Within(1e-9));
                Assert.That(j.Heading, Is.EqualTo(0).Within(1e-12), "down the run");
            }
        }

        [Test]
        public void TheTestLineSkipsFlatSteepMogulsAndBends()
        {
            double t = Math.Tan(Hill * D);
            // flat for the first 200 m, then the hill
            var flatTop = new ParkPlane((x, y) => y < 200 ? -0.02 * y : -4 - t * (y - 200), (x, y) => (0, y < 200 ? -0.02 : -t));
            var first = JumpLine.Along(flatTop, StraightRun, JumpSize.Small)[0];
            Assert.That(first.Y, Is.GreaterThanOrEqualTo(200 - 1), "not on the flat");
            Assert.That(JumpLine.Along(ParkPlane.Falling(30), StraightRun, Sizes), Is.Empty, "too steep everywhere");

            var bumpy = ParkPlane.Falling(Hill);
            bumpy.Moguls = (x, y) => y > 50 && y < 250 ? 0.3 : 0;
            Assert.That(JumpLine.Along(bumpy, StraightRun, JumpSize.Small)[0].Y, Is.GreaterThanOrEqualTo(250), "not over the moguls");

            // 70 m north, then 30 deg east of it, still downhill: the first spot's jump would run across the bend
            double e = Math.Sin(30 * D), n = Math.Cos(30 * D);
            var bent = new List<double[]> { new[] { 0.0, 0 }, new[] { 0.0, 70 } };
            bent.AddRange(Enumerable.Range(1, 40).Select(i => new[] { e * i * 10, 70 + n * i * 10 }));
            var after = JumpLine.Along(ParkPlane.Falling(18), bent, JumpSize.Small)[0];
            Assert.That(after.Heading, Is.EqualTo(30 * D).Within(1e-9), "laid after the bend, along the new leg");
        }
    }
}

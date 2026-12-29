using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// A jump as two pieces of snow: the drop behind the lip, the deck and the landing's back, on every hill it can stand on;
    /// the flight over them; and the mesh vertices its creases take.
    /// </summary>
    public partial class JumpTests
    {
        /// <summary>every hill `size` stands on, a quarter of a degree apart</summary>
        static double[] Hills(JumpSize size) =>
            Enumerable.Range(0, 160).Select(i => i / 4.0).Where(h => Jump(size, h) != null).ToArray();

        [Test]
        public void OnEveryHillTheSnowOnlyFillsAndRunsUnbroken([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var hills = Hills(size);
            var spec = JumpSpec.For(size);
            TestContext.WriteLine($"{size}: {hills.First()} to {hills.Last()} deg");
            Assert.That(hills.First(), Is.LessThan(6), "gentle runs have parks too");
            Assert.That(hills.Length, Is.EqualTo((hills.Last() - hills.First()) * 4 + 1), "no hole in the range");
            foreach (double hill in hills)
            {
                var j = Jump(size, hill);
                double tanHill = Math.Tan(hill * D), before = 0;
                for (double s = 0.01; s < j.EndS; s += 0.01)
                {
                    double h = j.Profile(s, out double slope);
                    Assert.That(h, Is.GreaterThanOrEqualTo(-1e-9), $"{hill} deg at {s:F2}: under the hill's own snow");
                    Assert.That(Math.Abs(h - before), Is.LessThan(0.04), $"{hill} deg at {s:F2}: a step");
                    if (s > j.FloorS && s < j.KnuckleS)
                        Assert.That(Math.Atan(slope - tanHill) / D, Is.LessThan(spec.BackDeg + 0.01), $"{hill} deg: the back is no wall");
                    before = h;
                }
                Assert.That(before, Is.LessThan(0.01), $"{hill} deg: ends flush");
                Assert.That(j.LandingLength, Is.GreaterThanOrEqualTo(spec.MinLanding - 1e-9));
                double crown = Level(j, j.KnuckleS), lip = Level(j, j.LipS);
                Assert.That(crown, Is.LessThan(lip + 1e-6), $"{hill} deg: the landing never stands over the lip");
            }
        }

        /// <summary>the snow's height above the run-in's start, not above the hill under it</summary>
        static double Level(JumpShape j, double s) => j.Profile(s, out _) - Math.Tan(j.HillDeg * D) * s;

        [Test]
        public void TheSnowDropsBehindTheLipToADeckAndRisesToALandingOfItsOwn([Values(JumpSize.Medium, JumpSize.Large)] JumpSize size)
        {
            var j = Jump(size);
            double lip = j.LipHeight, deck = j.Profile(j.FloorS, out _), crown = j.Profile(j.KnuckleS, out _);
            Assert.That(lip - deck, Is.EqualTo(j.Spec.Drop).Within(0.2), "the drop");
            Assert.That(lip - j.Profile(j.LipS + 1, out _), Is.GreaterThan(1), "steep behind the lip, not sloped away");
            Assert.That(crown, Is.GreaterThan(deck + 2), "the landing is the big piece");
            Assert.That(Level(j, j.LipS) - Level(j, j.KnuckleS), Is.GreaterThan(j.Spec.Step - 0.01), "its crown is under the lip");
            double low = Enumerable.Range(0, 200).Min(i => Level(j, j.FloorS + (j.KnuckleS - j.FloorS) * i / 200));
            Assert.That(Level(j, j.KnuckleS) - low, Is.GreaterThan(0.3), "with a hollow between the two");
        }

        [Test]
        public void ADropPastTheLipsHeightIsAnOpenGapDownToTheHill([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var spec = JumpSpec.For(size);
            spec.Drop = double.PositiveInfinity;
            var j = JumpShape.Build(size, spec, 0, 0, 0, Hill);
            Assert.That(j.Profile(j.FloorS + 0.01, out _), Is.InRange(-1e-9, 0.02), "the hill behind the takeoff");
            for (double s = 0; s <= j.EndS; s += 0.05) Assert.That(j.Profile(s, out _), Is.GreaterThanOrEqualTo(-1e-9), $"at {s:F2}");
            Assert.That(j.ClearSpeed, Is.EqualTo(Jump(size).ClearSpeed).Within(0.01), "the same speed clears it");
        }

        [TestCase(JumpSize.Large, 12.0)]
        [TestCase(JumpSize.Large, 10.9)]
        [TestCase(JumpSize.Large, 4.0)]
        [TestCase(JumpSize.Small, 7.5)]
        [TestCase(JumpSize.Small, 7.3)]
        public void BreckenridgesGentleHillsTakeTheirJumps(JumpSize size, double hill) => Assert.That(Jump(size, hill), Is.Not.Null);

        [Test]
        public void TheClearSpeedFliesOverTheDeckAndTheCrown([ValueSource(nameof(Sizes))] JumpSize size)
        {
            foreach (double hill in Hills(size))
            {
                var j = Jump(size, hill);
                double v = j.ClearSpeed * j.Spec.LipBoost, up = Math.Tan(j.Spec.LipDeg * D);
                for (double s = j.LipS + 0.5; s < j.LandingS; s += 0.1)
                {
                    double d = s - j.LipS, z = Level(j, j.LipS) + d * up - 9.81 * d * d / (2 * v * v);
                    Assert.That(z, Is.GreaterThan(Level(j, s)), $"{hill} deg at {s:F1}");
                }
            }
        }

        /// <summary>
        /// the sign's speed is worth trusting on any hill: the ride, which flies a little under the ideal arc, clears the roll
        /// too, and the arc itself comes down before the run-out
        /// </summary>
        [Test]
        public void TheClearSpeedLandsOnTheLandingOnEveryHill([ValueSource(nameof(Sizes))] JumpSize size)
        {
            foreach (double hill in Hills(size).Where(h => h * 2 % 1 == 0))
            {
                // as a line lays it, for the speed the hill gives
                if (!(JumpLine.At(ParkPlane.Falling(hill), 0, 0, 0, size, out _) is JumpShape j)) continue;
                Assert.That(j.ClearSpeed, Is.LessThan(j.LipSpeedTo(j.RunOutS)), $"{hill} deg: aimed past the landing");
                // from the run-in's start: on a steep hill a longer way in is faster than the lip wants
                var run = RideAt(j, On(j, hill), j.ClearSpeed, 0, 0.005);
                TestContext.WriteLine($"{size} on {hill} deg: lip {run.LipSpeed:F2} m/s (clear {j.ClearSpeed:F2}), " +
                    $"down {run.LandS - j.LandingS:F2} m into a {j.LandingLength:F1} m landing, {run.Quality}");
                Assert.That(run.LipSpeed, Is.EqualTo(j.ClearSpeed).Within(0.01 * j.ClearSpeed), $"{hill} deg: at the sign's speed");
                Assert.That(run.LandS, Is.InRange(j.LandingS, j.RunOutS), $"{hill} deg");
                // the packs' steepest park jump stands on 22 deg; past 25 the landing, 34 deg at most, no longer softens the drop
                Assert.That(run.Quality, hill <= 25 ? Is.EqualTo(LandingQuality.Clean) : Is.Not.Null, $"{hill} deg");
            }
        }

        /// <summary>an even hill's sign stays what it was: the uneven ground's terms and the cap both come to nothing there</summary>
        [Test]
        public void AnEvenHillsSpeedIsTheSweetSpotOrWhatClearsTheRoll([ValueSource(nameof(Sizes))] JumpSize size)
        {
            foreach (double hill in Hills(size))
            {
                var j = Jump(size, hill);
                Assert.That(j.ClearSpeed, Is.EqualTo(Sign(j)).Within(1e-9), $"{hill} deg");
                // at the very end of the range the grade read back off the ground can round past it
                if (!(JumpLine.At(ParkPlane.Falling(hill), 3, 7, 0, size, out _) is JumpShape laid)) continue;
                // a short landing's band is narrow, and the sign keeps to its middle
                Assert.That(laid.ClearSpeed, Is.LessThanOrEqualTo(Sign(laid) + 1e-6), $"{hill} deg, on the ground");
                Assert.That(laid.ClearSpeed, Is.InRange(laid.LipSpeedTo(laid.LandingS), laid.LipSpeedTo(laid.RunOutS)),
                    $"{hill} deg, on the ground");
            }

            static double Sign(JumpShape j)
            {
                double want = j.LipSpeedTo(j.LandingS + Math.Max(j.LandingLength / 3, 1.5));
                for (int i = 0; i <= 20; i++)
                    want = Math.Max(want, j.LipSpeedTo(j.KnuckleS + (j.LandingS - j.KnuckleS) * i / 20, 0.025 * (j.LandingS - j.LipS)));
                return want;
            }
        }

        /// <summary>the ground's bumps: how high and how far down the jump, both shares of its length, each a few metres wide</summary>
        static readonly double[][] Bumps =
        {
            new[] { -0.03, 0.7 }, new[] { 0.015, 0.7 }, new[] { -0.01, 0.25, 0.003, 0.7 },
            new[] { 0.02, 0.2 }, new[] { 0.02, 0.45, -0.02, 0.8 },
        };

        /// <summary>the sign gives the speed for the ground the jump stands on, not for an even hill</summary>
        [Test]
        public void TheClearSpeedLandsOnTheLandingOnUnevenGround([ValueSource(nameof(Sizes))] JumpSize size,
            [ValueSource(nameof(Bumps))] double[] bumps, [Values(6, 10, 15)] double hill)
        {
            double length = Jump(size, hill).EndS, wide = length / 6, tan = Math.Tan(hill * D);
            double Rise(double y, out double slope)
            {
                double z = slope = 0;
                for (int i = 0; i < bumps.Length; i += 2)
                {
                    double u = (y - bumps[i + 1] * length) / wide, h = bumps[i] * length * Math.Exp(-u * u);
                    z += h; slope -= 2 * u / wide * h;
                }
                return z;
            }
            var g = new ParkPlane((x, y) => Rise(y, out _) - tan * y, (x, y) => { Rise(y, out double s); return (0, s - tan); });
            var j = JumpLine.At(g, 0, 0, 0, size, out _);
            g.Edits = new TerrainEdits();
            g.Edits.Add(j);
            // a metre's hump under a Large's lip on a gentle hill lifts it that much further over its landing: a wobble,
            // with his legs bent for it
            bool humped = size == JumpSize.Large && bumps[0] == 0.02 && bumps.Length == 2;
            var run = RideAt(j, g, j.ClearSpeed, 0, 0.0002, humped);
            TestContext.WriteLine($"{size} on {j.HillDeg:F1} deg: {j.ClearSpeed:F2} m/s " +
                $"({Jump(size, j.HillDeg).ClearSpeed:F2} on an even hill), down {run.LandS - j.LandingS:F2} m into a {j.LandingLength:F1} m landing, {run.Quality}");
            Assert.That(run.LandS, Is.InRange(j.LandingS, j.RunOutS));
            Assert.That(run.Quality, humped ? Is.Not.EqualTo(LandingQuality.Crash) : Is.EqualTo(LandingQuality.Clean));
        }

        [Test]
        public void GroundNoSpeedClearsGetsNoJump()
        {
            // even from end to end, with a wall between the lip and the landing's foot
            var g = new ParkPlane((x, y) => -Math.Tan(Hill * D) * y + (y > 15 && y < 25 ? 60 : 0), (x, y) => (0, -Math.Tan(Hill * D)));
            Assert.That(JumpLine.At(g, 0, 0, 0, JumpSize.Medium, out _), Is.Null);
        }

        [Test]
        public void ASlightlyCrookedLineStillLandsClean([ValueSource(nameof(Sizes))] JumpSize size, [Values(-5, 5)] double angle)
        {
            var j = Jump(size);
            var f = Fly(j, Approach(j), angle: angle * D);
            TestContext.WriteLine($"{size} at {angle} deg: down at {f.LandS:F1} (landing {j.LandingS:F1} to {j.RunOutS:F1}), {f.Quality}");
            Assert.That(f.LandS, Is.InRange(j.LandingS, j.RunOutS));
            Assert.That(Math.Abs(f.LandT), Is.LessThan(j.Spec.LandingWidth / 2), "on its flat top, not down a side");
            Assert.That(f.Quality, Is.EqualTo(LandingQuality.Clean));
        }

        [Test]
        public void TheTakeoffsBackIsNoLip([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            double mid = (j.LipS + j.FloorS) / 2;
            Assert.That(j.BoostFrom(0, mid, 0, j.LipS - 0.1), Is.EqualTo(1), "up it from below");
            Assert.That(j.BoostFrom(0, mid, 0, mid), Is.EqualTo(1), "a pop on it");
            Assert.That(j.BoostFrom(0, j.LipS - 0.05, 0, j.LipS + 0.05), Is.EqualTo(j.Spec.LipBoost).Within(0.01), "over the lip");
        }

        /// <summary>too slow to leave the lip: he stalls on the edge and slides down one side, on the energy he came with</summary>
        [Test]
        public void ARiderWhoCrawlsOverTheLipGainsNothing([ValueSource(nameof(Sizes))] JumpSize size, [Values(0.5, 1.5)] double speed)
        {
            var j = Jump(size);
            var g = On(j);
            var r = new Rider(g, null) { PressMode = PressMode.Off, FallLine = 0 };
            r.Surface.Groomed = 1;
            r.Reset(0, j.LipS - 0.03, 0);
            r.Z = g.groundHeight(0, j.LipS - 0.03);
            r.Vy = speed; r.Vz = speed * Math.Tan(j.Spec.LipDeg * D);
            double Energy() => Geom2D.Length(r.Vx, r.Vy, r.Vz) * Geom2D.Length(r.Vx, r.Vy, r.Vz) / 2 + Tuning.G * r.Z;
            double start = Energy() * j.Spec.LipBoost * j.Spec.LipBoost + 0.5;
            var idle = new Input();
            for (int i = 0; i < 600; i++)
            {
                r.Update(DT, idle);
                Assert.That(double.IsNaN(r.Z + r.Vx + r.Vy), Is.False);
                Assert.That(Energy(), Is.LessThan(start));
            }
            Assert.That(Math.Abs(r.Y - j.LipS), Is.GreaterThan(0.5), "off the edge, one way or the other");
        }

        // ---- the mesh

        [Test]
        public void VerticesBesideACreaseMoveOntoItWithoutAGap(
            [ValueSource(nameof(Sizes))] JumpSize size, [Values(0.25, 0.5, 1)] double res, [Values(0, 0.4, 0.785)] double heading)
        {
            var j = JumpShape.Build(size, 3, 7, heading, Hill);
            var onLip = new System.Collections.Generic.HashSet<(int, int)>();
            for (int a = (int)(j.MinX / res); a <= j.MaxX / res; a++)
                for (int b = (int)(j.MinY / res); b <= j.MaxY / res; b++)
                {
                    double x = a * res, y = b * res;
                    bool moved = j.Snap(res, ref x, ref y);
                    Assert.That(Geom2D.Length(x - a * res, y - b * res), Is.LessThan(1.01 * res), "never past the next vertex");
                    if (!moved) Assert.That((x, y), Is.EqualTo((a * res, b * res)));
                    j.Local(x, y, out double s, out double t);
                    if (Math.Abs(s - j.LipS) < 1e-6 && Math.Abs(t) <= j.Spec.Width / 2 + 1e-6) onLip.Add((a, b));
                }
            // each one meets the next along a grid line, so the mesh has an edge between them whichever way its quads are cut
            Assert.That(onLip.Count, Is.GreaterThan(j.Spec.Width / res * 0.7));
            var seen = new System.Collections.Generic.HashSet<(int, int)>();
            var next = new System.Collections.Generic.Stack<(int, int)>();
            next.Push(onLip.First());
            while (next.Count > 0)
            {
                var (a, b) = next.Pop();
                if (!onLip.Contains((a, b)) || !seen.Add((a, b))) continue;
                next.Push((a + 1, b)); next.Push((a - 1, b)); next.Push((a, b + 1)); next.Push((a, b - 1));
            }
            Assert.That(seen.Count, Is.EqualTo(onLip.Count), "one unbroken chain across the lip");
        }

        [Test]
        public void ACoarseGridKeepsItsVertices()
        {
            var j = Jump(JumpSize.Large);
            double x = 0.5, y = j.LipS + 0.2;
            Assert.That(j.Snap(4, ref x, ref y), Is.False);
            Assert.That((x, y), Is.EqualTo((0.5, j.LipS + 0.2)));
        }

        [Test]
        public void OnlyABoxOverTheSnowMeetsIt()
        {
            var j = JumpShape.Build(JumpSize.Large, 0, 0, Math.PI / 4, Hill);
            j.PointAt(j.KnuckleS, out double x, out double y);
            Assert.That(j.Meets(x - 1, y - 1, x + 1, y + 1), Is.True);
            Assert.That(j.Meets(j.MinX + 0.5, j.MaxY - 4, j.MinX + 3, j.MaxY - 0.5), Is.False, "a corner of its box, beside the snow");
            Assert.That(j.Meets(j.MaxX + 1, y, j.MaxX + 9, y + 8), Is.False);
        }
    }
}

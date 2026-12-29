using System;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A jump fitted to the speed its line brings, and what knees and a long drop do off its lip.</summary>
    public partial class JumpTests
    {
        static JumpShape Laid(JumpSize size, double hill, JumpShape above = null, double y = 0, double room = double.PositiveInfinity) =>
            JumpLine.At(ParkPlane.Falling(hill), 0, y, 0, size, out _, above, room);

        [Test]
        public void AFasterRunInGetsAFlatterLipAndALandingFurtherDown([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var first = Laid(size, 14);
            var second = Laid(size, 14, first, first.EndS + 60);
            Assert.That(second.FlowSpeed, Is.GreaterThan(first.FlowSpeed + 1), "he comes off the first faster than from a stand");
            Assert.That(second.Spec.LipDeg, Is.LessThan(first.Spec.LipDeg));
            Assert.That(second.LipSpeedTo(second.RunOutS), Is.GreaterThan(first.LipSpeedTo(first.RunOutS) + 1));
            foreach (var j in new[] { first, second })
                Assert.That(j.FlowSpeed, Is.InRange(j.LipSpeedTo(j.LandingS), j.LipSpeedTo(j.RunOutS)), "pointed, he is on the landing");
        }

        [Test]
        public void AJumpTooFarAboveCountsForNothing()
        {
            var above = Laid(JumpSize.Medium, 14);
            double alone = Laid(JumpSize.Medium, 14, null, above.EndS + JumpShape.MaxJoin + 5).FlowSpeed;
            Assert.That(Laid(JumpSize.Medium, 14, above, above.EndS + JumpShape.MaxJoin + 5).FlowSpeed, Is.EqualTo(alone).Within(1e-6));
            Assert.That(Laid(JumpSize.Medium, 14, above, above.EndS + JumpShape.MaxJoin - 5).FlowSpeed, Is.GreaterThan(alone + 1));
        }

        /// <summary>two rollers on the way from the drop-in, natural ground: what he pumps there is in what the jump is built for</summary>
        [Test]
        public void ARunInWithRollersIsBuiltForThePumpHeGetsThere()
        {
            const double hill = 12;
            var rollers = new RollerShape(0, -34, 0, count: 2, height: 0.8);
            double fall = Math.Tan(hill * Plane.D);
            var g = new ParkPlane((x, y) => -fall * y + rollers.Offset(x, y, out _, out _),
                (x, y) => { rollers.Offset(x, y, out double gx, out double gy); return (gx, gy - fall); });
            var j = JumpLine.At(g, 0, 0, 0, JumpSize.Small, out _);
            g.Edits = new TerrainEdits();
            g.Edits.Add(j);
            double Lip(PumpTune tune, bool timed)
            {
                var pilot = new PumpPilot();
                var r = new Rider(g, null) { PressMode = PressMode.Off, FallLine = 0, PumpTune = tune };
                r.Surface.Groomed = 1;
                r.Reset(0, -JumpLine.DropIn(JumpSize.Small), 0);
                r.Z = g.groundHeight(r.X, r.Y);
                double lip = double.NaN;
                for (int i = 0; i < 40 * 120 && r.OnGround; i++)
                {
                    lip = r.Speed;
                    r.Update(Tuning.Step, new Input { Squat = timed && r.Y < 0 && pilot.Squat(r, Tuning.Step) });
                }
                Assert.That(r.Y, Is.GreaterThan(j.LipS - 0.5), "off the lip");
                return lip;
            }
            double none = Lip(PumpTune.Off, false), own = Lip(PumpTune.Real, false), timed = Lip(PumpTune.Real, true);
            TestContext.WriteLine($"at the lip: no pump {none:F2}, his own {own:F2} (built for {j.FlowSpeed:F2}), "
                + $"timed {timed:F2} (says {j.TimedSpeed:F2})");
            Assert.That(own, Is.GreaterThan(none + 0.02));
            Assert.That(j.TimedSpeed, Is.GreaterThan(j.FlowSpeed));
            Assert.That(own, Is.EqualTo(j.FlowSpeed).Within(0.04 * own));
            Assert.That(timed, Is.EqualTo(j.TimedSpeed).Within(0.05 * timed));
            foreach (double v in new[] { none, own, timed })
                Assert.That(v, Is.InRange(j.LipSpeedTo(j.LandingS), j.LipSpeedTo(j.RunOutS)), "all three land");
        }

        [Test]
        public void AJumpKeepsToItsRoom()
        {
            var above = Laid(JumpSize.Small, 18);
            double y = above.EndS + 10, free = Laid(JumpSize.Small, 18, above, y).EndS;
            Assert.That(free, Is.GreaterThan(26), "the case bites");
            Assert.That(Laid(JumpSize.Small, 18, above, y, 25).EndS, Is.LessThanOrEqualTo(25));
            Assert.That(Laid(JumpSize.Small, 18, above, y, 1), Is.Not.Null, "with no room at all it still stands");
        }

        /// <summary>a lip lower than the drop behind it leaves a gap down to the hill, whose height rounds to just under 0</summary>
        [Test]
        public void ALowLargesOpenGapHasABox()
        {
            for (double hill = 8; hill <= 20; hill += 0.25)
                for (double lip = 12; lip <= 32; lip += 0.8)
                {
                    var spec = JumpSpec.For(JumpSize.Large);
                    spec.Table = 14; spec.LandingDeg = 26; spec.Landing = spec.MinLanding = 20; spec.LipDeg = lip;
                    if (!(JumpShape.Build(JumpSize.Large, spec, 0, 0, 0, hill) is JumpShape j)) continue;
                    Assert.That(double.IsFinite(j.MinX) && double.IsFinite(j.MaxY), $"{hill} deg, lip {lip}");
                }
        }

        [Test]
        public void SoftKneesTakeAirOutInRealisticOnly([ValueSource(nameof(Sizes))] JumpSize size)
        {
            var j = Jump(size);
            double v = Approach(j) * 1.1;
            Flight At(JumpMode mode, bool squat, bool charge = false) =>
                Fly(j, v, (r, s) => new Input { Squat = squat && s > j.LipS - 4, JumpHeld = charge && s > j.LipS - 4 }, mode);
            Flight stiff = At(JumpMode.Real, false), soft = At(JumpMode.Real, true);
            TestContext.WriteLine($"{size}: {stiff.LandS - j.LipS:F1} m stiff, {soft.LandS - j.LipS:F1} m soft");
            Assert.That(soft.LandS, Is.LessThan(stiff.LandS - 0.5));
            Assert.That(soft.LandS, Is.GreaterThan(j.LipS + j.Spec.Table / 2), "he still flies");
            Assert.That(At(JumpMode.Real, true, true).LandS, Is.GreaterThanOrEqualTo(stiff.LandS - 0.3),
                "with a jump charging they are a spring");
            Assert.That(At(JumpMode.Arcade, true).LandS, Is.EqualTo(At(JumpMode.Arcade, false).LandS).Within(0.3), "Arcade: as ever");
        }

        [Test]
        public void ADropFarPastTheLandingCostsOffAKickerInRealisticOnly()
        {
            var j = Jump(JumpSize.Medium);
            double v = Approach(j);
            // his legs bent in the air, so only the kicker's own limits count
            Flight At(double by, JumpMode mode, bool soaks = true) =>
                Fly(j, v * by, (r, s) => new Input { Squat = soaks && !r.OnGround }, mode);
            Assert.That(At(1, JumpMode.Real).Quality, Is.EqualTo(LandingQuality.Clean));
            Flight over = At(1.35, JumpMode.Real), far = At(1.7, JumpMode.Real);
            TestContext.WriteLine($"{over.LandS:F1} {over.Quality}, {far.LandS:F1} {far.Quality} (ends {j.EndS:F1})");
            Assert.That(over.LandS, Is.GreaterThan(j.EndS));
            Assert.That(over.Quality, Is.EqualTo(LandingQuality.Sketchy));
            Assert.That(far.Quality, Is.EqualTo(LandingQuality.Crash));
            Assert.That(At(1.35, JumpMode.Real, false).Quality, Is.EqualTo(LandingQuality.Crash), "on straight legs it is a fall");
            Assert.That(At(1.35, JumpMode.Arcade).Quality, Is.EqualTo(LandingQuality.Clean), "Arcade: as ever");
        }

        /// <summary>the drop's cost is a kicker's: a cliff, a roller or a rail asks only for his legs</summary>
        [Test]
        public void ANaturalDropAsHardIsStillCleanSoaked([Values] bool soaks)
        {
            // up a natural roller and 9 m down onto the flat: 13 m/s into the snow
            var g = new ParkPlane((x, y) => y < 20 ? 0.27 * y : -3, (x, y) => (0, y < 20 ? 0.27 : 0));
            var r = new Rider(g, null) { PressMode = PressMode.Off, FallLine = 0 };
            r.Reset(0, 0, 0); r.Vy = 14;
            LandingQuality? quality = null;
            r.Landed += l => quality ??= l.Quality;
            for (int i = 0; i < 600 && quality == null; i++) r.Update(Tuning.Step, new Input { Squat = soaks && !r.OnGround });
            Assert.That(quality, Is.EqualTo(soaks ? LandingQuality.Clean : LandingQuality.Crash));
        }
    }
}

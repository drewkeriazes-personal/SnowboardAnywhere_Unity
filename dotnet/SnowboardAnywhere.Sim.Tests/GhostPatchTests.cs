using System;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// A Challenge ghost's path as it lies and as it rides: each trail's cone, each path's feel, Ice's banks, and that it is
    /// the same at a moment whether it grew there step by step or was laid at once.
    /// </summary>
    public class GhostPatchTests
    {
        static readonly GhostAbility[] Abilities = { GhostAbility.Melt, GhostAbility.Freeze, GhostAbility.Boost };
        const int At12 = 1440;

        static GhostLine LineAt(GhostAbility ability, GhostSample[] ghost, int steps, GhostLine line = null)
        {
            line ??= new GhostLine(ability, GhostLine.BlessedWidth);
            double t = steps * Tuning.Step;
            line.Show(ghost, t, GhostSample.At(ghost, t));
            return line;
        }

        static double Full(GhostAbility a) =>
            a == GhostAbility.Melt ? GhostLine.BurnWidth : a == GhostAbility.Freeze ? GhostLine.IceWidth : GhostLine.BlessedWidth;

        [TestCaseSource(nameof(Abilities))]
        public void EveryTrailIsACone(GhostAbility ability)
        {
            var line = LineAt(ability, GhostRuns.Winding(6, 20), At12);
            var half = line.HalfWidths;
            Assert.That(half.Count, Is.GreaterThan(20));
            Assert.AreEqual(GhostLine.ConeTip / 2, half[half.Count - 1], 1e-6, "narrow at the board");
            for (int i = 0; i < half.Count; i++)
            {
                double age = line.Time - line.Points[i].t;
                if (age >= GhostLine.ConeAge) Assert.AreEqual(Full(ability) / 2, half[i], 1e-6, $"full width {age:F2} s back");
                if (i > 0) Assert.That(half[i], Is.LessThanOrEqualTo(half[i - 1] + 1e-9), "widening with age");
            }
        }

        /// <summary>a point of the trail 2 s old or more, away from its ends, and the unit across it</summary>
        static (double x, double y, double t, double ux, double uy, double half) Settled(GhostLine line)
        {
            var p = line.Points;
            int i = p.Count - 3;
            while (line.Time - p[i].t < 2) i--;
            double dx = p[i + 1].x - p[i - 1].x, dy = p[i + 1].y - p[i - 1].y, l = Math.Sqrt(dx * dx + dy * dy);
            return (p[i].x, p[i].y, p[i].t, -dy / l, dx / l, line.HalfWidths[i]);
        }

        [TestCaseSource(nameof(Abilities))]
        public void EachPathHasItsFeel(GhostAbility ability)
        {
            var ghost = GhostRuns.Winding(6, 20);
            var line = LineAt(ability, ghost, At12);
            var p = Settled(line);
            var patch = new GhostPatch(ability, ghost) { Steps = At12 };
            var snow = new SnowState();
            var surface = new SurfaceInfo();
            patch.Apply(p.x, p.y, snow, surface);
            var feel = ability == GhostAbility.Melt ? GhostPatch.Scorched
                : ability == GhostAbility.Freeze ? GhostPatch.Glazed : GhostPatch.Blessed;
            var want = new SnowState();
            // Heavenly's push fades with its trail
            feel.BlendInto(want, ability == GhostAbility.Boost ? 1 - (line.Time - p.t) / GhostLine.Window : 1);
            Assert.AreEqual(want.grip, snow.grip, 1e-9, "grip");
            Assert.AreEqual(want.drag0, snow.drag0, 1e-9, "base drag");
            Assert.AreEqual(want.skidScrub, snow.skidScrub, 1e-9, "skid scrub");
            Assert.AreEqual(ability == GhostAbility.Melt ? 0.6 : 0, surface.Rock, 1e-9, "scrapes like rock");

            var away = new SnowState();
            patch.Apply(p.x + p.ux * 30, p.y + p.uy * 30, away, new SurfaceInfo());
            Assert.AreEqual(new SnowState().grip, away.grip, 0, "off the path, the snow's own");
            var before = new SnowState();
            new GhostPatch(ability, ghost).Apply(ghost[0].x, ghost[0].y, before, new SurfaceInfo());
            Assert.AreEqual(new SnowState().grip, before.grip, 0, "none as the run starts");
        }

        [Test]
        public void TheFeelsAreWhatTheirNamesSay()
        {
            var plain = new SnowState();
            Assert.That(GhostPatch.Glazed.Grip, Is.LessThan(plain.grip), "ice grips less");
            Assert.That(GhostPatch.Glazed.Drag0, Is.LessThan(plain.drag0), "and runs faster");
            Assert.That(GhostPatch.Scorched.Drag0, Is.GreaterThan(plain.drag0 * 10), "bare ground drags");
            Assert.That(GhostPatch.Blessed.Drag0, Is.LessThan(0), "Heavenly pushes");
        }

        [Test]
        public void IceBuildsBanksEitherSide()
        {
            var ghost = GhostRuns.Winding(6, 20);
            var p = Settled(LineAt(GhostAbility.Freeze, ghost, At12));
            var patch = new GhostPatch(GhostAbility.Freeze, ghost) { Steps = At12 };
            double crest = p.half + GhostPatch.BankWidth * GhostPatch.BankCrest, past = p.half + GhostPatch.BankWidth + 0.3;
            Assert.AreEqual(0, patch.Bank(p.x, p.y), 0, "none on the path");
            foreach (int side in new[] { -1, 1 })
            {
                Assert.AreEqual(GhostPatch.BankHeight, patch.Bank(p.x + side * p.ux * crest, p.y + side * p.uy * crest), 0.02,
                    $"side {side}: its crest");
                Assert.AreEqual(0, patch.Bank(p.x + side * p.ux * past, p.y + side * p.uy * past), 0, $"side {side}: past its foot");
            }
            Assert.AreEqual(0.5, GhostPatch.BankHeight, "half a metre high");
            Assert.AreEqual(2.6, GhostPatch.BankWidth, "2.6 m wide");
            Assert.AreEqual(0, GhostPatch.Profile(1, 0), "none where the ghost just passed: they build behind it");
            var fire = new GhostPatch(GhostAbility.Melt, ghost) { Steps = At12 };
            Assert.AreEqual(0, fire.Bank(p.x + p.ux * crest, p.y + p.uy * crest), 0, "Fire builds none");
        }

        /// <summary>how far (x, y) is out of the path: negative inside it (m)</summary>
        static double OutOf(GhostLine line, double x, double y)
        {
            var p = line.Points;
            double best = double.PositiveInfinity;
            for (int i = 1; i < p.Count; i++)
            {
                double dx = p[i].x - p[i - 1].x, dy = p[i].y - p[i - 1].y, l2 = dx * dx + dy * dy;
                double t = l2 > 1e-9 ? Math.Max(0, Math.Min(1, ((x - p[i - 1].x) * dx + (y - p[i - 1].y) * dy) / l2)) : 0;
                double cx = p[i - 1].x + dx * t - x, cy = p[i - 1].y + dy * t - y;
                double h = line.HalfWidths[i - 1] + (line.HalfWidths[i] - line.HalfWidths[i - 1]) * t;
                best = Math.Min(best, Math.Sqrt(cx * cx + cy * cy) - h);
            }
            return best;
        }

        /// <summary>
        /// the bank the board rides is never inside the run and never steps (a step is a wall it climbs in one frame and
        /// leaves as a kicker): across the straight legs and round a hairpin, where each bank meets the other leg's path,
        /// it is 0 everywhere inside the path and samples 0.1 m apart differ by at most the bank's own slope
        /// </summary>
        [Test]
        public void BankStaysOutOfTheRunAndNeverSteps()
        {
            var ghost = GhostRuns.Hairpin();
            int end = (int)Math.Round(ghost[ghost.Length - 1].t / Tuning.Step);
            var patch = new GhostPatch(GhostAbility.Freeze, ghost) { Steps = end };
            var line = LineAt(GhostAbility.Freeze, ghost, end);
            double worst = 0, top = 0, inside = 0;
            int insideSamples = 0;
            for (double y = -32; y <= -5; y += 0.5)
            {
                double prev = patch.Bank(-6, y);
                for (double x = -5.9; x <= 11; x += 0.1)
                {
                    double h = patch.Bank(x, y);
                    worst = Math.Max(worst, Math.Abs(h - prev));
                    top = Math.Max(top, h);
                    if (OutOf(line, x, y) < 0) { inside = Math.Max(inside, h); insideSamples++; }
                    prev = h;
                }
            }
            Assert.That(insideSamples, Is.GreaterThan(500), "the sweep crosses the path");
            Assert.AreEqual(0, inside, 0, "no bank inside the path, on the legs or round the bend");
            Assert.That(top, Is.EqualTo(GhostPatch.BankHeight).Within(0.02), "the banks stand");
            Assert.That(worst, Is.LessThanOrEqualTo(0.08), "no step in the bank's height");
        }

        /// <summary>one that lost its poses for a second and a half: the samples from 5 s on have no place</summary>
        static GhostSample[] Gapped()
        {
            var ghost = GhostRuns.Winding(12, 60);
            for (int i = 50; i < 65; i++) ghost[i].x = double.NaN;
            return ghost;
        }

        /// <summary>he stands with the map open while the ghost rides on, so his next step asks for the path seconds later</summary>
        [Test, Combinatorial]
        public void AJumpInTimeIsLaidAtOnce([ValueSource(nameof(Abilities))] GhostAbility ability, [Values(481, 540, 600, 1680)] int next)
        {
            var ghost = GhostRuns.Winding(12, 60);
            var line = LineAt(ability, ghost, 480);
            LineAt(ability, ghost, next, line);
            var fresh = LineAt(ability, ghost, next);
            Assert.That(line.Points, Is.EqualTo(fresh.Points), "its points");
            Assert.That(line.HalfWidths, Is.EqualTo(fresh.HalfWidths), "its widths");
        }

        [Test, Combinatorial]
        public void GrownStepByStepIsLaidAtOnce([ValueSource(nameof(Abilities))] GhostAbility ability, [Values] bool gapped)
        {
            var ghost = gapped ? Gapped() : GhostRuns.Winding(12, 60);
            var grownLine = new GhostLine(ability, GhostLine.BlessedWidth);
            var grown = new GhostPatch(ability, ghost);
            for (int step = 0; step <= 7000; step++)
            {
                LineAt(ability, ghost, step, grownLine);
                grown.Steps = step;
                grown.Bank(0, 0);
                grown.Apply(0, 0, new SnowState(), new SurfaceInfo());
                if (step % 700 != 0 && step != 720) continue; // 720: in the gap
                var line = LineAt(ability, ghost, step);
                Assert.That(grownLine.Points, Is.EqualTo(line.Points), $"step {step}: its points");
                Assert.That(grownLine.HalfWidths, Is.EqualTo(line.HalfWidths), $"step {step}: its widths");
                var laid = new GhostPatch(ability, ghost) { Steps = step };
                double y0 = step * Tuning.Step * 12;
                for (double back = 0; back < 60; back += 1.7)
                    for (double x = -6; x <= 6; x += 0.5)
                    {
                        SnowState a = new SnowState(), b = new SnowState();
                        grown.Apply(x, y0 - back, a, new SurfaceInfo());
                        laid.Apply(x, y0 - back, b, new SurfaceInfo());
                        Assert.That((a.grip, a.drag0, grown.Bank(x, y0 - back)), Is.EqualTo((b.grip, b.drag0, laid.Bank(x, y0 - back))),
                            $"step {step}, {x:F1} m across, {back:F1} m back");
                    }
            }
            Assert.That(grownLine.Points.Any(p => double.IsNaN(p.x)), Is.False);
        }
    }
}

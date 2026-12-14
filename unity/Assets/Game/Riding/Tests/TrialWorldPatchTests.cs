using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Riding.Tests
{
    /// <summary>
    /// The ghost's path under the player's board (Settings > Time trial > Ghost abilities), through TrialWorld's frame:
    /// when the rider gets the patch, each style's cone and feel, and Ice's banks.
    /// </summary>
    public sealed partial class TrialWorldTests
    {
        /// <summary>the player's rider on the test ground, handed to the world as the trial mode does</summary>
        SnowboardAnywhere.Sim.Rider Player()
        {
            var r = new SnowboardAnywhere.Sim.Rider(ground, null);
            world.Player = r;
            return r;
        }

        [Test]
        public void PatchOnlyWithAbilitiesWhileRunning()
        {
            var rider = Player();
            world.Ghost.Abilities = false;
            RunAt(3);
            Assert.IsNull(rider.SnowPatch, "Ghost abilities off (the default): the plain mountain");
            Assert.False(world.Ghost.Banks.Visible, "and no banks");

            world.Ghost.Abilities = true;
            foreach (GhostStyle style in Enum.GetValues(typeof(GhostStyle)))
            {
                world.Ghost.Style = style;
                RunAt(3);
                bool rides = GhostLook.Of(style).Ability != GhostAbility.None;
                Assert.AreSame(rides ? world.Ghost.Patch : null, rider.SnowPatch, $"{style}: its path rides");
                Assert.AreEqual(style == GhostStyle.Ice, world.Ghost.Banks.Visible, $"{style}: banks are Ice's");
            }
            Assert.AreEqual(GhostAbility.None, GhostLook.Of(GhostStyle.Shadow).Ability, "Shadow is looks only");

            world.Ghost.Style = GhostStyle.Ice;
            var trial = RunAt(3);
            trial.cancel("Off course");
            world.Frame(trial, 1 / 60.0);
            Assert.IsNull(rider.SnowPatch, "the run over: gone");
            RunAt(3);
            Assert.NotNull(rider.SnowPatch);
            world.SetEnabled(false);
            Assert.IsNull(rider.SnowPatch, "the trial switched off: gone");
        }

        [Test]
        public void EveryTrailIsACone()
        {
            world.Ghost.Abilities = true;
            foreach (GhostStyle style in Enum.GetValues(typeof(GhostStyle)))
            {
                world.Ghost.Style = style;
                SlowRunAt(12);
                var trail = world.Ghost.Trail;
                var half = trail.HalfWidths;
                double full = style == GhostStyle.Fire ? GhostTrail.BurnWidth
                    : style == GhostStyle.Ice ? GhostTrail.IceWidth : GhostLook.Of(style).TrailWidth;
                Assert.AreEqual(GhostTrail.ConeTip / 2, half[half.Count - 1], 1e-6, $"{style}: narrow at the board");
                for (int i = 0; i < half.Count; i++)
                {
                    double age = trail.Time - trail.Points[i].t;
                    if (age >= GhostTrail.ConeAge) Assert.AreEqual(full / 2, half[i], 1e-6, $"{style}: full width {age:F2} s back");
                    if (i > 0) Assert.That(half[i], Is.LessThanOrEqualTo(half[i - 1] + 1e-9), $"{style}: widening with age");
                }
            }
        }

        /// <summary>a point of the trail <paramref name="minAge"/> s old or more, away from its ends, and the unit across it</summary>
        static (double x, double y, double t, double ux, double uy, double half) Settled(GhostTrail trail, double minAge)
        {
            var pts = trail.Points;
            for (int i = pts.Count - 3; i >= 2; i--)
            {
                if (trail.Time - pts[i].t < minAge) continue;
                double dx = pts[i + 1].x - pts[i - 1].x, dy = pts[i + 1].y - pts[i - 1].y, l = Math.Sqrt(dx * dx + dy * dy);
                return (pts[i].x, pts[i].y, pts[i].t, -dy / l, dx / l, trail.HalfWidths[i]);
            }
            Assert.Fail("no settled point on the trail");
            return default;
        }

        [Test]
        public void EachPathHasItsFeel()
        {
            world.Ghost.Abilities = true;
            foreach (var (style, feel) in new[]
            {
                (GhostStyle.Fire, GhostPatch.Scorched), (GhostStyle.Ice, GhostPatch.Glazed), (GhostStyle.Heavenly, GhostPatch.Blessed),
            })
            {
                world.Ghost.Style = style;
                SlowRunAt(12);
                var trail = world.Ghost.Trail;
                var p = Settled(trail, 2);
                var snow = new SnowState();
                var surface = new SurfaceInfo();
                world.Ghost.Patch.Apply(p.x, p.y, snow, surface);
                var want = new SnowState();
                // Heavenly's push fades with its trail
                feel.BlendInto(want, style == GhostStyle.Heavenly ? 1 - (trail.Time - p.t) / GhostTrail.Window : 1);
                Assert.AreEqual(want.grip, snow.grip, 1e-9, $"{style}: grip");
                Assert.AreEqual(want.drag0, snow.drag0, 1e-9, $"{style}: base drag");
                Assert.AreEqual(want.skidScrub, snow.skidScrub, 1e-9, $"{style}: skid scrub");
                Assert.AreEqual(style == GhostStyle.Fire ? 0.6 : 0, surface.Rock, 1e-9, $"{style}: scrapes like rock");

                var away = new SnowState();
                world.Ghost.Patch.Apply(p.x + p.ux * 30, p.y + p.uy * 30, away, new SurfaceInfo());
                Assert.AreEqual(new SnowState().grip, away.grip, 0, $"{style}: off the path, the snow's own");
            }
            Assert.That(GhostPatch.Glazed.Grip, Is.LessThan(new SnowState().grip), "ice grips less");
            Assert.That(GhostPatch.Glazed.Drag0, Is.LessThan(new SnowState().drag0), "and runs faster");
            Assert.That(GhostPatch.Scorched.Drag0, Is.GreaterThan(new SnowState().drag0 * 10), "bare ground drags");
            Assert.That(GhostPatch.Blessed.Drag0, Is.LessThan(0), "Heavenly pushes");
        }

        [Test]
        public void IceBuildsBanksEitherSide()
        {
            world.Ghost.Abilities = true;
            world.Ghost.Style = GhostStyle.Ice;
            SlowRunAt(12);
            var patch = world.Ghost.Patch;
            var p = Settled(world.Ghost.Trail, GhostPatch.BankBuilt + 0.5);
            double crest = p.half + GhostPatch.BankWidth * GhostPatch.BankCrest;
            Assert.AreEqual(0, patch.Bank(p.x, p.y), 0, "none on the path");
            foreach (int side in new[] { -1, 1 })
            {
                Assert.AreEqual(GhostPatch.BankHeight, patch.Bank(p.x + side * p.ux * crest, p.y + side * p.uy * crest), 0.02,
                    $"side {side}: its crest");
                double past = p.half + GhostPatch.BankWidth + 0.3;
                Assert.AreEqual(0, patch.Bank(p.x + side * p.ux * past, p.y + side * p.uy * past), 0, $"side {side}: past its foot");
            }
            Assert.AreEqual(0.5, GhostPatch.BankHeight, "half a metre high");
            Assert.AreEqual(2.6, GhostPatch.BankWidth, "2.6 m wide");
            Assert.AreEqual(0, GhostPatch.Profile(1, 0), "none where the ghost just passed: they build behind it");

            var banks = world.Ghost.Banks;
            Assert.True(banks.Visible, "drawn");
            world.Ghost.Style = GhostStyle.Fire;
            SlowRunAt(12);
            Assert.AreEqual(0, world.Ghost.Patch.Bank(p.x + p.ux * crest, p.y + p.uy * crest), 0, "Fire builds none");
            Assert.False(banks.Visible);
        }

        /// <summary>Ghost abilities off: Fire still burns its path, lying on unmelted snow; switched on, the snow melts under it</summary>
        [Test]
        public void FireMeltsOnlyWithAbilities()
        {
            var deform = new SnowDeform();
            var stamp = new Material(Shader.Find("Hidden/SnowboardAnywhere/SnowStamp"));
            try
            {
                world.Ghost.MeltInto(deform, stamp);
                var rider = Player();
                world.Ghost.Abilities = false;
                world.Ghost.Style = GhostStyle.Fire;
                SlowRunAt(12);
                var trail = world.Ghost.Trail;
                var melt = world.Ghost.Melt;
                Assert.True(world.Ghost.Fire.Flames.isPlaying && world.Ghost.Fire.Light.enabled, "its flames and light stay");
                Assert.True(trail.Visible && trail.Lasting && trail.Material.GetFloat("_Bare") == 1, "its burned path");
                Assert.False(melt.On || deform.sources.Contains(melt), "on unmelted snow");
                Assert.IsNull(rider.SnowPatch, "and it rides as plain snow");

                world.Ghost.Abilities = true;
                SlowRunAt(12);
                Assert.True(melt.On && deform.sources.Contains(melt), "on: the snow melts under it");
                world.Ghost.Abilities = false;
                Assert.False(melt.On || deform.sources.Contains(melt), "switched off mid-run: the melt goes at once");
                SlowRunAt(12);
                Assert.True(trail.Lasting, "and the burned path stays");
                Assert.False(melt.On);
            }
            finally
            {
                deform.Dispose();
                Object.DestroyImmediate(stamp);
            }
        }

        /// <summary>
        /// a hairpin: 25 m down, a turn round 2.5 m (so each side's bank crosses the other side's path), 25 m back, at 5 m/s
        /// </summary>
        static Best Hairpin()
        {
            var s = new System.Collections.Generic.List<GhostSample>();
            double t = 0;
            for (double y = 0; y > -25; y -= 0.5, t += 0.1) s.Add(new GhostSample { t = t, x = 0, y = y });
            for (double a = 0; a < Math.PI; a += 0.2, t += 0.1)
                s.Add(new GhostSample { t = t, x = 2.5 - 2.5 * Math.Cos(a), y = -25 - 2.5 * Math.Sin(a) });
            for (double y = -25; y < 0; y += 0.5, t += 0.1) s.Add(new GhostSample { t = t, x = 5, y = y });
            return new Best { time = t - 0.1, samples = s.ToArray() };
        }

        /// <summary>how far (x, y) is out of <paramref name="trail"/>'s path: negative inside it (m)</summary>
        static double OutOf(GhostTrail trail, double x, double y)
        {
            var p = trail.Points;
            double best = double.PositiveInfinity;
            for (int i = 1; i < p.Count; i++)
            {
                double dx = p[i].x - p[i - 1].x, dy = p[i].y - p[i - 1].y, l2 = dx * dx + dy * dy;
                double t = l2 > 1e-9 ? Math.Max(0, Math.Min(1, ((x - p[i - 1].x) * dx + (y - p[i - 1].y) * dy) / l2)) : 0;
                double cx = p[i - 1].x + dx * t - x, cy = p[i - 1].y + dy * t - y;
                double h = trail.HalfWidths[i - 1] + (trail.HalfWidths[i] - trail.HalfWidths[i - 1]) * t;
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
            world.Ghost.Abilities = true;
            world.Ghost.Style = GhostStyle.Ice;
            var best = Hairpin();
            RunAt(best.time, best);
            var patch = world.Ghost.Patch;
            var trail = world.Ghost.Trail;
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
                    if (OutOf(trail, x, y) < 0) { inside = Math.Max(inside, h); insideSamples++; }
                    prev = h;
                }
            }
            Assert.That(insideSamples, Is.GreaterThan(500), "the sweep crosses the path");
            Assert.AreEqual(0, inside, 0, "no bank inside the path, on the legs or round the bend");
            Assert.That(top, Is.EqualTo(GhostPatch.BankHeight).Within(0.02), "the banks stand");
            Assert.That(worst, Is.LessThanOrEqualTo(0.08), "no step in the bank's height");
        }

        /// <summary>a 2 minute best down a winding line, 10 samples a second</summary>
        static Best LongBest()
        {
            var s = Enumerable.Range(0, 1200)
                .Select(i => new GhostSample { t = i * 0.1, x = 30 * Math.Sin(i / 60.0), y = -1.2 * i }).ToArray();
            return new Best { time = s[s.Length - 1].t, samples = s };
        }

        /// <summary>the trail kept frame to frame over a long run, and after a restart, is the one read from scratch</summary>
        [Test]
        public void LongRunTrailMatchesFromScratch([Values(GhostStyle.Ice, GhostStyle.Heavenly)] GhostStyle style)
        {
            var best = LongBest();
            var kept = world.Ghost.Trail;
            kept.Apply(GhostLook.Of(style));
            var fresh = new GhostTrail(parent.transform, ground, Shader.Find("SnowboardAnywhere/GhostGlow"));
            try
            {
                fresh.Apply(GhostLook.Of(style));
                void Same(GhostSample now, string when)
                {
                    kept.Show(best, now.t, now);
                    fresh.Hide();
                    fresh.Show(best, now.t, now);
                    Assert.AreEqual(fresh.Points.Count, kept.Points.Count, $"{when}: points");
                    for (int i = 0; i < fresh.Points.Count; i++)
                    {
                        Assert.AreEqual(fresh.Points[i], kept.Points[i], $"{when}: point {i}");
                        Assert.AreEqual(fresh.HalfWidths[i], kept.HalfWidths[i], 1e-12, $"{when}: width {i}");
                    }
                }
                for (int k = 0; k < best.samples.Length; k += 3)
                {
                    var s = best.samples[k];
                    kept.Show(best, s.t, new GhostSample { t = s.t - 0.05, x = s.x, y = s.y });
                }
                Same(best.samples[best.samples.Length - 1], "the run's end");
                Assert.That(kept.Points.Count, Is.GreaterThan(style == GhostStyle.Ice ? 300 : 50), "a long trail");
                Same(best.samples[400], "a restart");
            }
            finally { fresh.Destroy(); }
        }
    }
}

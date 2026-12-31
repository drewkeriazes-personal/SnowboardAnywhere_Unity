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
    /// The ghost's path drawn (Settings > Time trial mode > Challenge), through TrialWorld's frame: Ice's banks, Fire's melt
    /// and the trail over a long run. How it rides is dotnet's GhostPatchTests and ChallengeClockTests.
    /// </summary>
    public sealed partial class TrialWorldTests
    {
        [Test]
        public void BanksAreDrawnForIceWithAbilities()
        {
            world.Ghost.Abilities = false;
            RunAt(3);
            Assert.False(world.Ghost.Banks.Visible, "Speed (the default): no banks");
            world.Ghost.Abilities = true;
            foreach (GhostStyle style in Enum.GetValues(typeof(GhostStyle)))
            {
                world.Ghost.Style = style;
                RunAt(3);
                Assert.AreEqual(style == GhostStyle.Ice, world.Ghost.Banks.Visible, $"{style}: banks are Ice's");
            }
        }

        /// <summary>on whole steps he would judder above 120 fps: drawn part of the way through the last one, as the rider is</summary>
        [Test]
        public void TheGhostIsDrawnBetweenTheLastTwoSteps()
        {
            var trial = RunAt(3);
            world.Frame(trial, 1 / 144.0, 0.25);
            double shown = 3 - 0.75 * Tuning.Step;
            Assert.AreEqual(shown, world.Ghost.Trail.Time, 1e-12, "the trail");
            Assert.AreEqual(trial.ghostAt(shown).y, world.Ghost.Pose.y, 1e-12, "and the ghost");
            trial.time = 0;
            world.Frame(trial, 1 / 144.0, 0.25);
            Assert.AreEqual(0, world.Ghost.Pose.t, "never before its start");
        }

        /// <summary>Speed: Fire still burns its path, lying on unmelted snow; switched on, the snow melts under it</summary>
        [Test]
        public void FireMeltsOnlyWithAbilities()
        {
            var deform = new SnowDeform();
            var stamp = new Material(Shader.Find("Hidden/SnowboardAnywhere/SnowStamp"));
            try
            {
                world.Ghost.MeltInto(deform, stamp);
                world.Ghost.Abilities = false;
                world.Ghost.Style = GhostStyle.Fire;
                SlowRunAt(12);
                var trail = world.Ghost.Trail;
                var melt = world.Ghost.Melt;
                Assert.True(world.Ghost.Fire.Flames.isPlaying && world.Ghost.Fire.Light.enabled, "its flames and light stay");
                Assert.True(trail.Visible && trail.Lasting && trail.Material.GetFloat("_Bare") == 1, "its burned path");
                Assert.False(melt.On || deform.sources.Contains(melt), "on unmelted snow");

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

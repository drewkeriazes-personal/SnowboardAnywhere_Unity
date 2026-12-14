using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding.Tests
{
    /// <summary>The ghost's styles, its trail on the snow and the race the HUD reads, through TrialWorld's frame.</summary>
    public sealed partial class TrialWorldTests
    {
        /// <summary>a frame of the fixture best's run at <paramref name="t"/> s</summary>
        TimeTrial RunAt(double t, Best best = null)
        {
            var trial = Running(BornFree, best ?? FixtureBest());
            trial.time = t;
            world.Frame(trial, 1 / 60.0);
            return trial;
        }

        [Test]
        public void GhostShadersShip()
        {
            var body = world.Ghost.Materials[0].shader;
            var glow = world.Ghost.Aura.ParticleMaterial.shader;
            Assert.AreEqual("SnowboardAnywhere/GhostBody", body.name, "Resources/GhostBody, not the error shader");
            Assert.AreEqual("SnowboardAnywhere/GhostGlow", glow.name, "Resources/GhostGlow");
            Assert.True(body.isSupported && glow.isSupported, "both compile for this GPU");
            Assert.AreSame(glow, world.Ghost.Trail.Material.shader, "the trail glows with the particles");
        }

        [Test]
        public void StyleSwitchesLive()
        {
            RunAt(2);
            Assert.AreEqual(GhostStyle.Ice, world.Ghost.Style, "Ice until picked");
            foreach (GhostStyle style in System.Enum.GetValues(typeof(GhostStyle)))
            {
                world.Ghost.Style = style;
                var look = GhostLook.Of(style);
                world.Frame(Running(BornFree, FixtureBest()), 1 / 60.0);
                foreach (var m in world.Ghost.Materials)
                {
                    Assert.True(look.Rim == m.GetColor("_RimColor"), $"{style}: the rim on {m.name}"); // Color == is to 1e-5
                    Assert.AreEqual(look.Opacity, m.GetColor("_BaseColor").a, 1e-6, $"{style}: the body's opacity");
                }
                float dst = world.Ghost.Aura.ParticleMaterial.GetFloat("_DstBlend");
                Assert.AreEqual(look.Additive ? 1f : 10f, dst, $"{style}: additive glow, or a dark blend for Shadow");
                Assert.AreEqual(look.Halo, world.Ghost.Aura.HaloShown, $"{style}: the halo is Heavenly's");
                Assert.AreEqual(look.Marker, world.HudGhost.Color, $"{style}: the marker's colour");
            }
            Assert.AreEqual(GhostStyle.Ice, GhostLook.Parse(null), "no setting: Ice");
            Assert.AreEqual(GhostStyle.Smoke, GhostLook.Parse("SMOKE"));
            Assert.AreEqual(GhostStyle.Ice, GhostLook.Parse("glitter"), "an unknown name: Ice");
        }

        [Test]
        public void TrailFadesOverItsWindow()
        {
            // the fixture's 6 s run slowed to 18 s, so 12 s in the trail has samples both sides of its 8 s window
            var best = FixtureBest();
            best.time *= 3;
            foreach (var s in best.samples) s.t *= 3;
            double t = 12;
            RunAt(t, best);
            var trail = world.Ghost.Trail;
            Assert.True(trail.Visible, "a trail behind the ghost");
            Assert.That(trail.Points.Count, Is.GreaterThan(2));
            Assert.True(trail.Points.All(p => p.t > t - GhostTrail.Window && p.t <= t), "only the last 8 s of the run");
            Assert.AreEqual(world.Ghost.Pose.t, trail.Points[trail.Points.Count - 1].t, 1e-9, "it ends at the ghost");
            var alpha = trail.Mesh.colors.Select(c => c.a).ToArray();
            Assert.That(alpha[alpha.Length - 1], Is.GreaterThan(alpha[0]), "faded at its old end");
            for (int i = 2; i < alpha.Length; i++) Assert.That(alpha[i], Is.GreaterThanOrEqualTo(alpha[i - 2] - 1e-6f), "fading with age");
            var p0 = trail.Points[0];
            Assert.AreEqual(trail.Mesh.colors[0].a, world.Ghost.Look.Trail.a * (1 - (t - p0.t) / GhostTrail.Window), 1e-4);
        }

        [Test]
        public void TrailGoesWithTheGhost()
        {
            var trial = RunAt(3);
            Assert.True(world.Ghost.Trail.Visible && world.Race.Live, "the run: trail and race");
            Assert.NotNull(world.HudGhost.Race, "the HUD gets the race");
            trial.cancel("Off course");
            world.Frame(trial, 1 / 60.0);
            Assert.False(world.Ghost.Trail.Visible, "cancelled: no trail");
            Assert.False(world.Race.Live, "cancelled: no race");
            Assert.IsNull(world.HudGhost.Race, "no marker without the ghost");
            Assert.AreEqual(0, world.Ghost.Aura.Particles.particleCount, "no particles left behind");
            RunAt(3);
            world.SetEnabled(false);
            Assert.False(world.Ghost.Trail.Visible || world.Race.Live, "the trial switched off");
        }

        [Test]
        public void TrailSkipsNaN()
        {
            var best = FixtureBest();
            int i = best.samples.Length / 3;
            double t = best.samples[i].t + 1;
            best.samples[i].x = double.NaN;
            RunAt(t, best);
            var trail = world.Ghost.Trail;
            Assert.True(trail.Visible);
            Assert.False(trail.Points.Any(p => double.IsNaN(p.x) || double.IsNaN(p.y)), "a NaN sample is left out");
            Assert.False(trail.Mesh.vertices.Any(v => float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z)),
                "and the mesh stays finite");
        }
    }
}

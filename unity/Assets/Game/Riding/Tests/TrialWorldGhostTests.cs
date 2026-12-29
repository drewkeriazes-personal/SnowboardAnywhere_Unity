using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Snow;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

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
            Assert.AreEqual(GhostStyle.Ice, GhostStyles.Parse(null), "no setting: Ice");
            Assert.AreEqual(GhostStyle.Shadow, GhostStyles.Parse("SMOKE"), "Smoke is folded into Shadow");
            Assert.AreEqual(GhostStyle.Ice, GhostStyles.Parse("glitter"), "an unknown name: Ice");
        }

        [Test]
        public void TrailFadesOverItsWindow()
        {
            // Heavenly's glowing trail; the fixture's 6 s run slowed to 18 s, so 12 s in it has samples both sides of its
            // 8 s window
            world.Ghost.Style = GhostStyle.Heavenly;
            double t = 12;
            SlowRunAt(t);
            var trail = world.Ghost.Trail;
            Assert.False(trail.Lasting, "Heavenly's trail glows and fades");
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

        /// <summary>the fixture best slowed to 18 s, 12 s in (samples either side of the trail's 8 s window)</summary>
        TimeTrial SlowRunAt(double t)
        {
            var best = FixtureBest();
            best.time *= 3;
            foreach (var s in best.samples) s.t *= 3;
            return RunAt(t, best);
        }

        [Test]
        public void FireBurnsLightsAndMelts()
        {
            var deform = new SnowDeform();
            var stamp = new Material(Shader.Find("Hidden/SnowboardAnywhere/SnowStamp"));
            try
            {
                world.Ghost.MeltInto(deform, stamp);
                world.Ghost.Style = GhostStyle.Fire;
                world.Ghost.Abilities = true;
                Assert.AreEqual(GhostAbility.Melt, world.Ghost.Look.Ability, "Fire is the style with an ability");
                var trial = SlowRunAt(12);
                var fire = world.Ghost.Fire;
                Assert.True(fire.Flames.isPlaying && fire.Embers.isPlaying && fire.Wake.isPlaying, "flames, embers and the burning wake");
                var light = fire.Light;
                Assert.True(light.enabled && light.type == LightType.Point && light.shadows == LightShadows.None, "one point light, no shadows");
                Assert.True(fire.Glowing, "the glow on the snow");
                int particles = fire.Flames.main.maxParticles + fire.Embers.main.maxParticles + fire.Wake.main.maxParticles;
                Assert.That(particles, Is.LessThanOrEqualTo(468), "the particle budget");

                var melt = world.Ghost.Melt;
                Assert.True(melt.On && deform.sources.Contains(melt), "the melt stamps into the snow");
                var offsets = new System.Collections.Generic.List<Vector2>();
                melt.Mesh.GetUVs(1, offsets);
                Assert.AreEqual(-GhostMelt.Depth, offsets[offsets.Count - 1].x, 0.01, "deepest where the ghost is");
                Assert.AreEqual(-GhostMelt.Depth, offsets[0].x, 1e-6, "melted the whole run: the path's first point too");
                var trail = world.Ghost.Trail.Material;
                Assert.AreEqual(10f, trail.GetFloat("_DstBlend"), "the slush darkens the snow (alpha blend)");
                Assert.AreEqual(1f, trail.GetFloat("_OnSnow"), "and lies down in the melt");

                // the window rendered round the ghost: the snow sags under the trail a second behind it
                var p = world.Ghost.Trail.Points[world.Ghost.Trail.Points.Count - 4];
                deform.Update(p.x, p.y, 0, 0);
                Assert.That(Depression(deform, p.x, p.y), Is.GreaterThan(0.02f), "the snow sank there");

                world.Ghost.Style = GhostStyle.Ice;
                world.Frame(trial, 1 / 60.0);
                Assert.False(fire.Light.enabled || fire.Glowing || fire.Flames.isPlaying, "other styles do not burn");
                Assert.False(melt.On || deform.sources.Contains(melt), "nor melt");
                Assert.AreEqual(5f, trail.GetFloat("_SrcBlend"));
                Assert.AreEqual(0f, trail.GetFloat("_OnSnow"), "Ice's trail as it was");
                deform.Capture();
                Assert.AreEqual(0, Depression(deform, p.x, p.y), 1e-3, "the snow is back");

                world.Ghost.Style = GhostStyle.Fire;
                SlowRunAt(12);
                trial.cancel("Off course");
                world.Frame(trial, 1 / 60.0);
                Assert.False(fire.Light.enabled || melt.On, "the run's end puts it out");
            }
            finally
            {
                deform.Dispose();
                Object.DestroyImmediate(stamp);
            }
        }

        [Test]
        public void FireFlickers()
        {
            float lo = float.MaxValue, hi = float.MinValue;
            for (float t = 0; t < 10; t += 0.01f)
            {
                float f = GhostFire.Flicker(t);
                lo = Mathf.Min(lo, f); hi = Mathf.Max(hi, f);
            }
            Assert.That(lo, Is.GreaterThanOrEqualTo(0.6f));
            Assert.That(hi, Is.LessThanOrEqualTo(1.2f));
            Assert.That(hi - lo, Is.GreaterThan(0.3f), "it flickers");
        }

        /// <summary>the window's depression (m) at pack (x, y)</summary>
        static float Depression(SnowDeform d, double x, double y)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = d.Texture;
            var t = new Texture2D(d.Resolution, d.Resolution, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, d.Resolution, d.Resolution), 0, 0);
            RenderTexture.active = prev;
            int ix = (int)((x - d.originX) / d.size * d.Resolution), iy = (int)((y - d.originY) / d.size * d.Resolution);
            float r = t.GetPixel(ix, iy).r * 0.5f;
            Object.DestroyImmediate(t);
            return r;
        }
    }
}

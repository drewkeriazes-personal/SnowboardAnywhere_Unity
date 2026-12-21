using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The crowd where a playtest rode Vail and saw no one (Lionshead, Eagle's Nest down to the Pride Express bottom): it
    /// fills, stands on the snow, and puts riders ahead of a player riding the runs; and its materials keep the instanced
    /// shader a player build needs to draw it.
    /// </summary>
    public sealed class CrowdVailTests
    {
        /// <summary>the Little Eagle lift's bottom, at Eagle's Nest (pack metres)</summary>
        const double NestX = -3107, NestY = 2295;

        /// <summary>
        /// CrowdView draws with RenderMeshInstanced over copies of RiderLit.mat. With Instancing Variants on Strip Unused
        /// (GraphicsSettings), a build keeps URP Lit's instanced variants only if a built material asks for them, and
        /// without them a player draws no crowd at all though the Editor does.
        /// </summary>
        [Test]
        public void TheCrowdsMaterialKeepsItsInstancedVariantsInABuild()
        {
            string mat = File.ReadAllText(Path.Combine(Repo.Assets, "Game", "Rider", "Resources", "RiderLit.mat"));
            Assert.That(mat, Does.Contain("m_EnableInstancingVariants: 1"));
            string graphics = File.ReadAllText(Path.Combine(Repo.Root, "unity", "ProjectSettings", "GraphicsSettings.asset"));
            Assert.That(graphics, Does.Contain("m_InstancingStripping: 0"), "Strip Unused: if this moves, this test's reason does too");
        }

        /// <summary>
        /// A player at 12 m/s down the longest green and blue lines through Eagle's Nest, looking down its line: every rider
        /// stands on the snow (CrowdView draws only those), and some are ahead within 150 m most of the ride.
        /// </summary>
        [Test]
        public void RidingLionsheadThereAreRidersAhead()
        {
            var reader = PackReader.Load(Repo.PackDir("vail"));
            var session = new RideSession(new PackStream(reader, _ => { }));
            var f = reader.Features;
            var picks = new CrowdLines(f).Lines.Where(l => l.Grade != Grade.Black && Near(l) < 1200).OrderByDescending(l => l.Length).Take(4).ToList();
            Assert.That(picks, Has.Count.EqualTo(4), "Lionshead's runs are crowd lines");
            double cos = Math.Cos(50 * Math.PI / 180);
            int frames = 0, ahead = 0, ungrounded = 0;
            foreach (var line in picks)
            {
                var crowd = new Crowd(f, session.Ground, session.Colliders.Collider, 7) { Enabled = true };
                int lineFrames = 0, lineAhead = 0;
                for (double s = 0; s < line.Length; s += 12 / 30.0)
                {
                    line.At(s, out double x, out double y, out double tx, out double ty);
                    var p = session.Rider;
                    p.X = x; p.Y = y; p.Z = session.Ground.groundHeight(x, y);
                    crowd.Step(1 / 30.0, p, tx, ty, true);
                    ungrounded += crowd.Riders.Count(g => !g.Grounded);
                    bool any = crowd.Riders.Any(g =>
                    {
                        double dx = g.X - x, dy = g.Y - y, d = Math.Sqrt(dx * dx + dy * dy);
                        return d > 1 && d < 150 && (dx * tx + dy * ty) / d > cos;
                    });
                    lineFrames++;
                    if (any) lineAhead++;
                }
                TestContext.WriteLine($"{f.Runs[line.Run].Name} ({line.Grade}, {line.Length:F0} m): riders ahead {100.0 * lineAhead / lineFrames:F0}% of the ride");
                frames += lineFrames;
                ahead += lineAhead;
            }
            Assert.That(ungrounded, Is.Zero, "every rider on the snow, so drawn");
            Assert.That((double)ahead / frames, Is.GreaterThan(0.4), "riders ahead within 150 m most of the ride");

            var still = new Crowd(f, session.Ground, session.Colliders.Collider, 7) { Enabled = true };
            session.Rider.X = NestX; session.Rider.Y = NestY;
            still.Step(1 / 30.0, session.Rider, 0, 1, true);
            TestContext.WriteLine($"at the Little Eagle bottom: {still.Riders.Count} riders of a crowd of {still.Target}");
            Assert.That(still.Riders.Count, Is.GreaterThanOrEqualTo(20), "the base greens are crowded at once");
        }

        /// <summary>
        /// Every crowd rider round Eagle's Nest for a minute and a half at 30 fps, while a player rides down among them (the
        /// look and the give-way on, no bumps), read off the positions drawn. Each is its own bound, as a person on skis or
        /// a board could ride it: the sideways pull never past its grip (G tan of its lean, at most 0.84 g), the heading
        /// never snapping, the speed over the snow a cruiser's, and no braking harder than its edges hold.
        /// </summary>
        [Test]
        public void CrowdRidersTurnLikePeopleOnLionshead()
        {
            var reader = PackReader.Load(Repo.PackDir("vail"));
            var session = new RideSession(new PackStream(reader, _ => { }));
            var f = reader.Features;
            var line = new CrowdLines(f).Lines.Where(l => l.Grade == Grade.Blue && Near(l) < 1200).OrderByDescending(l => l.Length).First();
            var crowd = new Crowd(f, session.Ground, session.Colliders.Collider, 11) { Enabled = true, Density = CrowdDensity.Busy };
            const double dt = 1 / 30.0;
            double ceiling = Crowd.G * Math.Tan(Crowd.MaxLean);
            var last = new Dictionary<CrowdRider, (double x, double y, double vx, double vy)>();
            double worstPull = 0, worstOver = 0, worstSpeed = 0, worstBrake = 0, worstTurn = 0;
            int samples = 0;
            var p = session.Rider;
            var clock = new System.Diagnostics.Stopwatch();
            int most = 0;
            for (int i = 0; i < 90 * 30; i++)
            {
                line.At(Math.Min(line.Length, i * dt * 10), out double x, out double y, out double tx, out double ty);
                p.X = x; p.Y = y; p.Z = session.Ground.groundHeight(x, y);
                clock.Start();
                crowd.Step(dt, p, tx, ty, false);
                clock.Stop();
                most = Math.Max(most, crowd.Riders.Count);
                var now = new Dictionary<CrowdRider, (double, double, double, double)>();
                foreach (var g in crowd.Riders)
                {
                    if (g.State == CrowdState.Stand) continue;
                    if (last.TryGetValue(g, out var a))
                    {
                        double vx = (g.X - a.x) / dt, vy = (g.Y - a.y) / dt, v = Geom2D.Length(vx, vy), v0 = Geom2D.Length(a.vx, a.vy);
                        now[g] = (g.X, g.Y, vx, vy);
                        worstSpeed = Math.Max(worstSpeed, v);
                        if (v0 < 0.5 || v < 0.5) continue;
                        double turn = Math.Asin(Math.Max(-1, Math.Min(1, (a.vx * vy - a.vy * vx) / (v0 * v)))) / dt; // rad/s
                        double pull = Math.Abs(turn) * v;
                        samples++;
                        worstPull = Math.Max(worstPull, pull);
                        worstOver = Math.Max(worstOver, pull - g.Grip);
                        worstTurn = Math.Max(worstTurn, Math.Abs(turn) - v / Crowd.MinRadius);
                        worstBrake = Math.Max(worstBrake, (v0 - v) / dt - g.Grip);
                    }
                    else now[g] = (g.X, g.Y, g.Vx, g.Vy);
                }
                last = now.ToDictionary(kv => kv.Key, kv => ((double x, double y, double vx, double vy))kv.Value);
            }
            TestContext.WriteLine($"{samples} samples: worst pull {worstPull / Crowd.G:F2} g (ceiling {ceiling / Crowd.G:F2} g), "
                + $"top speed {worstSpeed:F1} m/s; Busy, up to {most} riders: {clock.Elapsed.TotalMilliseconds / (90 * 30):F3} ms a step");
            Assert.That(samples, Is.GreaterThan(5000), "the crowd rode");
            Assert.That(worstPull, Is.LessThanOrEqualTo(ceiling * 1.01), "no turn pulls past 0.84 g (a 40 degree lean)");
            Assert.That(worstOver, Is.LessThanOrEqualTo(0.05), "no rider turns harder than its own grip");
            Assert.That(worstTurn, Is.LessThanOrEqualTo(0.01), "no turn tighter than a slalom racer's 5 m");
            Assert.That(worstSpeed, Is.LessThanOrEqualTo(Crowd.SpeedCap * 1.01), "nobody over the snow faster than 49.6 km/h");
            Assert.That(worstBrake, Is.LessThanOrEqualTo(0.05), "no rider brakes harder than its edges hold");
        }

        static double Near(CrowdLine l)
        {
            l.Nearest(NestX, NestY, out double d);
            return d;
        }
    }
}

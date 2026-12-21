using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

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

        static double Near(CrowdLine l)
        {
            l.Nearest(NestX, NestY, out double d);
            return d;
        }
    }
}

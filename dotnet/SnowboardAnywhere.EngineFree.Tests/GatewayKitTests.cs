using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>the timber gateway over a run: what holds it up, what is written on it and its far versions</summary>
    public sealed class GatewayKitTests
    {
        static readonly SignFont Font = SignFont.Parse(File.ReadAllText(Path.Combine(Repo.Assets, "Game/Props/Resources/SignFont.json")));
        static readonly string[] Height = { "ELEV.", "11,250" };

        static GatewayKit Kit(string text = "THE LEGENDARY BACK BOWLS", string[] sub = null) => new GatewayKit(7.1, 3.55, text, sub, Font);

        [Test]
        public void ARiderHasTheWholeClearanceBetweenThePosts()
        {
            var (m, _) = Kit(sub: Height).Build(-0.4, 0);
            Assert.That(m.Pos.Where(p => Math.Abs(p.X) < 3.55 - 1.2).Min(p => p.Y), Is.GreaterThan(3.549), "nothing hangs in the way");
            Assert.That(m.Pos.Where(p => Math.Abs(p.X) > 3.55 + 0.5 && p.Y > 1).Min(p => p.Y), Is.EqualTo(3.55).Within(1e-3), "the rail's ends");
        }

        [Test]
        public void EachPostReachesItsOwnSnowAndTheBoardStaysLevel()
        {
            var (flat, _) = Kit().Build(0, 0);
            var (sloped, _) = Kit().Build(0, 0.8);
            double Low(BuiltMesh m, int side) => m.Pos.Where(p => p.X * side > 2.5).Min(p => p.Y);
            Assert.That(Low(sloped, -1), Is.EqualTo(Low(flat, -1)).Within(1e-3));
            Assert.That(Low(sloped, 1), Is.EqualTo(Low(flat, 1) + 0.8).Within(1e-3));
            Assert.That(sloped.Pos.Max(p => p.Y), Is.EqualTo(flat.Pos.Max(p => p.Y)).Within(1e-3));
        }

        [TestCase("THE LEGENDARY BACK BOWLS", true)]
        [TestCase("THE LEGENDARY BACK BOWLS", false)]
        [TestCase("WELCOME TO THE LONGEST NAME ANYONE EVER PUT ON A MOUNTAIN GATEWAY", true)]
        [TestCase("A", false)]
        [TestCase("  ", true)]
        [TestCase(null, false)]
        public void TheLetteringStaysOnTheBoardAndClearOfTheHeight(string text, bool height)
        {
            var kit = Kit(text, height ? Height : null);
            var (m, print) = kit.Build(0, 0);
            // a glyph's square is wider than its letter by the distance field round it
            const double Field = 0.06;
            Assert.That(print.Pos.All(p => Math.Abs(p.X) < kit.BoardWide / 2 + Field && p.Y < kit.Top + Field && p.Y > kit.Top - 0.58 - Field));
            Assert.That(print.Pos.All(p => p.Z < -0.04 && p.Z > -0.05), "just off the board");
            if (!height || string.IsNullOrWhiteSpace(text)) return;
            int small = 4 * Height.Sum(s => s.Length);
            Assert.That(print.Pos.Skip(4 + small).Max(p => p.X), Is.LessThan(print.Pos.Skip(4).Take(small).Min(p => p.X) + Field));
        }

        [Test]
        public void AFarVersionIsLighterWithTheSameOutline()
        {
            var levels = Enumerable.Range(0, BuiltDetail.Levels).Select(i => Kit(sub: Height).Build(0, -0.3, BuiltDetail.Finest(i))).ToList();
            TestContext.Out.WriteLine($"{string.Join(" / ", levels.Select(l => l.mesh.Tri.Count / 3))} triangles a level, print {levels[0].print.Tri.Count / 3}");
            var near = levels[0].mesh;
            for (int i = 0; i < levels.Count; i++)
            {
                var (m, print) = levels[i];
                Assert.That(m.Tri, Is.All.InRange(0, m.Pos.Count - 1));
                Assert.That(m.Pos.All(p => !float.IsNaN(p.X + p.Y + p.Z)));
                if (i > 0) Assert.That(m.Tri.Count, Is.LessThan(levels[i - 1].mesh.Tri.Count).Or.EqualTo(levels[3].mesh.Tri.Count));
                Assert.That(m.Pos.Max(p => p.Y), Is.EqualTo(near.Pos.Max(p => p.Y)).Within(1e-3));
                Assert.That(m.Pos.Where(p => p.Y > 3.6).Max(p => p.X), Is.EqualTo(4.1).Within(0.02));
                Assert.That(print == null, Is.EqualTo(BuiltDetail.Finest(i) >= 0.1));
            }
        }
    }
}

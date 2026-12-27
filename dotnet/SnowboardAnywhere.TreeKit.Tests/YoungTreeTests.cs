using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>The young spruce and pine (YoungShapes) and which records draw them (ShrubKit.Look).</summary>
    public class YoungTreeTests
    {
        static readonly SpeciesRule Species = PackContract.Load(TestContext.CurrentContext.TestDirectory).Species;
        static readonly double[] Half = Enumerable.Repeat(0.5, 12).ToArray();
        static readonly KitMesh[] Shrubs = ShrubShapes.Build(Half, Half);

        [Test]
        public void AboutFifteenInAHundred()
        {
            const int N = 20000;
            var r = TreeSpecies.Rng(9);
            int pines = 0, spruces = 0;
            for (int i = 0; i < N; i++)
            {
                int m = ShrubKit.Look(Species, r() * 4000 - 2000, r() * 4000 - 2000, 2, 0.4, ShrubKit.YoungConifer).Mesh;
                Assert.That(m, Is.InRange(7, 14));
                if (m == 9 || m == 10) pines++;
                if (m < 9) spruces++;
            }
            Assert.That(pines / (double)N, Is.EqualTo(0.15).Within(0.01), "pines");
            Assert.That(spruces / (double)N, Is.EqualTo(0.85 * 0.6).Within(0.015), "spruces, of the rest");
        }

        /// <summary>a pine is drawn at the crown, height and place its record had: only its mesh is its own</summary>
        [Test]
        public void APineKeepsItsNumbers()
        {
            var r = TreeSpecies.Rng(9);
            int seen = 0;
            for (int i = 0; i < 2000; i++)
            {
                double x = r() * 4000, y = r() * 4000, h = 0.5 + 3 * r();
                var look = ShrubKit.Look(Species, x, y, h, 0.4, ShrubKit.YoungConifer);
                if (look.Mesh != 9 && look.Mesh != 10) continue;
                int sp = Hash.species01(x, y, 7) < 0.6 ? 0 : 3;
                Assert.That(look.Crown, Is.EqualTo(Math.Max(Species.CrownRatio[sp] * h * 1.35, Math.Min(0.4, 0.32 * h))).Within(1e-12));
                seen++;
            }
            Assert.That(seen, Is.GreaterThan(100));
        }

        [TestCase(7)]
        [TestCase(8)]
        [TestCase(9)]
        [TestCase(10)]
        public void AYoungTreeStandsAtItsOwnSize(int mesh)
        {
            var m = Shrubs[mesh];
            Assert.That(m.Triangles, Is.LessThanOrEqualTo(96), "the cone's budget");
            double top = 0, wide = 0, low = 0;
            for (int i = 0; i < m.Pos.Length; i += 3)
            {
                top = Math.Max(top, m.Pos[i + 1]); low = Math.Min(low, m.Pos[i + 1]);
                wide = Math.Max(wide, Math.Sqrt(m.Pos[i] * m.Pos[i] + m.Pos[i + 2] * m.Pos[i + 2]));
            }
            Assert.That(top, Is.EqualTo(1).Within(1e-6), "unit height");
            Assert.That(low, Is.GreaterThan(-0.12), "no bough hangs through the snow");
            Assert.That(wide, Is.InRange(0.9, 1.6), "crown radius 1, the cards' corners past it");
        }

        [Test]
        public void AYoungTreeHoldsAYoungTreesSnow()
        {
            for (int mesh = 7; mesh <= 10; mesh++)
            {
                var m = Shrubs[mesh];
                Assert.That(m.Hold.Max(), Is.LessThanOrEqualTo(0.85f + 1e-6f), "less than a grown tree's bough");
                Assert.That(m.Kind.Count(k => k == KitMesh.BranchCard), Is.GreaterThan(m.VertexCount / 2), "its boughs take the pads");
                Assert.That(m.Kind, Has.None.EqualTo(KitMesh.NearTrunk), "too thin a stem to show a windward side");
            }
        }

        /// <summary>a young pine's branches leave its trunk in rings, bare trunk between them</summary>
        [TestCase(9)]
        [TestCase(10)]
        public void APineIsRingsWithTrunkBetween(int mesh)
        {
            var m = Shrubs[mesh];
            // the height each branch leaves the trunk at, midway between its card's first two corners, which alone hold the full snow
            var corners = Enumerable.Range(0, m.VertexCount).Where(v => m.Hold[v] > 0.84f).Select(v => (double)m.Pos[v * 3 + 1]).ToArray();
            var roots = Enumerable.Range(0, corners.Length / 2).Select(i => (corners[2 * i] + corners[2 * i + 1]) / 2)
                .OrderBy(y => y).ToArray();
            int gaps = roots.Zip(roots.Skip(1), (a, b) => b - a).Count(g => g > 0.1);
            Assert.That(gaps, Is.GreaterThanOrEqualTo(4), "five rings, clear of each other");
        }
    }
}

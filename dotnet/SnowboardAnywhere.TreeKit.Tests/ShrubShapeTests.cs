using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>The willow, juniper, sagebrush and oak meshes (ShrubShapes): fans of twigs and boughs at each record's size.</summary>
    public class ShrubShapeTests
    {
        static readonly double[] Half = Enumerable.Repeat(0.5, 12).ToArray();
        static readonly KitMesh[] Shrubs = ShrubShapes.Build(Half, Half);

        static IEnumerable<(int kind, KitMesh mesh, string at)> All() =>
            from kind in new[] { ShrubKit.Willow, ShrubKit.Juniper, ShrubKit.Sage, ShrubKit.Oak }
            from v in Enumerable.Range(0, ShrubKit.Kinds[kind].Variants)
            select (kind, Shrubs[ShrubKit.FirstMesh[kind] + v], $"{ShrubKit.Kinds[kind].Name} {v}");

        static double Reach(KitMesh m, int i) => Math.Sqrt(m.Pos[i * 3] * m.Pos[i * 3] + m.Pos[i * 3 + 2] * m.Pos[i * 3 + 2]);

        [Test]
        public void AShrubStandsAtItsOwnSize()
        {
            foreach (var (kind, m, at) in All())
            {
                var ys = Enumerable.Range(0, m.VertexCount).Select(i => (double)m.Pos[i * 3 + 1]).ToArray();
                Assert.That(ys.Max(), Is.EqualTo(1).Within(1e-6), $"{at}: unit height");
                Assert.That(ys.Min(), Is.GreaterThan(-0.3), $"{at}: stands on the ground");
                Assert.That(Enumerable.Range(0, m.VertexCount).Max(i => Reach(m, i)), Is.InRange(0.9, 1.6),
                    $"{at}: crown radius 1, the cards' corners past it");
                Assert.That(m.Triangles, Is.LessThanOrEqualTo(TreeKitBudget.ShrubTriangles[kind]), $"{at}: triangles");
            }
        }

        /// <summary>a juniper bough takes the snow pads; bare twigs have no snow map, so they must not ask for one</summary>
        [Test]
        public void OnlyTheJunipersBoughsTakePads()
        {
            foreach (var (kind, m, at) in All())
            {
                double pads = m.Kind.Count(k => k == KitMesh.BranchCard) / (double)m.VertexCount;
                if (kind == ShrubKit.Juniper) Assert.That(pads, Is.GreaterThan(0.5), $"{at}: mostly boughs");
                else Assert.That(pads, Is.EqualTo(0), $"{at}: no pads");
            }
        }

        /// <summary>a mat or a tuft keeps a closed middle, which is the hump that shows once snow has buried it</summary>
        [Test]
        public void AMatKeepsAClosedMiddle()
        {
            var dense = TreeAtlas.CellRect(TreeSpecies.Dense);
            foreach (var (kind, m, at) in All())
            {
                int closed = Enumerable.Range(0, m.VertexCount).Count(i =>
                    m.Uv[i * 2] >= dense.U0 - 1e-6 && m.Uv[i * 2 + 1] >= dense.V0 - 1e-6
                    && m.Uv[i * 2 + 1] <= dense.V1 + 1e-6);
                if (ShrubKit.Kinds[kind].Hump > 0) Assert.That(closed, Is.GreaterThanOrEqualTo(10), $"{at}: a dome of solid foliage");
                else Assert.That(closed, Is.EqualTo(0), $"{at}: open twigs");
            }
        }

        /// <summary>a winter willow is a fan: its cards leave the ground together and open upward</summary>
        [Test]
        public void AWillowOpensUpward()
        {
            for (int v = 0; v < ShrubKit.Kinds[ShrubKit.Willow].Variants; v++)
            {
                var m = Shrubs[v];
                double Widest(double from, double to) => Enumerable.Range(0, m.VertexCount)
                    .Where(i => m.Pos[i * 3 + 1] >= from && m.Pos[i * 3 + 1] < to).Select(i => Reach(m, i)).DefaultIfEmpty(0).Max();
                Assert.That(Widest(0.4, 1.01) - Widest(-1, 0.1), Is.GreaterThan(0.3), $"willow {v}: wider above than at its root");
            }
        }
    }
}

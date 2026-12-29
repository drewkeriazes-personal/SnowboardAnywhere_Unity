using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// The grown spruce, fir, Douglas, limber and hemlock (SpireShapes), which are not TS's: one tapering crown to a single
    /// leader, boughs all the way up with the trunk behind them, four trees that differ, and a LOD1 on the same outline.
    /// </summary>
    public class SpireShapeTests
    {
        const int Limber = 6;
        /// <summary>the species built by SpireShapes, and those that end in a fine spire</summary>
        public static readonly int[] Built = { 0, 3, 5, Limber, 9 };
        static readonly int[] Spires = { 0, 3, 5, 9 };
        const int Bands = 20;

        static readonly SpeciesRule Rule = PackContract.Load(TestContext.CurrentContext.TestDirectory).Species;
        static readonly double[] Half = Enumerable.Repeat(0.5, 12).ToArray();
        static readonly (KitMesh[][] lod0, KitMesh[][] lod1) Kit = TreeShapes.Build(Rule, Half, Half);

        static IEnumerable<(KitMesh lod0, KitMesh lod1, string at)> Trees(int[] species) =>
            from s in species
            from v in Enumerable.Range(0, TreeSpecies.Variants)
            select (Kit.lod0[s][v], Kit.lod1[s][v], $"{TreeSpecies.All[s].Name} {v}");

        /// <summary>vertex i's place from the leaning trunk's middle, in crown radii (y in heights)</summary>
        static V3 FromTrunk(KitMesh m, int i)
        {
            double y = m.Pos[i * 3 + 1];
            return new V3(m.Pos[i * 3] - y * m.Core[i * 4 + 2], y, m.Pos[i * 3 + 2] - y * m.Core[i * 4 + 3]);
        }

        static double Reach(KitMesh m, int i) { var p = FromTrunk(m, i); return Math.Sqrt(p.X * p.X + p.Z * p.Z); }

        /// <summary>the crown's reach at each twentieth of the height: where its triangles' edges cross it</summary>
        internal static double[] Outline(KitMesh m)
        {
            var o = new double[Bands];
            for (int t = 0; t < m.Idx.Length; t++)
            {
                int a = m.Idx[t], b = m.Idx[t % 3 == 2 ? t - 2 : t + 1];
                double ya = m.Pos[a * 3 + 1], yb = m.Pos[b * 3 + 1];
                for (int k = 0; k < Bands; k++)
                {
                    double y = (k + 0.5) / Bands;
                    if ((ya - y) * (yb - y) > 0 || ya == yb) continue;
                    double s = (y - ya) / (yb - ya);
                    V3 p = FromTrunk(m, a) * (1 - s) + FromTrunk(m, b) * s;
                    o[k] = Math.Max(o[k], Math.Sqrt(p.X * p.X + p.Z * p.Z));
                }
            }
            return o;
        }

        [Test]
        public void ASpireTapersToOneFineLeader()
        {
            foreach (var (m, _, at) in Trees(Spires))
            {
                var o = Outline(m);
                Assert.That(o[Bands - 1], Is.LessThan(0.12), $"{at}: one fine tip, not a cut or a fork");
                double low = o.Take(7).Max(), middle = o.Skip(8).Take(5).Max(), high = o.Skip(14).Max();
                Assert.That(middle, Is.LessThan(low * 0.9), $"{at}: widest low");
                Assert.That(high, Is.LessThan(middle * 0.8), $"{at}: narrower again toward the top");
            }
        }

        [Test]
        public void EveryTreeStandsAtItsOwnSize()
        {
            foreach (var (m, far, at) in Trees(Built))
                foreach (var mesh in new[] { m, far })
                {
                    var ys = Enumerable.Range(0, mesh.VertexCount).Select(i => mesh.Pos[i * 3 + 1]).ToArray();
                    Assert.That(ys.Max(), Is.EqualTo(1).Within(1e-6), $"{at}: unit height");
                    Assert.That(ys.Min(), Is.GreaterThan(-0.06), $"{at}: no bough hangs far through the snow");
                    Assert.That(Enumerable.Range(0, mesh.VertexCount).Max(i => Reach(mesh, i)), Is.InRange(0.65, 1.55),
                        $"{at}: crown radius");
                }
        }

        /// <summary>the brushing finds boughs by CrownProfile: every bough ends near it, never far outside</summary>
        [Test]
        public void TheBoughsKeepToTheProfileTheBrushReads()
        {
            foreach (int s in Built)
                foreach (var (m, _, at) in Trees(new[] { s }))
                {
                    var sp = TreeSpecies.All[s];
                    var o = Outline(m);
                    for (int k = 2; k < Bands - 2; k++)
                    {
                        double t = Math.Max(0, ((k + 0.5) / Bands - sp.CrownBase) / (1 - sp.CrownBase));
                        Assert.That(o[k] - CrownProfile.At(sp.Form, t), Is.InRange(-0.35, 0.35), $"{at} at {k} of {Bands}");
                    }
                }
        }

        [Test]
        public void NoGapShowsSeparateSkirts()
        {
            foreach (int s in Spires)
                for (int v = 0; v < 2; v++)
                {
                    var m = Kit.lod0[s][v];
                    // a bough's root is the pair of its card's corners nearest the trunk, which alone hold the full snow
                    var roots = Enumerable.Range(0, m.VertexCount).Where(i => m.Kind[i] == KitMesh.BranchCard && m.Hold[i] > 0.99f)
                        .Select(i => (double)m.Pos[i * 3 + 1]).OrderBy(y => y).ToArray();
                    double gap = roots.Zip(roots.Skip(1), (a, b) => b - a).Max();
                    Assert.That(gap, Is.LessThan(0.03), $"{TreeSpecies.All[s].Name} {v}: the longest stretch with no bough");
                }
        }

        /// <summary>from every side and height in the crown, a card stands before the trunk</summary>
        [Test]
        public void ACardStandsBeforeTheTrunkFromEverySide()
        {
            const int Sides = 12;
            foreach (var (m, _, at) in Trees(Spires))
            {
                int open = 0, seen = 0;
                for (int h = 0; h < 14; h++)
                    for (int k = 0; k < Sides; k++, seen++)
                    {
                        double y = 0.15 + 0.05 * h, az = (k + 0.5) * Math.PI * 2 / Sides;
                        if (!Hit(m, y, new V3(Math.Cos(az), 0, Math.Sin(az)))) open++;
                    }
                Assert.That(open / (double)seen, Is.LessThan(0.03), at);
            }
        }

        /// <summary>whether a card crosses the level line from the trunk's middle at height y outward along d</summary>
        static bool Hit(KitMesh m, double y, V3 d)
        {
            double barkTop = TreeAtlas.BarkRect(0, 0).V1;
            var from = new V3(0, y, 0);
            for (int t = 0; t < m.Idx.Length; t += 3)
            {
                if (m.Uv[m.Idx[t] * 2 + 1] <= barkTop) continue;
                V3 a = FromTrunk(m, m.Idx[t]), e1 = FromTrunk(m, m.Idx[t + 1]) + a * -1, e2 = FromTrunk(m, m.Idx[t + 2]) + a * -1;
                var p = V3.Cross(d, e2);
                double det = V3.Dot(e1, p);
                if (Math.Abs(det) < 1e-12) continue;
                var s = from + a * -1;
                double u = V3.Dot(s, p) / det;
                var q = V3.Cross(s, e1);
                double v = V3.Dot(d, q) / det, along = V3.Dot(e2, q) / det;
                if (u >= 0 && v >= 0 && u + v <= 1 && along > 0.02) return true;
            }
            return false;
        }

        [Test]
        public void TheFourTreesOfASpeciesDiffer()
        {
            foreach (int s in Built)
            {
                var outlines = Kit.lod0[s].Select(Outline).ToArray();
                for (int a = 0; a < outlines.Length; a++)
                    for (int b = a + 1; b < outlines.Length; b++)
                        Assert.That(outlines[a].Zip(outlines[b], (p, q) => Math.Abs(p - q)).Average(), Is.GreaterThan(0.03),
                            $"{TreeSpecies.All[s].Name} {a} and {b}: the outlines' mean difference (crown radii)");
            }
        }

        [Test]
        public void Lod1StandsOnTheSameOutline()
        {
            foreach (var (m, far, at) in Trees(Spires))
            {
                double[] near = Outline(m), cone = Outline(far);
                Assert.That(near.Zip(cone, (p, q) => Math.Abs(p - q)).Average(), Is.LessThan(0.3), $"{at}: mean difference (crown radii)");
                Assert.That(cone[Bands - 1], Is.LessThan(0.12), $"{at}: LOD1's tip is as fine");
            }
        }
    }
}

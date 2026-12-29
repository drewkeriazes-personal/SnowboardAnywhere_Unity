using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// The trees within a few metres (SpireShapes.Close): the spires alone have one, on LOD0's outline so the handover does not
    /// jump, with snow caps that lie on their own sprays and are gone with no snow, and no wind-blown snow behind the boughs.
    /// </summary>
    public class CloseTreeTests
    {
        static readonly SpeciesRule Rule = PackContract.Load(TestContext.CurrentContext.TestDirectory).Species;
        static readonly double[] Half = Enumerable.Repeat(0.5, 12).ToArray();
        static readonly KitMesh[][] Close = TreeShapes.CloseUp(Rule, Half, Half);
        static readonly KitMesh[][] Lod0 = TreeShapes.Build(Rule, Half, Half).lod0;

        static IEnumerable<(KitMesh close, KitMesh lod0, string at)> Trees() =>
            from s in SpireShapeTests.Built
            from v in Enumerable.Range(0, TreeSpecies.Variants)
            select (Close[s][v], Lod0[s][v], $"{TreeSpecies.All[s].Name} {v}");

        [Test]
        public void TheSpiresAloneHaveACloseTree()
        {
            for (int s = 0; s < TreeSpecies.All.Length; s++)
                foreach (var m in Close[s])
                    Assert.That(m != null, Is.EqualTo(SpireShapeTests.Built.Contains(s)), TreeSpecies.All[s].Name);
        }

        [Test]
        public void ItStandsOnLod0sOutline()
        {
            foreach (var (close, lod0, at) in Trees())
            {
                double[] a = SpireShapeTests.Outline(close), b = SpireShapeTests.Outline(lod0);
                double apart = a.Zip(b, (x, y) => Math.Abs(x - y)).Average();
                Assert.That(apart, Is.LessThan(0.16), $"{at}: crown radii between the two outlines");
            }
        }

        /// <summary>the vertices of each cap, with those of the needle cards built since the cap before it: its own spray last</summary>
        static IEnumerable<(List<int> cap, List<int> spray)> Caps(KitMesh m)
        {
            List<int> cap = new List<int>(), spray = new List<int>();
            for (int i = 0; i <= m.VertexCount; i++)
            {
                float kind = i < m.VertexCount ? m.Kind[i] : KitMesh.Plain;
                if (kind != KitMesh.SnowCap && cap.Count > 0)
                {
                    yield return (cap, spray);
                    (cap, spray) = (new List<int>(), new List<int>());
                }
                if (kind == KitMesh.SnowCap) cap.Add(i);
                else if (kind == KitMesh.BranchCard) spray.Add(i);
            }
        }

        /// <summary>a cap's lumps, each its middle, its inner ring and its outer one</summary>
        static IEnumerable<List<int>> Lumps(KitMesh m, List<int> cap)
        {
            var lump = new List<int>();
            foreach (int i in cap)
            {
                if (lump.Count > 0 && Place(m, i) == (0, 0)) { yield return lump; lump = new List<int>(); }
                lump.Add(i);
            }
            yield return lump;
        }

        /// <summary>where a vertex is on its lump, in its half length and width (TreeKit.hlsl TreeCapPlace)</summary>
        static (double x, double y) Place(KitMesh m, int i) =>
            ((m.Col[i * 3 + 1] * 2.0 - 1) * Reach, (m.Col[i * 3 + 2] * 2.0 - 1) * Reach);

        const double Reach = 1.25;

        static string Hlsl() =>
            File.ReadAllText(Path.Combine(TreeShedTests.Repo(), "unity", "Assets", "Game", "Trees", "Shaders", "TreeKit.hlsl"));

        [Test]
        public void EveryLumpLiesOnItsOwnSpray()
        {
            foreach (var (m, _, at) in Trees())
            {
                int n = 0;
                foreach (var (cap, spray) in Caps(m))
                {
                    n++;
                    foreach (var lump in Lumps(m, cap))
                    {
                        int sides = (lump.Count - 1) / 2;
                        for (int k = 1; k <= sides; k++)
                        {
                            // where the snow can reach: a radius out, on the way from the inner ring to the outer
                            int a = lump[k], b = lump[k + sides];
                            var (ax, ay) = Place(m, a);
                            var (bx, by) = Place(m, b);
                            double inner = Math.Sqrt(ax * ax + ay * ay), t = (1 - inner) / (Math.Sqrt(bx * bx + by * by) - inner);
                            for (int c = 0; c < 3; c++)
                            {
                                double lo = spray.Min(i => m.Pos[i * 3 + c]), hi = spray.Max(i => m.Pos[i * 3 + c]);
                                Assert.That(m.Pos[a * 3 + c] + (m.Pos[b * 3 + c] - m.Pos[a * 3 + c]) * t,
                                    Is.InRange(lo - 0.02, hi + 0.02), $"{at} cap {n}: off its spray");
                            }
                        }
                    }
                }
                Assert.That(n, Is.GreaterThan(60), $"{at}: caps");
            }
        }

        /// <summary>
        /// the farthest snow can reach on a lump is CAP_WIDE with CAP_LOBE's lobe whole; past that the mesh goes on, so its straight
        /// sides never end the snow
        /// </summary>
        [Test]
        public void ALumpsMeshGoesOnPastItsSnow()
        {
            string hlsl = Hlsl();
            StringAssert.Contains("CAP_WIDE = 0.7, CAP_LOBE = 0.84;", hlsl);
            StringAssert.Contains("CAP_REACH = 1.25;", hlsl);
            const double farthest = 0.7 * (1 + 0.84 * 0.5);
            foreach (var (m, _, at) in Trees())
                foreach (var (cap, _) in Caps(m))
                    foreach (var lump in Lumps(m, cap))
                    {
                        int sides = (lump.Count - 1) / 2;
                        Assert.That(lump.Count, Is.EqualTo(1 + 2 * sides), at);
                        for (int k = 0; k < sides; k++)
                        {
                            // the middle of a side of the outer ring is its nearest point
                            var (ax, ay) = Place(m, lump[1 + sides + k]);
                            var (bx, by) = Place(m, lump[1 + sides + (k + 1) % sides]);
                            double near = Math.Sqrt((ax + bx) * (ax + bx) + (ay + by) * (ay + by)) / 2;
                            Assert.That(near, Is.GreaterThan(farthest), $"{at}: a lump's side");
                        }
                        double start = m.Uv[lump[0] * 2 + 1];
                        Assert.That(start, Is.InRange(0, 0.5), $"{at}: a lump begins by half a load");
                        Assert.That(lump.All(i => m.Uv[i * 2 + 1] == (float)start), $"{at}: a lump begins as one");
                        Assert.That(lump.Take(1 + sides).All(i => m.Uv[i * 2] > 0), $"{at}: a lump with no height");
                    }
        }

        /// <summary>
        /// the clip that drops what lies past a lump's snow (TreeCapCut) reads the way from the middle straight between corners, which
        /// says too much inside a side: by CAP_CORNER at most, or it would cut into the snow
        /// </summary>
        [Test]
        public void TheClipPastALumpsSnowStaysOffIt()
        {
            StringAssert.Contains("CAP_CORNER = 1.25;", Hlsl());
            var m = Close[SpireShapeTests.Built.First()][0];
            for (int t = 0; t < m.Idx.Length; t += 3)
            {
                if (m.Kind[m.Idx[t]] != KitMesh.SnowCap) continue;
                var at = new[] { 0, 1, 2 }.Select(k => Place(m, m.Idx[t + k])).ToArray();
                double Far((double x, double y) p) => Math.Sqrt(p.x * p.x + p.y * p.y);
                for (int i = 0; i <= 12; i++)
                    for (int j = 0; i + j <= 12; j++)
                    {
                        double a = i / 12.0, b = j / 12.0, c = 1 - a - b;
                        double said = a * Far(at[0]) + b * Far(at[1]) + c * Far(at[2]);
                        double is_ = Far((a * at[0].x + b * at[1].x + c * at[2].x, a * at[0].y + b * at[1].y + c * at[2].y));
                        Assert.That(said, Is.LessThanOrEqualTo(1.25 * is_ + 1e-6));
                    }
            }
        }

        /// <summary>the lee of the boughs: TreeTrunkOpen is 1 over a hold of 0.18 and 0 under 0.12</summary>
        [Test]
        public void TheWindReachesASpiresTrunkAtItsFootAlone()
        {
            foreach (var (close, lod0, at) in Trees())
                foreach (var m in new[] { close, lod0 })
                    foreach (int i in Enumerable.Range(0, m.VertexCount).Where(i => m.Kind[i] == KitMesh.NearTrunk))
                        if (m.Pos[i * 3 + 1] > 0.15) Assert.That(m.Hold[i], Is.LessThan(0.12f), $"{at} at {m.Pos[i * 3 + 1]}");
            foreach (var m in Lod0[1])
                Assert.That(Enumerable.Range(0, m.VertexCount).Where(i => m.Kind[i] == KitMesh.NearTrunk).Min(i => m.Hold[i]),
                    Is.GreaterThan(0.18f), "an aspen's bare trunk keeps its snow");
        }
    }
}

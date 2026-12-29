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

        [Test]
        public void EveryCapLiesOnItsOwnSpray()
        {
            foreach (var (m, _, at) in Trees())
            {
                int n = 0;
                foreach (var (cap, spray) in Caps(m))
                {
                    n++;
                    for (int c = 0; c < 3; c++)
                    {
                        double lo = spray.Min(i => m.Pos[i * 3 + c]), hi = spray.Max(i => m.Pos[i * 3 + c]);
                        foreach (int i in cap)
                            Assert.That((double)m.Pos[i * 3 + c], Is.InRange(lo - 0.02, hi + 0.02), $"{at} cap {n}: off its spray");
                    }
                }
                Assert.That(n, Is.GreaterThan(60), $"{at}: caps");
            }
        }

        /// <summary>what TreeCapFull makes of a cap's start load</summary>
        static double Full(double start, double load) =>
            (load - start) / Math.Max(1 - start, 0.3) - 3 * Math.Clamp(1 - 20 * load, 0, 1);

        [Test]
        public void ACapIsGoneWithNoSnowAndNeverReachesItsRim()
        {
            string hlsl = File.ReadAllText(Path.Combine(TreeShedTests.Repo(), "unity", "Assets", "Game", "Trees", "Shaders", "TreeKit.hlsl"));
            StringAssert.Contains("return (load - start) / max(1.0 - start, 0.3) - 3.0 * saturate(1.0 - 20.0 * load);", hlsl);
            foreach (var (m, _, at) in Trees())
                foreach (var (cap, _) in Caps(m))
                {
                    var start = cap.Select(i => (double)m.Uv[i * 2 + 1]).ToArray();
                    Assert.That(start.Max(s => Full(s, 0)), Is.LessThan(-2.5), $"{at}: snow with no load, under the thickest lump");
                    Assert.That(start.Count(s => Full(s, 1) < 0), Is.GreaterThan(start.Length / 3), $"{at}: the rim holds none at a full load");
                    Assert.That(start.Max(s => Full(s, 1)), Is.GreaterThan(0.9), $"{at}: a full load fills its crests");
                    Assert.That(cap.All(i => m.Uv[i * 2] > 0), $"{at}: a cap with no depth");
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

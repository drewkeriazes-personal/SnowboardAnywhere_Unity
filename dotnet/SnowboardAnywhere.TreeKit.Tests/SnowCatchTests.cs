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
    /// The snow map in the detail map's alpha (SnowCatch): snow lies in pads round the main stem, and at every amount and mip a
    /// needle card carries as much as today's round noise gives it. The kinds (KitMesh.Kind) say which parts of a tree take it.
    /// </summary>
    public class SnowCatchTests
    {
        static readonly SpeciesRule Species = PackContract.Load(TestContext.CurrentContext.TestDirectory).Species;
        static TreeAtlas atlas;
        static List<byte[]> detail;

        [OneTimeSetUp]
        public void Bake()
        {
            atlas = TreeAtlas.Build();
            detail = CardMaps.Mips(CardMaps.Build(atlas.Mips[0]));
            SnowCatch.Lay(detail, atlas);
        }

        static TreeAtlas.Region Cell(int c) => TreeAtlas.Layout().First(r => !r.Bark && r.Cell == c);

        /// <summary>the byte offsets of a region's texels at mip m</summary>
        static IEnumerable<int> Texels(TreeAtlas.Region r, int m)
        {
            int size = TreeAtlas.Size >> m;
            for (int y = r.Y0 >> m; y < (r.Y0 + r.H) >> m; y++)
                for (int x = r.X0 >> m; x < (r.X0 + r.W) >> m; x++) yield return (y * size + x) * 4;
        }

        [Test]
        public void RealCardsKeepTheirSnow()
        {
            var r = TreeSpecies.Rng(5);
            for (int cell = 0; cell < CardMaps.NeedleCells; cell++)
                for (int m = 0; m < 5; m++)
                {
                    var solid = Texels(Cell(cell), m).Where(i => atlas.Mips[m][i + 3] >= 128).ToArray();
                    // the same draws of the noise for both, many a texel where a small mip has few
                    int turns = Math.Max(1, 20000 / solid.Length);
                    var draws = Enumerable.Range(0, turns).SelectMany(_ => solid)
                        .Select(i => (n: SnowCatch.Noise(r() * 90, r() * 90, r() * 90), a: detail[m][i + 3] / 255.0)).ToArray();
                    foreach (double cut in new[] { 0.3, 0.5, 0.7 })
                    {
                        double round = draws.Count(d => d.n > cut) / (double)draws.Length;
                        double pads = draws.Count(d => SnowCatch.Blend(d.n, d.a, SnowCatch.MapShare) > cut) / (double)draws.Length;
                        Assert.That(pads, Is.EqualTo(round).Within(0.04), $"cell {cell} mip {m}: the share of the card over {cut}");
                    }
                }
        }

        /// <summary>a pad is thickest on the main stem, bridges the gaps between twigs, and leaves the outer needles dark</summary>
        [Test]
        public void SnowLiesInPadsRoundTheStem()
        {
            for (int cell = 0; cell < CardMaps.NeedleCells; cell++)
            {
                var r = Cell(cell);
                var main = atlas.Stems[cell][0];
                var on = new List<int>(); var between = new List<int>(); var outer = new List<int>();
                for (int y = 0; y < r.H; y++)
                    for (int x = 0; x < r.W; x++)
                    {
                        int i = ((r.Y0 + y) * TreeAtlas.Size + r.X0 + x) * 4;
                        if (atlas.Mips[0][i + 3] < 128) continue;
                        double near = atlas.Stems[cell].Min(s => s.Nearest(x + 0.5, r.H - y - 0.5).distance);
                        var (side, along) = main.Nearest(x + 0.5, r.H - y - 0.5);
                        if (side < 1.5) on.Add(detail[0][i + 3]);
                        if (side < 40 && along < 0.5 && near > 4) between.Add(detail[0][i + 3]);
                        if (side > 70) outer.Add(detail[0][i + 3]);
                    }
                Assert.That(on.Average(), Is.GreaterThan(170), $"cell {cell}: along the main stem");
                Assert.That(between.Average(), Is.GreaterThan(140), $"cell {cell}: over the gaps between twigs, near the trunk");
                Assert.That(outer.Average(), Is.LessThan(100), $"cell {cell}: out at the needles' ends");
            }
        }

        [Test]
        public void EmptyTexelsCopyASolidOne()
        {
            // beside every solid texel an empty one carries a solid one's value, so a card's edge never blends to a false one
            var r = Cell(TreeSpecies.SpruceA);
            byte[] a = atlas.Mips[0], d = detail[0];
            int compared = 0;
            for (int y = 1; y < r.H - 1; y++)
                for (int x = 1; x < r.W - 1; x++)
                {
                    int i = ((r.Y0 + y) * TreeAtlas.Size + r.X0 + x) * 4;
                    if (a[i + 3] >= 128) continue;
                    int row = TreeAtlas.Size * 4;
                    var solid = new[] { i - 4, i + 4, i - row, i + row }.Where(j => a[j + 3] >= 128).ToArray();
                    if (solid.Length == 0) continue;
                    Assert.That(solid.Select(j => d[j + 3]), Does.Contain(d[i + 3]), $"texel {x}, {y}");
                    compared++;
                }
            Assert.That(compared, Is.GreaterThan(1000));
        }

        [Test]
        public void OnlyNeedleCardsHaveAMap()
        {
            foreach (var r in TreeAtlas.Layout().Where(r => r.Bark || r.Cell >= CardMaps.NeedleCells))
                Assert.That(Texels(r, 0).All(i => detail[0][i + 3] == SnowCatch.Neutral), $"cell {r.Cell} (bark {r.Bark})");
            Assert.That(SnowCatch.Blend(0.37, 0.9, 0), Is.EqualTo(0.37).Within(1e-12), "no weight: the round noise itself");
        }

        /// <summary>the vertices of a mesh whose uv lies on bark, or on a card</summary>
        static bool OnBark(KitMesh m, int v) => m.Uv[v * 2 + 1] <= TreeAtlas.BarkRect(0, 0).V1;

        [Test]
        public void OnlyBranchCardsFollowTheMap()
        {
            var (lod0, lod1) = TreeShapes.Build(Species, atlas.CellMean, atlas.BarkMean);
            for (int s = 0; s < lod0.Length; s++)
                foreach (var m in lod0[s])
                {
                    var branch = Enumerable.Range(0, m.VertexCount).Where(v => m.Kind[v] == KitMesh.BranchCard).ToArray();
                    bool needled = TreeSpecies.All[s].Cells[0] < CardMaps.NeedleCells;
                    Assert.That(branch.Length > 0, Is.EqualTo(needled), $"{TreeSpecies.All[s].Name}: branch cards");
                    foreach (int v in branch)
                    {
                        int col = (int)(m.Uv[v * 2] * 4), row = (int)((1 - m.Uv[v * 2 + 1]) * 4);
                        Assert.That(row * 4 + col, Is.LessThan(CardMaps.NeedleCells), $"{TreeSpecies.All[s].Name}: a needle cell");
                    }
                }
            Assert.That(lod1.SelectMany(v => v).SelectMany(m => m.Kind), Is.All.EqualTo(KitMesh.Plain), "cones keep the round patches");
        }

        [Test]
        public void OnlyNearTrunksAreTrunks()
        {
            var lod0 = TreeShapes.Build(Species, atlas.CellMean, atlas.BarkMean).lod0;
            for (int s = 0; s < lod0.Length; s++)
                foreach (var m in lod0[s])
                {
                    var trunk = Enumerable.Range(0, m.VertexCount).Where(v => m.Kind[v] == KitMesh.NearTrunk).ToArray();
                    // a mat of krummholz has no trunk to speak of
                    Assert.That(trunk.Length > 0, Is.EqualTo(TreeSpecies.All[s].Form != TreeForm.Krummholz), TreeSpecies.All[s].Name);
                    Assert.That(trunk.All(v => OnBark(m, v)), $"{TreeSpecies.All[s].Name}: bark");
                    Assert.That(Enumerable.Range(0, m.VertexCount).Where(v => m.Root[v] > 0).All(v => m.Kind[v] == KitMesh.NearTrunk),
                        $"{TreeSpecies.All[s].Name}: from the ground up");
                }
        }

        [Test]
        public void TheKitFileKeepsTheSnowKinds()
        {
            var mesh = new KitMesh
            {
                Pos = new float[9], Nor = new float[9], Uv = new float[6], Col = new float[9], Hold = new float[3], Core = new float[12],
                Root = new float[3], Kind = new[] { KitMesh.BranchCard, KitMesh.Plain, KitMesh.NearTrunk }, Idx = new[] { 0, 1, 2 },
            };
            KitFile.Image Img() => new KitFile.Image { Width = 1, Height = 1, Mips = { new byte[4] } };
            var kit = new KitFile
            {
                Atlas = Img(), Detail = Img(), ImpAlbedo = Img(), ImpNormal = Img(), ImpSnow = Img(), Lod0 = new[] { mesh },
                Lod0Mid = new KitMesh[0], Lod1 = new KitMesh[0], Close = new KitMesh[0], Shrubs = new KitMesh[0],
                HalfW = new double[0], CrownRatio = new double[0],
            };
            Assert.That(KitFile.Read(kit.Write()).Lod0[0].Kind, Is.EqualTo(mesh.Kind));
        }
    }
}

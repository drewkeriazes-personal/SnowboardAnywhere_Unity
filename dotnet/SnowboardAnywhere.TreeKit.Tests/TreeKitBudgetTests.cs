using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// The tree kit's budgets (TreeKitBudget, TS treeshot.mjs): the kit the code builds meets its triangle budgets, and a
    /// kit over any one budget, or missing a part, says exactly that. The impostors are baked on the GPU, so the committed
    /// kit's texture memory is TreeKitAssetTests' (Unity).
    /// </summary>
    public class TreeKitBudgetTests
    {
        static KitFile cpuKit;

        /// <summary>the CPU half of the kit as TreeKitBake builds it: the card atlas, its detail map and every mesh</summary>
        static KitFile CpuKit()
        {
            if (cpuKit != null) return cpuKit;
            var species = PackContract.Load(TestContext.CurrentContext.TestDirectory).Species;
            var atlas = TreeAtlas.Build();
            var (l0, l1) = TreeShapes.Build(species, atlas.CellMean, atlas.BarkMean);
            return cpuKit = new KitFile
            {
                Atlas = new KitFile.Image { Width = TreeAtlas.Size, Height = TreeAtlas.Size, Srgb = true, Mips = atlas.Mips },
                Detail = new KitFile.Image { Width = TreeAtlas.Size, Height = TreeAtlas.Size, Mips = CardMaps.Mips(CardMaps.Build(atlas.Mips[0])) },
                Lod0 = l0.SelectMany(v => v).ToArray(),
                Lod0Mid = TreeShapes.Lod0Chords(species, atlas.CellMean, atlas.BarkMean).SelectMany(v => v).ToArray(),
                Lod1 = l1.SelectMany(v => v).ToArray(),
                Close = TreeShapes.CloseUp(species, atlas.CellMean, atlas.BarkMean).SelectMany(v => v).ToArray(),
                Shrubs = ShrubShapes.Build(atlas.CellMean, atlas.BarkMean),
            };
        }

        /// <summary>a copy of the CPU kit whose mesh sets can be changed without touching the shared one</summary>
        static KitFile Copy()
        {
            var k = CpuKit();
            return new KitFile
            {
                Atlas = k.Atlas, Detail = k.Detail, Lod0 = (KitMesh[])k.Lod0.Clone(), Lod0Mid = (KitMesh[])k.Lod0Mid.Clone(),
                Lod1 = (KitMesh[])k.Lod1.Clone(), Close = (KitMesh[])k.Close.Clone(), Shrubs = (KitMesh[])k.Shrubs.Clone(),
            };
        }

        static KitMesh Triangles(int n) => new KitMesh { Idx = new int[n * 3], Pos = new float[9] };

        [Test]
        public void TheKitTheCodeBuildsMeetsItsTriangleBudgets()
        {
            var kit = CpuKit();
            TestContext.WriteLine(TreeKitBudget.Table(kit));
            Assert.That(TreeKitBudget.TriangleBreaks(kit), Is.Empty);
        }

        [Test]
        public void TheCapsAreTsByForm()
        {
            var want = new Dictionary<string, int>
            {
                ["Engelmann spruce"] = 600, ["aspen"] = 400, ["krummholz"] = 200, ["subalpine fir"] = 600, ["lodgepole pine"] = 600,
                ["Douglas-fir"] = 600, ["limber pine"] = 600, ["snag"] = 200, ["bare hardwood"] = 400, ["eastern hemlock"] = 600,
            };
            foreach (var s in TreeSpecies.All) Assert.That(TreeKitBudget.Lod0Triangles(s.Form), Is.EqualTo(want[s.Name]), s.Name);
            Assert.That(TreeKitBudget.ShrubTriangles, Is.EqualTo(new[] { 60, 40, 40, 96, 60 }));
            Assert.That(ShrubKit.Kinds.Select(k => k.Name), Is.EqualTo(new[] { "willow", "juniper", "sagebrush", "young conifer", "gambel oak" }));
        }

        [Test]
        public void ATreeOverItsBudgetIsABreak()
        {
            const int Aspen = 1, Snag = 7, Douglas = 5; // Douglas-fir: no young conifer draws its LOD1
            var kit = Copy();
            kit.Lod0[Aspen * TreeSpecies.Variants + 2] = Triangles(401);
            kit.Lod0Mid[Snag * TreeSpecies.Variants] = Triangles(201);
            kit.Lod1[Douglas * TreeSpecies.Variants + 3] = Triangles(97);
            Assert.That(TreeKitBudget.TriangleBreaks(kit), Is.EqualTo(new[]
            {
                "aspen LOD0 401 triangles > 400", "snag one-quad LOD0 201 triangles > 200", "Douglas-fir LOD1 97 triangles > 96",
            }));
            kit.Lod0[Aspen * TreeSpecies.Variants + 2] = Triangles(400);
            kit.Lod0Mid[Snag * TreeSpecies.Variants] = Triangles(200);
            kit.Lod1[Douglas * TreeSpecies.Variants + 3] = Triangles(96);
            Assert.That(TreeKitBudget.TriangleBreaks(kit), Is.Empty, "at the budget is within it");
        }

        [Test]
        public void ACloseTreeHasABudgetOfItsOwn()
        {
            var kit = Copy();
            kit.Close[2] = Triangles(14001);
            Assert.That(TreeKitBudget.TriangleBreaks(kit), Is.EqualTo(new[] { "Engelmann spruce close 14001 triangles > 14000" }));
            kit.Close[2] = null;
            Assert.That(TreeKitBudget.TriangleBreaks(kit), Is.Empty, "a tree without one draws LOD0 up close");
        }

        [Test]
        public void AShrubOverItsBudgetIsABreak()
        {
            var kit = Copy();
            kit.Shrubs[ShrubKit.FirstMesh[ShrubKit.Juniper] + 1] = Triangles(41);
            // a young fir draws the kit's LOD1, so a LOD1 over 96 breaks both
            const int YoungFir = 11;
            kit.Lod1[ShrubKit.YoungLod1(YoungFir)] = Triangles(100);
            var breaks = TreeKitBudget.TriangleBreaks(kit);
            Assert.That(breaks, Does.Contain("juniper 41 triangles > 40"));
            Assert.That(breaks, Does.Contain("young conifer 100 triangles > 96"));
            Assert.That(breaks, Does.Contain("subalpine fir LOD1 100 triangles > 96"));
        }

        [Test]
        public void OnlyTheYoungFirsHaveNoMeshOfTheirOwn()
        {
            var kit = CpuKit();
            for (int m = 0; m < ShrubKit.MeshCount; m++)
                Assert.That(kit.Shrubs[m] == null, Is.EqualTo(ShrubKit.YoungLod1(m) >= 0), $"shrub mesh {m}");
        }

        [Test]
        public void TextureMemoryOverBudgetIsABreak()
        {
            static KitFile.Image Img(long bytes) => new KitFile.Image { Mips = { new byte[bytes] } };
            const long MiB = 1048576;
            var kit = new KitFile { Atlas = Img(6 * MiB), Detail = Img(6 * MiB), ImpAlbedo = Img(6 * MiB), ImpNormal = Img(6 * MiB), ImpSnow = Img(7 * MiB) };
            Assert.That(TreeKitBudget.TextureBreaks(kit), Is.Empty, "31 MiB is the budget");
            kit.ImpSnow = Img(7 * MiB + 1);
            Assert.That(TreeKitBudget.TextureBreaks(kit), Is.EqualTo(new[] { "texture memory 31.0 MiB > 31" }));
            // the CPU half: the card atlas and its detail map, 5.33 MiB each with mips
            Assert.That(TreeKitBudget.TextureBytes(CpuKit()), Is.EqualTo(2 * 5592404));
        }

        [Test]
        public void AMissingPartIsABreakNotAThrow()
        {
            var empty = new KitFile { Atlas = new KitFile.Image() }; // an image with no mips is as missing as none
            Assert.That(TreeKitBudget.Breaks(empty), Is.EqualTo(new[]
            {
                "no card atlas", "no card detail map", "no impostor albedo", "no impostor normal", "no impostor snow",
                "no LOD0 for every tree", "no one-quad LOD0 for every tree", "no LOD1 for every tree", "no close trees",
                "no shrub for every shrub mesh",
            }));
            Assert.That(TreeKitBudget.Table(empty), Does.Contain("texture memory 0.0 MiB"));
        }
    }
}

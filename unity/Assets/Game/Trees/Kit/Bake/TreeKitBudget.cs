using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The tree kit's budgets (port of game/tools/treeshot.mjs's checks): triangles per tree at each LOD and per shrub, and
    /// the kit's texture memory. <see cref="Breaks"/> lists every budget a kit breaks, which the bake and the tests fail on.
    /// TS also budgeted the kit's build time at load; Unity bakes the kit in the Editor and loads it, so there is none.
    /// </summary>
    public static class TreeKitBudget
    {
        /// <summary>triangles a tree at LOD1, and at LOD2 (the crossed quads drawn by TreeKitGpu)</summary>
        public const int Lod1Triangles = 96, Lod2Triangles = 8;

        /// <summary>
        /// MiB of every kit texture with its mips. TS held 28 MiB over the card atlas and the three impostor atlases (25.3
        /// used); the card detail map Unity adds is 5.33 more, so 31 (docs/port-decisions.md, register). These are the kit
        /// file's RGBA32 bytes; the GPU holds them as BC7 (TreeKitImporter), a quarter.
        /// </summary>
        public const double TextureMiB = 31;

        /// <summary>triangles a tree at LOD0 (and its one-quad cards): 400 for the broadleaf forms, 200 for the small ones</summary>
        public static int Lod0Triangles(TreeForm form) => form switch
        {
            TreeForm.Aspen or TreeForm.Hardwood => 400,
            TreeForm.Krummholz or TreeForm.Snag => 200,
            _ => 600,
        };

        /// <summary>triangles a tree within a few metres (SpireShapes.Close), where a stand puts a few dozen</summary>
        public const int CloseTriangles = 10000;

        /// <summary>triangles a shrub, by ShrubKit kind (TS shrubs.ts budget); young conifers are LOD1 cones or as light</summary>
        public static readonly int[] ShrubTriangles = { 60, 40, 40, Lod1Triangles, 60 };

        /// <summary>the bytes of every kit texture and its mips</summary>
        public static long TextureBytes(KitFile kit) =>
            Images(kit).Where(i => i.image != null).Sum(i => i.image.Mips.Sum(m => (long)m.Length));

        static IEnumerable<(string name, KitFile.Image image)> Images(KitFile kit) => new[]
        {
            ("card atlas", kit.Atlas), ("card detail map", kit.Detail), ("impostor albedo", kit.ImpAlbedo),
            ("impostor normal", kit.ImpNormal), ("impostor snow", kit.ImpSnow),
        };

        /// <summary>every budget the kit breaks, and every part it lacks, one line each; empty when it meets them all</summary>
        public static List<string> Breaks(KitFile kit)
        {
            var o = TextureBreaks(kit);
            o.AddRange(TriangleBreaks(kit));
            return o;
        }

        /// <summary>a missing kit texture, and the textures over <see cref="TextureMiB"/></summary>
        public static List<string> TextureBreaks(KitFile kit)
        {
            var o = new List<string>();
            foreach (var (name, image) in Images(kit))
                if (image == null || image.Mips.Count == 0) o.Add($"no {name}");
            double mib = TextureBytes(kit) / 1048576.0;
            if (mib > TextureMiB) o.Add(string.Format(CultureInfo.InvariantCulture, "texture memory {0:F1} MiB > {1}", mib, TextureMiB));
            return o;
        }

        /// <summary>a missing mesh set, and every tree LOD and shrub kind over its triangles</summary>
        public static List<string> TriangleBreaks(KitFile kit)
        {
            var o = new List<string>();
            foreach (var (lod, meshes) in TreeSets(kit))
            {
                if (meshes == null || meshes.Length != TreeSpecies.All.Length * TreeSpecies.Variants)
                {
                    o.Add($"no {lod} for every tree");
                    continue;
                }
                for (int s = 0; s < TreeSpecies.All.Length; s++)
                {
                    int cap = lod == "LOD1" ? Lod1Triangles : Lod0Triangles(TreeSpecies.All[s].Form), most = Largest(meshes, s);
                    if (most > cap) o.Add($"{TreeSpecies.All[s].Name} {lod} {most} triangles > {cap}");
                }
            }
            if (kit.Close == null || kit.Close.Length != TreeSpecies.All.Length * TreeSpecies.Variants) o.Add("no close trees");
            else
                for (int s = 0; s < TreeSpecies.All.Length; s++)
                    if (Largest(kit.Close, s) > CloseTriangles)
                        o.Add($"{TreeSpecies.All[s].Name} close {Largest(kit.Close, s)} triangles > {CloseTriangles}");
            if (kit.Shrubs == null || kit.Shrubs.Length != ShrubKit.MeshCount) o.Add("no shrub for every shrub mesh");
            else
                for (int k = 0; k < ShrubKit.Kinds.Length; k++)
                {
                    int most = ShrubLargest(kit, k);
                    if (most > ShrubTriangles[k]) o.Add($"{ShrubKit.Kinds[k].Name} {most} triangles > {ShrubTriangles[k]}");
                }
            return o;
        }

        /// <summary>the budget table the bake logs: the largest variant per species and LOD, per shrub kind, the textures</summary>
        public static string Table(KitFile kit)
        {
            var o = new List<string> { "triangles per tree (largest variant)", "species              close  LOD0  one-quad  LOD1" };
            for (int s = 0; s < TreeSpecies.All.Length; s++)
                o.Add($"{TreeSpecies.All[s].Name,-20} {Largest(kit.Close, s),5}  {Largest(kit.Lod0, s),4}"
                    + $"  {Largest(kit.Lod0Mid, s),8}  {Largest(kit.Lod1, s),4}"
                    + $"  (budget {CloseTriangles}, {Lod0Triangles(TreeSpecies.All[s].Form)}, {Lod1Triangles})");
            o.Add("shrub triangles (largest variant)");
            for (int k = 0; k < ShrubKit.Kinds.Length; k++)
                o.Add($"{ShrubKit.Kinds[k].Name,-20} {(kit.Shrubs == null ? 0 : ShrubLargest(kit, k)),4}  (budget {ShrubTriangles[k]})");
            o.Add(string.Format(CultureInfo.InvariantCulture, "texture memory {0:F1} MiB (budget {1})",
                TextureBytes(kit) / 1048576.0, TextureMiB));
            return string.Join("\n", o);
        }

        static IEnumerable<(string lod, KitMesh[] meshes)> TreeSets(KitFile kit) =>
            new[] { ("LOD0", kit.Lod0), ("one-quad LOD0", kit.Lod0Mid), ("LOD1", kit.Lod1) };

        /// <summary>the most triangles among species s's variants (0 for a set it is missing from)</summary>
        static int Largest(KitMesh[] set, int s)
        {
            int most = 0;
            for (int v = 0; v < TreeSpecies.Variants; v++)
            {
                int i = s * TreeSpecies.Variants + v;
                if (set != null && i < set.Length && set[i] != null) most = Math.Max(most, set[i].Triangles);
            }
            return most;
        }

        /// <summary>the most triangles among kind k's meshes; a young conifer's null mesh is the LOD1 tree it draws</summary>
        static int ShrubLargest(KitFile kit, int k)
        {
            int first = ShrubKit.FirstMesh[k], most = 0;
            int end = k + 1 < ShrubKit.FirstMesh.Length ? ShrubKit.FirstMesh[k + 1] : ShrubKit.MeshCount;
            for (int m = first; m < end; m++)
            {
                var mesh = kit.Shrubs[m];
                int lod1 = ShrubKit.YoungLod1(m);
                if (mesh == null && lod1 >= 0 && kit.Lod1 != null && lod1 < kit.Lod1.Length) mesh = kit.Lod1[lod1];
                if (mesh != null) most = Math.Max(most, mesh.Triangles);
            }
            return most;
        }
    }
}

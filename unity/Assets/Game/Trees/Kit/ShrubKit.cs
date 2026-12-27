using System;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>A shrub kind of the pack's shrubs/ records (their field 5).</summary>
    public sealed class ShrubKind
    {
        public string Name;
        /// <summary>meshes built (young conifers: <see cref="YoungSpruce"/>, <see cref="YoungPine"/> and the kit's fir LOD1)</summary>
        public int Variants;
        /// <summary>natural crown radius / height the geometry is built at</summary>
        public double Radius;
        /// <summary>stem or foliage colour range (sRGB hex), dark to light</summary>
        public uint Dark, Light;
        /// <summary>buried, it still shows as a snow-covered hump this high (m, at most; 0: it just disappears)</summary>
        public double Hump;
        /// <summary>the share of the snow mound it takes once more than half buried (mats and saplings hold it, stems do not)</summary>
        public double Mound;
        /// <summary>how high the snow drifts up it where it leaves the snow (m)</summary>
        public double Drift;
        /// <summary>how much it slows a board riding through, 0..1 of the brush drag</summary>
        public double Brush;
    }

    /// <summary>How a shrub shows under the snow.</summary>
    public struct ShrubBurial
    {
        /// <summary>how much shows above the snow (m): the part above it, or a buried mat's or sapling's hump</summary>
        public double Visible;
        /// <summary>the share of the height under the snow as drawn (the material's drift line)</summary>
        public double SnowLine;
        /// <summary>0..1 the snow mound over a half-buried mat or sapling</summary>
        public double Mound;
    }

    /// <summary>What one shrub record draws as: fixed for the record, whatever the snow.</summary>
    public struct ShrubLook
    {
        public int Kind;
        /// <summary>which of the <see cref="ShrubKit.MeshCount"/> meshes</summary>
        public int Mesh;
        /// <summary>crown radius (m), yaw (rad, three.js about +y), brightness, and the drift's share of the snowpack</summary>
        public double Crown, Yaw, Tint, Jitter;
    }

    /// <summary>
    /// Port of game/src/world/trees/shrubs.ts and the per-record half of world/Shrubs.ts: the shrub set (willow, juniper,
    /// sagebrush, young conifers, Gambel oak) that shares the trees' material and snow, what a record draws as, and how the
    /// snowpack buries it. The meshes are ShrubShapes', baked in the Editor.
    /// </summary>
    public static class ShrubKit
    {
        public const int Willow = 0, Juniper = 1, Sage = 2, YoungConifer = 3, Oak = 4;

        public static readonly ShrubKind[] Kinds =
        {
            new ShrubKind { Name = "willow", Variants = 3, Radius = 0.42, Dark = 0x8a2f1c, Light = 0xb8862e, Hump = 0, Mound = 0, Drift = 0.04, Brush = 0.8 },
            new ShrubKind { Name = "juniper", Variants = 2, Radius = 1.4, Dark = 0x2a3c2d, Light = 0x354b37, Hump = 0.3, Mound = 1, Drift = 0.25, Brush = 0.5 },
            new ShrubKind { Name = "sagebrush", Variants = 2, Radius = 0.6, Dark = 0x707a66, Light = 0x89927d, Hump = 0.25, Mound = 0.8, Drift = 0.2, Brush = 0.6 },
            new ShrubKind { Name = "young conifer", Variants = 4, Radius = 0, Hump = 0.4, Mound = 0.9, Drift = 0.2, Brush = 1 },
            new ShrubKind { Name = "gambel oak", Variants = 2, Radius = 0.5, Dark = 0x4f4339, Light = 0x6e6157, Hump = 0, Mound = 0, Drift = 0.06, Brush = 1 },
        };

        /// <summary>young conifers are spruce or fir (kit species), 60 / 40</summary>
        public static readonly int[] YoungSpecies = { 0, 3 };
        const double YoungSpruceShare = 0.6;
        /// <summary>of every young conifer, the ones drawn as a lodgepole pine: the pack's shrub records name no species</summary>
        const double YoungPineShare = 0.15;
        /// <summary>the first mesh of the young spruce and of the young pine, and each one's variants</summary>
        public const int YoungSpruce = 7, YoungPine = 9, YoungVariants = 2;

        /// <summary>
        /// each kind's first mesh: willow 0..2, juniper 3..4, sagebrush 5..6, young spruce 7..8, pine 9..10 and fir 11..14,
        /// oak 15..16
        /// </summary>
        public static readonly int[] FirstMesh = { 0, 3, 5, 7, 15 };
        public const int MeshCount = 17;

        /// <summary>
        /// which young conifer a mesh is: its <see cref="YoungSpecies"/> index, whose crown it is drawn at, *
        /// TreeSpecies.Variants + 0..3 (a pine draws in spruce's 2 and 3); -1 for another shrub's mesh
        /// </summary>
        public static int YoungMesh(int mesh)
        {
            int young = mesh - FirstMesh[YoungConifer];
            return young >= 0 && young < YoungSpecies.Length * TreeSpecies.Variants ? young : -1;
        }

        /// <summary>the kit's LOD1 cone a young fir draws with; -1 for every other mesh, which is its own</summary>
        public static int YoungLod1(int mesh)
        {
            int young = YoungMesh(mesh);
            if (young < TreeSpecies.Variants) return -1;
            return YoungSpecies[young / TreeSpecies.Variants] * TreeSpecies.Variants + young % TreeSpecies.Variants;
        }

        /// <summary>a buried hump fades out under this much more snow (m) than the shrub's height</summary>
        const double HumpFade = 2;

        // ---------------------------------------------------------------- a record

        /// <summary>What the record (x, y, height, radius, kind) draws as: hashed from its position, so the same every visit.</summary>
        public static ShrubLook Look(SpeciesRule species, double x, double y, double h, double r, double kindField)
        {
            int kind = (int)Math.Max(0, Math.Min(Kinds.Length - 1, DetMath.round(kindField)));
            var look = new ShrubLook
            {
                Kind = kind,
                Yaw = Hash.species01(x, y, 5) * Math.PI * 2,
                Tint = 0.92 + 0.16 * Hash.species01(x, y, 13),
                Jitter = 0.9 + 0.2 * Hash.species01(x, y, 23),
            };
            if (kind == YoungConifer)
            {
                int sp = Hash.species01(x, y, 7) < YoungSpruceShare ? 0 : 1, v = (int)(Hash.species01(x, y, 3) * TreeSpecies.Variants) % TreeSpecies.Variants;
                look.Mesh = Hash.species01(x, y, 31) < YoungPineShare ? YoungPine + v % YoungVariants
                    : sp == 0 ? YoungSpruce + v % YoungVariants : FirstMesh[kind] + sp * TreeSpecies.Variants + v;
                // a young tree is bushier than a grown one of its species: 1.35 times its natural crown, nudged by the record
                look.Crown = Math.Max(species.CrownRatio[YoungSpecies[sp]] * h * 1.35, Math.Min(r, 0.32 * h));
            }
            else
            {
                int n = Kinds[kind].Variants;
                look.Mesh = FirstMesh[kind] + (int)(Hash.species01(x, y, 3) * n) % n;
                // a willow record is one bush of a clump: about a third of its height across, so the clump reads as stems close together
                look.Crown = Math.Max(0.15, kind == Willow ? Math.Min(r, 0.35 * h) : r);
            }
            return look;
        }

        /// <summary>
        /// How a shrub of this kind and height h (m) shows under depth m of snow. The terrain is the snow surface, so only
        /// what stands above the snowpack is drawn; a juniper, sagebrush or young conifer buried past its top still shows
        /// as a hump, fading out under <see cref="HumpFade"/> m more snow, while willow and oak stems just go under.
        /// </summary>
        public static ShrubBurial Bury(int kind, double h, double depth)
        {
            var k = Kinds[kind];
            double hump = k.Hump > 0 ? Math.Min(k.Hump, 0.35 * h) * Math.Max(0, 1 - Math.Max(0, depth - h) / HumpFade) : 0;
            double visible = Math.Max(h - depth, hump);
            return new ShrubBurial { Visible = visible, SnowLine = 1 - visible / h, Mound = k.Mound * Geom2D.SmoothStep(depth / h, 0.5, 1) };
        }
    }
}

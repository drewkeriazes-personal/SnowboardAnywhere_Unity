using System;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>TS TreeForm: the shape the kit builds a species as</summary>
    public enum TreeForm { Spruce, Fir, Lodgepole, Douglas, Limber, Krummholz, Aspen, Snag, Hardwood, Hemlock }

    /// <summary>One kit species (TS world/trees/species.ts Species), ids as in the pack's tree records</summary>
    public sealed class Species
    {
        public int Id;
        public string Name;
        public TreeForm Form;
        /// <summary>needle colour range (sRGB hex), dark to light (twigs on aspen, snags and hardwood); bark colour</summary>
        public uint[] Needles;
        public uint Bark;
        /// <summary>the atlas cells of its branch cards and its bark swatch (TS textures.ts)</summary>
        public int[] Cells;
        public int BarkSwatch;
        /// <summary>trunk radius at the base / height</summary>
        public double Trunk;
        /// <summary>whorl count and cards per whorl ranges (the spires have their own boughs, SpireShapes)</summary>
        public int[] Whorls, Cards;
        /// <summary>where the foliage starts (share of the height)</summary>
        public double CrownBase;
        /// <summary>branch pitch below horizontal at the base (rad), and how much the outer half droops further (rad)</summary>
        public double Pitch, Droop;
        /// <summary>the four variants' weights; the last of a spire is the rare long, one-sided spike</summary>
        public double[] Weights;
    }

    /// <summary>
    /// FEAT-156: the ten kit species and the per-tree draws every LOD shares (TS world/trees/species.ts), bit for bit:
    /// the position hash, species for a pack id, variant, drawn crown radius and yaw. A species' crown radius over its
    /// height is the pack contract's (<see cref="SpeciesRule.CrownRatio"/>), which MapPacker's cover and stems use too.
    /// </summary>
    public static class TreeSpecies
    {
        public const int Variants = 4;

        /// <summary>TS CELL: the atlas cells of the branch cards</summary>
        public const int SpruceA = 0, SpruceB = 1, FirA = 2, FirB = 3, DouglasA = 4, DouglasB = 5, LodgepoleCell = 6, LimberCell = 7,
            AspenA = 8, AspenB = 9, Dead = 10, Dense = 11;

        static Species S(int id, string name, TreeForm form, uint n0, uint n1, uint bark, int c0, int c1, int barkSwatch, double trunk,
            int w0, int w1, int k0, int k1, double crownBase, double pitch, double droop, double[] weights) => new Species
            {
                Id = id, Name = name, Form = form, Needles = new[] { n0, n1 }, Bark = bark, Cells = new[] { c0, c1 },
                BarkSwatch = barkSwatch, Trunk = trunk, Whorls = new[] { w0, w1 }, Cards = new[] { k0, k1 }, CrownBase = crownBase,
                Pitch = pitch, Droop = droop, Weights = weights,
            };

        static readonly double[] Even = { 0.25, 0.25, 0.25, 0.25 }, TopHeavy = { 0.29, 0.28, 0.28, 0.15 };

        public static readonly Species[] All =
        {
            S(0, "Engelmann spruce", TreeForm.Spruce, 0x2f4a3a, 0x3c5a48, 0x5a4a40, SpruceA, SpruceB, 0, 0.014, 12, 15, 7, 8, 0.02, 0.42, 0.38, TopHeavy),
            S(1, "aspen", TreeForm.Aspen, 0x5f5a55, 0x7a746d, 0xd8cdb4, AspenA, AspenB, 1, 0.012, 9, 12, 2, 3, 0.62, -0.75, -0.15, Even),
            S(2, "krummholz", TreeForm.Krummholz, 0x29402f, 0x34503f, 0x4e4038, SpruceA, SpruceB, 0, 0.09, 2, 4, 12, 16, 0, 0.1, 0.15, Even),
            S(3, "subalpine fir", TreeForm.Fir, 0x2c4a33, 0x33543b, 0x8a8c86, FirA, FirB, 2, 0.012, 14, 18, 6, 7, 0.03, 0.2, 0.12, TopHeavy),
            S(4, "lodgepole pine", TreeForm.Lodgepole, 0x55613a, 0x606c42, 0x746c62, LodgepoleCell, LodgepoleCell, 3, 0.011, 8, 10, 6, 7, 0.64, 0.05, -0.1, Even),
            S(5, "Douglas-fir", TreeForm.Douglas, 0x34503e, 0x3f5c48, 0x5d4637, DouglasA, DouglasB, 4, 0.016, 9, 11, 7, 8, 0.04, 0.18, -0.12, Even),
            S(6, "limber pine", TreeForm.Limber, 0x34503a, 0x3e5a42, 0x8a8278, LimberCell, LimberCell, 5, 0.022, 7, 9, 6, 7, 0.14, -0.2, -0.15, Even),
            S(7, "snag", TreeForm.Snag, 0x8f8a83, 0x9a958d, 0x8f8a83, Dead, Dead, 6, 0.013, 0, 6, 1, 1, 0.3, 0.2, 0.1, Even),
            S(8, "bare hardwood", TreeForm.Hardwood, 0x6b6056, 0x83776a, 0x6a6159, AspenA, AspenB, 4, 0.016, 3, 4, 2, 2, 0.36, 0, 0, Even),
            S(9, "eastern hemlock", TreeForm.Hemlock, 0x22362a, 0x2b4133, 0x5b463a, DouglasA, DouglasB, 4, 0.016, 12, 14, 7, 8, 0.05, 0.1, 0.2, Even),
        };

        public static int Count => All.Length;

        /// <summary>
        /// What the <see cref="Species.Needles"/> colours are multiplied by (linear red, green, blue) wherever a needle is drawn,
        /// near or far: a winter conifer across open snow is close to black, its green more blue than yellow
        /// </summary>
        public static double[] NeedleDepth(TreeForm form) => form == TreeForm.Lodgepole ? PineDepth : SpruceDepth;

        /// <summary>lodgepole's own green is yellow in the hand; across a valley its stands are as blue as the spruce</summary>
        static readonly double[] SpruceDepth = { 0.5, 0.56, 0.72 }, PineDepth = { 0.36, 0.46, 0.8 };

        /// <summary>
        /// How much of the sun a crown of this form takes (TS world/TreeShade.ts DARK): leafless aspen, bare hardwood and
        /// snags let most of it through, lodgepole and limber pine's open crowns some
        /// </summary>
        public static double CrownOpacity(TreeForm form) => form switch
        {
            TreeForm.Aspen => 0.35,
            TreeForm.Hardwood => 0.4,
            TreeForm.Snag => 0.3,
            TreeForm.Lodgepole => 0.85,
            TreeForm.Limber => 0.8,
            _ => 1,
        };

        /// <summary>whether a form stands leafless in winter: its crown lets most of the light through</summary>
        public static bool LeafOff(TreeForm form) => CrownOpacity(form) < 0.5;

        /// <summary>krummholz flags stream downwind: the prevailing westerlies blow toward +x (TS Vegetation FLAG_YAW)</summary>
        public const double FlagYaw = 0;

        /// <summary>TS rng (mulberry32), bit for bit</summary>
        public static Func<double> Rng(double seed)
        {
            // DetMath: mulberry32's 32-bit integer ops, as JS does them
            uint a = DetMath.toUint32(seed);
            return () =>
            {
                unchecked
                {
                    a += 0x6d2b79f5;
                    int t = DetMath.imul((int)(a ^ (a >> 15)), (int)(1 | a));
                    t = (t + DetMath.imul(t ^ (int)((uint)t >> 7), 61 | t)) ^ t;
                    uint u = (uint)t;
                    return (u ^ (u >> 14)) / 4294967296.0;
                }
            };
        }

        /// <summary>TS hash01: a stable 0..1 hash of a position (pack metres) with a salt for independent draws</summary>
        public static double Hash01(double x, double y, int salt = 0)
        {
            unchecked
            {
                // DetMath: JS rounding and 32-bit ops, so every tree draws TS's species, variant and yaw
                uint h = (uint)DetMath.imul(DetMath.toInt32(DetMath.round(x * 10)), 0x27d4eb2d)
                    ^ (uint)DetMath.imul(DetMath.toInt32(DetMath.round(y * 10)), 0x165667b1)
                    ^ (uint)DetMath.imul(salt + 1, (int)0x9e3779b9);
                h = (h ^ (h >> 15)) * 0x85ebca6bu;
                h = (h ^ (h >> 13)) * 0xc2b2ae35u;
                return (h ^ (h >> 16)) / 4294967296.0;
            }
        }

        /// <summary>
        /// The kit species for a pack record. Packs from before DATA-020 (<paramref name="legacy"/>: no treeSpecies in the
        /// meta) have only 0 conifer, 1 aspen, 2 krummholz, the conifers split 60/40 into spruce and subalpine fir; an id past
        /// the table draws as spruce.
        /// </summary>
        public static int SpeciesFor(double packId, double x, double y, bool legacy)
        {
            // DetMath: JS rounding, so a fractional pack id picks TS's species
            double s = DetMath.round(packId);
            if (legacy) return s == 0 ? (Hash01(x, y, 7) < 0.6 ? 0 : 3) : s == 1 ? 1 : s == 2 ? 2 : 0;
            return s >= 0 && s < Count ? (int)s : 0;
        }

        /// <summary>the variant (0..3) of a tree, by the species' weights</summary>
        public static int VariantFor(int species, double x, double y)
        {
            var w = All[species].Weights;
            double u = Hash01(x, y, 3), acc = 0;
            for (int i = 0; i < Variants; i++) { acc += w[i]; if (u < acc) return i; }
            return Variants - 1;
        }

        /// <summary>
        /// The crown radius (m) to draw for a tree h m tall with record crown <paramref name="crown"/>: the species' own (the
        /// contract's crown ratio times h) nudged by the record (0.85..1.25 of it), or with <paramref name="drawn"/> (the
        /// pack has crownWidths) the record itself, kept within the contract's drawn clamp of the species' own; 0 means the
        /// species' own.
        /// </summary>
        public static double CrownRadius(SpeciesRule rule, int species, double h, double crown, bool drawn)
        {
            double nat = rule.CrownRatio[species] * h, k = nat > 0 && crown > 0 ? crown / nat : 1;
            // The record clamp: MapPacker mirrors this (pipeline/tests/test_unity_twins.py): change it with a MapPacker PR.
            return drawn ? nat * Math.Max(rule.DrawnMin, Math.Min(rule.DrawnMax, k)) : nat * Math.Max(0.85, Math.Min(1.25, k));
        }

        /// <summary>the yaw (rad): krummholz flag downwind, everything else a hash (TS Vegetation.prepare)</summary>
        public static double Yaw(int species, double x, double y) =>
            species == 2 ? FlagYaw + (Hash01(x, y, 11) - 0.5) * 0.7 : Hash01(x, y, 5) * Math.PI * 2;
    }
}

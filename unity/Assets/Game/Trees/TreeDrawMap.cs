using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The forest's indirect draws: which LOD, extra kit and shadow pass each draw index is, its bucket capacity, and the
    /// stats summed over the draws' arguments read back from the GPU.
    /// </summary>
    public static class TreeDrawMap
    {
        public const int TreeDraws = 282, NearKits = 40, ShadowDraws = 82, MidDraws = 162, CloseDraws = 202;
        /// <summary>the close trees' draws: a set for each side the camera is on, the same meshes with their near parts first</summary>
        public const int CloseOrders = 2;
        /// <summary>the kits that are not trees (TreeKit.hlsl): the rock variants, then the shrub meshes</summary>
        public const int RockKits = RockShape.Variants, ExtraKits = RockKits + ShrubKit.MeshCount;
        /// <summary>the trees' draws, then a main and a shadow draw per extra kit</summary>
        public const int Draws = TreeDraws + 2 * ExtraKits;
        /// <summary>uints of IndirectDrawIndexedArgs per draw; the instance count is the second</summary>
        public const int ArgsPerDraw = 5;
        /// <summary>bucket capacity per LOD (0..3), and per shadow caster draw</summary>
        static readonly int[] Caps = { 32768, 32768, 262144, 1048576 };
        const int ShadowCap = 8192;
        /// <summary>the close trees': a stand of 3,000 trees a hectare has about 400 within their 21 m</summary>
        const int CloseCap = 1024;
        /// <summary>bucket capacity per rock variant (Vail has 27,105 rocks in all) and per shrub mesh (about 1,500 in reach)</summary>
        const int RockCap = 16384, ShrubCap = 2048;

        /// <summary>
        /// the LOD of tree draw d: 0..39 LOD0, 40..79 LOD1, 80 LOD2, 81 impostors, then the shadow casters: 82..121 LOD0,
        /// 122..161 LOD1, then 162..201 LOD0 past the mid edge, 202..241 the close trees seen from their
        /// +z side and 242..281 from the other
        /// </summary>
        public static int DrawLod(int d) =>
            d >= MidDraws ? 0 : d >= ShadowDraws ? (d - ShadowDraws) / NearKits
            : d < NearKits ? 0 : d < 2 * NearKits ? 1 : d - 2 * NearKits + 2;

        /// <summary>the extra kit of draw d (282..302 main, 303..323 shadow), or -1 for a tree draw</summary>
        public static int ExtraKit(int d) => d < TreeDraws ? -1 : (d - TreeDraws) % ExtraKits;
        /// <summary>the submesh draw d draws: a close tree's index order, else the only one</summary>
        public static int SubMesh(int d) => d >= CloseDraws && d < TreeDraws ? (d - CloseDraws) / NearKits : 0;
        public static bool IsShadow(int d) => d < TreeDraws ? d >= ShadowDraws && d < MidDraws : d >= TreeDraws + ExtraKits;

        public static int DrawCap(int d)
        {
            int kit = ExtraKit(d);
            if (kit < 0 && d >= CloseDraws) return CloseCap;
            if (kit < 0) return IsShadow(d) ? ShadowCap : Caps[DrawLod(d)];
            return (kit < RockKits ? RockCap : ShrubCap) / (IsShadow(d) ? 4 : 1);
        }

        static uint Instances(uint[] args, int d) => args[d * ArgsPerDraw + 1];

        /// <summary>trees drawn per LOD (LOD0 with its one-quad cards and the close trees), shadow casters left out</summary>
        public static long[] DrawnPerLod(uint[] args)
        {
            var n = new long[4];
            for (int d = 0; d < TreeDraws; d++) if (!IsShadow(d)) n[DrawLod(d)] += Instances(args, d);
            return n;
        }

        /// <summary>LOD0 trees drawn as one-quad cards past the mid edge</summary>
        public static long DrawnMid(uint[] args)
        {
            long n = 0;
            for (int d = MidDraws; d < CloseDraws; d++) n += Instances(args, d);
            return n;
        }

        /// <summary>trees drawn with their close mesh</summary>
        public static long DrawnClose(uint[] args)
        {
            long n = 0;
            for (int d = CloseDraws; d < TreeDraws; d++) n += Instances(args, d);
            return n;
        }

        /// <summary>trees queued as shadow casters (LOD0 and LOD1)</summary>
        public static long DrawnCasters(uint[] args)
        {
            long n = 0;
            for (int d = ShadowDraws; d < MidDraws; d++) n += Instances(args, d);
            return n;
        }

        /// <summary>rocks and shrubs drawn, by the main and the shadow caster draws</summary>
        public static (long main, long shadow) DrawnExtras(uint[] args)
        {
            long main = 0, shadow = 0;
            for (int d = TreeDraws; d < Draws; d++) { if (IsShadow(d)) shadow += Instances(args, d); else main += Instances(args, d); }
            return (main, shadow);
        }
    }
}

using System;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// One tree on the GPU, 28 bytes (Shaders/TreeKit.hlsl UnpackTree): its base in the Unity frame (sunk 0.3 m, as TS),
    /// height and crown radius as halves, then packed: the Unity yaw (10 bits of a turn), kit species and variant, the
    /// BUG-081 thinning draw and the BUG-123 crown growth, the tint (and in its top byte a generated stem's handover draw,
    /// 0 on a detected crown), and the near LODs' trim and lean (TS aTrim, 4 x 8 bits).
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TreeGpu
    {
        /// <summary>three floats, as Vector3 and the shader's float3</summary>
        public Float3 Pos;
        public uint Hr, Bits, Tint, Trim;

        public const int Stride = 28;
        /// <summary>m a tree's drawn base is under its place (as TS)</summary>
        public const double Sunk = 0.3;

        /// <summary>v as one of `steps` steps of 0..max (a byte by default)</summary>
        internal static uint Quantize(double v, double max, uint steps = 255) => (uint)Math.Max(0, Math.Min(steps, Math.Round(v / max * steps)));

        /// <summary>a lean component (m): 0.02 m steps round 128</summary>
        static uint S(double v) => (uint)Math.Max(0, Math.Min(255, Math.Round(v / 0.02) + 128));

        /// <summary>the species code of the kits that are not trees (TreeKit.hlsl TREE_EXTRA_SPECIES)</summary>
        const uint ExtraSpecies = 15;

        /// <summary>
        /// An instance of a kit that is not a tree (a rock, a shrub): its mesh index <paramref name="kit"/> rides in the
        /// thinning byte, <paramref name="variant"/> (2 bits), <paramref name="tint"/> and <paramref name="trim"/> are the
        /// kit's own. <paramref name="turns"/> is the yaw as a share of a turn.
        /// </summary>
        public static TreeGpu Extra(Float3 pos, double h, double r, double turns, uint variant, int kit, uint tint, uint trim) => new TreeGpu
        {
            Pos = pos,
            Hr = UnityMath.FloatToHalf((float)h) | (uint)UnityMath.FloatToHalf((float)r) << 16,
            Bits = ((uint)Math.Round((turns - Math.Floor(turns)) * 1024) & 1023u) | ExtraSpecies << 10 | (variant & 3u) << 14 | (uint)kit << 16,
            Tint = tint,
            Trim = trim,
        };

        /// <summary>
        /// One tree placed by hand (tools: TreeShot), as <see cref="Stage"/> stages a generated one with no tint, trim, lean,
        /// thinning or stem growth: its base sunk 0.3 m into the snow at pack (x, y, z), <paramref name="turns"/> of yaw.
        /// </summary>
        public static TreeGpu Single(double x, double y, double z, double h, double crown, double turns, int species, int variant)
            => new TreeGpu
            {
                Pos = WorldFrame.Point(x, y, z - Sunk),
                Hr = UnityMath.FloatToHalf((float)h) | (uint)UnityMath.FloatToHalf((float)crown) << 16,
                Bits = ((uint)Math.Round((turns - Math.Floor(turns)) * 1024) & 1023u) | (uint)species << 10 | (uint)variant << 14,
                Tint = Quantize(0.15, 0.3) * 0x010101u,
                Trim = S(0) << 16 | S(0) << 24,
            };

        /// <summary>
        /// a generated stem's draw against the share of stems kept in the handover to the crowns (TreeBands.StemFade): 1..255,
        /// read back as the centre of its 1/255 step. Its own hash, not the thinning draw, so a stem both thinned and handed
        /// over is kept with the product of the two shares (they overlap on Low)
        /// </summary>
        static uint StemDraw(double x, double y) => 1 + (uint)Math.Floor(TreeSpecies.Hash01(x, y, 41) * 255);

        /// <summary>a cell's trees, staged off the main thread</summary>
        public static TreeGpu[] Stage(TreeCell c)
        {
            int n = c.Count;
            var o = new TreeGpu[n];
            var d = c.Records;
            var trim = new float[4];
            for (int i = 0; i < n; i++)
            {
                int r = i * 6;
                // TS yaws turn the three.js frame (z = -north); the kit meshes are flipped to Unity's z, so the yaw flips sign
                double turns = -c.Yaw[i] / (2 * Math.PI);
                TrimLean.StageTrim(c.Trim, c.Lean, i, c.Yaw[i], trim, 0);
                o[i] = new TreeGpu
                {
                    Pos = WorldFrame.Point(d[r], d[r + 1], d[r + 2] - Sunk),
                    Hr = UnityMath.FloatToHalf(d[r + 3]) | (uint)UnityMath.FloatToHalf(c.Crown[i]) << 16
                        | (c.Lone[i] ? 1u << 31 : 0), // the crown's sign bit
                    Bits = ((uint)Math.Round((turns - Math.Floor(turns)) * 1024) & 1023u) | (uint)c.Species[i] << 10 | (uint)c.Variant[i] << 14
                        | (uint)Math.Min(255, (int)(c.Thin[i] * 256)) << 16 | Quantize(c.Grow[i], 255 / 16.0) << 24,
                    Tint = Quantize(c.Tint[i * 3] - 0.85, 0.3) | Quantize(c.Tint[i * 3 + 1] - 0.85, 0.3) << 8
                        | Quantize(c.Tint[i * 3 + 2] - 0.85, 0.3) << 16
                        | (i >= c.CrownCount ? StemDraw(d[r], d[r + 1]) : 0) << 24,
                    // the lean vector is in the three.js instance frame: its z flips too
                    Trim = Quantize(trim[0], 3) | Quantize(trim[1], 2.55) << 8 | S(trim[2]) << 16 | S(-trim[3]) << 24,
                };
            }
            return o;
        }
    }
}

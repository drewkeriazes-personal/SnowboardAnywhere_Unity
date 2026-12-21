using System;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>A LOD's band, m from the camera: it fades in from the first edge to the second, out from the third to the fourth</summary>
    public readonly struct TreeBand
    {
        public readonly float FadeInStart, FadeInEnd, FadeOutStart, FadeOutEnd;

        public TreeBand(float fadeInStart, float fadeInEnd, float fadeOutStart, float fadeOutEnd)
        {
            FadeInStart = fadeInStart; FadeInEnd = fadeInEnd; FadeOutStart = fadeOutStart; FadeOutEnd = fadeOutEnd;
        }

        /// <summary>a band past any tree: its LOD draws nothing</summary>
        public static readonly TreeBand None = new TreeBand(1e8f, 1e8f + 1, 1e8f + 2, 1e8f + 3);

        public override string ToString() => $"({FadeInStart}, {FadeInEnd}, {FadeOutStart}, {FadeOutEnd})";
    }

    /// <summary>
    /// The LOD band edges for the Trees setting (m from the camera): b0 LOD0's, b1 LOD1's, b2 LOD2's, b3 the far edge; the
    /// near radius the stems reach 1000 m past, where the impostors thin, and where the forest ends before its 700 m tail.
    /// </summary>
    public readonly struct TreeBandEdges
    {
        public readonly float B0, B1, B2, B3, NearRadius, Thin, Far;

        public TreeBandEdges(float b0, float b1, float b2, float b3, float nearRadius, float thin, float far)
        {
            B0 = b0; B1 = b1; B2 = b2; B3 = b3; NearRadius = nearRadius; Thin = thin; Far = far;
        }
    }

    /// <summary>
    /// The trees' LOD bands that TreeRenderer sets each tick, and which of them draw into SSAO's prepass.
    /// </summary>
    public static class TreeBands
    {
        /// <summary>
        /// m: URP's SSAO shades nothing deeper than its Falloff plus its Radius (100.3 m in PC_Renderer), and a tree 270 m off
        /// is deeper than that up to 68 degrees off the view axis (the 90 degree compare views reach 64 in their corners)
        /// </summary>
        public const float PrepassReach = 270, PrepassMaxAngle = 68;

        /// <summary>
        /// m of linear eye depth: no depth or normal deeper than this moves URP's SSAO (Falloff 100 plus Radius 0.3, and a
        /// metre for its half-precision depths, which round by 0.0625 m there), so a tree wholly deeper leaves its prepass
        /// </summary>
        public const float SsaoDepth = 101.3f;

        // Mathf.Min and Max's argument order: a NaN first argument gives the second (Math's give NaN), as for -lod0 NaN
        static float Min(float a, float b) => a < b ? a : b;
        static float Max(float a, float b) => a > b ? a : b;

        /// <summary>whether a draw whose band is <paramref name="band"/> goes into the SSAO (DepthNormals) prepass</summary>
        public static bool InSsaoPrepass(TreeBand band, float reach) => band.FadeInStart < reach;

        internal static float FadeWidth(float e) => Max(10, e * 0.05f);
        internal static float FarFadeWidth(float e) => Max(60, e * 0.2f);

        /// <summary>
        /// TS setVegetationDensity and Vegetation edges for the Trees setting <paramref name="density"/> (0.25..1), LOD0 on or
        /// off (-lowgfx on Low), and -lod0's <paramref name="lod0Over"/>
        /// </summary>
        public static TreeBandEdges Edges(float density, bool lod0, double? lod0Over)
        {
            float k = Math.Clamp(density, 0.25f, 1), near = 1500 * k, thin = 4500 * k, far = thin * 2, lodK = 0.6f + 0.4f * k;
            float b2 = near, b0 = lod0 ? Min(Lod0Reach(k, lod0Over), b2 * 0.8f) : 0;
            float b1 = Min(Max(400 * lodK, b0), b2 * 0.8f), b3 = far + 700;
            return new TreeBandEdges(b0, b1, b2, b3, near, thin, far);
        }

        /// <summary>
        /// LOD0's and LOD1's bands for their edges b0 and b1 (TS TreeKit.setBands). b0 = 0 drops LOD0: its band lies past
        /// any tree and LOD1 runs from the camera.
        /// </summary>
        public static (TreeBand lod0, TreeBand lod1) Near(float b0, float b1)
        {
            float f0 = FadeWidth(b0) / 2, f1 = FadeWidth(b1) / 2;
            if (b0 <= 0) return (TreeBand.None, new TreeBand(-2, -1, b1 - f1, b1 + f1));
            return (new TreeBand(-2, -1, b0 - f0, b0 + f0), new TreeBand(b0 - f0, b0 + f0, b1 - f1, b1 + f1));
        }

        /// <summary>
        /// m the LOD0 cards reach for the Trees setting k (0.25..1; TS lod0ForDensity: 800 High, 400 Medium, 200 Low), or
        /// -lod0's <paramref name="over"/>, at least 10 (TS setLod0Reach)
        /// </summary>
        public static float Lod0Reach(float k, double? over) => over is double m ? Max(10, (float)m)
            : k >= 0.6f ? 400 + (k - 0.6f) / 0.4f * 400 : 200 + Max(0, k - 0.3f) / 0.3f * 200;

        /// <summary>
        /// LOD2's and the impostors' bands for edges b1, b2 and the far edge b3 (TS TreeKit.setBands): the impostors from b2 out,
        /// or with <paramref name="impostors"/> off (-noimpostors) LOD2's crossed quads to the far edge and no impostors.
        /// </summary>
        public static (TreeBand lod2, TreeBand impostor) Far(float b1, float b2, float b3, bool impostors)
        {
            float f1 = FadeWidth(b1) / 2, f2 = FadeWidth(b2) / 2, f3 = FarFadeWidth(b3);
            if (!impostors) return (new TreeBand(b1 - f1, b1 + f1, b3 - f3, b3), TreeBand.None);
            return (new TreeBand(b1 - f1, b1 + f1, b2 - f2, b2 + f2), new TreeBand(b2 - f2, b2 + f2, 1e8f, 1e8f + 1));
        }

        /// <summary>
        /// LOD0's band split at <paramref name="mid"/> m into the full cards' and the one-quad cards', crossfaded there as at
        /// any band edge; no split (the mid band past any tree) when LOD0 is off or ends before its crossfade would.
        /// </summary>
        public static (TreeBand near, TreeBand mid) Mid(TreeBand lod0, float b0, float mid)
        {
            float f = FadeWidth(mid) / 2;
            if (b0 <= 0 || mid + f >= lod0.FadeOutStart) return (lod0, TreeBand.None);
            return (new TreeBand(lod0.FadeInStart, lod0.FadeInEnd, mid - f, mid + f),
                new TreeBand(mid - f, mid + f, lod0.FadeOutStart, lod0.FadeOutEnd));
        }
    }
}

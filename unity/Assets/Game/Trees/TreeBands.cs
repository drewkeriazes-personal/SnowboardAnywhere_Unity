using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The trees' LOD bands (from, to, each a crossfade: start in, full in, start out, gone; m from the camera) that
    /// TreeRenderer sets each tick, and which of them draw into SSAO's prepass.
    /// </summary>
    public static class TreeBands
    {
        /// <summary>
        /// m: URP's SSAO shades nothing deeper than its Falloff plus its Radius (100.3 m in PC_Renderer), and a tree 270 m off
        /// is deeper than that up to 68 degrees off the view axis (the 90 degree compare views reach 64 in their corners)
        /// </summary>
        public const float PrepassReach = 270, PrepassMaxAngle = 68;

        /// <summary>whether a draw whose band is <paramref name="band"/> goes into the SSAO (DepthNormals) prepass</summary>
        public static bool InSsaoPrepass(Vector4 band, float reach) => band.x < reach;

        internal static float FadeWidth(float e) => Mathf.Max(10, e * 0.05f);
        internal static float FarFadeWidth(float e) => Mathf.Max(60, e * 0.2f);

        /// <summary>
        /// LOD0's and LOD1's bands (from, to, each a crossfade: start in, full in, start out, gone) for their edges b0 and b1 (m
        /// from the camera, TS TreeKit.setBands). b0 = 0 drops LOD0: its band lies past any tree and LOD1 runs from the camera.
        /// </summary>
        public static (Vector4 lod0, Vector4 lod1) Near(float b0, float b1)
        {
            float f0 = FadeWidth(b0) / 2, f1 = FadeWidth(b1) / 2;
            if (b0 <= 0) return (new Vector4(1e8f, 1e8f + 1, 1e8f + 2, 1e8f + 3), new Vector4(-2, -1, b1 - f1, b1 + f1));
            return (new Vector4(-2, -1, b0 - f0, b0 + f0), new Vector4(b0 - f0, b0 + f0, b1 - f1, b1 + f1));
        }

        /// <summary>
        /// LOD0's band split at <paramref name="mid"/> m into the full cards' and the one-quad cards', crossfaded there as at
        /// any band edge; no split (the mid band past any tree) when LOD0 is off or ends before its crossfade would.
        /// </summary>
        public static (Vector4 near, Vector4 mid) Mid(Vector4 lod0, float b0, float mid)
        {
            float f = FadeWidth(mid) / 2;
            if (b0 <= 0 || mid + f >= lod0.z) return (lod0, new Vector4(1e8f, 1e8f + 1, 1e8f + 2, 1e8f + 3));
            return (new Vector4(lod0.x, lod0.y, mid - f, mid + f), new Vector4(mid - f, mid + f, lod0.z, lod0.w));
        }
    }
}

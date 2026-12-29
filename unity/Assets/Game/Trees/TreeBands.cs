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
    /// Where the drawn trees hand the far forest on (TS Vegetation.update and Terrain.update): to the clumps (Medium and
    /// below) or to the terrain's own timber tone (High, -noclumps, a pack without cover levels). Distances in m.
    /// </summary>
    public readonly struct ForestHandover
    {
        /// <summary>whether the clumps carry the far forest; their fade in is ClumpNear +- ClumpFade, and they reach ClumpFar</summary>
        public readonly bool Clumps;
        public readonly float ClumpNear, ClumpFade, ClumpFar;
        /// <summary>the terrain's canopy lift starts here: past the clumps, or past the trees' far edge without them</summary>
        public readonly float TerrainTreeReach;
        /// <summary>where the terrain takes its timber over from the trees (from, to)</summary>
        public readonly float TerrainTreeEndFrom, TerrainTreeEndTo;
        /// <summary>how far tree cells stream from the nearer stream point</summary>
        public readonly float StreamReach;

        public ForestHandover(bool clumps, float clumpNear, float clumpFade, float clumpFar, float terrainTreeReach,
            float terrainTreeEndFrom, float terrainTreeEndTo, float streamReach)
        {
            Clumps = clumps; ClumpNear = clumpNear; ClumpFade = clumpFade; ClumpFar = clumpFar; TerrainTreeReach = terrainTreeReach;
            TerrainTreeEndFrom = terrainTreeEndFrom; TerrainTreeEndTo = terrainTreeEndTo; StreamReach = streamReach;
        }
    }

    /// <summary>
    /// The trees' LOD bands that TreeRenderer sets each tick.
    /// </summary>
    public static class TreeBands
    {
        // Mathf.Min and Max's argument order: a NaN first argument gives the second (Math's give NaN), as for -lod0 NaN
        static float Min(float a, float b) => a < b ? a : b;
        static float Max(float a, float b) => a > b ? a : b;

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

        /// <summary>m from the stream points that cells get their generated stems within (TS vegetationStemReach)</summary>
        public static float StemReach(float nearRadius) => nearRadius + 1000;

        /// <summary>the share of the stems' reach where they start handing over to the grown crowns</summary>
        public const float StemFadeFrom = 0.65f;

        /// <summary>
        /// Where the generated stems hand over to the detected crowns, m of horizontal distance from the camera: the stems
        /// dissolve tree by tree while each crown's area grows by its stand's stem ratio, so the drawn canopy holds. The band
        /// ends at <paramref name="stemReach"/> because inside it every stem's cell is built (TreeStream gives stems to a
        /// cell whose nearest point is in reach), and it starts past LOD2's edge for every Trees setting, so it is impostors
        /// on both sides. 1e8 (no stems drawn) puts it past any tree.
        /// </summary>
        public static (float From, float To) StemFade(float stemReach) => (stemReach * StemFadeFrom, stemReach);

        /// <summary>m past the far edge that tree cells stream to, so a cell is in before it fades in at the edge</summary>
        public const float StreamAhead = 250;

        /// <summary>
        /// The far handover for these edges and the Trees setting <paramref name="density"/>: the clumps (<see cref="Clumps.Band"/>)
        /// when they are on (<paramref name="clumps"/>, -noclumps off), the pack has cover levels to place them from and the trees
        /// end well short of <paramref name="clumpFar"/> (-clumpfar); else the terrain's timber takes over at the trees' far fade.
        /// </summary>
        public static ForestHandover Handover(TreeBandEdges e, float density, bool clumps, double clumpFar, bool cover)
        {
            bool on = Clumps.Band(density, out double near, out double fade, out double far, clumpFar) && clumps && cover;
            float f3 = FarFadeWidth(e.B3), stream = e.B3 + StreamAhead;
            if (!on) return new ForestHandover(false, 0, 0, 0, e.Far, e.B3 - f3, e.B3, stream);
            float n = (float)near, f = (float)fade, r = (float)far;
            return new ForestHandover(true, n, f, r, r, n - f, n + f, stream);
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
        /// the close trees' crossfade as a share of their reach: 13.6 to 18.4 m at 16 m. Both forms draw in it, and most of the
        /// trees within the far end of a wide one stand in it
        /// </summary>
        public const float CloseFade = 0.3f;
        /// <summary>m that crossfade is wide at least: 0.3 s at 10 m/s where a dense stand draws the edge in</summary>
        const float CloseFadeLeast = 3;

        /// <summary>m the close trees' crossfade ends at for their reach; and the reach for that end</summary>
        public static float CloseEnd(float reach, float fade) => reach + Max(CloseFadeLeast, reach * fade) / 2;
        public static float CloseReach(float end, float fade) => Min(end / (1 + fade / 2), end - CloseFadeLeast / 2);

        /// <summary>
        /// The close trees' band, from the camera to <paramref name="reach"/> m, crossfaded there over <paramref name="fade"/> of
        /// it into LOD0's full cards (<paramref name="near"/>, which starts at this band's fade for the species that have one:
        /// TreeKit.hlsl TreeNearBand);
        /// none when LOD0 is off or ends before the crossfade would, or the reach is shorter than half
        /// its own fade.
        /// </summary>
        public static TreeBand Close(TreeBand near, float reach, float fade = CloseFade)
        {
            float f = CloseEnd(reach, fade) - reach;
            bool on = near.FadeInStart < 0 && reach > f && reach + f < near.FadeOutStart;
            return on ? new TreeBand(near.FadeInStart, near.FadeInEnd, reach - f, reach + f) : TreeBand.None;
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

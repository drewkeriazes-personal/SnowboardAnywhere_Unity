using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The terms of the snow and terrain shaders' forward passes that a perf run can switch off, one bit each, so a slow terrain names the
    /// term behind it (port of the TS game/tools/terrain-terms.json). The values are the shader's `TERM_` bits.
    /// </summary>
    [Flags]
    public enum TerrainTerm
    {
        None = 0,
        /// <summary>the 20, 7 and 3 m drift relief in the snow's normal</summary>
        SnowBump = 1 << 0,
        Corduroy = 1 << 1,
        /// <summary>the rock and talus albedo, detail normal and roughness</summary>
        RockSurfaces = 1 << 2,
        /// <summary>the noise that moves the rock and talus edges, and the ledges' snow</summary>
        RockNoise = 1 << 3,
        /// <summary>the ungroomed snow's wind tone, ripples and grain</summary>
        SnowTone = 1 << 4,
        Glints = 1 << 5,
        CoverLevels = 1 << 6,
        Moguls = 1 << 7,
        TimberCrowns = 1 << 8,
        ShadowLookups = 1 << 9,
        OldTracks = 1 << 10,
        Chop = 1 << 11,
        /// <summary>the plants showing through a thin snowpack far off</summary>
        Plants = 1 << 12,
        /// <summary>the baked sky visibility (ambient occlusion)</summary>
        SkyVisibility = 1 << 13,
        /// <summary>a flat 0.9 albedo in place of the snow, rock and groomer blend; only part of "all detail off", as TS's</summary>
        PlainBase = 1 << 14,
        /// <summary>the drawn trees' shadows past the real shadow map: the shade map and the 4 m tree map</summary>
        TreeShade = 1 << 15,
        /// <summary>tracks and boot prints lit as the snow they are cut into, not plain Lambert and sky fill</summary>
        TrackLight = 1 << 16,
        /// <summary>a track's or print's walls' own shadow and the sky they hide</summary>
        TrenchShadow = 1 << 17,
        /// <summary>the blue rim along a cast shadow's soft edge on snow</summary>
        ShadowEdge = 1 << 18,
        /// <summary>the close-up relief maps: grain, clods, ice scratches, a track's streaks</summary>
        SnowDetail = 1 << 19,
        /// <summary>the tiller's fine ribs on a groomer</summary>
        CorduroyRibs = 1 << 20,
        /// <summary>ice drawn where the rider's snow is ice</summary>
        SnowIce = 1 << 21,
        /// <summary>the relief map's slopes and rock on the mountains past the resort</summary>
        FarRelief = 1 << 22,
        /// <summary>the mountains' shade from the horizon map</summary>
        MountainShade = 1 << 23,
        /// <summary>the day's ski lines on open snow</summary>
        SkiLines = 1 << 24,
        /// <summary>the sky the rider, the trees and what is built hide from the snow</summary>
        SkyShade = 1 << 25,
    }

    /// <summary>
    /// Switches terms of the terrain, track and boot print shaders off for a perf run.
    /// <see cref="TerrainTerm.None"/> is the shader every frame
    /// ships with: the keyword off, so its terms compile with no switch in them at all.
    /// </summary>
    public static class TerrainTerms
    {
        static readonly GlobalKeyword Keyword = GlobalKeyword.Create("_TERRAIN_TERMS");
        static readonly int OffId = Shader.PropertyToID("_TerrainTermsOff");

        public static void Set(TerrainTerm off)
        {
            Shader.SetGlobalInteger(OffId, (int)off);
            Shader.SetKeyword(Keyword, off != TerrainTerm.None);
        }
    }
}

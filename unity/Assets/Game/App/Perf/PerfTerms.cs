using System.Collections;
using System.Linq;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Terrain;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-perfTerms`: at a held view, the frame with one term of the terrain shader switched off at a time, each window between
    /// two of the shipped shader, so a slow terrain names the term behind it (port of game/tools/playperf.mjs --variants with
    /// terrain-terms.json). tools/perf_budgets.mjs takes each term's cost from the mean of its two shipped neighbours.
    /// </summary>
    static class PerfTerms
    {
        /// <summary>
        /// after a switch, before the window: the frames already queued drew the old shader. TS waited 1.5 s and 1 s for
        /// WebGL to relink the program; a player's variants are built ahead, so only the queue is left (PerfAblation's wait)
        /// </summary>
        const double SwitchSeconds = 0.3;
        /// <summary>each window, playperf.mjs's `quick`</summary>
        const double WindowSeconds = 3;

        /// <summary>TS's "all detail off": every term but the shadow lookups, on plain standard snow</summary>
        const TerrainTerm AllDetail = TerrainTerm.SnowBump | TerrainTerm.Corduroy | TerrainTerm.RockSurfaces | TerrainTerm.RockNoise
            | TerrainTerm.SnowTone | TerrainTerm.Glints | TerrainTerm.CoverLevels | TerrainTerm.Moguls | TerrainTerm.TimberCrowns
            | TerrainTerm.OldTracks | TerrainTerm.Chop | TerrainTerm.Plants | TerrainTerm.SkyVisibility | TerrainTerm.PlainBase
            | TerrainTerm.TreeShade | TerrainTerm.TrackLight | TerrainTerm.TrenchShadow | TerrainTerm.ShadowEdge | TerrainTerm.SnowDetail
            | TerrainTerm.CorduroyRibs | TerrainTerm.SnowIce | TerrainTerm.FarRelief | TerrainTerm.MountainShade
            | TerrainTerm.SkiLines | TerrainTerm.SkyShade;

        /// <summary>The rows in run order, TS's terrain-terms.json first, then the terms the Unity shader has beyond it.</summary>
        static readonly (string Label, TerrainTerm Off)[] Rows =
        {
            ("all detail off (plain standard snow)", AllDetail),
            ("snow bump normal (3 fbm2G)", TerrainTerm.SnowBump),
            ("corduroy", TerrainTerm.Corduroy),
            ("rock + talus surfaces", TerrainTerm.RockSurfaces),
            ("rock threshold noise (bn, bn2, ledge)", TerrainTerm.RockNoise),
            ("snow tone (wind, ripple, grain)", TerrainTerm.SnowTone),
            ("glints", TerrainTerm.Glints),
            ("cover levels (coverForest)", TerrainTerm.CoverLevels),
            ("tree shade map + 4 m tree shadows", TerrainTerm.TreeShade),
            ("moguls", TerrainTerm.Moguls),
            ("timber crowns", TerrainTerm.TimberCrowns),
            ("shadow lookups (receive, for reference)", TerrainTerm.ShadowLookups),
            ("old tracks", TerrainTerm.OldTracks),
            ("chop", TerrainTerm.Chop),
            ("plants through the snowpack", TerrainTerm.Plants),
            ("sky visibility (baked AO)", TerrainTerm.SkyVisibility),
            ("track light", TerrainTerm.TrackLight),
            ("track wall shadows", TerrainTerm.TrenchShadow),
            ("shadow edge rim", TerrainTerm.ShadowEdge),
            ("snow relief maps", TerrainTerm.SnowDetail),
            ("corduroy ribs", TerrainTerm.CorduroyRibs),
            ("ice patches", TerrainTerm.SnowIce),
            ("far relief (the mountains past the resort)", TerrainTerm.FarRelief),
            ("mountain shade", TerrainTerm.MountainShade),
            ("ski lines", TerrainTerm.SkiLines),
            ("sky shade (rider, trees, built)", TerrainTerm.SkyShade),
        };

        /// <summary>
        /// A shipped window, then per term: the term off, its window, the shipped shader, a window that is also the next
        /// term's "before". Into the row's <see cref="PerfRow.terms"/>; the shipped shader is back at the end, thrown or not.
        /// </summary>
        public static IEnumerator Measure(PerfProbe probe, PerfRow row, RideScene scene)
        {
            yield return Window(probe, row, AblationWindow.Shipped);
            // the Shadows setting turns the sun's off (GraphicsApply.SunShadows): the shipped variant has no lookup to save
            bool shadows = scene.Sky.Sun.shadows != LightShadows.None;
            foreach (var (label, off) in Rows.Where(r => shadows || r.Off != TerrainTerm.ShadowLookups))
            {
                TerrainTerms.Set(off);
                try
                {
                    yield return PerfRun.Wait(SwitchSeconds);
                    yield return Window(probe, row, label);
                }
                finally { TerrainTerms.Set(TerrainTerm.None); }
                yield return PerfRun.Wait(SwitchSeconds);
                yield return Window(probe, row, AblationWindow.Shipped);
            }
        }

        static IEnumerator Window(PerfProbe probe, PerfRow row, string label)
        {
            var measured = new PerfRow();
            yield return probe.Measure(measured, WindowSeconds);
            row.terms.Add(AblationWindow.Of(label, measured));
        }
    }
}

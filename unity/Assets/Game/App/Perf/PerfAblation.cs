using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Vfx;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-perfAblate`: at a held view, the frame with each scene group hidden in turn and without the shadow pass, so a
    /// budget break names the system behind it (port of game/tools/playperf.mjs --ablate). A group is a child of the
    /// ride scene with something drawn; it keeps updating while hidden, as a three.js group with `visible` false did.
    /// </summary>
    static class PerfAblation
    {
        /// <summary>after a switch, before the window: the frames already queued drew the old scene (playperf.mjs waits 300 ms)</summary>
        const double SwitchSeconds = 0.3;
        /// <summary>each window, playperf.mjs's `quick`</summary>
        const double WindowSeconds = 3;

        /// <summary>The base window, then one per group, into the row's <see cref="PerfRow.ablation"/>.</summary>
        public static IEnumerator Measure(PerfProbe probe, PerfRow row, RideScene scene, Camera cam)
        {
            var all = new PerfRow();
            yield return probe.Measure(all, WindowSeconds);
            row.ablation.Add(AblationWindow.Of(AblationWindow.AllDrawn, all));
            foreach (var (name, hide) in Groups(scene, cam))
            {
                var hidden = new PerfRow();
                hide(true);
                try
                {
                    yield return PerfRun.Wait(SwitchSeconds);
                    yield return probe.Measure(hidden, WindowSeconds);
                }
                finally { hide(false); }
                row.ablation.Add(AblationWindow.Of(name, hidden));
            }
        }

        /// <summary>
        /// Each child of the scene with something drawn, and the shadow pass. Hiding sets what was found back on show, so
        /// a switch the game had off stays off. Found per view: the chunks and cells drawn differ from view to view.
        /// </summary>
        static IEnumerable<(string Name, Action<bool> Hide)> Groups(RideScene scene, Camera cam)
        {
            foreach (Transform child in scene.transform)
            {
                // drawn now: active, enabled and not already forced off (none in the game is; only this switches it)
                var drawn = child.GetComponentsInChildren<Renderer>().Where(r => r.enabled && !r.forceRenderingOff).ToList();
                // the forest (trees, rocks, shrubs, clumps) and the snow effects draw through the Graphics API and a pass
                var trees = child.GetComponent<TreeRenderer>();
                var vfx = child.GetComponent<SnowVfx>();
                bool treesDrawn = trees != null && trees.drawTrees, vfxDrawn = vfx != null && vfx.enabled;
                if (drawn.Count == 0 && !treesDrawn && !vfxDrawn) continue;
                yield return (child.name, hidden =>
                {
                    // a renderer freed while hidden is skipped (Unity's null)
                    foreach (var r in drawn) if (r != null) r.forceRenderingOff = hidden;
                    if (treesDrawn) trees.drawTrees = !hidden;
                    // its Init runs once, so OnEnable after OnDisable only enqueues the pass again
                    if (vfxDrawn) vfx.enabled = !hidden;
                });
            }

            // the Shadows setting turns the sun's off (GraphicsApply.SunShadows), so there is no pass to time
            if (scene.Sky.Sun.shadows == LightShadows.None) yield break;
            var data = cam.GetUniversalAdditionalCameraData();
            // no keep-the-old-map switch in URP (TS turned off shadowMap.autoUpdate): this is the passes and the lookups
            if (data.renderShadows) yield return (AblationWindow.ShadowPass, hidden => data.renderShadows = !hidden);
        }
    }
}

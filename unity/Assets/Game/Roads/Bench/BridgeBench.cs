using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using Unity.Profiling;
using UnityEngine;

namespace SnowboardAnywhere.Game.Roads.Bench
{
    /// <summary>
    /// FEAT-443 (U-54): what the bridges cost in draw calls, in a player (the render counters stay at 0 in batchmode).
    /// At each view (Vail Village from 400 m up, where most of the 86 bridges are; a run bridge from the snow) it waits for
    /// the terrain to settle, then reads URP's "Draw Calls Count" over 20 frames with the bridges shown and 20 hidden; the
    /// difference is the bridges' forward pass, depth prepass and shadow cascades. A screenshot of each view goes beside
    /// the log. Arguments: -packs dir, -out dir (default beside the exe). Logs "BridgeBench:" lines and quits.
    /// </summary>
    public sealed class BridgeBench : MonoBehaviour
    {
        public const int Budget = 20;
        public TerrainLod terrain;
        public Roads roads;
        public Bridges bridges;
        public Camera cam;

        static readonly EyePose[] Views =
        {
            new EyePose { id = "village", x = -1500, y = 2600, h = 20, pitch = -22, fov = 60, eye = 400 },
            new EyePose { id = "run-bridge", x = 646, y = -1846, h = 345, pitch = -6, fov = 60, eye = 2 },
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PacksFromArgs()
        {
            string p = Arg("-packs");
            if (p != null) Environment.SetEnvironmentVariable("SBA_PACKS", Path.GetFullPath(p)); // TerrainLod opens vail from it at Start
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        IEnumerator Start()
        {
            string outDir = Path.GetFullPath(Arg("-out") ?? Path.Combine(Application.dataPath, ".."));
            Directory.CreateDirectory(outDir);
            yield return null; // TerrainLod.Start has opened the pack
            var stream = terrain.Tiles;
            bridges.Init(stream.Reader);
            roads.decks = bridges.Decks;
            roads.Init(terrain);
            using var calls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            using var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            int code = 0;
            foreach (var v in Views)
            {
                terrain.Finish();
                EyeCamera.Place(cam, v, stream.GroundNow);
                float t0 = Time.realtimeSinceStartup;
                do yield return null; while (!terrain.Settled && Time.realtimeSinceStartup - t0 < 180);
                for (int i = 0; i < 30; i++) yield return null; // the dips under the new fine tiles (Bridges.Update every 0.5 s)
                ScreenCapture.CaptureScreenshot(Path.Combine(outDir, $"bridges-{v.id}.png"));
                var on = new long[20];
                var off = new long[20];
                for (int i = 0; i < 20; i++) { yield return null; on[i] = calls.LastValue; }
                bridges.gameObject.SetActive(false);
                for (int i = 0; i < 20; i++) { yield return null; off[i] = calls.LastValue; }
                long b = batches.LastValue;
                bridges.gameObject.SetActive(true);
                yield return null;
                long a = Median(on), z = Median(off), cost = a - z;
                Debug.Log(string.Format(CultureInfo.InvariantCulture,
                    "BridgeBench: {0}: {1} bridges ({2} vertices in one mesh); draw calls with bridges {3} (min {4}, max {5}), without {6} (batches {7}); the bridges cost {8} draw calls: {9}",
                    v.id, bridges.Count, bridges.Mesh.vertexCount, a, on.Min(), on.Max(), z, b, cost, cost < Budget ? "under " + Budget : "OVER " + Budget));
                if (cost >= Budget || a == 0) code = 1;
            }
            Debug.Log($"BridgeBench: done, {(code == 0 ? "ok" : "FAILED")}");
            Application.Quit(code);
        }

        static long Median(long[] a) { var s = (long[])a.Clone(); Array.Sort(s); return s[s.Length / 2]; }
    }
}

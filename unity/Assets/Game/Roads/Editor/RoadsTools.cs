// FEAT-443 (U-54): the bridges' draw calls, measured on the GPU. From the repo root (batchmode without -quit or
// -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.Roads.EditorTools.RoadsTools.BridgeDrawCalls -logFile -
//     [-size 1280x720] [-out <dir>] [-packs <dir>]
// For each view (Vail Village from 400 m up, where most bridges are; a run bridge from the snow) it renders the scene
// with the bridges shown and hidden and logs the draw calls of each (URP's "Draw Calls Count" render counter and
// UnityStats) and the difference, which is what the bridges cost: their forward pass, depth prepass and shadow
// cascades. Writes bridges-<view>.jpg into -out (default docs/compare/unity/vail/bridges/). Exit 1 over 20.
using System;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.World;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;

namespace SnowboardAnywhere.Game.Roads.EditorTools
{
    public static class RoadsTools
    {
        const int Budget = 20;

        static readonly EyePose[] Views =
        {
            new EyePose { id = "village", x = -1500, y = 2600, h = 20, pitch = -22, fov = 60, eye = 400 },
            new EyePose { id = "run-bridge", x = 646, y = -1846, h = 345, pitch = -6, fov = 60, eye = 2 },
        };

        public static void BridgeDrawCalls()
        {
            int code = 1;
            try { code = Measure(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int Measure()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outDir = Path.GetFullPath(Path.Combine(repo, Arg("-out") ?? Path.Combine("docs", "compare", "unity", "vail", "bridges")));
            Directory.CreateDirectory(outDir);
            string[] wh = (Arg("-size") ?? "1280x720").Split('x');
            ShaderUtil.allowAsyncCompilation = false;
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            var stream = PackStream.Open("vail", Arg("-packs"));
            var cam = StillCapture.MakeScene(stream, out var terrain);
            var bridges = new GameObject("Bridges").AddComponent<Bridges>();
            bridges.Init(stream.Reader);
            var roads = new GameObject("Roads").AddComponent<Roads>();
            roads.decks = bridges.Decks;
            roads.Init(terrain);
            var rt = new RenderTexture(int.Parse(wh[0]), int.Parse(wh[1]), 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            int code = 0;
            foreach (var v in Views)
            {
                EyeCamera.Place(cam, v, stream.GroundNow);
                StillCapture.Settle(terrain, cam);
                roads.Tick(cam.transform.position);
                var (px, py, _) = WorldFrame.ToPack(cam.transform.position);
                bridges.Maintain(1, px, py);
                var on = Count(cam, rt, out var tex);
                File.WriteAllBytes(Path.Combine(outDir, $"bridges-{v.id}.jpg"), tex.EncodeToJPG(90));
                UnityEngine.Object.DestroyImmediate(tex);
                bridges.gameObject.SetActive(false);
                var off = Count(cam, rt, out tex);
                UnityEngine.Object.DestroyImmediate(tex);
                bridges.gameObject.SetActive(true);
                long cost = on.counter - off.counter;
                Debug.Log(string.Format(CultureInfo.InvariantCulture,
                    "RoadsTools: {0}: {1} bridges ({2} vertices in one mesh); draw calls with bridges {3} (UnityStats {4}, batches {5}), without {6} (UnityStats {7}); the bridges cost {8}: {9}",
                    v.id, bridges.Count, bridges.Mesh.vertexCount, on.counter, on.stats, on.batches, off.counter, off.stats, cost, cost < Budget ? "under " + Budget : "OVER " + Budget));
                if (cost >= Budget || on.counter == 0) code = 1;
            }
            rt.Release();
            return code;
        }

        static (long counter, int stats, int batches) Count(Camera cam, RenderTexture rt, out Texture2D tex)
        {
            UnityEngine.Object.DestroyImmediate(StillCapture.Render(cam, rt)); // warm: shaders and buffers
            using var rec = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            tex = StillCapture.Render(cam, rt);
            return (rec.CurrentValue, UnityStats.drawCalls, UnityStats.batches);
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }
    }
}

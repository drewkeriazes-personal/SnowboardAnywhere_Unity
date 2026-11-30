// U-12 spike scene and compare stills. From the repo root, on the GPU (no -nographics):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Spike.Trees.EditorTools.SpikeTreesCapture.Run -logFile -
// It (re)builds Assets/Scenes/SpikeTrees.unity, loads the pack (SBA_PACKS or the repo's packs/), renders each view of
// docs/compare/<pack>/<spot>/spot.json (-spot <slug>, default mid-vail-wildwood) with the TS eye camera, 1280 x 720,
// into docs/compare/unity/<pack>/<spot>/eye-<view>.png, and logs the frame time, the instances drawn and the buffer memory
// (also written to stats.json there).
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Spike.Trees.EditorTools
{
    public static class SpikeTreesCapture
    {
        const string ScenePath = "Assets/Scenes/SpikeTrees.unity", Dir = "Assets/Spike/Trees/";
        const int Width = 1280, Height = 720, TimedFrames = 60;
        // the TS overcast sky and haze (shoot_spots with weather=overcast), sRGB
        static readonly Color Sky = new Color(0.76f, 0.77f, 0.80f);

        [MenuItem("Spike/Trees/Build scene")]
        public static void BuildScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.00011f;
            RenderSettings.fogColor = Sky;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = Sky;

            var cam = new GameObject("Eye camera", typeof(Camera)).GetComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Sky;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 30000;

            var spike = new GameObject("Trees (spike)").AddComponent<TreeSpike>();
            spike.cull = AssetDatabase.LoadAssetAtPath<ComputeShader>(Dir + "Shaders/TreeCull.compute");
            spike.treeShader = AssetDatabase.LoadAssetAtPath<Shader>(Dir + "Shaders/TreeMesh.shader");
            spike.impostorShader = AssetDatabase.LoadAssetAtPath<Shader>(Dir + "Shaders/TreeImpostor.shader");
            spike.groundShader = AssetDatabase.LoadAssetAtPath<Shader>(Dir + "Shaders/Ground.shader");
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        static string Arg(string name, string fallback)
        {
            var a = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }

        static double Num(Dictionary<string, object> o, string k, double fallback) => o.TryGetValue(k, out var v) && v is double d ? d : fallback;

        public static void Run()
        {
            int exit = 1;
            try { Capture(Arg("-spot", "mid-vail-wildwood")); exit = 0; }
            catch (System.Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(exit);
        }

        static void Capture(string spotSlug)
        {
            BuildScene();
            var spike = Object.FindFirstObjectByType<TreeSpike>();
            var cam = Camera.main;
            var load = Stopwatch.StartNew();
            spike.Load();
            Debug.Log($"[trees] loaded in {load.ElapsedMilliseconds} ms; GPU buffers {spike.BufferBytes / 1048576.0:F1} MB ({spike.Forest.Trees.Length} trees x {TreeGpu.Stride} B)");

            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            var spot = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(repo, "docs", "compare", spike.slug, spotSlug, "spot.json")));
            string outDir = Path.Combine(repo, "docs", "compare", "unity", spike.slug, spotSlug);
            Directory.CreateDirectory(outDir);
            SavePng(spike.Atlas, Path.Combine(Application.temporaryCachePath, "tree-atlas.png"));

            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var stats = new StringBuilder("{\n  \"views\": [\n");
            var views = ((List<object>)spot["views"]).Cast<Dictionary<string, object>>().ToList();
            foreach (var v in views)
            {
                // the TS eye camera (ChaseCamera.setEye): heading clockwise from north, pitch up, vertical FOV, eye m above the ground
                var eye = v.TryGetValue("eye", out var e) ? (Dictionary<string, object>)e : new Dictionary<string, object>();
                var game = (Dictionary<string, object>)spot["game"];
                double x = Num(eye, "x", Num(v, "x", Num(game, "x", 0))), y = Num(eye, "y", Num(v, "y", Num(game, "y", 0)));
                float h = (float)Num(eye, "h", Num(v, "h", Num(v, "heading", 0))), pitch = (float)Num(eye, "pitch", Num(v, "pitch", 0));
                float fov = (float)Num(eye, "fov", Num(v, "fov", 75)), height = (float)Num(eye, "eye", 1.7);
                cam.transform.SetPositionAndRotation(new Vector3((float)x, (float)spike.Pack.DemHeight(x, y) + height, (float)y), Quaternion.Euler(-pitch, h, 0));
                cam.fieldOfView = fov;

                Render(spike, cam, rt, true);
                SavePng(rt, Path.Combine(outDir, $"eye-{v["id"]}.png"));
                var drawn = spike.DrawnCounts();
                uint near = 0;
                for (int d = 0; d < TreeKit.Count; d++) near += drawn[d];
                uint imp = drawn[TreeKit.Count];
                double withTrees = Timed(spike, cam, rt, true), ground = Timed(spike, cam, rt, false);
                Debug.Log($"[trees] {spotSlug}/{v["id"]}: {near} near + {imp} impostors drawn; frame {withTrees:F2} ms with trees, {ground:F2} ms ground only");
                { // DIAG (temporary)
                    float nd = spike.nearDist;
                    spike.nearDist = 0; double impOnly = Timed(spike, cam, rt, true);
                    spike.nearDist = nd; float fe = spike.farEnd; spike.farEnd = nd; double nearOnly = Timed(spike, cam, rt, true); spike.farEnd = fe;
                    var sw = Stopwatch.StartNew(); for (int i = 0; i < TimedFrames; i++) spike.Draw(cam); AsyncGPUReadback.Request(rt).WaitForCompletion();
                    Debug.Log($"[trees] DIAG {v["id"]}: impostors-only {impOnly:F2} ms, near-only {nearOnly:F2} ms, cull-only {sw.Elapsed.TotalMilliseconds / TimedFrames:F2} ms");
                }
                stats.Append($"    {{ \"id\": \"{v["id"]}\", \"near\": {near}, \"impostors\": {imp}, \"perSpecies\": [{string.Join(", ", drawn.Take(TreeKit.Count))}], \"frameMs\": {withTrees:F2}, \"groundOnlyMs\": {ground:F2} }}{(v == views[views.Count - 1] ? "" : ",")}\n");
            }
            stats.Append($"  ],\n  \"trees\": {spike.Forest.Trees.Length}, \"crowns\": {spike.Forest.Crowns}, \"stems\": {spike.Forest.StemCount}, \"cells\": {spike.Forest.Cells.Length},\n");
            stats.Append($"  \"bufferMB\": {spike.BufferBytes / 1048576.0:F1}, \"gpu\": \"{SystemInfo.graphicsDeviceName}\", \"api\": \"{SystemInfo.graphicsDeviceType}\", \"size\": \"{Width}x{Height}\"\n}}\n");
            File.WriteAllText(Path.Combine(outDir, "stats.json"), stats.ToString());
            rt.Release();
        }

        static void Render(TreeSpike spike, Camera cam, RenderTexture rt, bool trees)
        {
            if (trees) spike.Draw(cam);
            var req = new RenderPipeline.StandardRequest { destination = rt };
            RenderPipeline.SubmitRenderRequest(cam, req);
        }

        /// <summary>wall ms per frame over TimedFrames back-to-back renders, waited out on the GPU: GPU-bound, so near the GPU time</summary>
        static double Timed(TreeSpike spike, Camera cam, RenderTexture rt, bool trees)
        {
            Render(spike, cam, rt, trees);
            AsyncGPUReadback.Request(rt).WaitForCompletion();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < TimedFrames; i++) Render(spike, cam, rt, trees);
            AsyncGPUReadback.Request(rt).WaitForCompletion();
            return sw.Elapsed.TotalMilliseconds / TimedFrames;
        }

        static void SavePng(RenderTexture rt, string path)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log($"[trees] wrote {path}");
        }
    }
}

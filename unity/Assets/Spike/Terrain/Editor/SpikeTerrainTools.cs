// FEAT-403 (U-11 spike): the SpikeTerrain scene from code, and a batchmode still from a compare spot's eye camera.
// From the repo root (real GPU: batchmode without -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Spike.Terrain.Editor.SpikeTerrainTools.Capture -logFile -
//     [-spot vail/china-bowl-north-rim] [-view southwest] [-size 1280x720] [-out docs/compare/unity/<spot>] [-packs <dir>]
//   writes unity-eye-<view>.png and far-ring.png, and logs "SpikeTerrain:" lines with the build and frame times.
//   ...SpikeTerrainTools.BuildScene writes Assets/Scenes/SpikeTerrain.unity (also Tools > Spike > Build terrain scene).
// Packs come from -packs, else SBA_PACKS, else ../packs beside the repo (read only).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Spike.Terrain.Editor
{
    public static class SpikeTerrainTools
    {
        const string ScenePath = "Assets/Scenes/SpikeTerrain.unity";
        const string MaterialPath = "Assets/Spike/Terrain/SpikeTerrain.mat";
        const float EyeHeight = 1.7f; // TS ChaseCamera.setEye default

        /// <summary>a spot view's eye pose: pack metres, heading clockwise from north, pitch up, vertical FOV (degrees)</summary>
        struct Pose { public string id; public double x, y, h, pitch, fov; }

        [MenuItem("Tools/Spike/Build terrain scene")]
        public static void BuildScene()
        {
            var (terrain, cam) = MakeScene("", "vail"); // the scene keeps no machine path
            terrain.Init();
            Place(cam, terrain.Pack, ReadPose(Path.Combine(RepoRoot(), "docs", "compare", "vail", "china-bowl-north-rim", "spot.json"), null));
            EditorSceneManager.SaveScene(terrain.gameObject.scene, ScenePath);
            Debug.Log($"SpikeTerrain: wrote {ScenePath}");
        }

        public static void Capture()
        {
            int code = 1;
            try { code = RunCapture(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int RunCapture()
        {
            string spot = Arg("-spot", "vail/china-bowl-north-rim"), view = Arg("-view", null);
            string[] wh = Arg("-size", "1280x720").Split('x');
            int w = int.Parse(wh[0]), h = int.Parse(wh[1]);
            string repo = RepoRoot();
            string outDir = Path.GetFullPath(Path.Combine(repo, Arg("-out", Path.Combine("docs", "compare", "unity", Path.GetFileName(spot)))));
            Directory.CreateDirectory(outDir);
            var pose = ReadPose(Path.Combine(repo, "docs", "compare", spot, "spot.json"), view);
            string slug = spot.Split('/')[0];

            var total = Stopwatch.StartNew();
            var (terrain, cam) = MakeScene(Arg("-packs", ""), slug);
            terrain.maxBuilds = int.MaxValue;
            terrain.Init();
            Debug.Log($"SpikeTerrain: pack {terrain.Pack.Dir} build {terrain.Pack.Meta.Build}");
            Place(cam, terrain.Pack, pose);
            var settle = Stopwatch.StartNew();
            int ticks = 0;
            while (true)
            {
                terrain.Tick(cam.transform.position);
                ticks++;
                if (terrain.Settled) break;
                if (settle.Elapsed.TotalSeconds > 600) { Debug.LogError("SpikeTerrain: not settled after 600 s"); return 1; }
                if (terrain.Tiles.Pending > 0) Thread.Sleep(2);
            }
            Debug.Log($"SpikeTerrain: settled in {settle.Elapsed.TotalMilliseconds:F0} ms over {ticks} ticks ({total.Elapsed.TotalMilliseconds:F0} ms from the pack load); " +
                $"{terrain.Selected} chunks selected ({terrain.FarChunks} on the far set, deepest level {terrain.MaxLevelSelected}), {terrain.Built} drawn, {terrain.Triangles} triangles; " +
                $"chunk builds {terrain.BuildMs:F0} ms on the main thread, tile reads and decodes {terrain.Tiles.DecodeMs:F0} ms over the workers ({terrain.Tiles.Loaded} tiles, {terrain.Tiles.Failed} failed)");

            string still = Path.Combine(outDir, $"unity-eye-{pose.id}.png");
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            Save(Render(cam, rt), still);
            Debug.Log($"SpikeTerrain: wrote {still}");

            // frame time: N renders of the settled view, then a readback that waits for the GPU; CPU submit + GPU, an upper bound
            const int frames = 120;
            Render(cam, rt);
            var ft = Stopwatch.StartNew();
            for (int i = 0; i < frames; i++) Submit(cam, rt);
            UnityEngine.Object.DestroyImmediate(Render(cam, rt));
            Debug.Log($"SpikeTerrain: {ft.Elapsed.TotalMilliseconds / (frames + 1):F2} ms per frame at {w}x{h} over {frames + 1} renders (submit + GPU, batchmode, {SystemInfo.graphicsDeviceName})");

            // the far ring: the same chunk selection (focus at the spot), seen from 140 km up with each LOD level tinted
            terrain.material.SetFloat("_LevelTint", 1);
            var pack = terrain.Pack;
            var far = (pack.Far ?? pack.Mid).Meta;
            cam.transform.SetPositionAndRotation(new Vector3((float)((far.MinX + far.MaxX) / 2), 140000, (float)((far.MinY + far.MaxY) / 2)), Quaternion.Euler(90, 0, 0));
            cam.fieldOfView = 90; cam.farClipPlane = 400000;
            Save(Render(cam, rt), Path.Combine(outDir, "far-ring.png"));
            terrain.material.SetFloat("_LevelTint", 0);
            Debug.Log($"SpikeTerrain: wrote {Path.Combine(outDir, "far-ring.png")}");
            rt.Release();
            return 0;
        }

        static (ChunkTerrain, Camera) MakeScene(string packsDir, string slug)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("SnowboardAnywhere/SpikeTerrain"));
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }
            var camGo = new GameObject("Eye camera", typeof(Camera)) { tag = "MainCamera" };
            var cam = camGo.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.42f, 0.62f, 0.88f);
            cam.nearClipPlane = 0.5f; cam.farClipPlane = 300000; // TS PerspectiveCamera(.., 0.5, 300000)
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, 0.97f, 0.92f);
            sun.transform.rotation = Quaternion.Euler(32, 330, 0); // from the south-south-east, as the TS still's shadows fall
            var terrain = new GameObject("Terrain").AddComponent<ChunkTerrain>();
            terrain.material = mat;
            terrain.packsDir = packsDir;
            terrain.slug = slug;
            return (terrain, cam);
        }

        /// <summary>TS ChaseCamera.placeEye: the ground under the spot plus the eye height; heading clockwise from north</summary>
        static void Place(Camera cam, PackReader pack, Pose p)
        {
            foreach (var s in pack.Sets)
            {
                int tx = (int)Math.Floor((p.x - s.Meta.MinX) / s.Size), ty = (int)Math.Floor((p.y - s.Meta.MinY) / s.Size);
                if (s.Contains(p.x, p.y) && !s.IsLoaded(tx, ty)) s.LoadTile(tx, ty);
            }
            double ground = pack.DemHeight(p.x, p.y);
            cam.transform.SetPositionAndRotation(new Vector3((float)p.x, (float)(ground + EyeHeight), (float)p.y), Quaternion.Euler((float)-p.pitch, (float)p.h, 0));
            cam.fieldOfView = (float)p.fov;
            Debug.Log($"SpikeTerrain: eye at x {p.x} y {p.y} ground {ground:F2} m, heading {p.h}, pitch {p.pitch}, fov {p.fov}");
        }

        /// <summary>shoot_spots.mjs's pose: the view's x, y, h, pitch, fov, else the spot's game x, y and the heading</summary>
        static Pose ReadPose(string spotJson, string view)
        {
            var spec = (Dictionary<string, object>)Json.Parse(File.ReadAllText(spotJson));
            var game = spec.TryGetValue("game", out var g) ? g as Dictionary<string, object> : null;
            Dictionary<string, object> v = null;
            foreach (var o in (List<object>)spec["views"])
            {
                var d = (Dictionary<string, object>)o;
                if (view == null || (string)d["id"] == view) { v = d; break; }
            }
            if (v == null) throw new ArgumentException($"{spotJson} has no view {view}");
            double Num(Dictionary<string, object> d, string k, double fb) => d != null && d.TryGetValue(k, out var x) && x is double n ? n : fb;
            return new Pose
            {
                id = (string)v["id"],
                x = Num(v, "x", Num(game, "x", 0)), y = Num(v, "y", Num(game, "y", 0)),
                h = Num(v, "h", Num(v, "heading", 0)), pitch = Num(v, "pitch", 0), fov = Num(v, "fov", 75),
            };
        }

        static void Submit(Camera cam, RenderTexture rt)
        {
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
        }

        static Texture2D Render(Camera cam, RenderTexture rt)
        {
            Submit(cam, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            return tex;
        }

        static void Save(Texture2D tex, string path)
        {
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        static string RepoRoot() => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        static string Arg(string name, string fallback)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }
    }
}

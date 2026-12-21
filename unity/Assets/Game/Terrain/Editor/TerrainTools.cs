// FEAT-430 (U-41): the terrain's seam check and its hitch bench. From the repo root (the project closed in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.Terrain.EditorTools.TerrainTools.SeamCheck -logFile -
//     [-view aerial] [-size 1920x1080] [-out <dir>] [-packs <dir>]
//   On the GPU (no -quit, no -nographics). For each view of Assets/Game/Terrain/Editor/views.json (U-14's: vail-start,
//   born-free, slot-corner, aerial, the 700 m aerial of TS canopy-views.json): settles the terrain at the eye camera,
//   runs TerrainLod.SeamCheck (the drawn heights on both sides of every chunk edge), renders eye-<view> as it looks and
//   lod-<view> with each LOD level tinted, the quad grid and chunk borders drawn, the skirts hidden and a magenta clear
//   colour, then counts magenta pixels below the skyline (holes). Writes into -out (default
//   docs/compare/unity/vail/terrain-lod/). Exits 1 on any hole or any edge stepping more than 1 mm.
//   ...TerrainTools.BuildScene (with -quit) writes Assets/Scenes/Terrain.unity: eye camera, sun, TerrainLod, TerrainRide.
//   ...TerrainTools.BuildPlayer (with -quit) builds that scene to unity/Builds/TerrainBench/TerrainBench.exe (gitignored);
//   run it with -packs <dir> [-speed 15] [-out log.json] for the hitch log (see TerrainRide).
// All three keep StillCapture's flat light, not the sky: the seam check counts holes as clear-colour pixels and reads the
// depth probe's pure green and red, and the sky's pass paints the sky into every far pixel and hazes the rest; its eye
// still is context for the seam numbers, not a look compare (StillCapture's spots are). The bench saves its scene, and
// SkyRig builds its clock, light and pass at run time (SkyRig.Create), so a saved rig would draw nothing.
using System;
using System.Collections.Generic;
using System.IO;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Terrain.Bench;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTools
{
    public static class TerrainTools
    {
        static CommandArgs Args => CommandArgs.Current;

        const string ViewsPath = "Assets/Game/Terrain/Editor/views.json";
        public const string ScenePath = "Assets/Scenes/Terrain.unity";
        const string PlayerPath = "Builds/TerrainBench/TerrainBench.exe";
        static readonly Color32 Hole = new Color32(255, 0, 255, 255);

        public static void SeamCheck()
        {
            int code = 1;
            try { code = Seams(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int Seams()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outDir = Path.GetFullPath(Path.Combine(repo, Args.Get("-out") ?? Path.Combine("docs", "compare", "unity", "vail", "terrain-lod")));
            Directory.CreateDirectory(outDir);
            var (w, h) = Args.Size(1920, 1080);

            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stream = PackStream.Open("vail");
            var cam = StillCapture.MakeScene(stream, out var terrain);
            var look = terrain.material;
            var debug = new Material(look);
            debug.SetFloat("_LevelTint", 1);
            debug.SetFloat("_HideSkirts", 1);
            var sky = cam.backgroundColor;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var crisp = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 1 };
            int code = 0;
            string only = RunOptions.Current.View;
            foreach (var pose in Views(Path.Combine(Application.dataPath, "..", ViewsPath)))
            {
                if (only != null && pose.id != only) continue;
                terrain.Finish();
                EyeCamera.Place(cam, pose, stream.GroundNow);
                var t0 = DateTime.UtcNow;
                StillCapture.Settle(terrain, cam);
                double settleMs = (DateTime.UtcNow - t0).TotalMilliseconds;
                var (worst, over, points) = terrain.SeamCheck();

                Save(StillCapture.Render(cam, rt), Path.Combine(outDir, $"eye-{pose.id}.png"));
                Debug.Log($"TerrainTools: {pose.id} _CameraDepthTexture: {DepthCheck(cam, rt)}");
                foreach (var c in terrain.Shown) c.Renderer.sharedMaterial = debug;
                cam.backgroundColor = Hole;
                var tex = StillCapture.Render(cam, crisp);
                var (holes, ground) = CountHoles(tex);
                Save(tex, Path.Combine(outDir, $"lod-{pose.id}.png"));
                foreach (var c in terrain.Shown) c.Renderer.sharedMaterial = look;
                cam.backgroundColor = sky;

                bool ok = holes == 0 && over == 0;
                if (!ok) code = 1;
                Debug.Log($"TerrainTools: {pose.id} ({pose}): {terrain.Built} chunks drawn, levels to {terrain.MaxLevelShown}, {terrain.Triangles:N0} triangles, " +
                          $"settled in {settleMs:F0} ms (worker builds {terrain.BuildMs:F0} ms summed, main thread uploads {terrain.UploadMs:F0} ms, stitching {terrain.StitchMs:F0} ms so far); " +
                          $"edges: {points:N0} points, worst step {worst * 1000:F3} mm, {over} over 1 mm; holes (skirts hidden): {holes} px of {ground:N0} ground px: {(ok ? "no seams" : "SEAMS")}");
            }
            rt.Release();
            crisp.Release();
            return code;
        }

        /// <summary>
        /// For U-56's sky pass: render with the camera's depth texture on and a quad in front of the camera, drawn after
        /// the opaques, that paints green where _CameraDepthTexture is nearer than the far plane (DepthProbe.shader).
        /// </summary>
        static string DepthCheck(Camera cam, RenderTexture rt)
        {
            var data = cam.GetUniversalAdditionalCameraData();
            bool was = data.requiresDepthTexture;
            data.requiresDepthTexture = true;
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.GetComponent<MeshRenderer>().sharedMaterial = new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Game/Terrain/Editor/DepthProbe.shader"));
            float h = 2.4f * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad / 2);
            quad.transform.SetParent(cam.transform, false);
            quad.transform.localPosition = new Vector3(0, 0, 1);
            quad.transform.localScale = new Vector3(h * cam.aspect * 1.2f, h, 1);
            var tex = StillCapture.Render(cam, rt);
            Object.DestroyImmediate(quad);
            data.requiresDepthTexture = was;
            int green = 0, red = 0;
            foreach (var p in tex.GetPixels32()) { if (p.g > 200 && p.r < 50) green++; else if (p.r > 200 && p.g < 50) red++; }
            Object.DestroyImmediate(tex);
            return $"{green:N0} px nearer than the far plane, {red:N0} px at it (the sky), {rt.width * rt.height - green - red:N0} other";
        }
        /// <summary>clear-colour pixels under the first ground pixel of their column: where the sky shows through the ground</summary>
        static (int holes, int ground) CountHoles(Texture2D tex)
        {
            var px = tex.GetPixels32();
            int w = tex.width, h = tex.height, holes = 0, ground = 0;
            for (int x = 0; x < w; x++)
            {
                bool below = false;
                for (int y = h - 1; y >= 0; y--) // row 0 is the bottom
                {
                    var p = px[y * w + x];
                    bool clear = p.r == Hole.r && p.g == Hole.g && p.b == Hole.b;
                    if (!clear) { below = true; ground++; }
                    else if (below) holes++;
                }
            }
            return (holes, ground);
        }

        static void Save(Texture2D tex, string png)
        {
            File.WriteAllBytes(png, tex.EncodeToPNG());
            File.WriteAllBytes(Path.ChangeExtension(png, ".jpg"), tex.EncodeToJPG(90));
            Object.DestroyImmediate(tex);
            Debug.Log($"TerrainTools: wrote {png} and .jpg");
        }

        /// <summary>U-14's views.json: id, x, y, h, pitch, fov, eye</summary>
        static List<EyePose> Views(string path)
        {
            var o = new List<EyePose>();
            foreach (Dictionary<string, object> v in (List<object>)Json.Parse(File.ReadAllText(path)))
                o.Add(new EyePose { id = (string)v["id"], x = (double)v["x"], y = (double)v["y"], h = (double)v["h"], pitch = (double)v["pitch"], fov = (double)v["fov"], eye = (double)v["eye"] });
            return o;
        }

        [MenuItem("SnowboardAnywhere/Terrain/Build Terrain scene")]
        public static void BuildScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stream = PackStream.Open("vail");
            var cam = StillCapture.MakeScene(stream, out var terrain); // the stream is not saved; the scene opens its own at Start
            terrain.maxBuilds = TerrainLod.DefaultMaxBuilds; // the capture builds everything at once; play mode in batches
            var ride = new GameObject("Terrain ride").AddComponent<TerrainRide>();
            ride.terrain = terrain;
            ride.cam = cam;
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"TerrainTools: saved {ScenePath}");
        }

        public static void BuildPlayer()
        {
            BuildScene();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = PlayerPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"TerrainTools: player {s.result}, {s.totalErrors} errors, {s.totalSize} bytes -> {PlayerPath}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}

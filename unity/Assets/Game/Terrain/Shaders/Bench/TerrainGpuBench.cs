using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
#endif

namespace SnowboardAnywhere.Game.Terrain.Bench
{
    /// <summary>
    /// FEAT-431 (U-42): GPU time at the Vail start for "no worse than TS on the same GPU". The player stands the eye camera at
    /// U-14's vail-start view (Spike/Measure/views.json: pack meta.start, heading 162, pitch -8, fov 75, eye 1.7) under U-56's
    /// sky, lets the terrain settle, then holds still: 3 s warm-up, 10 s of FrameTimingManager GPU times. Then again with U-43's
    /// mogul shading off (the start is a mogul field), and with the terrain hidden, so the differences are their own costs.
    /// Uncapped (no vsync). Writes JSON to -out and quits.
    /// Build: Unity.exe -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.Terrain.Bench.TerrainGpuBench.BuildPlayer
    /// Run:   unity/Builds/TerrainGpuBench/TerrainGpuBench.exe -packs dir -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -out file.json
    /// </summary>
    public sealed class TerrainGpuBench : MonoBehaviour
    {
        public Material material;
        static readonly EyePose Start0 = new EyePose { id = "vail-start", x = -722.64, y = 510.17, h = 162, pitch = -8, fov = 75, eye = 1.7 };

        [Serializable] sealed class Pass { public string id; public int frames; public double gpuMedianMs, gpuP15Ms, gpuP85Ms, cpuMainMedianMs; }
        [Serializable] sealed class Log { public string gpu, api, size, packBuild, view; public double settleMs; public Pass[] passes; }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        IEnumerator Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var stream = PackStream.Open("vail", Arg("-packs"));
            SkyRig.Create(stream.Reader.Meta);
            var cam = new GameObject("Eye camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            var terrain = new GameObject("Terrain").AddComponent<TerrainLod>();
            terrain.material = material;
            terrain.Init(stream);
            EyeCamera.Place(cam, Start0, stream.GroundNow);
            var log = new Log { gpu = SystemInfo.graphicsDeviceName, api = SystemInfo.graphicsDeviceType.ToString(), size = $"{Screen.width}x{Screen.height}", packBuild = stream.Reader.Meta.Build, view = Start0.ToString() };
            float t0 = Time.realtimeSinceStartup;
            for (int quiet = 0; quiet < 5 && Time.realtimeSinceStartup - t0 < 180;) { yield return null; quiet = terrain.Settled ? quiet + 1 : 0; }
            log.settleMs = (Time.realtimeSinceStartup - t0) * 1000;
            var passes = new List<Pass>();
            yield return Measure("terrain", passes);
            Shader.SetGlobalFloat("_MogulScale", 0); // the mogul shading off (the bumps stay in the 1 and 2 m chunks' geometry)
            yield return Measure("terrain, mogul shading off", passes);
            terrain.gameObject.SetActive(false);
            yield return Measure("no terrain", passes);
            log.passes = passes.ToArray();
            string outPath = Arg("-out") ?? Path.Combine(Path.GetDirectoryName(Application.dataPath), "terrain-gpu.json");
            File.WriteAllText(outPath, JsonUtility.ToJson(log, true));
            foreach (var p in passes) Debug.Log($"[terrain-gpu] {p.id}: GPU median {p.gpuMedianMs:F2} ms (p15 {p.gpuP15Ms:F2}, p85 {p.gpuP85Ms:F2}) over {p.frames} frames; CPU main {p.cpuMainMedianMs:F2} ms");
            if (!Application.isEditor) Application.Quit();
        }

        static IEnumerator Measure(string id, List<Pass> passes)
        {
            for (float w = Time.realtimeSinceStartup; Time.realtimeSinceStartup - w < 3;) yield return null;
            var gpu = new List<double>(); var cpu = new List<double>();
            var timing = new FrameTiming[1];
            for (float t = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t < 10;)
            {
                yield return null;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) != 1) continue;
                if (timing[0].gpuFrameTime > 0) gpu.Add(timing[0].gpuFrameTime);
                if (timing[0].cpuMainThreadFrameTime > 0) cpu.Add(timing[0].cpuMainThreadFrameTime);
            }
            gpu.Sort(); cpu.Sort();
            double Q(List<double> a, double q) => a.Count == 0 ? -1 : a[Math.Min(a.Count - 1, (int)(a.Count * q))];
            passes.Add(new Pass { id = id, frames = gpu.Count, gpuMedianMs = Q(gpu, 0.5), gpuP15Ms = Q(gpu, 0.15), gpuP85Ms = Q(gpu, 0.85), cpuMainMedianMs = Q(cpu, 0.5) });
        }

#if UNITY_EDITOR
        const string ScenePath = "Assets/Game/Terrain/Shaders/Bench/TerrainGpuBench.unity", PlayerPath = "Builds/TerrainGpuBench/TerrainGpuBench.exe";

        /// <summary>a scene with the bench from code (deleted after the build), built to unity/Builds/TerrainGpuBench/</summary>
        public static void BuildPlayer()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Bench").AddComponent<TerrainGpuBench>().material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Terrain/Terrain.mat");
            EditorSceneManager.SaveScene(scene, ScenePath);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = PlayerPath, target = BuildTarget.StandaloneWindows64 });
            AssetDatabase.DeleteAsset(ScenePath);
            var s = report.summary;
            Debug.Log($"TerrainGpuBench: player {s.result}, {s.totalErrors} errors -> {PlayerPath}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
#endif
    }
}

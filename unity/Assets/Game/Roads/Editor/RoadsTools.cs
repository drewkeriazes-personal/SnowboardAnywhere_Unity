// FEAT-443 (U-54): the bridge draw call bench. From the repo root (the project closed in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.Roads.EditorTools.RoadsTools.BuildBench -logFile -
// writes Assets/Game/Roads/Bench/BridgeBench.unity (camera, sun, terrain, roads, bridges, BridgeBench) from code and a
// development player to unity/Builds/BridgeBench/BridgeBench.exe (gitignored). Run it with -packs <dir> [-out <dir>]
// -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile <file>: it logs "BridgeBench:" lines (see BridgeBench).
// The scene keeps StillCapture's flat light, not the sky: SkyRig builds its clock, light and pass at run time
// (SkyRig.Create), so a saved rig would draw nothing; the bench counts draw calls, its shots are not a look compare.
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Roads.Bench;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SnowboardAnywhere.Game.Roads.EditorTools
{
    public static class RoadsTools
    {
        const string ScenePath = "Assets/Game/Roads/Bench/BridgeBench.unity", PlayerPath = "Builds/BridgeBench/BridgeBench.exe";

        public static void BuildBench()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = StillCapture.MakeScene(PackStream.Open("vail"), out var terrain); // the bench opens its own pack at Start
            terrain.maxBuilds = TerrainLod.DefaultMaxBuilds;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Game/Roads/Roads.shader");
            var bench = new GameObject("Bridge bench").AddComponent<BridgeBench>();
            bench.terrain = terrain;
            bench.cam = cam;
            bench.roads = new GameObject("Roads").AddComponent<Roads>();
            bench.roads.shader = shader;
            bench.bridges = new GameObject("Bridges").AddComponent<Bridges>();
            bench.bridges.shader = shader;
            EditorSceneManager.SaveScene(scene, ScenePath);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = PlayerPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development,
            });
            var s = report.summary;
            Debug.Log($"RoadsTools: player {s.result}, {s.totalErrors} errors -> {PlayerPath}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}

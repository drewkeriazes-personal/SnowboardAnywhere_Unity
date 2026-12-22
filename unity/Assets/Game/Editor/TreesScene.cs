// U-45: the Trees scene (Assets/Scenes/Trees.unity, built from code) and its measuring player. From the repo root:
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.EditorTools.TreesScene.BuildPlayer -logFile -
// builds unity/Builds/TreesMeasure/TreesMeasure.exe (gitignored). Run it with SBA_PACKS set:
//   TreesMeasure.exe -pack vail -views unity/Assets/Game/Terrain/Editor/views.json -spots docs/compare/vail/mid-vail-wildwood/spot.json -out <json> -screen-width 1920 -screen-height 1080 -screen-fullscreen 0
// (TreesMeasure.cs: per view the GPU ms with and without the trees, FrameTimingManager, as U-14; -noocclusion for the
// cost with every tree in view drawn; -before "-noshadowreach" for the shadow casters' test against every tree casting).
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Measure;
using SnowboardAnywhere.Game.Terrain;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SnowboardAnywhere.Game.EditorTools
{
    public static class TreesScene
    {
        const string ScenePath = "Assets/Scenes/Trees.unity", PlayerPath = "Builds/TreesMeasure/TreesMeasure.exe", Shaders = "Assets/Game/Trees/Shaders/";

        [MenuItem("Game/Trees/Build scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // the camera, sun and ground StillCapture shoots with
            var cam = new GameObject("Eye camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.42f, 0.62f, 0.88f);
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, 0.97f, 0.92f);
            sun.transform.rotation = Quaternion.Euler(32, 330, 0);
            // soft shadows and the main light, as the game's sun (SkyRig), so the trees' shadow pass is in the measure
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
            var terrain = new GameObject("Terrain").AddComponent<TerrainLod>();
            terrain.material = AssetDatabase.LoadAssetAtPath<Material>(StillCapture.TerrainMaterial);
            terrain.enabled = false; // TreesMeasure ticks it
            var t = new GameObject("Trees").AddComponent<TreeRenderer>();
            t.cull = AssetDatabase.LoadAssetAtPath<ComputeShader>(Shaders + "TreeCull.compute");
            t.nearShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "TreeNear.shader");
            t.farShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "TreeFar.shader");
            t.clumpShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "Clumps.shader");
            t.clumpBakeShader = AssetDatabase.LoadAssetAtPath<Shader>(Shaders + "ClumpBake.shader");
            t.targetCamera = cam;
            var m = new GameObject("Measure").AddComponent<TreesMeasure>();
            m.trees = t; m.terrain = terrain; m.cam = cam;
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"TreesScene: saved {ScenePath}");
        }

        public static void BuildPlayer()
        {
            Build();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath }, locationPathName = PlayerPath, target = BuildTarget.StandaloneWindows64, options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"TreesScene: player {s.result}, {s.totalErrors} errors, {s.totalSize} bytes -> {PlayerPath}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}

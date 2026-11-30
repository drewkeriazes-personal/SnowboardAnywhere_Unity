// U-14 (FEAT-406): the whole spike in one scene and a Windows player of it. From the repo root:
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Spike.Measure.Editor.SpikeAllScene.Build -logFile -
//   ...SpikeAllScene.BuildPlayer builds the scene first, then unity/Builds/SpikeMeasure/SpikeMeasure.exe (gitignored).
// The scene is U-13's SpikeRide scene (rider, driver, chase camera) with its stand-in ground taken out, U-11's terrain
// and U-12's trees (their stand-in ground off) put in, and SpikeMeasure. Run the player with -measure: see SpikeMeasure.
using SnowboardAnywhere.Spike.Ride;
using SnowboardAnywhere.Spike.Ride.Editor;
using SnowboardAnywhere.Spike.Terrain;
using SnowboardAnywhere.Spike.Trees;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SnowboardAnywhere.Spike.Measure.Editor
{
    public static class SpikeAllScene
    {
        public const string ScenePath = "Assets/Scenes/SpikeAll.unity";
        const string PlayerPath = "Builds/SpikeMeasure/SpikeMeasure.exe";

        [MenuItem("SnowboardAnywhere/Spike/Build SpikeAll scene")]
        public static void Build()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SpikeRideScene.ScenePath) == null) SpikeRideScene.Build();
            var scene = EditorSceneManager.OpenScene(SpikeRideScene.ScenePath);
            var driver = Object.FindFirstObjectByType<RideDriver>();
            Object.DestroyImmediate(driver.ground.gameObject);
            driver.ground = null;

            RenderSettings.fogMode = FogMode.Exponential; // the ride scene's linear fog hid its 600 m patch; the terrain runs to 262 km
            RenderSettings.fogDensity = 0.00011f;
            var cam = Camera.main;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 300000; // TS PerspectiveCamera(.., 0.5, 300000)

            var terrain = new GameObject("Terrain").AddComponent<ChunkTerrain>();
            terrain.material = AssetDatabase.LoadAssetAtPath<Material>("Assets/Spike/Terrain/SpikeTerrain.mat");

            const string td = "Assets/Spike/Trees/Shaders/";
            var trees = new GameObject("Trees").AddComponent<TreeSpike>();
            trees.cull = AssetDatabase.LoadAssetAtPath<ComputeShader>(td + "TreeCull.compute");
            trees.treeShader = AssetDatabase.LoadAssetAtPath<Shader>(td + "TreeMesh.shader");
            trees.impostorShader = AssetDatabase.LoadAssetAtPath<Shader>(td + "TreeImpostor.shader");
            trees.groundShader = AssetDatabase.LoadAssetAtPath<Shader>(td + "Ground.shader");
            trees.placeholderGround = false;
            trees.start = new Vector2(-3245.3f, 2220.8f); // stems built round Born Free (RunStart on vail) at load

            var m = new GameObject("Measure").AddComponent<SpikeMeasure>();
            m.views = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Spike/Measure/views.json");
            m.terrain = terrain; m.trees = trees; m.ride = driver; m.cam = cam;
            m.chase = cam.GetComponent<ChaseCamera>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"SpikeAllScene: saved {ScenePath}");
        }

        public static void BuildPlayer()
        {
            Build();
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = PlayerPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"SpikeAllScene: player {s.result}, {s.totalErrors} errors, {s.totalSize} bytes -> {PlayerPath}");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}

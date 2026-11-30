// FEAT-454 (U-71): builds Assets/Scenes/Main.unity from code: one App object (the bootstrap and state machine) with
// the ride scene's materials and shaders (FEAT-478, RideAssets), the stand-in figures' material and the ride bindings;
// App makes the rest at run time. From the Editor: SnowboardAnywhere > Build Main scene. From the repo root:
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.App.EditorTools.MainScene.Build -logFile -
using SnowboardAnywhere.Game.Riding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.App.EditorTools
{
    public static class MainScene
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";
        const string Trees = "Assets/Game/Trees/Shaders/", Snow = "Assets/Game/Snow/";

        [MenuItem("SnowboardAnywhere/Build Main scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var app = new GameObject("App").AddComponent<App>();
            app.RideAssets = Assets();
            app.figureMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Spike/Ride/Materials/Rider.mat");
            app.actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Game/Ride/Ride.inputactions");
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"MainScene: saved {ScenePath}");
        }

        /// <summary>the ride scene's materials and shaders, from their areas</summary>
        public static RideAssets Assets() => new RideAssets
        {
            Terrain = Load<Material>("Assets/Game/Terrain/Terrain.mat"),
            Buildings = Load<Material>("Assets/Game/Buildings/Buildings.mat"),
            TreeCull = Load<ComputeShader>(Trees + "TreeCull.compute"),
            TreeNear = Load<Shader>(Trees + "TreeNear.shader"),
            TreeFar = Load<Shader>(Trees + "TreeFar.shader"),
            TreeBake = Load<Shader>(Trees + "TreeBake.shader"),
            Clumps = Load<Shader>(Trees + "Clumps.shader"),
            ClumpBake = Load<Shader>(Trees + "ClumpBake.shader"),
            Roads = Load<Shader>("Assets/Game/Roads/Roads.shader"),
            Tracks = Load<Shader>(Snow + "Tracks.shader"),
            TrackStamp = Load<Shader>(Snow + "Stamp.shader"),
            Bootprints = Load<Shader>(Snow + "Bootprints.shader"),
            PrintStamp = Load<Shader>(Snow + "PrintStamp.shader"),
        };

        static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new System.IO.FileNotFoundException($"MainScene: {path} not found");
    }
}

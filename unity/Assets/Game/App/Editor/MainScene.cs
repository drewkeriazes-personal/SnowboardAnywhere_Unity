// Builds Assets/Scenes/Main.unity from code: one App object (the composition root) wired to its config assets.
// GameConfig.asset (the designer's tuning) is made once and then left to the Inspector; GameAssets.asset (what the game
// draws with) is refreshed from the areas each build; MainCamera.prefab is made once. App makes the rest at run time.
// From the Editor: SnowboardAnywhere > Build Main scene. From the repo root:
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
        const string Dir = "Assets/Game/App/", Trees = "Assets/Game/Trees/Shaders/", Snow = "Assets/Game/Snow/";

        [MenuItem("SnowboardAnywhere/Build Main scene")]
        public static void Build()
        {
            // the new scene first: opening it unloads assets made before it
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var config = AssetDatabase.LoadAssetAtPath<GameConfig>(Dir + "GameConfig.asset");
            if (config == null) AssetDatabase.CreateAsset(config = ScriptableObject.CreateInstance<GameConfig>(), Dir + "GameConfig.asset");
            var assets = AssetDatabase.LoadAssetAtPath<GameAssets>(Dir + "GameAssets.asset");
            if (assets == null) AssetDatabase.CreateAsset(assets = ScriptableObject.CreateInstance<GameAssets>(), Dir + "GameAssets.asset");
            assets.Ride = Assets();
            assets.CameraPrefab = CameraPrefab();
            assets.FigureMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Spike/Ride/Materials/Rider.mat");
            assets.Actions = Load<InputActionAsset>("Assets/Game/Ride/Ride.inputactions");
            EditorUtility.SetDirty(assets);
            AssetDatabase.SaveAssets();

            var app = new SerializedObject(new GameObject("App").AddComponent<App>());
            app.FindProperty("_config").objectReferenceValue = config;
            app.FindProperty("_assets").objectReferenceValue = assets;
            app.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"MainScene: saved {ScenePath}");
        }

        /// <summary>the main camera: a Camera and the AudioListener, tagged MainCamera</summary>
        static Camera CameraPrefab()
        {
            const string path = Dir + "MainCamera.prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<Camera>(path);
            if (prefab != null) return prefab;
            var go = new GameObject("Camera", typeof(Camera), typeof(AudioListener)) { tag = "MainCamera" };
            prefab = PrefabUtility.SaveAsPrefabAsset(go, path).GetComponent<Camera>();
            Object.DestroyImmediate(go);
            return prefab;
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
            Rocks = Load<Shader>(Trees + "Rocks.shader"),
            Roads = Load<Shader>("Assets/Game/Roads/Roads.shader"),
            RunLines = Load<Shader>("Assets/Game/Roads/RunLines.shader"),
            Tracks = Load<Shader>(Snow + "Tracks.shader"),
            TrackStamp = Load<Shader>(Snow + "Stamp.shader"),
            Bootprints = Load<Shader>(Snow + "Bootprints.shader"),
            PrintStamp = Load<Shader>(Snow + "PrintStamp.shader"),
        };

        static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new System.IO.FileNotFoundException($"MainScene: {path} not found");
    }
}

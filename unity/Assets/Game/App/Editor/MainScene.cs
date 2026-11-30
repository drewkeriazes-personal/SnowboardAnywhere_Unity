// FEAT-454 (U-71): builds Assets/Scenes/Main.unity from code: one App object (the bootstrap and state machine) with
// the spike terrain material and the ride bindings; App makes the rest at run time. From the Editor: SnowboardAnywhere >
// Build Main scene. From the repo root:
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.App.EditorTools.MainScene.Build -logFile -
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.App.EditorTools
{
    public static class MainScene
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("SnowboardAnywhere/Build Main scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var app = new GameObject("App").AddComponent<App>();
            app.terrainMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Spike/Terrain/SpikeTerrain.mat");
            app.figureMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Spike/Ride/Materials/Rider.mat");
            app.actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Game/Ride/Ride.inputactions");
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"MainScene: saved {ScenePath}");
        }
    }
}

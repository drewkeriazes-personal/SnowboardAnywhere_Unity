// FEAT-448 (U-59): builds Assets/Scenes/Cameras.unity, the camera harness (Harness/CameraHarness), from code. From the repo
// root (the Editor closed on this project):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.Cameras.EditorTools.CamerasScene.Build -logFile -
// Then open the scene and press Play: the rider rides Born Free on a script and every camera key works (README > Controls).
using SnowboardAnywhere.Game.Cameras.Harness;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras.EditorTools
{
    public static class CamerasScene
    {
        public const string ScenePath = "Assets/Scenes/Cameras.unity";
        public const string TerrainMaterial = "Assets/Spike/Terrain/SpikeTerrain.mat";

        [MenuItem("SnowboardAnywhere/Cameras/Build camera harness scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            CameraHarness.Build(AssetDatabase.LoadAssetAtPath<Material>(TerrainMaterial));
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"CamerasScene: wrote {ScenePath}");
        }
    }
}

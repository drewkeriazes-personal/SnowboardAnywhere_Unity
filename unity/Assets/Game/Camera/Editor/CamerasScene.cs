// FEAT-448 (U-59): builds Assets/Scenes/Cameras.unity, the camera harness (Harness/CameraHarness), from code. From the repo
// root (the Editor closed on this project):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Game.Cameras.EditorTools.CamerasScene.Build -logFile -
// Then open the scene and press Play: the rider rides Born Free on a script and every camera key works (README > Controls).
// CamerasScene.Play (run it without -quit) enters Play mode in the scene for 5 s instead and exits 0 when the ride stepped
// and the camera followed it (RideCamera's rig made, the chase camera behind the rider and over the snow).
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

        const string PlayKey = "CamerasScene.Play";

        public static void Play()
        {
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool(PlayKey, true);
            EditorApplication.isPlaying = true;
        }

        /// <summary>after the domain reload that entering Play mode does: wait 5 s of play, log, exit</summary>
        [InitializeOnLoadMethod]
        static void WatchPlay()
        {
            if (!SessionState.GetBool(PlayKey, false)) return;
            double t0 = -1;
            EditorApplication.update += () =>
            {
                var ride = EditorApplication.isPlaying ? Object.FindAnyObjectByType<SimRide>() : null;
                if (ride == null || ride.sim == null) return;
                if (t0 < 0) t0 = EditorApplication.timeSinceStartup;
                if (EditorApplication.timeSinceStartup - t0 < 5) return;
                SessionState.EraseBool(PlayKey);
                var rig = ride.rideCamera.rig;
                var cam = ride.rideCamera.transform.position;
                var r = ride.sim;
                double behind = rig == null ? 0 : (r.vx * (r.x - (cam.x + World.WorldFrame.Origin.x)) + r.vy * (r.y - (cam.z + World.WorldFrame.Origin.y))) / System.Math.Max(1e-6, r.speed);
                double over = cam.y + World.WorldFrame.Origin.z - ride.GroundHeight(r.x, r.y);
                bool ok = rig != null && r.steps > 0 && behind > 1 && over > 0.8;
                Debug.Log($"CamerasScene.Play: {r.steps} sim steps, {ride.time:F1} s, speed {r.speed:F1} m/s, camera {rig?.mode} {behind:F1} m behind the rider and {over:F1} m over the snow at it, fov {Camera.main.fieldOfView:F1}: {(ok ? "ok" : "FAIL")}");
                EditorApplication.Exit(ok ? 0 : 1);
            };
        }
    }
}

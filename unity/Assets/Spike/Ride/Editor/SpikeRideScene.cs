// Builds Assets/Scenes/SpikeRide.unity from code (U-13). From the Editor: SnowboardAnywhere > Spike > Build SpikeRide scene.
// From the repo root:
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Spike.Ride.Editor.SpikeRideScene.Build -logFile -
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Spike.Ride.Editor
{
    public static class SpikeRideScene
    {
        public const string ScenePath = "Assets/Scenes/SpikeRide.unity";
        const string Dir = "Assets/Spike/Ride";

        [MenuItem("SnowboardAnywhere/Spike/Build SpikeRide scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(40, 150, 0);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.88f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.6f, 0.68f);
            RenderSettings.ambientGroundColor = new Color(0.35f, 0.35f, 0.38f);
            var sky = new Color(0.55f, 0.7f, 0.9f);
            // the ground patch ends 600 m out: fog it away before then
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = sky;
            RenderSettings.fogStartDistance = 250;
            RenderSettings.fogEndDistance = 560;

            var ground = new GameObject("Ground", typeof(MeshFilter), typeof(MeshRenderer));
            ground.GetComponent<MeshRenderer>().sharedMaterial = Material("Snow", new Color(0.93f, 0.95f, 0.98f), 0.35f);

            var rider = new GameObject("Rider").transform;
            var board = new GameObject("Board").transform;
            board.SetParent(rider, false);
            Part(PrimitiveType.Cube, "Deck", board, new Vector3(0, 0.03f, 0), new Vector3(0.28f, 0.03f, 1.55f), Material("Board", new Color(0.85f, 0.2f, 0.15f), 0.6f));
            Part(PrimitiveType.Capsule, "Body", board, new Vector3(0, 0.9f, 0), new Vector3(0.45f, 0.85f, 0.45f), Material("Rider", new Color(0.12f, 0.25f, 0.55f), 0.3f));

            var driver = new GameObject("RideDriver").AddComponent<RideDriver>();
            driver.actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Game/Ride/Ride.inputactions");
            driver.rider = rider;
            driver.board = board;
            driver.ground = ground.AddComponent<GroundPatch>();

            var cam = new GameObject("Chase Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = sky;
            cam.fieldOfView = 70;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 2000;
            cam.gameObject.AddComponent<AudioListener>();
            cam.gameObject.AddComponent<ChaseCamera>().driver = driver;

            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"SpikeRideScene: saved {ScenePath}");
        }

        static void Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material m)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        /// <summary>a URP Lit material asset in Assets/Spike/Ride/Materials, made once and reused</summary>
        static Material Material(string name, Color c, float smooth)
        {
            string path = $"{Dir}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            if (!AssetDatabase.IsValidFolder($"{Dir}/Materials")) AssetDatabase.CreateFolder(Dir, "Materials");
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", smooth);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}

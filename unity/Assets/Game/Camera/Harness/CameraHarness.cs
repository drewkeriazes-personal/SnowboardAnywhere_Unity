using SnowboardAnywhere.Spike.Terrain;
using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras.Harness
{
    /// <summary>
    /// FEAT-448 (U-59): the camera harness built from code into the open scene: a sun, U-11's spike terrain (the ground until
    /// U-41), a capsule and board for the rider, the scripted <see cref="SimRide"/> and a <see cref="RideCamera"/> on it.
    /// Editor/CamerasScene saves it as Assets/Scenes/Cameras.unity; Editor/CameraStills builds it to shoot each camera.
    /// </summary>
    public static class CameraHarness
    {
        public static SimRide Build(Material terrainMaterial)
        {
            var sun = new GameObject("Sun", typeof(Light)).GetComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1, 0.97f, 0.92f);
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(32, 330, 0);

            var terrain = new GameObject("Terrain (U-11 spike)").AddComponent<ChunkTerrain>();
            terrain.material = terrainMaterial;

            var body = Part(PrimitiveType.Capsule, "Rider", null, new Vector3(0, 0.9f, 0), new Vector3(0.45f, 0.9f, 0.45f), new Color(0.75f, 0.12f, 0.1f));
            var board = new GameObject("Board").transform;
            board.SetParent(body, false);
            Part(PrimitiveType.Cube, "Deck", board, new Vector3(0, 0.03f, 0), new Vector3(0.28f, 0.03f, 1.55f), new Color(0.1f, 0.1f, 0.12f));

            var cam = new GameObject("Ride camera", typeof(Camera)) { tag = "MainCamera" };
            var c = cam.GetComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.42f, 0.62f, 0.88f);
            var rideCam = cam.AddComponent<RideCamera>();
            terrain.focus = cam.transform;

            // Awake opens the pack in Play mode; in edit mode (CameraStills) the caller calls Open
            var ride = new GameObject("Ride (scripted)").AddComponent<SimRide>();
            ride.rideCamera = rideCam;
            ride.terrain = terrain;
            ride.body = body;
            ride.board = board;
            rideCam.target = ride;
            return ride;
        }

        static Transform Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var t = go.transform;
            if (parent != null) t.SetParent(parent, false);
            t.localPosition = pos;
            t.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = new Material(r.sharedMaterial) { name = name, color = color };
            if (parent != null) return t;
            // the capsule's pivot at the board, so the ride places it on the snow
            var root = new GameObject(name).transform;
            t.SetParent(root, false);
            go.name = name + " mesh";
            return root;
        }
    }
}

// FEAT-448 (U-59): a still from every camera at the same moment of a scripted Born Free ride. From the repo root, on the
// GPU (batchmode without -quit or -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.Cameras.EditorTools.CameraStills.Run -logFile -
//     [-t 8] [-size 1280x720] [-out <dir>] [-packs <dir>]
// Each shot rides from the top of Born Free (SimRide: straight, tucked under 12 m/s) for t seconds of 60 Hz frames with its
// camera from the first frame, then: look behind held for the last 72 frames (1.2 s) in the *-behind shots, Widen view with
// speed on in chase-speedfov, and for free, free fly entered at t and flown 1 s forward. Writes cam-<shot>.png and .jpg into
// -out (default docs/compare/unity/cameras/vail-born-free/) and logs a "CameraStills:" line per shot with the rider and the
// camera pose in pack terms, to put beside the same ride shot in the TS game.
using System;
using System.Globalization;
using System.IO;
using System.Threading;
using SnowboardAnywhere.Game.Cameras.Harness;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Spike.Terrain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Cameras.EditorTools
{
    public static class CameraStills
    {
        const float DT = 1 / 60f;

        struct Shot
        {
            public string name;
            public CameraMode mode;
            public bool behind, speedFov;
        }

        static readonly Shot[] Shots =
        {
            new Shot { name = "chase", mode = CameraMode.chase },
            new Shot { name = "close", mode = CameraMode.close },
            new Shot { name = "far", mode = CameraMode.far },
            new Shot { name = "cine", mode = CameraMode.cine },
            new Shot { name = "fp", mode = CameraMode.fp },
            new Shot { name = "helmet", mode = CameraMode.helmet },
            new Shot { name = "free", mode = CameraMode.free },
            new Shot { name = "chase-behind", mode = CameraMode.chase, behind = true },
            new Shot { name = "fp-behind", mode = CameraMode.fp, behind = true },
            new Shot { name = "chase-speedfov", mode = CameraMode.chase, speedFov = true },
        };

        public static void Run()
        {
            int code = 1;
            try { code = Shoot(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int Shoot()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string outDir = Path.GetFullPath(Path.Combine(repo, StillCapture.Arg("-out") ?? Path.Combine("docs", "compare", "unity", "cameras", "vail-born-free")));
            Directory.CreateDirectory(outDir);
            double seconds = double.Parse(StillCapture.Arg("-t") ?? "8", CultureInfo.InvariantCulture);
            string[] wh = (StillCapture.Arg("-size") ?? "1280x720").Split('x');
            int w = int.Parse(wh[0]), h = int.Parse(wh[1]);
            int frames = (int)Math.Round(seconds * 60);

            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var ride = CameraHarness.Build(AssetDatabase.LoadAssetAtPath<Material>(CamerasScene.TerrainMaterial));
            ride.packsDir = StillCapture.Arg("-packs") ?? "";
            ride.Open();
            var cam = ride.rideCamera.GetComponent<Camera>();
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.aspect = (float)w / h;
            // a ride first, so the fine tiles along the line are in before the first shot (the sim reads a coarser set without them)
            for (int f = 0; f < frames; f++) ride.Tick(DT);
            foreach (var s in Shots)
            {
                ride.Restart();
                var rig = new CameraRig(cam, ride) { mode = s.mode == CameraMode.free ? CameraMode.chase : s.mode, speedFov = s.speedFov };
                rig.Snap();
                for (int f = 1; f <= frames; f++)
                {
                    ride.Tick(DT);
                    rig.Frame(DT, new CameraInput { glance = s.behind && f > frames - 72 });
                }
                if (s.mode == CameraMode.free)
                {
                    rig.EnterFree(); // as ` does; the rider stands still while the camera flies
                    for (int f = 0; f < 60; f++) rig.Frame(DT, new CameraInput { flyForward = 1 });
                }
                ride.Draw();
                Log(s.name, ride, cam);
                Settle(ride.terrain, cam);
                var tex = StillCapture.Render(cam, rt);
                string png = Path.Combine(outDir, $"cam-{s.name}.png");
                File.WriteAllBytes(png, tex.EncodeToPNG());
                File.WriteAllBytes(Path.ChangeExtension(png, ".jpg"), tex.EncodeToJPG(90));
                Object.DestroyImmediate(tex);
            }
            rt.Release();
            Debug.Log($"CameraStills: wrote {Shots.Length} shots ({w}x{h}) to {outDir}");
            return 0;
        }

        static void Log(string name, SimRide ride, Camera cam)
        {
            var r = ride.sim;
            var (x, y, z) = WorldFrame.ToPack(cam.transform.position);
            var (hd, pitch, roll) = WorldFrame.HeadingPitchRoll(cam.transform.rotation);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "CameraStills: {0,-14} t {1:F2} rider x {2:F2} y {3:F2} z {4:F2} speed {5:F2} | camera x {6:F2} y {7:F2} z {8:F2} h {9:F2} pitch {10:F2} roll {11:F2} fov {12:F2}",
                name, ride.time, r.x, r.y, r.z, r.speed, x, y, z, hd, pitch, roll, cam.fieldOfView));
        }

        /// <summary>the harness's spike terrain settled round the camera (StillCapture.Settle takes U-41's TerrainLod now)</summary>
        static void Settle(ChunkTerrain terrain, Camera cam)
        {
            var t0 = DateTime.UtcNow;
            while (true)
            {
                terrain.Tick(cam.transform.position);
                if (terrain.Settled) return;
                if ((DateTime.UtcNow - t0).TotalSeconds > 600) throw new TimeoutException("terrain not settled after 600 s");
                if (terrain.Tiles.Pending > 0) Thread.Sleep(2);
            }
        }
    }
}

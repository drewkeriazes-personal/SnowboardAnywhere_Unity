// The scripted spike ride (U-13): opens SpikeRide.unity, rides Born Free for 20 s through RideDriver.Tick at 60 frames a
// second with an autopilot that steers down the run's line, logs distance, speed and the gap to the snow, and saves two
// chase camera stills. Exit code 0 when it passes. From the repo root (the Editor closed on this project):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -quit -projectPath unity -executeMethod SnowboardAnywhere.Spike.Ride.Editor.SpikeRideCheck.Run -logFile -
// Stills land in unity/Logs/SpikeRide/ (or SBA_SHOTS). Add -nographics to skip them on a machine with no GPU.
// SpikeRideCheck.Play (run it without -quit) enters Play mode in the scene for 5 s instead: Start, the Input System actions
// and Update stepping the sim with no keys down, then exits 0 when the sim stepped.
using System;
using System.IO;
using System.Text;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SnowboardAnywhere.Spike.Ride.Editor
{
    public static class SpikeRideCheck
    {
        const double SECONDS = 20, FRAME = 1.0 / 60, LOOK = 25, MAX_SPEED = 14;
        static readonly double[] Shots = { 6, 16 };

        [MenuItem("SnowboardAnywhere/Spike/Scripted Born Free ride")]
        public static void Run()
        {
            bool ok = false;
            try { ok = Ride(); }
            catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        const string PlayKey = "SpikeRideCheck.Play";

        public static void Play()
        {
            EditorSceneManager.OpenScene(SpikeRideScene.ScenePath);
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
                var d = EditorApplication.isPlaying ? UnityEngine.Object.FindAnyObjectByType<RideDriver>() : null;
                if (d == null || d.sim == null) return;
                if (t0 < 0) t0 = EditorApplication.timeSinceStartup;
                if (EditorApplication.timeSinceStartup - t0 < 5) return;
                SessionState.EraseBool(PlayKey);
                var r = d.sim;
                Debug.Log($"SpikeRideCheck.Play: {r.steps} sim steps in Play mode, {r.distance:F1} m, speed {r.speed:F1} m/s, frame {Time.deltaTime * 1000:F1} ms");
                EditorApplication.Exit(r.steps > 0 ? 0 : 1);
            };
        }

        static bool Ride()
        {
            EditorSceneManager.OpenScene(SpikeRideScene.ScenePath);
            var driver = UnityEngine.Object.FindAnyObjectByType<RideDriver>();
            var chase = UnityEngine.Object.FindAnyObjectByType<ChaseCamera>();
            driver.Init();
            var r = driver.sim;
            var start = driver.start;
            var input = new Sim.Input();
            double z0 = r.z, maxGap = 0, below = 0, offRun = 0, air = 0, t = 0;
            int crashes = 0, shot = 0;
            bool wasCrashed = false, finite = true;
            string shotDir = Environment.GetEnvironmentVariable("SBA_SHOTS");
            if (string.IsNullOrEmpty(shotDir)) shotDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs", "SpikeRide"));
            var log = new StringBuilder();
            log.AppendLine($"SpikeRideCheck: {start.points.Count}-point line, start ({start.x:F1}, {start.y:F1}, {z0:F1}) heading {start.heading * 180 / Math.PI:F1} deg");
            log.AppendLine("   t      x       y       z   speed  dist  ground  offRun  crashed");
            chase.Follow(0);
            for (int f = 1; t < SECONDS - 1e-9; f++)
            {
                Autopilot(r, start, input);
                driver.Tick(FRAME, input);
                t = f * FRAME;
                chase.Follow((float)FRAME);
                finite &= !double.IsNaN(r.x + r.y + r.z + r.vx + r.vy + r.vz);
                double g = driver.dem.groundHeight(r.x, r.y), d = start.DistanceTo(r.x, r.y, out _);
                if (r.onGround) maxGap = Math.Max(maxGap, Math.Abs(r.z - g)); else air += FRAME;
                below = Math.Max(below, g - r.z);
                offRun = Math.Max(offRun, d);
                bool c = r.crashed > 0;
                if (c && !wasCrashed) crashes++;
                wasCrashed = c;
                if (f % 120 == 0)
                    log.AppendLine($"{t,5:F1} {r.x,7:F1} {r.y,7:F1} {r.z,7:F1} {r.speed,6:F1} {r.distance,5:F0} {(r.onGround ? "on" : "air"),6} {d,6:F1}  {c}");
                if (shot < Shots.Length && t >= Shots[shot] - 1e-9)
                {
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    {
                        var cam = chase.GetComponent<Camera>();
                        var cp = cam.transform.position;
                        log.AppendLine($"  still: {Still(cam, Path.Combine(shotDir, $"born-free-{Shots[shot]:F0}s.png"))}, camera {cp.y - driver.dem.groundHeight(cp.x, cp.z):F1} m above the snow");
                    }
                    shot++;
                }
            }
            bool pass = finite && r.distance > 100 && z0 - r.z > 20 && maxGap < 1e-6 && below < 1e-6 && crashes == 0 && offRun < 30;
            log.AppendLine($"SpikeRideCheck: {(pass ? "PASS" : "FAIL")}: {r.distance:F0} m in {SECONDS:F0} s, down {z0 - r.z:F1} m, speed {r.speed:F1} m/s (max {r.maxSpeed:F1}), " +
                           $"worst gap to the snow on the ground {maxGap:E1} m, deepest below it {below:E1} m, {air:F2} s in the air, crashes {crashes}, " +
                           $"furthest from the run's line {offRun:F1} m, {r.steps} sim steps, {driver.pack.Fine.LoadedCount} fine tiles");
            Debug.Log(log.ToString());
            return pass;
        }

        /// <summary>steer at the point LOOK m further down the run's line than the nearest, brake over MAX_SPEED</summary>
        static void Autopilot(Rider r, RunStart run, Sim.Input input)
        {
            run.DistanceTo(r.x, r.y, out int seg);
            var p = run.points;
            double left = LOOK, tx = p[p.Count - 1][0], ty = p[p.Count - 1][1];
            double ax = r.x, ay = r.y;
            for (int i = seg; i < p.Count; i++)
            {
                double dx = p[i][0] - ax, dy = p[i][1] - ay, l = Math.Sqrt(dx * dx + dy * dy);
                if (l >= left) { tx = ax + dx / l * left; ty = ay + dy / l * left; break; }
                left -= l; ax = p[i][0]; ay = p[i][1];
            }
            double travel = r.speed > 2 ? Math.Atan2(r.vx, r.vy) : r.heading;
            double err = RiderMath.wrap(Math.Atan2(tx - r.x, ty - r.y) - travel);
            input.steer = Math.Max(-1, Math.Min(1, err * 2.5));
            input.brake = r.speed > MAX_SPEED;
            input.tuck = false;
        }

        static string Still(Camera cam, string path)
        {
            var rt = new RenderTexture(1280, 720, 24);
            var was = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = was;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = prev;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            return path;
        }
    }
}

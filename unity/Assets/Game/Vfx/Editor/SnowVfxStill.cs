// U-50: stills of the snow effects on a recorded ride, beside TS stills of the same moments. From the repo root, on the
// GPU (batchmode without -quit or -nographics; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity -executeMethod SnowboardAnywhere.Game.Vfx.EditorTools.SnowVfxStill.Run -logFile -
//     -ride <ride.json> [-out <dir>] [-pack synth] [-size 1280x720] [-time 12] [-weather off] [-bench 300]
// The ride file holds every frame's rider state and the shot cameras of a scripted TS ride (written by a TS tool, see the
// developer guide). Each frame's state goes into a Rider, through BoardSnow.FromRider and SnowVfx.Ride, at the frame's
// dt, and each frame's spawn count is checked against TS's (the counts do not depend on the random draws). At each shot
// the camera takes TS's pose and writes unity-<day>-<label>.png and .jpg into -out (default the ride file's folder). -bench N then renders the last shot N times with the effects off and N times on, and logs the GPU time
// of the frame (FrameTimingManager, which needs a presented frame: run without -batchmode), of the effects' pass (its
// profiling sampler) and the wall clock of a render and read back; -benchat <label> benches at that shot instead.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Vfx.EditorTools
{
    public static class SnowVfxStill
    {
#pragma warning disable 0649 // filled by JsonUtility
        [Serializable] class Frame
        {
            public double x, y, z, vx, vy, vz, speed, edge, boardYaw, landingShock, skid, scrape, hardCarve, lean;
            public double powder, slush, chop, ice, depth, rock, scree, crashed;
            public int spawned;
            public bool sw, goofy, onGround, onFoot;
            public double[] normal, surf;
        }
        [Serializable] class Cam { public float[] pos, quat; public float fov; }
        [Serializable] class Shot { public string label; public int frame; public Cam cam; }
        [Serializable] class RideFile { public string day; public double dt; public Frame[] frames; public Shot[] shots; }
#pragma warning restore 0649

        public static void Run()
        {
            try { Capture(); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        static void Capture()
        {
            string path = Path.GetFullPath(StillCapture.Arg("-ride") ?? throw new ArgumentException("give -ride <ride.json>"));
            var ride = JsonUtility.FromJson<RideFile>(File.ReadAllText(path));
            string outDir = Path.GetFullPath(StillCapture.Arg("-out") ?? Path.GetDirectoryName(path));
            Directory.CreateDirectory(outDir);
            string[] wh = (StillCapture.Arg("-size") ?? "1280x720").Split('x');
            int w = int.Parse(wh[0]), h = int.Parse(wh[1]);

            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var stream = PackStream.Open(StillCapture.Arg("-pack") ?? "synth", StillCapture.Arg("-packs"));
            var cam = StillCapture.MakeScene(stream, out var terrain, out var sky);
            sky.CloudTime = 0;
            string weather = StillCapture.Arg("-weather") ?? "off";
            sky.SetWeather(Weather.Parse(weather) ?? throw new ArgumentException($"unknown weather {weather}"), false);
            terrain.material.SetColor("_Fill", RenderSettings.ambientSkyColor);
            cam.nearClipPlane = 0.1f;
            var vfx = SnowVfx.Create(sky, stream.GroundNow, seed: 1);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };

            var r = new Rider(null, null);
            float dt = (float)ride.dt;
            int next = 0, same = 0;
            for (int i = 0; i < ride.frames.Length; i++)
            {
                var f = ride.frames[i];
                Fill(r, f);
                // TS RiderView.surf is three.js (x, z up, -y)
                vfx.Ride(BoardSnow.FromRider(r, WorldFrame.ToUnity(f.surf[0], -f.surf[2], f.surf[1])), dt);
                vfx.Advance(dt);
                if (vfx.Spray.Spawned == f.spawned) same++;
                else Debug.Log($"SnowVfxStill: frame {i} spawned {vfx.Spray.Spawned}, TS {f.spawned}");
                if (next >= ride.shots.Length || ride.shots[next].frame != i) continue;
                var s = ride.shots[next++];
                Place(cam, s.cam);
                StillCapture.Settle(terrain, cam);
                var tex = StillCapture.Render(cam, rt);
                string png = Path.Combine(outDir, $"unity-{ride.day}-{s.label}.png");
                File.WriteAllBytes(png, tex.EncodeToPNG());
                File.WriteAllBytes(Path.ChangeExtension(png, ".jpg"), tex.EncodeToJPG(90));
                Object.DestroyImmediate(tex);
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "SnowVfxStill: {0} frame {1}: speed {2:F1} edge {3:F0} deg depth {4:F2} powder {5:F2} ground {6} shock {7:F2}, {8} spawned, light {10}; wrote {9}",
                    s.label, i, f.speed, f.edge * 180 / Math.PI, f.depth, f.powder, f.onGround, f.landingShock, vfx.Spray.Spawned, png, vfx.SprayColor));
                if (s.label == StillCapture.Arg("-benchat")) break;
            }
            Debug.Log($"SnowVfxStill: particles spawned the same as TS on {same} of {ride.frames.Length} frames");
            int bench = (int)StillCapture.Num("-bench", 0);
            if (bench <= 0) { rt.Release(); EditorApplication.Exit(0); return; }
            Bench(cam, rt, vfx, bench);
        }

        static void Fill(Rider r, Frame f)
        {
            r.x = f.x; r.y = f.y; r.z = f.z; r.vx = f.vx; r.vy = f.vy; r.vz = f.vz; r.speed = f.speed;
            r.edge = f.edge; r.boardYaw = f.boardYaw; r.@switch = f.sw; r.goofy = f.goofy;
            Array.Copy(f.normal, r.normal, 3);
            r.onGround = f.onGround; r.landingShock = f.landingShock; r.skid = f.skid; r.scrape = f.scrape; r.hardCarve = f.hardCarve; r.lean = f.lean;
            r.snow.powder = f.powder; r.snow.slush = f.slush; r.snow.chop = f.chop; r.snow.ice = f.ice; r.snow.depth = f.depth;
            r.surface.rock = f.rock; r.surface.scree = f.scree; r.crashed = f.crashed; r.onFoot = f.onFoot;
        }

        /// <summary>TS's camera (three.js position and quaternion, vertical fov) in Unity</summary>
        static void Place(Camera cam, Cam c)
        {
            var q = new Quaternion(c.quat[0], c.quat[1], c.quat[2], c.quat[3]);
            Vector3 fwd = q * Vector3.back, up = q * Vector3.up; // three.js cameras look down -z
            cam.transform.SetPositionAndRotation(WorldFrame.ToUnity(c.pos[0], -c.pos[2], c.pos[1]),
                Quaternion.LookRotation(new Vector3(fwd.x, fwd.y, -fwd.z), new Vector3(up.x, up.y, -up.z)));
            cam.fieldOfView = c.fov;
        }

        /// <summary>the last shot n times with the effects off, then on, one render per Editor tick so the GPU timings come in</summary>
        static void Bench(Camera cam, RenderTexture rt, SnowVfx vfx, int n)
        {
            var rec = Recorder.Get(SnowVfxPass.Sampler.name);
            rec.enabled = true;
            var timings = new FrameTiming[1];
            var gpu = new List<double>[] { new List<double>(), new List<double>() };
            var pass = new List<double>();
            var wall = new List<double>[] { new List<double>(), new List<double>() };
            var sw = new System.Diagnostics.Stopwatch();
            int tick = 0;
            EditorApplication.update += Step;

            void Step()
            {
                int phase = tick / (n + 10), k = tick % (n + 10); // 10 warm-up renders per phase
                tick++;
                if (phase == 2)
                {
                    EditorApplication.update -= Step;
                    Debug.Log(string.Format(CultureInfo.InvariantCulture,
                        "SnowVfxStill: bench {0} renders at {1}x{2}: frame GPU median {3:F3} ms off, {4:F3} ms on (FrameTimingManager, {5} and {6} samples); the pass's GPU median {7:F3} ms ({8} samples, {9} spray slots, {10} flakes); render and read back wall clock median {12:F2} ms off, {13:F2} ms on; GPU {11}",
                        n, rt.width, rt.height, Median(gpu[0]), Median(gpu[1]), gpu[0].Count, gpu[1].Count, Median(pass), pass.Count, vfx.Spray.Count, vfx.Snow.Count, SystemInfo.graphicsDeviceName,
                        Median(wall[0]), Median(wall[1])));
                    rt.Release();
                    EditorApplication.Exit(0);
                    return;
                }
                vfx.gameObject.SetActive(phase == 1);
                FrameTimingManager.CaptureFrameTimings();
                if (k >= 10 && FrameTimingManager.GetLatestTimings(1, timings) > 0 && timings[0].gpuFrameTime > 0) gpu[phase].Add(timings[0].gpuFrameTime);
                if (k >= 10 && phase == 1 && rec.gpuElapsedNanoseconds > 0) pass.Add(rec.gpuElapsedNanoseconds / 1e6);
                sw.Restart();
                Object.DestroyImmediate(StillCapture.Render(cam, rt));
                if (k >= 10) wall[phase].Add(sw.Elapsed.TotalMilliseconds);
            }
        }

        static double Median(List<double> v)
        {
            if (v.Count == 0) return double.NaN;
            v.Sort();
            return v[v.Count / 2];
        }
    }
}

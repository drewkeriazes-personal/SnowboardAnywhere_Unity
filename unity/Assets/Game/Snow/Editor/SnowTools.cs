// FEAT-438 (U-49): replay a TS ride (a log from the TS trailcheck-style ride: start pose, snow world, the keys held per
// 1/60 s frame, the shot moments and their chase camera) on the Unity sim with the tracks and the deformation, and at
// each shot moment write a still and measure the trench. From the repo root, on the GPU (no -quit, no -nographics):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity
//     -executeMethod SnowboardAnywhere.Game.Snow.EditorTools.SnowTools.Ride -logFile - -ride <log.json> -out <dir>
//     [-packs <dir>] [-size 960x720] [-nodeform]
// Writes <mode>_<shot>.png and deform_<mode>_<shot>.png (the 64 m window, r depression, g lip) and logs "SnowTools:"
// lines: the rider beside TS's at each shot, the trench across the track 3 m behind the rider from the 64 m target (12.5 cm
// texels, as TS's probe) and from a 2 m capture of the same stamps at 2 mm texels, and the deformation pass's time.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Snow.EditorTools
{
    public static class SnowTools
    {
        const string TracksShader = "Assets/Game/Snow/Tracks.shader", StampShader = "Assets/Game/Snow/Stamp.shader";
        const float Dt = 1 / 60f;
        const double BoardW = 0.26, BoardL = 1.55;

#pragma warning disable 0649 // JsonUtility fills these
        [Serializable] class World { public double hour, storm, newSnow, zLow, zHigh; public string day; }
        [Serializable] class State { public double x, y, z, heading, vx, vy, speed, depth, slip; public string kind; public World world; public double[] moguls; }
        [Serializable] class Step { public int steps, steer; public bool tuck, brake; }
        [Serializable] class Shot { public string label; public double back, side, up, ahead; public int step; public State after; }
        [Serializable] class Log { public string mode; public State spawn, start; public Step[] schedule; public Shot[] shots; }
#pragma warning restore 0649

        public static void Ride()
        {
            int code = 1;
            try { code = Run(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int Run()
        {
            var log = JsonUtility.FromJson<Log>(File.ReadAllText(Arg("-ride")));
            string outDir = Path.GetFullPath(Arg("-out") ?? "."), packs = Arg("-packs");
            Directory.CreateDirectory(outDir);
            string[] wh = (Arg("-size") ?? "960x720").Split('x');
            int w = int.Parse(wh[0]), h = int.Parse(wh[1]);
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // the terrain and the ride each get their own stream: TerrainLod applies tiles only between its worker batches
            var cam = StillCapture.MakeScene(PackStream.Open("synth", packs), out var terrain);
            cam.fieldOfView = 70; cam.nearClipPlane = 0.05f; cam.farClipPlane = 20000;
            var session = new RideSession(PackStream.Open("synth", packs));
            var sim = session.sim;
            terrain.SetMoguls(log.start.moguls[0], log.start.moguls[1]);
            session.ground.setMoguls(log.start.moguls[0], log.start.moguls[1]);
            var deform = new SnowDeform();
            deform.enabled = !Flag("-nodeform");
            var tracks = new SnowTracks(session.ground, new Material(Load(TracksShader)), new Material(Load(StampShader)), deform);
            session.Place(log.spawn.x, log.spawn.y, log.spawn.heading, log.mode == "groomer");
            var wd = log.start.world;
            var sw = sim.snowWorld;
            sw.hour = wd.hour; sw.storm = wd.storm; sw.newSnow = wd.newSnow; sw.zLow = wd.zLow; sw.zHigh = wd.zHigh;
            sw.day = (SnowDay)Enum.Parse(typeof(SnowDay), wd.day);

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var input = new Sim.Input();
            int step = 0, shot = 0;
            foreach (var s in log.schedule)
                for (int k = 0; k < s.steps; k++)
                {
                    // TS places the shot camera from the rider before the shot frame, then runs that frame and draws it
                    bool shoot = shot < log.shots.Length && log.shots[shot].step == step + 1;
                    if (shoot) Aim(cam, sim, log.shots[shot]);
                    input.steer = s.steer; input.tuck = s.tuck; input.brake = s.brake;
                    session.Tick(Dt, input);
                    SnowTrail.Frame(tracks, deform, sim, Dt);
                    step++;
                    if (!shoot) continue;
                    var sh = log.shots[shot++];
                    StillCapture.Settle(terrain, cam);
                    var tex = StillCapture.Render(cam, rt);
                    File.WriteAllBytes(Path.Combine(outDir, $"{log.mode}_{sh.label}.png"), tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    Debug.Log(F("SnowTools: {0} {1} step {2}: Unity rider x {3:F2} y {4:F2} z {5:F2} speed {6:F2} m/s edge {7:F0} deg snow {8} {9:F2} m; TS x {10:F2} y {11:F2} z {12:F2} speed {13:F2}; apart {14:F2} m",
                        log.mode, sh.label, step, sim.x, sim.y, sim.z, sim.speed, Math.Abs(sim.edge) * 180 / Math.PI, sim.snow.kind, sim.snow.depth,
                        sh.after.x, sh.after.y, sh.after.z, sh.after.speed, Js.hypot(sim.x - sh.after.x, sim.y - sh.after.y)));
                    Measure(log.mode, sh.label, deform, sim, sh.label.StartsWith("05") ? 2 : 3, outDir);
                }
            TimePass(deform);
            rt.Release();
            tracks.Dispose();
            deform.Dispose();
            return 0;
        }

        static Shader Load(string path) => AssetDatabase.LoadAssetAtPath<Shader>(path) ?? throw new FileNotFoundException(path);

        /// <summary>trailcheck's shot camera: `back` m behind the rider along its travel, `side` m right, `up` m above, at a point `ahead` m on</summary>
        static void Aim(Camera cam, Rider r, Shot s)
        {
            double sp = Js.hypot(r.vx, r.vy), yaw = sp > 0.5 ? Math.Atan2(r.vx, r.vy) : r.heading;
            double fx = Math.Sin(yaw), fy = Math.Cos(yaw), rx = fy, ry = -fx;
            var eye = WorldFrame.ToUnity(r.x - fx * s.back + rx * s.side, r.y - fy * s.back + ry * s.side, r.z + s.up);
            var at = WorldFrame.ToUnity(r.x + fx * s.ahead, r.y + fy * s.ahead, r.z + 0.1);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
        }

        /// <summary>the trench across the travel `back` m behind the rider, from the 64 m target and from a 2 m capture at 2 mm texels</summary>
        static void Measure(string mode, string label, SnowDeform deform, Rider r, double back, string outDir)
        {
            double sp = Js.hypot(r.vx, r.vy), yaw = sp > 0.5 ? Math.Atan2(r.vx, r.vy) : r.heading;
            double fx = Math.Sin(yaw), fy = Math.Cos(yaw), px = r.x - fx * back, py = r.y - fy * back;
            var full = deform.Read();
            SaveImage(full, deform.Resolution, Path.Combine(outDir, $"deform_{mode}_{label}.png"));
            var coarse = new StringBuilder();
            for (int k = -4; k <= 4; k++)
            {
                var t = deform.TexelAt(full, px + fy * k * 0.125, py - fx * k * 0.125);
                coarse.Append(t == null ? " -" : F(" {0:F1}", t.Value.r / 255.0 * 50));
            }
            var fine = new SnowDeform(1000, 2) { originX = px - 1, originY = py - 1 };
            fine.sources.AddRange(deform.sources);
            fine.Capture();
            var px2 = fine.Read();
            // across the track every 2 mm: the depressed span round the deepest point, and the highest lip
            double deepest = 0, deepAt = 0, lip = 0;
            var depth = new double[901];
            for (int k = -450; k <= 450; k++)
            {
                var t = fine.TexelAt(px2, px + fy * k * 0.002, py - fx * k * 0.002);
                double d = t == null ? 0 : t.Value.r / 255.0 * 0.5;
                depth[k + 450] = d;
                if (d > deepest) { deepest = d; deepAt = k; }
                if (t != null) lip = Math.Max(lip, t.Value.g / 255.0 * 0.5);
            }
            int lo = (int)deepAt + 450, hi = lo;
            while (lo > 0 && depth[lo - 1] > 0) lo--;
            while (hi < 900 && depth[hi + 1] > 0) hi++;
            int hlo = (int)deepAt + 450, hhi = hlo;
            while (hlo > 0 && depth[hlo - 1] >= deepest / 2) hlo--;
            while (hhi < 900 && depth[hhi + 1] >= deepest / 2) hhi++;
            double footprint = BoardL * Math.Abs(Math.Sin(r.slip)) + BoardW * Math.Abs(Math.Cos(r.slip));
            Debug.Log(F("SnowTools: {0} {1} trench {2} m behind: deepest {3:F1} cm, depressed width {4:F3} m (at half depth {5:F3} m), lip {6:F1} cm; board {7} m wide, footprint across the travel {8:F3} m: {9}; 64 m target every 12.5 cm across (cm):{10}",
                mode, label, back, deepest * 100, (hi - lo + 1) * 0.002, (hhi - hlo + 1) * 0.002, lip * 100, BoardW, footprint,
                (hi - lo + 1) * 0.002 <= footprint + 0.004 ? "no wider than the board" : "WIDER THAN THE BOARD", coarse));
            SaveImage(px2, fine.Resolution, Path.Combine(outDir, $"deform2m_{mode}_{label}.png"));
            fine.sources.Clear();
            fine.Dispose();
        }

        /// <summary>the 64 m pass, timed: captures back to back, waited on through a readback, less the same with no stamps</summary>
        static void TimePass(SnowDeform deform)
        {
            const int N = 300;
            double Ms(bool stamps)
            {
                var keep = deform.sources.ToArray();
                if (!stamps) deform.sources.Clear();
                deform.Capture();
                AsyncGPUReadback.Request(deform.Texture).WaitForCompletion();
                var sw = Stopwatch.StartNew();
                for (int i = 0; i < N; i++) deform.Capture();
                AsyncGPUReadback.Request(deform.Texture).WaitForCompletion();
                double ms = sw.Elapsed.TotalMilliseconds / N;
                deform.sources.Clear(); deform.sources.AddRange(keep);
                return ms;
            }
            double with = Ms(true), without = Ms(false), with2 = Ms(true);
            Debug.Log(F("SnowTools: deformation pass ({0} px, {1} m): {2:F3} ms a capture with the stamps ({3:F3} on a second run), {4:F3} ms clear and mips only, so the stamps {5:F3} ms; wall clock over {6} back-to-back captures through a GPU readback",
                deform.Resolution, deform.size, with, with2, without, Math.Min(with, with2) - without, N));
        }

        /// <summary>a copy of the target as a picture: depression red, lip green, packed blue, each stretched to its maximum</summary>
        static void SaveImage(Color32[] px, int res, string path)
        {
            byte mr = 1, mg = 1;
            foreach (var c in px) { mr = Math.Max(mr, c.r); mg = Math.Max(mg, c.g); }
            var o = new Color32[px.Length];
            for (int i = 0; i < px.Length; i++) o[i] = new Color32((byte)(px[i].r * 255 / mr), (byte)(px[i].g * 255 / mg), px[i].b, 255);
            var t = new Texture2D(res, res, TextureFormat.RGBA32, false);
            t.SetPixels32(o);
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        static string F(string f, params object[] a) => string.Format(CultureInfo.InvariantCulture, f, a);

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static bool Flag(string name) => Array.IndexOf(Environment.GetCommandLineArgs(), name) >= 0;
    }
}

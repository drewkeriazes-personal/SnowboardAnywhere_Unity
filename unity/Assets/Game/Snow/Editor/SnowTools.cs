// FEAT-438 (U-49): replay a TS ride (a log from the TS trailcheck-style ride: start pose, snow world, the keys held per
// 1/60 s frame, the shot moments and their chase camera) on the Unity sim with the tracks and the deformation, and at
// each shot moment write a still and measure the trench. From the repo root, on the GPU (no -quit, no -nographics):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity
//     -executeMethod SnowboardAnywhere.Game.Snow.EditorTools.SnowTools.Ride -logFile - -ride <log.json> -out <dir>
//     [-packs <dir>] [-size 960x720] [-nodeform] [-time <hour>] [-month <1..12>] [-weather <cover>] [-cloudtime <s>]
// Stills render under the sky and its tone mapping, as the game: the log's hour and snow day, February, scattered cloud
// (TS's defaults), cumulus at -cloudtime plus the ride's time; with the rider, its spray and the trees, as TS's stills of
// the game's page (ReplayDressing). TS's powder log: fixtures/snow/powder-ride.json.
// Writes <mode>_<shot>.png and deform_<mode>_<shot>.png (the 64 m window, r depression, g lip) and logs "SnowTools:"
// lines: the rider beside TS's at each shot, what the still dressed (the rider's viewport point, live spray, the powder
// hold, the trees), the trench across the track 3 m behind the rider from the 64 m target (12.5 cm texels, as TS's
// probe) and from a 2 m capture of the same stamps at 2 mm texels (while moving), and the deformation pass's GPU time.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.Vfx;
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
        static CommandArgs Args => CommandArgs.Current;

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
            try
            {
                var (w, h) = Args.Size(960, 720);
                code = Run(Args.Get("-ride"), Args.Get("-out") ?? ".", w, h);
            }
            catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>replay the ride log at <paramref name="ridePath"/> on synth, its stills w x h into <paramref name="outDir"/>;
        /// 0 on success</summary>
        public static int Run(string ridePath, string outDir, int w, int h)
        {
            var log = JsonUtility.FromJson<Log>(File.ReadAllText(ridePath));
            outDir = Path.GetFullPath(outDir);
            Directory.CreateDirectory(outDir);
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // the terrain and the ride each get their own stream: TerrainLod applies tiles only between its worker batches
            var wd = log.start.world;
            var cam = SkyScene(wd.hour, out var terrain, out var sky);
            double cloudTime = Args.Number("-cloudtime", 0);
            var session = new RideSession(PackStream.Open("synth"));
            var sim = session.Rider;
            terrain.SetMoguls(log.start.moguls[0], log.start.moguls[1]);
            session.Ground.setMoguls(log.start.moguls[0], log.start.moguls[1]);
            var deform = new SnowDeform();
            deform.enabled = !RunOptions.Current.NoDeform;
            var tracks = new SnowTracks(session.Ground, new Material(Load(TracksShader)), new Material(Load(StampShader)), deform);
            session.Place(log.spawn.x, log.spawn.y, log.spawn.heading, log.mode == "groomer");
            var sw = sim.SnowWorld;
            sw.hour = wd.hour; sw.storm = wd.storm; sw.newSnow = wd.newSnow; sw.zLow = wd.zLow; sw.zHigh = wd.zHigh;
            sw.day = (SnowDay)Enum.Parse(typeof(SnowDay), wd.day);
            DrawDay(sky, sw.day, wd.newSnow);

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var input = new Sim.Input();
            using var dress = new ReplayDressing(cam, sky, terrain, session);
            int step = 0, shot = 0;
            foreach (var s in log.schedule)
                for (int k = 0; k < s.steps; k++)
                {
                    // TS places the shot camera from the rider before the shot frame, then runs that frame and draws it
                    bool shoot = shot < log.shots.Length && log.shots[shot].step == step + 1;
                    if (shoot) Aim(cam, session.Ground, sim, log.shots[shot], s);
                    input.Steer = s.steer; input.Tuck = s.tuck; input.Brake = s.brake;
                    session.Tick(Dt, input);
                    dress.Frame(Dt, input);
                    SnowTrail.Frame(tracks, deform, sim, Dt);
                    step++;
                    if (!shoot) continue;
                    var sh = log.shots[shot++];
                    StillCapture.Settle(terrain, cam);
                    dress.Settle();
                    sky.CloudTime = cloudTime + step * Dt;
                    var tex = StillCapture.Render(cam, rt);
                    Debug.Log($"SnowTools: {log.mode} {sh.label} {dress.Report()}");
                    File.WriteAllBytes(Path.Combine(outDir, $"{log.mode}_{sh.label}.png"), tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    Debug.Log(F("SnowTools: {0} {1} step {2}: Unity rider x {3:F2} y {4:F2} z {5:F2} speed {6:F2} m/s edge {7:F0} deg snow {8} {9:F2} m; TS x {10:F2} y {11:F2} z {12:F2} speed {13:F2}; apart {14:F2} m",
                        log.mode, sh.label, step, sim.X, sim.Y, sim.Z, sim.Speed, Math.Abs(sim.Edge) * 180 / Math.PI, sim.Snow.kind, sim.Snow.depth,
                        sh.after.x, sh.after.y, sh.after.z, sh.after.speed, Geom2D.Length(sim.X - sh.after.x, sim.Y - sh.after.y)));
                    Measure(log.mode, sh.label, deform, sim, outDir);
                }
            TimePass(deform);
            rt.Release();
            tracks.Dispose();
            deform.Dispose();
            return 0;
        }

        /// <summary>synth under the sky as the game draws it, at <paramref name="hour"/> (-time overrides) and -weather
        /// (default scattered, TS's Clouds setting), with trailcheck's 70 degree shot camera; the sky sets the far plane,
        /// as for the game's eye</summary>
        internal static Camera SkyScene(double hour, out TerrainLod terrain, out SkyRig sky)
        {
            var cam = StillCapture.MakeScene(PackStream.Open("synth"), out terrain, out sky, hour);
            string weather = RunOptions.Current.Cover ?? "scattered";
            var cover = Weather.Parse(weather) ?? throw new ArgumentException($"unknown weather {weather}");
            sky.SetWeather(cover, RunOptions.Current.ValleyFog);
            cam.fieldOfView = 70; cam.nearClipPlane = EyeCamera.Near;
            return cam;
        }

        /// <summary>the day's snow on the terrain as the ride scene draws it (RideScene.ApplyDaySnow at the sky's hour)</summary>
        internal static void DrawDay(SkyRig sky, SnowDay day, double newSnow)
        {
            double hour = sky.Clock.Hour(DateTime.UtcNow);
            TerrainLook.SetSnowCover(newSnow, FallingSnow.CalmWind.x, FallingSnow.CalmWind.y);
            TerrainLook.SetSkied(DaySnow.Skied(hour, day, newSnow), DaySnow.Spring(day));
            TerrainLook.SetSnowpack(Snowpack.snowpackState(sky.Clock.Month, day, newSnow));
        }

        static Shader Load(string path) => AssetDatabase.LoadAssetAtPath<Shader>(path) ?? throw new FileNotFoundException(path);

        /// <summary>
        /// trailcheck's shot camera: `back` m behind the rider along its travel, `side` m right, `up` m above, looking at a
        /// point `ahead` m on; then TS ChaseCamera.updateFree for the shot frame: the arrow keys held move it 1 m (60 m/s),
        /// and it stays 1.5 m over the ground, keeping its direction
        /// </summary>
        static void Aim(Camera cam, DemGround g, Rider r, Shot s, Step keys)
        {
            double sp = Geom2D.Length(r.Vx, r.Vy), yaw = sp > 0.5 ? Math.Atan2(r.Vx, r.Vy) : r.Heading;
            double fx = Math.Sin(yaw), fy = Math.Cos(yaw), rx = fy, ry = -fx;
            var eye = WorldFrame.ToUnity(r.X - fx * s.back + rx * s.side, r.Y - fy * s.back + ry * s.side, r.Z + s.up);
            var dir = (WorldFrame.ToUnity(r.X + fx * s.ahead, r.Y + fy * s.ahead, r.Z + 0.1) - eye).normalized;
            var right = new Vector3(dir.z, 0, -dir.x).normalized;
            float step = 60 * Dt;
            eye += dir * step * ((keys.tuck ? 1 : 0) - (keys.brake ? 1 : 0)) + right * step * keys.steer;
            var (px, py, pz) = WorldFrame.ToPack(eye);
            double floor = g.groundHeight(px, py) + 1.5;
            if (pz < floor) eye = WorldFrame.ToUnity(px, py, floor);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(dir));
        }

        /// <summary>the trench across the travel `back` m behind the rider, from the 64 m target and from a 2 m capture at 2 mm texels</summary>
        static void Measure(string mode, string label, SnowDeform deform, Rider r, string outDir)
        {
            const double back = 3;
            var full = Read(deform);
            SaveImage(full, deform.Resolution, Path.Combine(outDir, $"deform_{mode}_{label}.png"));
            double sp = Geom2D.Length(r.Vx, r.Vy);
            if (sp < 2) return; // stopped: the travel direction, and so "across", is gone
            double fx = r.Vx / sp, fy = r.Vy / sp, px = r.X - fx * back, py = r.Y - fy * back;
            var coarse = new StringBuilder();
            for (int k = -4; k <= 4; k++)
            {
                var t = TexelAt(deform, full, px + fy * k * 0.125, py - fx * k * 0.125);
                coarse.Append(t == null ? " -" : F(" {0:F1}", t.Value.r / 255.0 * 50));
            }
            var fine = new SnowDeform(1000, 2) { originX = px - 1, originY = py - 1 };
            fine.sources.AddRange(deform.sources);
            fine.Capture();
            var px2 = Read(fine);
            // across the track every 2 mm: the depressed span round the deepest point, and the highest lip
            double deepest = 0, deepAt = 0, lip = 0;
            var depth = new double[901];
            for (int k = -450; k <= 450; k++)
            {
                var t = TexelAt(fine, px2, px + fy * k * 0.002, py - fx * k * 0.002);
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
            double footprint = BoardL * Math.Abs(Math.Sin(r.Slip)) + BoardW * Math.Abs(Math.Cos(r.Slip));
            Debug.Log(F("SnowTools: {0} {1} trench {2} m behind: deepest {3:F1} cm, depressed width {4:F3} m (at half depth {5:F3} m), lip {6:F1} cm; board {7} m wide, its footprint across the travel now {8:F3} m (the section 3 m back was laid with its own slip and skid); 64 m target every 12.5 cm across (cm):{9}",
                mode, label, back, deepest * 100, (hi - lo + 1) * 0.002, (hhi - hlo + 1) * 0.002, lip * 100, BoardW, footprint,
                coarse));
            SaveImage(px2, fine.Resolution, Path.Combine(outDir, $"deform2m_{mode}_{label}.png"));
            fine.sources.Clear();
            fine.Dispose();
        }

        /// <summary>
        /// The 64 m pass, timed on the GPU: N captures recorded into one command buffer, executed and waited on through a
        /// readback, less the same wait with nothing recorded; then the same with no stamps (the clear and the mips alone).
        /// </summary>
        static void TimePass(SnowDeform deform)
        {
            const int N = 500;
            var keep = deform.sources.ToArray();
            double Ms(int n)
            {
                using var c = new CommandBuffer();
                for (int i = 0; i < n; i++) deform.Record(c);
                double best = double.PositiveInfinity;
                for (int run = 0; run < 5; run++)
                {
                    AsyncGPUReadback.Request(deform.Texture).WaitForCompletion();
                    var sw = Stopwatch.StartNew();
                    Graphics.ExecuteCommandBuffer(c);
                    AsyncGPUReadback.Request(deform.Texture).WaitForCompletion();
                    best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
                }
                return best;
            }
            double idle = Ms(0), with = (Ms(N) - idle) / N;
            deform.sources.Clear();
            double without = (Ms(N) - idle) / N;
            deform.sources.AddRange(keep);
            Debug.Log(F("SnowTools: deformation pass ({0} px, {1} m, {2} stamp sources): {3:F4} ms a capture, of which the clear and mips {4:F4} ms; {5} captures in one command buffer, best of 5, through a GPU readback",
                deform.Resolution, deform.size, keep.Length, with, without, N));
        }

        /// <summary>a copy of the target as a picture: depression red, lip green, packed blue, each stretched to its maximum</summary>
        internal static void SaveImage(Color32[] px, int res, string path)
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

        /// <summary>the target's texels, row 0 at the window's south edge</summary>
        internal static Color32[] Read(SnowDeform d)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = d.Texture;
            var t = new Texture2D(d.Resolution, d.Resolution, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, d.Resolution, d.Resolution), 0, 0);
            RenderTexture.active = prev;
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        /// <summary>the texel under a pack point, or null outside the window</summary>
        static Color32? TexelAt(SnowDeform d, Color32[] px, double x, double y)
        {
            int i = (int)Math.Floor((x - d.originX) / d.size * d.Resolution), j = (int)Math.Floor((y - d.originY) / d.size * d.Resolution);
            return i < 0 || j < 0 || i >= d.Resolution || j >= d.Resolution ? (Color32?)null : px[j * d.Resolution + i];
        }

        static string F(string f, params object[] a) => string.Format(CultureInfo.InvariantCulture, f, a);
    }
}

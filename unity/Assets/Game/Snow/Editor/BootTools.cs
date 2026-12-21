// FEAT-067 (U-51): the bootprints beside TS. Reads a log from the TS walk ride (a scratch copy of U-49's trackride: ride,
// stop, strap out, walk; the keys held per 1/60 s frame, the strap press, the shot moments, the render-pose rider each
// frame and every foot plant) and checks the port two ways. From the repo root, on the GPU (no -quit, no -nographics):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -projectPath unity
//     -executeMethod SnowboardAnywhere.Game.Snow.EditorTools.BootTools.Walk -logFile - -walk <log.json> -out <dir>
//     [-packs <dir>] [-size 960x720] [-time <hour>] [-month <1..12>] [-weather <cover>] [-cloudtime <s>]
// Stills render under the sky and its tone mapping, as the game and SnowTools.Ride: the log's hour and snow day, February,
// scattered cloud (TS's defaults), cumulus at -cloudtime plus the walk's time; with the rider, its spray and the trees, as
// TS's stills of the game's page (ReplayDressing), the rider view stepping the gait the prints come from.
// 1. Trace: TS's own rider, frame by frame, into FootSteps: every plant against TS's (cm and frame).
// 2. Replay: the same keys and strap press on the Unity sim with the tracks, the deformation and the prints; a still at
//    each shot moment (<mode>_<shot>.png), the deformation window after the walk (deform_<mode>.png), the plants against
//    TS's (as laid, and from where each rider stood when the board came off), and the target's depression at each print.
// Logs "BootTools:" lines; exits 1 when a traced plant is more than 1 cm or a frame off TS's.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Snow.EditorTools
{
    public static class BootTools
    {
        static CommandArgs Args => CommandArgs.Current;

        const string Dir = "Assets/Game/Snow/";
        const float Dt = 1 / 60f;

#pragma warning disable 0649 // JsonUtility fills these
        [Serializable] class World { public double hour, storm, newSnow, zLow, zHigh; public string day; }
        [Serializable] class State { public double x, y, z, heading, speed; public World world; public double[] moguls; }
        [Serializable] class Step { public int steps, steer; public bool tuck, brake, strap; }
        [Serializable] class Shot { public string label; public double back, side, up, ahead; public int step; public State after; }
        [Serializable] class Frame { public int f; public double dt, x, y, z, heading, vx, vy, sink, slopeDeg, slideSpeed, footU; public bool onGround, slipping; public double[] normal; public string strapState; }
        [Serializable] class TsPlant { public int f, side; public double x, y, yaw, sink, kick; }
        [Serializable] class Log { public string mode; public State spawn, start; public Step[] schedule; public Shot[] shots; public Frame[] trace; public TsPlant[] plants; }
#pragma warning restore 0649

        public static void Walk()
        {
            int code = 1;
            try
            {
                var (w, h) = Args.Size(960, 720);
                code = Run(Args.Get("-walk"), Args.Get("-out") ?? ".", w, h);
            }
            catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>check the walk log at <paramref name="walkPath"/> on synth and write its stills (w x h) into <paramref name="outDir"/>;
        /// 0 when every traced plant matches TS's</summary>
        public static int Run(string walkPath, string outDir, int w, int h)
        {
            var log = JsonUtility.FromJson<Log>(File.ReadAllText(walkPath));
            outDir = Path.GetFullPath(outDir);
            Directory.CreateDirectory(outDir);
            ShaderUtil.allowAsyncCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var cam = SnowTools.SkyScene(log.start.world.hour, out var terrain, out var sky);
            var session = new RideSession(PackStream.Open("synth"));
            terrain.SetMoguls(log.start.moguls[0], log.start.moguls[1]);
            session.Ground.setMoguls(log.start.moguls[0], log.start.moguls[1]);

            bool traced = Trace(log, session);
            Replay(log, session, cam, terrain, sky, w, h, outDir);
            return traced ? 0 : 1;
        }

        /// <summary>TS's render-pose rider, frame by frame, into FootSteps; every plant against TS's</summary>
        static bool Trace(Log log, RideSession session)
        {
            var r = new Rider(session.Ground, session.Colliders.Collider);
            var steps = new FootSteps((x, y) => session.Ground.groundHeight(x, y));
            var got = new List<(int f, Plant p, double sink)>();
            int frame = 0;
            steps.onPlant = (p, sink) => got.Add((frame, p, sink));
            foreach (var t in log.trace)
            {
                frame = t.f;
                r.X = t.x; r.Y = t.y; r.Z = t.z; r.Heading = t.heading; r.Vx = t.vx; r.Vy = t.vy; r.OnGround = t.onGround; r.Sink = t.sink;
                Array.Copy(t.normal, r.Normal, 3);
                r.SlopeDeg = t.slopeDeg; r.SlideVx = t.slideSpeed; r.SlideVy = 0;
                r.StrapState = WireText.Parse<StrapState>(t.strapState);
                r.IsOnFoot = r.StrapState == StrapState.None && t.footU >= 1;
                r.StrapT = r.StrapState == StrapState.Off ? t.footU * Tuning.UnstrapTime : r.StrapState == StrapState.On ? (1 - t.footU) * Tuning.StrapTime : 0;
                r.SlipT = t.slipping && t.slideSpeed <= 0.6 ? 1 : 0;
                steps.Update(r, t.dt);
            }
            double worst = 0;
            int frameOff = 0;
            for (int i = 0; i < Math.Max(got.Count, log.plants.Length); i++)
            {
                if (i >= got.Count || i >= log.plants.Length) { Debug.Log(F("BootTools: trace plant {0}: missing on the {1} side", i, i >= got.Count ? "Unity" : "TS")); frameOff++; continue; }
                var (f, p, sink) = got[i];
                var ts = log.plants[i];
                double d = Geom2D.Length(p.x - ts.x, p.y - ts.y);
                worst = Math.Max(worst, d);
                if (f != ts.f || p.side != ts.side) frameOff++;
                Debug.Log(F("BootTools: trace plant {0} side {1} frame {2} (TS {3}): x {4:F4} y {5:F4} yaw {6:F4} sink {7:F3} kick {8:F2}; TS x {9:F4} y {10:F4} yaw {11:F4} sink {12:F3}; apart {13:F2} cm",
                    i, p.side, f, ts.f, p.x, p.y, p.yaw, sink, p.kick, ts.x, ts.y, ts.yaw, ts.sink, d * 100));
            }
            Debug.Log(F("BootTools: trace: {0} plants (TS {1}), worst {2:F3} cm apart, {3} off by a frame, side or count", got.Count, log.plants.Length, worst * 100, frameOff));
            return worst < 0.01 && frameOff == 0;
        }

        /// <summary>the TS keys and strap press on the Unity sim, with stills, the plants and the deformation at each print</summary>
        static void Replay(Log log, RideSession session, Camera cam, Terrain.TerrainLod terrain, SkyRig sky, int w, int h, string outDir)
        {
            double cloudTime = Args.Number("-cloudtime", 0);
            var sim = session.Rider;
            var deform = new SnowDeform();
            var tracks = new SnowTracks(session.Ground, new Material(Load("Tracks.shader")), new Material(Load("Stamp.shader")), deform);
            var boots = new BootTrail(session.Ground, Load("Bootprints.shader"), Load("PrintStamp.shader"), deform);
            var got = new List<(int f, Plant p)>();
            int step = 0, shot = 0, strapStep = -1;
            double strapX = 0, strapY = 0;
            var add = boots.steps.onPlant;
            boots.steps.onPlant = (p, sink) => { got.Add((step, p)); add(p, sink); };
            session.Place(log.spawn.x, log.spawn.y, log.spawn.heading, false);
            var wd = log.start.world;
            var sw = sim.SnowWorld;
            sw.hour = wd.hour; sw.storm = wd.storm; sw.newSnow = wd.newSnow; sw.zLow = wd.zLow; sw.zHigh = wd.zHigh;
            sw.day = (SnowDay)Enum.Parse(typeof(SnowDay), wd.day);
            StillCapture.DrawDay(sky, sw.day, wd.newSnow);
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            var input = new Sim.Input();
            using var dress = new ReplayDressing(cam, sky, terrain, session, boots);
            foreach (var s in log.schedule)
            {
                if (s.strap)
                {
                    Debug.Log(F("BootTools: strap at frame {0}: \"{1}\" (speed {2:F2} m/s)", step + 1, sim.ToggleBoard(), sim.Speed));
                    strapStep = step + 1; strapX = sim.X; strapY = sim.Y;
                }
                for (int k = 0; k < s.steps; k++)
                {
                    bool shoot = shot < log.shots.Length && log.shots[shot].step == step + 1;
                    if (shoot) Aim(cam, session.Ground, sim, log.shots[shot], s);
                    input.Steer = s.steer; input.Tuck = s.tuck; input.Brake = s.brake;
                    session.Tick(Dt, input);
                    step++;
                    dress.Frame(Dt, input); // steps the gait after step++, so a plant counts on this frame
                    SnowTrail.Frame(tracks, deform, sim, Dt, boots);
                    if (!shoot) continue;
                    var sh = log.shots[shot++];
                    StillCapture.Settle(terrain, cam);
                    dress.Settle();
                    sky.CloudTime = cloudTime + step * Dt;
                    var tex = StillCapture.Render(cam, rt);
                    Debug.Log($"BootTools: {log.mode} {sh.label} {dress.Report()}");
                    File.WriteAllBytes(Path.Combine(outDir, $"{log.mode}_{sh.label}.png"), tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    Debug.Log(F("BootTools: {0} {1} frame {2}: Unity rider x {3:F2} y {4:F2} z {5:F2} speed {6:F2}, on foot {7}, {8} prints; TS x {9:F2} y {10:F2} z {11:F2} speed {12:F2}; apart {13:F2} m",
                        log.mode, sh.label, step, sim.X, sim.Y, sim.Z, sim.Speed, sim.IsOnFoot, boots.prints.Count,
                        sh.after.x, sh.after.y, sh.after.z, sh.after.speed, Geom2D.Length(sim.X - sh.after.x, sim.Y - sh.after.y)));
                }
            }
            // TS's rider where the board came off: the trace frame before the strap frame
            var tsAt = Array.Find(log.trace, t => t.f == strapStep - 1) ?? log.trace[0];
            for (int i = 0; i < Math.Max(got.Count, log.plants.Length); i++)
            {
                if (i >= got.Count || i >= log.plants.Length) { Debug.Log(F("BootTools: replay plant {0}: missing on the {1} side", i, i >= got.Count ? "Unity" : "TS")); continue; }
                var (f, p) = got[i];
                var ts = log.plants[i];
                double ux = p.x - strapX, uy = p.y - strapY, tx = ts.x - tsAt.x, ty = ts.y - tsAt.y;
                Debug.Log(F("BootTools: replay plant {0} side {1} frame {2} (TS {3}): x {4:F3} y {5:F3} yaw {6:F3} (TS {7:F3} {8:F3} yaw {9:F3}), {10:F2} m apart; from where the board came off ({11:F3}, {12:F3}) m (TS ({13:F3}, {14:F3})), {15:F1} cm apart",
                    i, p.side, f, ts.f, p.x, p.y, p.yaw, ts.x, ts.y, ts.yaw, Geom2D.Length(p.x - ts.x, p.y - ts.y),
                    ux, uy, tx, ty, Geom2D.Length(ux - tx, uy - ty) * 100));
            }
            Depressions(deform, boots.prints, Path.Combine(outDir, $"deform_{log.mode}.png"));
            rt.Release();
            boots.Dispose();
            tracks.Dispose();
            deform.Dispose();
        }

        /// <summary>the deformation target's depression under each print's centre, and the window as a picture (red depression, green lip)</summary>
        static void Depressions(SnowDeform d, Bootprints prints, string path)
        {
            d.Capture();
            var px = SnowTools.Read(d);
            var o = WorldFrame.Origin;
            for (int s = 0; s < prints.Count; s++)
            {
                var (pos, depth, fill) = prints[s];
                int i = (int)Math.Floor((pos.x + o.x - d.originX) / d.size * d.Resolution), j = (int)Math.Floor((pos.z + o.y - d.originY) / d.size * d.Resolution);
                string at = i < 0 || j < 0 || i >= d.Resolution || j >= d.Resolution ? "outside the window" : F("{0:F1} cm", px[j * d.Resolution + i].r / 255.0 * 50);
                Debug.Log(F("BootTools: print {0} depth {1:F3} m fill {2:F2}: the target's depression under its centre {3} (texel {4:F3} m)", s, depth, fill, at, d.size / d.Resolution));
            }
            SnowTools.SaveImage(px, d.Resolution, path);
        }

        static Shader Load(string file) => AssetDatabase.LoadAssetAtPath<Shader>(Dir + file) ?? throw new FileNotFoundException(Dir + file);

        /// <summary>the TS shot camera (SnowTools.Aim): `back` m behind the rider along its travel (its heading when slow), `side` m right, `up` m above, looking `ahead` m on; the arrow keys held move it 1 m and it stays 1.5 m over the ground</summary>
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

        static string F(string f, params object[] a) => string.Format(CultureInfo.InvariantCulture, f, a);
    }
}

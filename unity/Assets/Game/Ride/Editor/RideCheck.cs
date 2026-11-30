// FEAT-465 (U-91): the headless ride check, the Unity side of MapPacker's ride stage (TS game/tools/shoot.mjs; M-7's
// --engine unity). From the repo root (no GPU needed; the project must not be open in the Editor):
//   "C:\Program Files\Unity\Hub\Editor\6000.3.29f1\Editor\Unity.exe" -batchmode -nographics -projectPath unity -executeMethod SnowboardAnywhere.Game.EditorTools.RideCheck.Run -logFile -
//     -pack vail [-packs <dir>] [-trace fixtures/traces/carve-synth.json] -out <raw>/shots/ride-unity.json
// Rides the pack from its start (meta.start) through RideSession, the production ride's frame loop, on the input of
// shoot.mjs (settle, tuck 4 s, carve right 2 s, carve left 2 s, charge, jump, ride on 5 s, at 60 fps), or on a recorded
// FEAT-398 input trace (-trace: its per-frame dt and input; its start too when it was recorded on this pack). Logs one
// "RideCheck:" line per stage as shoot.mjs logs its stills. Passes when the pack loads, every frame's pose is finite
// and the rider gets down the hill (moves 5 m or more); then writes -out in the shape of MapPacker's ride.json
// ({build, at}, plus engine, stages and timings) and exits 0. Exits 1 (and writes nothing) otherwise.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Game.EditorTools
{
    public static class RideCheck
    {
        /// <summary>shoot.mjs's ride: (label, frames at 1/60 s, input); the jump is released on the first frame of "06_jump"</summary>
        static readonly (string label, int frames, Func<Sim.Input> input)[] ShootScript =
        {
            ("01_start", 30, () => new Sim.Input()),
            ("02_tuck_4s", 240, () => new Sim.Input { tuck = true }),
            ("03_carve_right", 120, () => new Sim.Input { steer = 1 }),
            ("04_carve_left", 120, () => new Sim.Input { steer = -1 }),
            ("05_charge", 40, () => new Sim.Input { jumpHeld = true }),
            ("06_jump", 30, () => new Sim.Input()),
            ("07_later", 300, () => new Sim.Input()),
        };

        public static void Run()
        {
            int code = 1;
            try { code = Ride(); } catch (Exception e) { Debug.LogException(e); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        static int Ride()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string slug = Arg("-pack") ?? throw new ArgumentException("give -pack <slug> -out <ride.json>");
            string outFile = Path.GetFullPath(Path.Combine(repo, Arg("-out") ?? throw new ArgumentException("give -out <ride.json>")));
            var wall = Stopwatch.StartNew();
            var stream = PackStream.Open(slug, Arg("-packs"));
            var meta = stream.Reader.Meta;
            var session = new RideSession(stream);
            var r = session.Rider;
            double sx = meta.StartX, sy = meta.StartY, sh = meta.StartHeading, sv = 0;

            // the frames to ride: (dt, input, the stage it ends, if any)
            var frames = new List<(double dt, Sim.Input input, string stage)>();
            string inputName = Arg("-trace");
            if (inputName != null)
            {
                var trace = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(repo, inputName)));
                var list = (List<object>)trace["frames"];
                for (int i = 0; i < list.Count; i++)
                {
                    var f = (Dictionary<string, object>)list[i];
                    frames.Add(((double)f["dt"], ToInput((Dictionary<string, object>)f["input"]), i == list.Count - 1 ? "trace_end" : null));
                }
                var ground = trace.TryGetValue("ground", out var g) ? g as Dictionary<string, object> : null;
                if (ground != null && ground.TryGetValue("pack", out var p) && (string)p == slug)
                {
                    var st = (Dictionary<string, object>)trace["start"];
                    sx = (double)st["x"]; sy = (double)st["y"]; sh = (double)st["heading"]; sv = (double)st["v"];
                }
            }
            else
            {
                inputName = "shoot.mjs";
                foreach (var (label, n, input) in ShootScript)
                    for (int i = 0; i < n; i++)
                    {
                        var inp = input();
                        inp.jumpReleased = label == "06_jump" && i == 0;
                        frames.Add((1.0 / 60, inp, i == n - 1 ? label : null));
                    }
            }

            session.Place(sx, sy, sh, false);
            if (sv != 0) // the trace recorder's start speed, along the snow (TraceRideTests)
            {
                var nrm = session.Ground.groundNormal(r.x, r.y, new double[] { 0, 0, 1 });
                r.vx = Math.Sin(sh) * sv; r.vy = Math.Cos(sh) * sv; r.vz = -(nrm[0] * r.vx + nrm[1] * r.vy) / nrm[2];
            }
            double z0 = r.z, moved = 0, simT = 0;
            var problems = new List<string>();
            var stages = new StringBuilder();
            Debug.Log(F("RideCheck: pack {0} build {1}, start x {2:F2} y {3:F2} heading {4:F4} z {5:F2}, input {6} ({7} frames); loaded in {8} ms",
                stream.Reader.Dir, meta.Build, sx, sy, sh, z0, inputName, frames.Count, wall.ElapsedMilliseconds));
            var rideClock = Stopwatch.StartNew();
            for (int i = 0; i < frames.Count; i++)
            {
                session.Tick(frames[i].dt, frames[i].input);
                simT += frames[i].dt;
                if (!(Finite(r.x) && Finite(r.y) && Finite(r.z) && Finite(r.speed))) { problems.Add($"pose not finite at frame {i}"); break; }
                moved = Math.Max(moved, Math.Sqrt((r.x - sx) * (r.x - sx) + (r.y - sy) * (r.y - sy)));
                if (frames[i].stage == null) continue;
                string line = F("{{\"label\": \"{0}\", \"frame\": {1}, \"x\": {2:F2}, \"y\": {3:F2}, \"z\": {4:F2}, \"speed\": {5:F2}, \"onGround\": {6}, \"crashed\": {7}}}",
                    frames[i].stage, i + 1, r.x, r.y, r.z, r.speed, r.onGround ? "true" : "false", r.crashed > 0 ? "true" : "false");
                Debug.Log("RideCheck: " + line);
                stages.Append(stages.Length > 0 ? ",\n    " : "").Append(line);
            }
            long rideMs = rideClock.ElapsedMilliseconds;
            if (moved < 5) problems.Add(F("the rider moved only {0:F2} m from the start", moved));
            Debug.Log(F("RideCheck: {0} frames ({1:F1} s of sim, {2} steps) in {3} ms; moved {4:F1} m, dropped {5:F1} m; {6}",
                frames.Count, simT, r.steps, rideMs, moved, z0 - r.z, problems.Count == 0 ? "ride ok" : "RIDE FAILED: " + string.Join("; ", problems)));
            if (problems.Count > 0) return 1;

            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            File.WriteAllText(outFile, F("{{\n  \"build\": \"{0}\",\n  \"at\": \"{1}\",\n  \"engine\": \"unity\",\n  \"unity\": \"{2}\",\n  \"pack\": \"{3}\",\n" +
                "  \"input\": \"{4}\",\n  \"start\": {{\"x\": {5}, \"y\": {6}, \"heading\": {7}}},\n  \"frames\": {8},\n  \"steps\": {9},\n  \"simSeconds\": {10:F3},\n" +
                "  \"rideMs\": {11},\n  \"wallMs\": {12},\n  \"moved\": {13:F2},\n  \"dropped\": {14:F2},\n  \"stages\": [\n    {15}\n  ]\n}}\n",
                meta.Build, DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), Application.unityVersion, slug,
                inputName.Replace("\\", "/"), sx, sy, sh, frames.Count, r.steps, simT, rideMs, wall.ElapsedMilliseconds, moved, z0 - r.z, stages));
            Debug.Log($"RideCheck: wrote {outFile}");
            return 0;
        }

        static Sim.Input ToInput(Dictionary<string, object> o) => new Sim.Input
        {
            steer = (double)o["steer"], tuck = (bool)o["tuck"], brake = (bool)o["brake"], jumpHeld = (bool)o["jumpHeld"],
            jumpReleased = (bool)o["jumpReleased"], grab = (bool)o["grab"], squat = (bool)o["squat"], skate = (bool)o["skate"],
            lean = (double)o["lean"], balance = (double)o["balance"],
        };

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        static string F(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }
    }
}

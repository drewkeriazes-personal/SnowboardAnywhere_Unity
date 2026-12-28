using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-perf &lt;out.json&gt;`: the frame cost of the game as shipped, for tools/perf_budgets.mjs (docs/dev/testing.md).
    /// Once the menu is live it holds the eye camera at each view of the `-perfSpots` spot.json files (`;` between
    /// them), the menu away, as the TS gpu_ab.mjs does: settle, warm up, then `-perfHold` seconds measured. Then it
    /// rides free ride from the start as the TS playperf.mjs does, `-perfRide` seconds standing and as many tucking,
    /// writes the report and quits. The report also holds the launch's load (its steps, sim ready and menu live, as
    /// the TS loadperf.mjs prints them) and per row the tiles that landed in it (as tileperf.mjs). `-perfPreset
    /// low|medium|high` is the Graphics detail level over the default settings; the frame cap is off, and vsync too
    /// unless `-vsync`. `-perfAblate` adds <see cref="PerfAblation"/> at each view, `-perfTerms`
    /// <see cref="PerfTerms"/>, and `-perfMarks` <see cref="PerfMarks"/> to every row.
    /// </summary>
    sealed class PerfRun
    {
        const double WarmupSeconds = 3, RestartSeconds = 0.5, SettleTimeoutSeconds = 180;
        /// <summary>frames in a row with nothing streaming before a view counts as settled</summary>
        const int QuietFrames = 5;
        const double KmhPerMs = 3.6;

        readonly string _out, _preset;
        readonly List<(string Spot, EyePose Pose)> _views = new List<(string, EyePose)>();
        readonly double _holdSeconds, _rideSeconds;
        readonly bool _vsync, _ablate, _terms, _marks;
        bool _tuck;

        PerfRun(GameOptions o)
        {
            // a refused -perf* value would measure the defaults into a report that looks valid, so the run stops instead
            string refused = o.Warnings.Find(w => w.StartsWith("-perf", StringComparison.Ordinal));
            if (refused != null) throw new ArgumentException(refused);
            _out = Path.GetFullPath(o.Perf);
            _preset = o.PerfPreset;
            _holdSeconds = o.PerfHold ?? 10;
            _rideSeconds = o.PerfRide ?? 10;
            _vsync = CommandArgs.Current.Has("-vsync");
            _ablate = o.PerfAblate;
            _terms = o.PerfTerms;
            _marks = o.PerfMarks;
            foreach (string file in (o.PerfSpots ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string spot = Path.GetFileName(Path.GetDirectoryName(Path.GetFullPath(file)));
                foreach (var pose in EyePose.FromSpot(file)) _views.Add((spot, pose));
            }
        }

        public static PerfRun FromOptions(GameOptions o) => o.Perf != null ? new PerfRun(o) : null;

        /// <summary>The measured settings over the defaults: the preset, the back buffer's own resolution, no frame cap.</summary>
        public void Preset(Settings settings)
        {
            if (_preset != null) Settings.ApplyQuality(settings, _preset);
            settings["pixelRatio"] = 1.0;
            settings["targetFps"] = 0.0;
        }

        /// <summary>The scripted hands on the ride: nothing, or the tuck, whatever the devices read.</summary>
        public void Drive(Sim.Input input)
        {
            input.Steer = input.Lean = input.Balance = input.Fore = 0;
            input.Brake = input.JumpHeld = input.JumpReleased = input.Grab = input.Squat = input.Skate = false;
            input.Tuck = _tuck;
            input.TuckDepth = 1;
        }

        /// <summary>
        /// The whole run, started when the menu goes live. A step that throws quits the player with exit code 1: Unity
        /// only stops a coroutine that throws, and the tool would wait out its timeout for a report that never comes.
        /// </summary>
        public IEnumerator Run(App app) => Guarded(Steps(app));

        internal static IEnumerator Guarded(IEnumerator run)
        {
            var steps = new Stack<IEnumerator>();
            steps.Push(run);
            while (steps.Count > 0)
            {
                object next;
                try
                {
                    if (!steps.Peek().MoveNext()) { steps.Pop(); continue; }
                    next = steps.Peek().Current;
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    foreach (var step in steps) (step as IDisposable)?.Dispose();
                    Application.Quit(1);
                    yield break;
                }
                // a nested step is walked here, not handed to Unity, so its throw is caught too
                if (next is IEnumerator nested) steps.Push(nested);
                else yield return next;
            }
        }

        IEnumerator Steps(App app)
        {
            QualitySettings.vSyncCount = _vsync ? 1 : 0;
            var scene = app.Scene;
            var report = NewReport(app);
            using var marks = _marks ? new PerfMarks() : null;
            using var probe = new PerfProbe(RideScene.PassMarkers, marks);
            foreach (var (spot, pose) in _views)
            {
                app.MenuFlow.HoldEye(pose);
                var row = new PerfRow { spot = spot, view = pose.id };
                long from = Stopwatch.GetTimestamp();
                var fallbacks = FallbacksNow(scene);
                yield return Settle(scene, row);
                yield return Wait(WarmupSeconds);
                yield return probe.Measure(row, _holdSeconds);
                if (_ablate) yield return PerfAblation.Measure(probe, row, scene, Camera.main);
                if (_terms) yield return PerfTerms.Measure(probe, row, scene);
                Finish(row, from, fallbacks, scene, report.views);
            }

            app.OnRide(Mode.free);
            foreach (bool tuck in new[] { false, true })
            {
                var row = new PerfRow { spot = "ride", view = tuck ? "tuck" : "stand" };
                long from = Stopwatch.GetTimestamp();
                // settled is read at the start, where the window is measured; the rider slides while it waits, so place again
                app.Rides.Place();
                yield return Settle(scene, row);
                app.Rides.Place();
                // the place zeroes the rider's step counts, so the pack's are taken from here too
                var fallbacks = FallbacksNow(scene);
                yield return Wait(RestartSeconds);
                _tuck = tuck;
                yield return probe.Measure(row, _rideSeconds);
                _tuck = false;
                var rider = scene.Session.Rider;
                (row.x, row.y, row.speedKmh) = (rider.X, rider.Y, rider.Speed * KmhPerMs);
                (row.steps, row.coarseSteps) = (rider.Steps, rider.CoarseSteps);
                Finish(row, from, fallbacks, scene, report.ride);
            }

            report.size = $"{Screen.width}x{Screen.height}";
            Directory.CreateDirectory(Path.GetDirectoryName(_out));
            File.WriteAllText(_out, JsonUtility.ToJson(report, true));
            Debug.Log($"Perf: wrote {_out}");
            Application.Quit();
        }

        PerfReport NewReport(App app) => new PerfReport
        {
            load = LoadOf(app.MenuFlow, app.Scene.Session.Stream),
            unityVersion = Application.unityVersion, version = Application.version, pack = app.PackSlug,
            packBuild = app.Scene.Session.Pack.Meta.Build, preset = app.Settings.str("quality"), vsync = _vsync,
            development = Debug.isDebugBuild, gpu = SystemInfo.graphicsDeviceName, api = SystemInfo.graphicsDeviceType.ToString(),
            cpu = SystemInfo.processorType, os = SystemInfo.operatingSystem, machine = Environment.MachineName,
            started = DateTime.UtcNow.ToString("s", CultureInfo.InvariantCulture) + "Z",
            systemMemoryMB = SystemInfo.systemMemorySize, graphicsMemoryMB = SystemInfo.graphicsMemorySize,
            holdS = _holdSeconds, rideS = _rideSeconds,
        };

        /// <summary>The load to the menu going live: its steps and the tiles that landed by then.</summary>
        static LoadReport LoadOf(MenuFlow menu, PackStream stream)
        {
            var log = menu.Load;
            var tiles = TileRow.Of(stream.Tiles, log.TimestampAt(0), log.TimestampAt(menu.LiveMs));
            return LoadReport.Of(log, menu.SimReadyMs, menu.LiveMs, tiles);
        }

        /// <summary>Waits until neither the terrain nor the trees are streaming, or the timeout, which the row records.</summary>
        internal static IEnumerator Settle(RideScene scene, PerfRow row)
        {
            var clock = Stopwatch.StartNew();
            for (int quiet = 0; quiet < QuietFrames && clock.Elapsed.TotalSeconds < SettleTimeoutSeconds;)
            {
                yield return null;
                quiet = scene.Terrain.SettledWithLines && scene.Trees.Settled ? quiet + 1 : 0;
                row.settled = quiet >= QuietFrames;
            }
            row.settleMs = clock.Elapsed.TotalMilliseconds;
        }

        internal static IEnumerator Wait(double seconds)
        {
            for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds;) yield return null;
        }

        /// <summary>The pack's coarse height fallbacks so far: in the rider's physics step, and every other read.</summary>
        static (int physics, int other) FallbacksNow(RideScene scene) =>
            (scene.Session.Pack.CoarseFallbacks, scene.Session.Pack.OtherFallbacks);

        /// <param name="from">the row's start (Stopwatch timestamp): the tiles that landed since are the row's</param>
        /// <param name="fallbacks">the pack's fallback counts at the row's start (<see cref="FallbacksNow"/>)</param>
        static void Finish(PerfRow row, long from, (int physics, int other) fallbacks, RideScene scene, List<PerfRow> rows)
        {
            row.tiles = TileRow.Of(scene.Session.Stream.Tiles, from, Stopwatch.GetTimestamp());
            var now = FallbacksNow(scene);
            (row.physicsFallbacks, row.otherFallbacks) = (now.physics - fallbacks.physics, now.other - fallbacks.other);
            row.chunks = scene.Terrain.Built;
            row.terrainTriangles = scene.Terrain.Triangles;
            row.treesLive = scene.Trees.LiveTrees;
            row.treesDrawn = scene.Trees.DrawnPerLod();
            rows.Add(row);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "Perf: {0}/{1}: GPU {2:F2} ms (p15 {3:F2}, {4} samples), frame {5:F2} ms (p95 {6:F2}, max {7:F2}, {8} over 33 ms), " +
                "CPU main {9:F2} ms, {10} draw calls, {11} triangles, {12} chunks, {13} trees, {14:F0} MB used; settled {15} in {16:F0} ms",
                row.spot, row.view, row.gpuMs.median, row.gpuMs.p15, row.gpuMs.n, row.frameMs.median, row.frameMs.p95, row.frameMs.max,
                row.frameMs.over33, row.cpuMainMs.median, row.drawCalls, row.triangles, row.chunks, row.treesLive, row.totalUsedMB,
                row.settled, row.settleMs));
        }
    }
}

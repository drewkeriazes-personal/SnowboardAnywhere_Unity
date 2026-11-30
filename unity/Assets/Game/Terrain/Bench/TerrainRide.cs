using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.Ride;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Game.Terrain.Bench
{
    /// <summary>
    /// FEAT-430 (U-41): the hitch log for "no hitch over 33 ms while riding the start". A scripted eye camera moves at
    /// riding speed along two legs, each after the terrain has settled at its first point: "vail-start", the TS game's
    /// start (pack meta.start, the Back Bowls gateway) straight down its heading, and "born-free", U-13's Born Free
    /// polyline (Game/Ride RunStart). The camera sits eye metres over the drawn surface and looks down the path. Every frame of the
    /// ride: the frame time (unscaled delta), and from FrameTimingManager the main thread's CPU time and the GPU time.
    /// Arguments (player or Play mode): -packs dir, -speed m/s (default 15), -seconds per leg at most (default 120), -out file.json (default terrain-ride-&lt;time&gt;.json
    /// beside the exe, or in the project folder in the Editor), -vsync to cap at the display rate as a game would (else uncapped);
    /// the player quits when done.
    /// </summary>
    public sealed class TerrainRide : MonoBehaviour
    {
        public TerrainLod terrain;
        public Camera cam;
        public float speed = 15, eye = 2.5f, pitch = -8, maxSeconds = 120, straightMetres = 1200;
        public const double HitchMs = 1000.0 / 30;

        [Serializable]
        public sealed class Leg
        {
            public string id;
            public double metres, seconds, settleMs;
            public int frames, over33, over16;
            public double worstMs, worstAtMetres, medianMs, p99Ms, worstCpuMainMs, medianCpuMainMs, worstGpuMs, medianGpuMs;
            public int maxUploadsPerFrame, maxStitchesPerFrame, chunksShownMax;
            public double mainThreadUploadAndStitchMs, workerBuildMs, worstTickMs;
            public Hitch[] hitches; // the frames over 16.7 ms
        }

        [Serializable]
        public sealed class Hitch { public double atMetres, ms, tickMs; public int uploads, stitches, gcs; } // tickMs: TerrainLod.Tick that frame; gcs: collections that frame

        [Serializable]
        sealed class Log { public string mode, gpu, api, cpu, size, packBuild; public bool vsync; public double refreshHz; public float speed; public Leg[] legs; }

        readonly FrameTiming[] timing = new FrameTiming[1];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PacksFromArgs()
        {
            string p = Arg("-packs");
            if (p != null) Environment.SetEnvironmentVariable("SBA_PACKS", Path.GetFullPath(p));
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        IEnumerator Start()
        {
            bool vsync = Environment.GetCommandLineArgs().Contains("-vsync");
            QualitySettings.vSyncCount = vsync ? 1 : 0;
            Application.targetFrameRate = -1;
            if (float.TryParse(Arg("-speed"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sp)) speed = sp;
            if (float.TryParse(Arg("-seconds"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ms)) maxSeconds = ms;
            if (terrain.Pack == null) terrain.Init();
            terrain.focus = cam.transform;
            var p = terrain.Pack;
            var legs = new List<Leg>();

            double h0 = p.Meta.StartHeading;
            var straight = new List<double[]>();
            for (double t = 0; t <= straightMetres; t += 50) straight.Add(new[] { p.Meta.StartX + Math.Sin(h0) * t, p.Meta.StartY + Math.Cos(h0) * t });
            yield return Ride("vail-start", straight, legs);
            var bf = RunStart.Find(p.Features, "Born Free");
            if (bf != null) yield return Ride("born-free", new List<double[]>(bf.Points), legs);
            else Debug.LogWarning("[terrain-ride] no Born Free in this pack");

            var log = new Log
            {
                mode = Application.isEditor ? "play mode (Editor)" : "player", gpu = SystemInfo.graphicsDeviceName, api = SystemInfo.graphicsDeviceType.ToString(),
                cpu = SystemInfo.processorType, size = $"{Screen.width}x{Screen.height}", packBuild = p.Meta.Build, speed = speed, vsync = vsync, refreshHz = Screen.currentResolution.refreshRateRatio.value, legs = legs.ToArray(),
            };
            string outPath = Arg("-out") ?? Path.Combine(Path.GetDirectoryName(Application.dataPath), $"terrain-ride-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(outPath, JsonUtility.ToJson(log, true));
            Debug.Log($"[terrain-ride] wrote {outPath}");
            if (!Application.isEditor) Application.Quit();
        }

        /// <summary>point and heading at distance s along a polyline of pack (x, y)</summary>
        static (double x, double y, double h) At(List<double[]> pts, double[] cum, double s)
        {
            int i = Array.BinarySearch(cum, s);
            if (i < 0) i = ~i;
            i = Math.Max(1, Math.Min(pts.Count - 1, i));
            double seg = cum[i] - cum[i - 1], t = seg > 0 ? (s - cum[i - 1]) / seg : 0;
            double dx = pts[i][0] - pts[i - 1][0], dy = pts[i][1] - pts[i - 1][1];
            return (pts[i - 1][0] + dx * t, pts[i - 1][1] + dy * t, Math.Atan2(dx, dy) * 180 / Math.PI);
        }

        void Place(List<double[]> pts, double[] cum, double s, ref double heading, bool snap)
        {
            var (x, y, _) = At(pts, cum, s);
            var (ax, ay, _) = At(pts, cum, Math.Min(cum[cum.Length - 1], s + 25)); // look 25 m ahead
            double want = Math.Atan2(ax - x, ay - y) * 180 / Math.PI;
            double d = ((want - heading) % 360 + 540) % 360 - 180;
            heading = snap ? want : heading + d * Math.Min(1, Time.unscaledDeltaTime * 3);
            double g = terrain.SurfaceHeight(x, y);
            if (double.IsNaN(g)) g = terrain.Pack.DemHeight(x, y);
            cam.transform.SetPositionAndRotation(WorldFrame.ToUnity(x, y, g + eye), WorldFrame.View(heading, pitch));
        }

        IEnumerator Ride(string id, List<double[]> pts, List<Leg> legs)
        {
            var cum = new double[pts.Count];
            for (int i = 1; i < pts.Count; i++) cum[i] = cum[i - 1] + Math.Sqrt(Math.Pow(pts[i][0] - pts[i - 1][0], 2) + Math.Pow(pts[i][1] - pts[i - 1][1], 2));
            var leg = new Leg { id = id };
            double heading = 0;
            // jump: the batch on its way must finish before the ground under the camera loads on this thread
            terrain.Finish();
            terrain.Tiles.GroundNow(pts[0][0], pts[0][1]);
            Place(pts, cum, 0, ref heading, true);
            var sw = Stopwatch.StartNew();
            int quiet = 0;
            while (quiet < 5 && sw.Elapsed.TotalSeconds < 180) { yield return null; Place(pts, cum, 0, ref heading, true); quiet = terrain.Settled ? quiet + 1 : 0; }
            leg.settleMs = sw.Elapsed.TotalMilliseconds;
            for (var w = Stopwatch.StartNew(); w.Elapsed.TotalSeconds < 1;) yield return null;

            var frame = new List<double>(20000); var main = new List<double>(20000); var gpu = new List<double>(20000);
            var hitches = new List<Hitch>();
            int gc0 = GC.CollectionCount(0);
            double s = 0, upload0 = terrain.UploadMs + terrain.StitchMs, build0 = terrain.BuildMs;
            var ride = Stopwatch.StartNew();
            FrameTimingManager.CaptureFrameTimings();
            while (s < cum[cum.Length - 1] && ride.Elapsed.TotalSeconds < maxSeconds)
            {
                yield return null;
                double dt = Time.unscaledDeltaTime;
                s += speed * dt;
                Place(pts, cum, Math.Min(s, cum[cum.Length - 1]), ref heading, false);
                frame.Add(dt * 1000);
                if (dt * 1000 > leg.worstMs) { leg.worstMs = dt * 1000; leg.worstAtMetres = s; }
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) == 1)
                {
                    if (timing[0].cpuMainThreadFrameTime > 0) main.Add(timing[0].cpuMainThreadFrameTime);
                    if (timing[0].gpuFrameTime > 0) gpu.Add(timing[0].gpuFrameTime);
                }
                leg.maxUploadsPerFrame = Math.Max(leg.maxUploadsPerFrame, terrain.UploadsLastFrame);
                leg.maxStitchesPerFrame = Math.Max(leg.maxStitchesPerFrame, terrain.StitchesLastFrame);
                leg.chunksShownMax = Math.Max(leg.chunksShownMax, terrain.Built);
                leg.worstTickMs = Math.Max(leg.worstTickMs, terrain.LastTickMs);
                int gcs = GC.CollectionCount(0);
                if (dt * 1000 > 1000.0 / 60)
                    hitches.Add(new Hitch { atMetres = s, ms = dt * 1000, tickMs = terrain.LastTickMs, uploads = terrain.UploadsLastFrame, stitches = terrain.StitchesLastFrame, gcs = gcs - gc0 });
                gc0 = gcs;
            }
            leg.seconds = ride.Elapsed.TotalSeconds;
            leg.metres = Math.Min(s, cum[cum.Length - 1]);
            leg.frames = frame.Count;
            leg.over33 = frame.Count(f => f > HitchMs);
            leg.over16 = frame.Count(f => f > 1000.0 / 60);
            leg.medianMs = Q(frame, 0.5); leg.p99Ms = Q(frame, 0.99);
            leg.worstCpuMainMs = main.Count > 0 ? main.Max() : -1; leg.medianCpuMainMs = Q(main, 0.5);
            leg.worstGpuMs = gpu.Count > 0 ? gpu.Max() : -1; leg.medianGpuMs = Q(gpu, 0.5);
            leg.mainThreadUploadAndStitchMs = terrain.UploadMs + terrain.StitchMs - upload0;
            leg.workerBuildMs = terrain.BuildMs - build0;
            leg.hitches = hitches.ToArray();
            legs.Add(leg);
            Debug.Log($"[terrain-ride] {id}: {leg.metres:F0} m in {leg.seconds:F1} s, {leg.frames} frames, worst {leg.worstMs:F2} ms at {leg.worstAtMetres:F0} m, " +
                      $"{leg.over33} over 33 ms, {leg.over16} over 16.7 ms, median {leg.medianMs:F2} ms, p99 {leg.p99Ms:F2} ms; CPU main worst {leg.worstCpuMainMs:F2} ms, GPU worst {leg.worstGpuMs:F2} ms; " +
                      $"uploads/frame max {leg.maxUploadsPerFrame}, stitches/frame max {leg.maxStitchesPerFrame}, main thread upload+stitch {leg.mainThreadUploadAndStitchMs:F0} ms, worst Tick {leg.worstTickMs:F2} ms, worker builds {leg.workerBuildMs:F0} ms; settled in {leg.settleMs:F0} ms");
        }

        static double Q(List<double> a, double q)
        {
            if (a.Count == 0) return -1;
            var s = a.OrderBy(x => x).ToList();
            return s[Math.Min(s.Count - 1, (int)Math.Floor(s.Count * q))];
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Spike.Ride;
using SnowboardAnywhere.Spike.Terrain;
using SnowboardAnywhere.Spike.Trees;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Spike.Measure
{
    /// <summary>
    /// U-14 (FEAT-406): the whole spike's numbers in a player build. Always: time to first ride, from process start to the
    /// rider at the Born Free start with the terrain settled and the trees loaded. With -measure: then each view of
    /// views.json with the eye camera (the rider hidden), settled, warmed up, held; per view the GPU and CPU frame times
    /// from FrameTimingManager, draw calls and triangles where the player has the counters, memory; written as JSON to
    /// -out (default measure-unity-&lt;time&gt;.json beside the exe), with -shots &lt;dir&gt; a still per view, then the player quits. While it runs, -status gets the
    /// current phase, for tools/spike_measure's memory sampler. Packs: -packs, else SBA_PACKS, else packs/ beside the exe.
    /// Two passes: "spike" (the spike as merged, sun shadows off) and, with -tslike, "tslike": the TS High shadow and tree
    /// settings (TS world/Sky.ts: one 4096 map over a 520 m box round the rider, so one cascade to TsShadowDistance; near
    /// tree meshes to 1500 m, TS trees/index.ts b2), with the terrain and the near trees casting and receiving.
    /// </summary>
    public sealed class SpikeMeasure : MonoBehaviour
    {
        public TextAsset views;
        public ChunkTerrain terrain;
        public TreeSpike trees;
        public RideDriver ride;
        public ChaseCamera chase;
        public Camera cam;
        public float warmup = 3, hold = 10, settleTimeout = 180;
        const float TsShadowDistance = 300, TsNearTrees = 1500;

        [Serializable] public sealed class View { public string id, note; public double x, y, h, pitch, fov, eye; }
        [Serializable] sealed class ViewList { public View[] items; }

        [Serializable]
        public sealed class Stat { public double median, p15, p95; public int n; }

        [Serializable]
        public sealed class ViewResult
        {
            public string id;
            public bool settled;
            public double settleMs;
            public Stat gpuMs, cpuMs, cpuMainMs, cpuRenderMs, frameMs;
            // -1 where the player has no such counter
            public long drawCalls = -1, batches = -1, setPassCalls = -1, triangles = -1;
            public long terrainTriangles, treesNear, treesImpostor;
            public double totalUsedMB = -1, totalReservedMB = -1, gfxUsedMB = -1, gcUsedMB = -1, systemUsedMB = -1;
            // process private bytes and GPU memory: sampled from outside by tools/spike_measure (Mono reports no private bytes)
        }

        [Serializable]
        public sealed class Result
        {
            public string game = "unity-spike", pass, gpu, api, cpu, os, machine, started, size, packs, packBuild;
            public int systemMemoryMB, graphicsMemoryMB;
            public float warmupS, holdS;
            public bool frameTimingAvailable;
            public double firstRideMs, firstRideFrames, treeBufferMB;
            public ViewResult[] views;
        }

        readonly Dictionary<string, ProfilerRecorder> rec = new Dictionary<string, ProfilerRecorder>();
        readonly FrameTiming[] timing = new FrameTiming[1];
        string statusPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void PacksFromArgs()
        {
            // the three spike parts read SBA_PACKS; set it before their OnEnable and Start
            string p = Arg("-packs");
            if (p == null && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SBA_PACKS")) && !Application.isEditor)
                p = Path.Combine(Path.GetDirectoryName(Application.dataPath), "packs");
            if (p != null) Environment.SetEnvironmentVariable("SBA_PACKS", Path.GetFullPath(p));
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        static bool Has(string name) => Environment.GetCommandLineArgs().Contains(name);

        bool Ready => ride.sim != null && terrain.Settled && trees.Forest != null && !trees.Reloading;

        IEnumerator Start()
        {
            bool measure = Has("-measure");
            statusPath = Arg("-status");
            if (measure)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                if (float.TryParse(Arg("-hold"), out var hs)) hold = hs;
                if (float.TryParse(Arg("-warmup"), out var ws)) warmup = ws;
            }
            bool tsLike = Has("-tslike");
            if (tsLike)
            {
                var urp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                urp.shadowDistance = TsShadowDistance;
                urp.shadowCascadeCount = 1;
                urp.mainLightShadowmapResolution = 4096;
                RenderSettings.sun.shadows = LightShadows.Soft;
                trees.nearDist = TsNearTrees;
                trees.castShadows = true;
            }
            else if (measure) RenderSettings.sun.shadows = LightShadows.None;
            Status("load");
            var started = Process.GetCurrentProcess().StartTime;
            int frames = 0;
            while (!Ready) { frames++; yield return null; }
            var r = new Result
            {
                pass = tsLike ? "tslike" : "spike", firstRideMs = (DateTime.Now - started).TotalMilliseconds, firstRideFrames = frames,
                gpu = SystemInfo.graphicsDeviceName, api = SystemInfo.graphicsDeviceType.ToString(), cpu = SystemInfo.processorType,
                os = SystemInfo.operatingSystem, machine = Environment.MachineName, started = started.ToString("s"),
                systemMemoryMB = SystemInfo.systemMemorySize, graphicsMemoryMB = SystemInfo.graphicsMemorySize,
                packs = Environment.GetEnvironmentVariable("SBA_PACKS"), packBuild = ride.pack.Meta.Build,
                warmupS = warmup, holdS = hold, treeBufferMB = trees.BufferBytes / 1048576.0,
            };
            Debug.Log($"[measure] first ride {r.firstRideMs:F0} ms after process start ({frames} frames); terrain {terrain.Built} chunks, {trees.Forest.Trees.Length} trees");
            if (!measure) { Status("riding"); yield break; }

            ride.enabled = false;
            chase.enabled = false;
            ride.rider.gameObject.SetActive(false);
            foreach (var n in new[] { "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Triangles Count" }) rec[n] = ProfilerRecorder.StartNew(ProfilerCategory.Render, n);
            foreach (var n in new[] { "Total Used Memory", "Total Reserved Memory", "Gfx Used Memory", "GC Used Memory", "System Used Memory" }) rec[n] = ProfilerRecorder.StartNew(ProfilerCategory.Memory, n);

            var list = JsonUtility.FromJson<ViewList>("{\"items\":" + views.text + "}").items;
            var results = new List<ViewResult>();
            foreach (var v in list)
            {
                Status($"settle {v.id}");
                Place(v);
                var vr = new ViewResult { id = v.id };
                var sw = Stopwatch.StartNew();
                int quiet = 0;
                while (quiet < 5 && sw.Elapsed.TotalSeconds < settleTimeout) { quiet = Ready ? quiet + 1 : 0; yield return null; }
                vr.settled = quiet >= 5;
                vr.settleMs = sw.Elapsed.TotalMilliseconds;
                Status($"warmup {v.id}");
                for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < warmup;) yield return null;
                Status($"hold {v.id}");
                yield return Hold(vr);
                if (Arg("-shots") is string shots)
                {
                    Directory.CreateDirectory(shots);
                    ScreenCapture.CaptureScreenshot(Path.Combine(shots, $"unity-{r.pass}-{v.id}.png"));
                    yield return null;
                    yield return null;
                }
                results.Add(vr);
                Debug.Log($"[measure] {v.id}: GPU {vr.gpuMs.median:F2} ms (p15 {vr.gpuMs.p15:F2}), CPU {vr.cpuMs.median:F2} ms, {vr.drawCalls} draws, {vr.triangles} tris, settled {vr.settled} in {vr.settleMs:F0} ms");
            }
            r.frameTimingAvailable = results.Any(x => x.gpuMs.n > 0);
            r.size = $"{Screen.width}x{Screen.height}";
            r.views = results.ToArray();
            string outPath = Arg("-out") ?? Path.Combine(Path.GetDirectoryName(Application.dataPath), $"measure-unity-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.WriteAllText(outPath, JsonUtility.ToJson(r, true));
            Debug.Log($"[measure] wrote {outPath}");
            Status("done");
            foreach (var p in rec.Values) p.Dispose();
            Application.Quit();
        }

        /// <summary>TS ChaseCamera.setEye: the ground under the spot plus the eye height, heading clockwise from north</summary>
        void Place(View v)
        {
            var pack = ride.pack;
            foreach (var s in pack.Sets)
            {
                int tx = (int)Math.Floor((v.x - s.Meta.MinX) / s.Size), ty = (int)Math.Floor((v.y - s.Meta.MinY) / s.Size);
                if (s.Contains(v.x, v.y) && !s.IsLoaded(tx, ty)) s.LoadTile(tx, ty);
            }
            double ground = pack.DemHeight(v.x, v.y);
            cam.transform.SetPositionAndRotation(new Vector3((float)v.x, (float)(ground + v.eye), (float)v.y), Quaternion.Euler((float)-v.pitch, (float)v.h, 0));
            cam.fieldOfView = (float)v.fov;
        }

        IEnumerator Hold(ViewResult vr)
        {
            var gpu = new List<double>(); var cpu = new List<double>(); var main = new List<double>(); var render = new List<double>(); var frame = new List<double>();
            var counts = new Dictionary<string, List<long>>();
            foreach (var k in rec.Keys) counts[k] = new List<long>();
            for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < hold;)
            {
                yield return null;
                frame.Add(Time.unscaledDeltaTime * 1000.0);
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) == 1)
                {
                    var f = timing[0];
                    if (f.gpuFrameTime > 0) gpu.Add(f.gpuFrameTime);
                    if (f.cpuFrameTime > 0) cpu.Add(f.cpuFrameTime);
                    if (f.cpuMainThreadFrameTime > 0) main.Add(f.cpuMainThreadFrameTime);
                    if (f.cpuRenderThreadFrameTime > 0) render.Add(f.cpuRenderThreadFrameTime);
                }
                foreach (var kv in rec) if (kv.Value.Valid) counts[kv.Key].Add(kv.Value.LastValue);
            }
            vr.gpuMs = Stats(gpu); vr.cpuMs = Stats(cpu); vr.cpuMainMs = Stats(main); vr.cpuRenderMs = Stats(render); vr.frameMs = Stats(frame);
            long Med(string k) => counts[k].Count == 0 ? -1 : counts[k].OrderBy(x => x).ElementAt(counts[k].Count / 2);
            double Mb(string k) { long b = Med(k); return b < 0 ? -1 : b / 1048576.0; }
            vr.drawCalls = Med("Draw Calls Count"); vr.batches = Med("Batches Count"); vr.setPassCalls = Med("SetPass Calls Count"); vr.triangles = Med("Triangles Count");
            vr.totalUsedMB = Mb("Total Used Memory"); vr.totalReservedMB = Mb("Total Reserved Memory"); vr.gfxUsedMB = Mb("Gfx Used Memory");
            vr.gcUsedMB = Mb("GC Used Memory"); vr.systemUsedMB = Mb("System Used Memory");
            vr.terrainTriangles = terrain.Triangles;
            var drawn = trees.DrawnCounts();
            vr.treesImpostor = drawn[drawn.Length - 1];
            vr.treesNear = drawn.Take(drawn.Length - 1).Sum(x => (long)x);
        }

        static Stat Stats(List<double> a)
        {
            if (a.Count == 0) return new Stat();
            a.Sort();
            double At(double q) => a[Math.Min(a.Count - 1, (int)Math.Floor(a.Count * q))];
            return new Stat { median = At(0.5), p15 = At(0.15), p95 = At(0.95), n = a.Count };
        }

        void Status(string s)
        {
            if (statusPath == null) return;
            try { File.WriteAllText(statusPath, s); } catch (IOException) { /* the sampler is reading it; the next phase writes again */ }
        }
    }
}

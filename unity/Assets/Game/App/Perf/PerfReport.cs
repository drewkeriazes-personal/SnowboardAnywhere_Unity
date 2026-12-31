using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// What a `-perf` run writes and tools/perf_budgets.mjs reads. The field names are the JSON keys, camelCase like
    /// the compare tooling's diff.json. No UnityEngine here, so the statistics are tested with `dotnet test`.
    /// </summary>
    [Serializable]
    sealed class PerfReport
    {
        public string tool = "perf", engine = "unity", unityVersion, version, pack, packBuild, preset, size;
        public string gpu, api, cpu, os, machine, started;
        public bool vsync, development;
        public int systemMemoryMB, graphicsMemoryMB;
        public double holdS, rideS;
        /// <summary>this launch's load, to the menu going live</summary>
        public LoadReport load = new LoadReport();
        /// <summary>one row per held view of a compare spot, the eye camera still</summary>
        public List<PerfRow> views = new List<PerfRow>();
        /// <summary>the ride from the start: `ride/stand` with no input, then `ride/tuck`</summary>
        public List<PerfRow> ride = new List<PerfRow>();
    }

    /// <summary>One measured window. A count is -1, and a time has `n` 0, where this build or platform has no such counter.</summary>
    [Serializable]
    sealed class PerfRow
    {
        public string spot, view;
        /// <summary>false: the terrain or the trees were still streaming when the wait ran out, so the row is not the view's cost</summary>
        public bool settled;
        public double settleMs;
        public FrameStats gpuMs, cpuMs, cpuMainMs, cpuRenderMs, frameMs;
        public long drawCalls = -1, batches = -1, setPassCalls = -1, triangles = -1, vertices = -1;
        public int chunks;
        public long terrainTriangles, treesLive;
        /// <summary>tree instances drawn: LOD0, LOD1, LOD2, impostors</summary>
        public long[] treesDrawn;
        /// <summary>
        /// garbage collections that finished in the window (-1: not measured), and the frame intervals of the frames they
        /// finished in, so a slow frame can be told apart as the collector's or not
        /// </summary>
        public int gcCollections = -1;
        public FrameStats gcFrameMs;
        /// <summary>the window, Unix ms, to match with how busy the PC was (tools/pc_load.mjs)</summary>
        public long fromMs, toMs;
        /// <summary>`-perfMarks`: what ran in the window's slow frames</summary>
        public FrameMarksRow marks = new FrameMarksRow();
        /// <summary>after a forced collection, so garbage does not count</summary>
        public double totalUsedMB = -1, gcUsedMB = -1, systemUsedMB = -1, gfxUsedMB = -1;
        /// <summary>the game's own render passes, where the build has profiler markers</summary>
        public List<PassCost> passes = new List<PassCost>();
        /// <summary>ride rows: where the rider ended, pack metres, and how fast</summary>
        public double x, y, speedKmh;
        /// <summary>ride rows: the rider's physics steps since its last place, and those that read a coarser set than 1 m</summary>
        public int steps, coarseSteps;
        /// <summary>
        /// height reads in the row's window (a ride row's from the rider's last place) that fell back past an unloaded finer
        /// tile: in the rider's physics step, and every other (cameras, tracks, the terrain's chunk builds)
        /// </summary>
        public int physicsFallbacks, otherFallbacks;
        /// <summary>the tiles that landed from the row's start (its settle included) to its end, per set</summary>
        public List<TileRow> tiles = new List<TileRow>();
        /// <summary>
        /// `-perfAblate` views: the view with everything drawn (<see cref="AblationWindow.AllDrawn"/>, first), then with each
        /// group hidden in turn; tools/perf_budgets.mjs prints what hiding each one saves
        /// </summary>
        public List<AblationWindow> ablation = new List<AblationWindow>();
        /// <summary>
        /// `-perfTerms` views: the shipped terrain shader (<see cref="AblationWindow.Shipped"/>), then each term off in turn,
        /// each followed by the shipped shader again; tools/perf_budgets.mjs prints what each term costs
        /// </summary>
        public List<AblationWindow> terms = new List<AblationWindow>();
    }

    /// <summary>A load as the TS loadperf.mjs prints one: ms from the player's launch.</summary>
    [Serializable]
    sealed class LoadReport
    {
        /// <summary>the first menu frame (TS: the frame loop starting), and the menu going live (TS: `menu settle`)</summary>
        public double simReadyMs, menuLiveMs;
        public List<LoadStepRow> steps = new List<LoadStepRow>();
        /// <summary>the tiles that landed from launch to the menu going live</summary>
        public List<TileRow> tiles = new List<TileRow>();

        public static LoadReport Of(LoadLog log, double simReadyMs, double menuLiveMs, List<TileRow> tiles) => new LoadReport
        {
            simReadyMs = simReadyMs, menuLiveMs = menuLiveMs, tiles = tiles,
            steps = log.Steps.Select(s => new LoadStepRow { step = s.Name, startMs = s.StartMs, ms = s.Ms }).ToList(),
        };
    }

    [Serializable]
    sealed class LoadStepRow
    {
        public string step;
        public double startMs, ms;
    }

    /// <summary>
    /// One set's tiles that landed in a window, as the TS tileperf.mjs prints a set's line: the count, the bytes, the
    /// worker's read and decode, the main thread's share, when the last one landed, and how many of the set were in by
    /// the window's end (Unity never drops a tile, so every one landed before it).
    /// </summary>
    [Serializable]
    sealed class TileRow
    {
        public string set;
        /// <summary>landed in the window, and by its end since launch (the ones let go since count, a second read twice)</summary>
        public int tiles, resident;
        public double mb, readMs, decodeMs, decodeMaxMs, applyMs, applyMaxMs;
        /// <summary>ms from the window's start to the last tile's landing</summary>
        public double lastAtMs;

        /// <summary>
        /// Per set, the tiles of <paramref name="log"/> that landed from <paramref name="from"/> up to but not at
        /// <paramref name="to"/> (Stopwatch timestamps, as tileperf's `l.t &gt;= from &amp;&amp; l.t &lt; to`); a set
        /// with none in the window has no row.
        /// </summary>
        public static List<TileRow> Of(IEnumerable<TileCost> log, long from, long to)
        {
            var landed = log.Where(t => t.At < to).ToList();
            return landed.Where(t => t.At >= from).GroupBy(t => t.Set).Select(g => new TileRow
            {
                set = g.Key, tiles = g.Count(), resident = landed.Count(t => t.Set == g.Key),
                mb = g.Sum(t => (double)t.Bytes) / (1 << 20), readMs = g.Sum(t => t.ReadMs),
                decodeMs = g.Sum(t => t.DecodeMs), decodeMaxMs = g.Max(t => t.DecodeMs),
                applyMs = g.Sum(t => t.ApplyMs), applyMaxMs = g.Max(t => t.ApplyMs),
                lastAtMs = (g.Max(t => t.At) - from) * 1000.0 / Stopwatch.Frequency,
            }).ToList();
        }
    }

    /// <summary>
    /// One short window of an ablation: the frame with <see cref="group"/> hidden, or with nothing hidden; or of the terrain's
    /// terms, with the term <see cref="group"/> off, or the shader as shipped.
    /// </summary>
    [Serializable]
    sealed class AblationWindow
    {
        public const string AllDrawn = "(all drawn)", ShadowPass = "(shadow pass)", Shipped = "(shipped)";

        public string group;
        public FrameStats gpuMs, frameMs;
        public long drawCalls = -1, triangles = -1;

        public static AblationWindow Of(string group, PerfRow measured) => new AblationWindow
        {
            group = group, gpuMs = measured.gpuMs, frameMs = measured.frameMs,
            drawCalls = measured.drawCalls, triangles = measured.triangles,
        };
    }

    [Serializable]
    sealed class PassCost
    {
        public string name;
        /// <summary>median GPU ms</summary>
        public double gpuMs;
    }

    /// <summary>
    /// A window's times in ms as the TS tools report them: each percentile is the sorted sample at floor(n q), capped at
    /// the last (playperf.mjs `qq`; gpu_ab.mjs's `low` is the 15th, the frame's own cost when other programs share the GPU).
    /// </summary>
    [Serializable]
    sealed class FrameStats
    {
        /// <summary>a frame slower than 30 fps, as playperf.mjs counts them</summary>
        public const double SlowMs = 33.4;

        public double median, p15, p95, p99, max;
        public int n, over33;

        public static FrameStats Of(IEnumerable<double> ms)
        {
            var sorted = ms.OrderBy(v => v).ToList();
            int n = sorted.Count;
            if (n == 0) return new FrameStats();
            double At(double q) => sorted[Math.Min(n - 1, (int)Math.Floor(n * q))];
            return new FrameStats
            {
                median = At(0.5), p15 = At(0.15), p95 = At(0.95), p99 = At(0.99), max = sorted[n - 1],
                n = n, over33 = sorted.Count(v => v > SlowMs),
            };
        }

        /// <summary>Frame intervals: the first spans the gap before the window opened, so it is left out (playperf.mjs).</summary>
        public static FrameStats OfIntervals(IEnumerable<double> ms) => Of(ms.Skip(1));
    }
}

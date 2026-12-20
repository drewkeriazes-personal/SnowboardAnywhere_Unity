using System;
using System.Collections.Generic;
using System.Linq;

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
        /// <summary>after a forced collection, so garbage does not count</summary>
        public double totalUsedMB = -1, gcUsedMB = -1, systemUsedMB = -1, gfxUsedMB = -1;
        /// <summary>the game's own render passes, where the build has profiler markers</summary>
        public List<PassCost> passes = new List<PassCost>();
        /// <summary>ride rows: where the rider ended, pack metres, and how fast</summary>
        public double x, y, speedKmh;
        /// <summary>
        /// `-perfAblate` views: the view with everything drawn (<see cref="AblationWindow.AllDrawn"/>, first), then with each
        /// group hidden in turn; tools/perf_budgets.mjs prints what hiding each one saves
        /// </summary>
        public List<AblationWindow> ablation = new List<AblationWindow>();
    }

    /// <summary>One short window of an ablation: the frame with <see cref="group"/> hidden, or with nothing hidden.</summary>
    [Serializable]
    sealed class AblationWindow
    {
        public const string AllDrawn = "(all drawn)", ShadowPass = "(shadow pass)";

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

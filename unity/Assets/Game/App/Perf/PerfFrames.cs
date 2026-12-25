using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>`-perfMarks`: what the main thread did in a window's slow frames, beside what each part usually takes.</summary>
    [Serializable]
    sealed class FrameMarksRow
    {
        /// <summary>slow frames kept, worst first, and the parts kept of each</summary>
        const int MaxSlow = 40, MaxParts = 8;
        /// <summary>a part under this (ms) is not worth a line</summary>
        const double MinMs = 0.5;

        public int frames, over33;
        public double worstMs;
        /// <summary>false: this platform does not say how long the thread ran, so every `ranMs` is -1</summary>
        public bool ranMeasured;
        public List<SlowFrame> slow = new List<SlowFrame>();
        /// <summary>every part with a frame over MinMs in the window, the slowest first</summary>
        public List<PartCost> parts = new List<PartCost>();

        public static FrameMarksRow Of(FrameLog log)
        {
            int n = log.Frames, count = log.Names.Count;
            var row = new FrameMarksRow { frames = n, ranMeasured = log.RunMeasured };
            var usual = new FrameStats[count];
            for (int p = 0; p < count; p++)
            {
                int part = p;
                usual[p] = FrameStats.Of(Enumerable.Range(0, n).Select(f => log.At(f, part).wall));
                if (usual[p].max >= MinMs)
                    row.parts.Add(new PartCost
                    {
                        part = log.Names[p], medianMs = usual[p].median, p99Ms = usual[p].p99, maxMs = usual[p].max,
                    });
            }
            row.parts = row.parts.OrderByDescending(p => p.maxMs).ToList();

            double at = 0;
            var all = new List<SlowFrame>();
            for (int f = 0; f < n; f++)
            {
                var parts = Enumerable.Range(0, count).Select(p => (p, ms: log.At(f, p))).ToList();
                double ms = parts.Sum(p => p.ms.wall);
                row.worstMs = Math.Max(row.worstMs, ms);
                if (ms > FrameStats.SlowMs)
                    all.Add(new SlowFrame
                    {
                        atS = at / 1000, ms = ms, ranMs = row.ranMeasured ? parts.Sum(p => p.ms.run) : -1,
                        parts = parts.Where(p => p.ms.wall >= MinMs).OrderByDescending(p => p.ms.wall).Take(MaxParts)
                            .Select(p => new SlowPart
                            {
                                part = log.Names[p.p], ms = p.ms.wall, ranMs = row.ranMeasured ? p.ms.run : -1, usualMs = usual[p.p].median,
                            }).ToList(),
                    });
                at += ms;
            }
            row.over33 = all.Count;
            row.slow = all.OrderByDescending(s => s.ms).Take(MaxSlow).ToList();
            return row;
        }
    }

    [Serializable]
    sealed class SlowFrame
    {
        /// <summary>s into the window</summary>
        public double atS;
        /// <summary>the frame, and how much of it the main thread was running (-1: not measured)</summary>
        public double ms, ranMs;
        public List<SlowPart> parts = new List<SlowPart>();
    }

    [Serializable]
    sealed class SlowPart
    {
        public string part;
        /// <summary>in this frame: the wall time, the time the thread ran; and the window's median</summary>
        public double ms, ranMs, usualMs;
    }

    [Serializable]
    sealed class PartCost
    {
        public string part;
        public double medianMs, p99Ms, maxMs;
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// Unity's own counters over one measured window: FrameTimingManager's GPU and CPU frame times, the render and memory
    /// counters a release player keeps (ProfilerRecorder), and the GPU time of the named render pass markers, which only
    /// the Editor and development players record.
    /// </summary>
    sealed class PerfProbe : IDisposable
    {
        const double BytesPerMB = 1048576.0;

        /// <summary>draw calls, batches, set-pass calls, triangles, vertices: last frame's, read every frame</summary>
        readonly ProfilerRecorder[] _render =
        {
            ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"),
            ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count"),
            ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count"),
            ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count"),
            ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count"),
        };
        /// <summary>total used, managed heap used, resident, graphics driver (bytes)</summary>
        readonly ProfilerRecorder[] _memory =
        {
            ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory"),
            ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Used Memory"),
            ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory"),
            ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory"),
        };
        readonly List<string> _passNames;
        readonly List<Recorder> _passes;
        readonly FrameTiming[] _timing = new FrameTiming[1];
        /// <summary>the main thread's marks, or null without `-perfMarks`</summary>
        readonly PerfMarks _marks;

        public PerfProbe(IEnumerable<string> passMarkers, PerfMarks marks = null)
        {
            _marks = marks;
            _passNames = passMarkers.ToList();
            _passes = _passNames.Select(Recorder.Get).ToList();
            foreach (var pass in _passes) pass.enabled = true;
        }

        /// <summary>Samples every frame for <paramref name="seconds"/>, then fills the row's times, counts and memory.</summary>
        public IEnumerator Measure(PerfRow row, double seconds)
        {
            var frame = new List<double>();
            var gpu = new List<double>();
            var cpu = new List<double>();
            var main = new List<double>();
            var render = new List<double>();
            var passMs = _passes.Select(_ => new List<double>()).ToList();
            var counts = _render.Select(_ => new List<double>()).ToList();
            var gcFrames = new List<double>();
            int gc0 = GC.CollectionCount(0), gcSeen = gc0;
            row.fromMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _marks?.Log.Clear();
            for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds;)
            {
                yield return null;
                frame.Add(Time.unscaledDeltaTime * 1000.0);
                int gcNow = GC.CollectionCount(0);
                if (gcNow != gcSeen) { gcFrames.Add(Time.unscaledDeltaTime * 1000.0); gcSeen = gcNow; }
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, _timing) == 1)
                {
                    AddMeasured(gpu, _timing[0].gpuFrameTime);
                    AddMeasured(cpu, _timing[0].cpuFrameTime);
                    AddMeasured(main, _timing[0].cpuMainThreadFrameTime);
                    AddMeasured(render, _timing[0].cpuRenderThreadFrameTime);
                }
                for (int i = 0; i < _render.Length; i++)
                    if (_render[i].Valid) counts[i].Add(_render[i].LastValue);
                for (int i = 0; i < _passes.Count; i++)
                    if (_passes[i].isValid) AddMeasured(passMs[i], _passes[i].gpuElapsedNanoseconds / 1e6);
            }
            row.toMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (_marks != null) row.marks = FrameMarksRow.Of(_marks.Log);
            row.frameMs = FrameStats.OfIntervals(frame);
            row.gpuMs = FrameStats.Of(gpu);
            row.cpuMs = FrameStats.Of(cpu);
            row.cpuMainMs = FrameStats.Of(main);
            row.cpuRenderMs = FrameStats.Of(render);
            row.drawCalls = Median(counts[0]);
            row.batches = Median(counts[1]);
            row.setPassCalls = Median(counts[2]);
            row.triangles = Median(counts[3]);
            row.vertices = Median(counts[4]);
            row.gcCollections = gcSeen - gc0;
            row.gcFrameMs = FrameStats.Of(gcFrames);
            for (int i = 0; i < _passes.Count; i++)
                if (passMs[i].Count > 0) row.passes.Add(new PassCost { name = _passNames[i], gpuMs = FrameStats.Of(passMs[i]).median });

            // after the window, so the collection is in no frame time; the counters take a frame to see it
            GC.Collect();
            yield return null;
            row.totalUsedMB = MB(_memory[0]);
            row.gcUsedMB = MB(_memory[1]);
            row.systemUsedMB = MB(_memory[2]);
            row.gfxUsedMB = MB(_memory[3]);
        }

        /// <summary>a timer that did not run reports 0</summary>
        static void AddMeasured(List<double> samples, double ms)
        {
            if (ms > 0) samples.Add(ms);
        }

        static long Median(List<double> seen) => seen.Count == 0 ? -1 : (long)FrameStats.Of(seen).median;

        static double MB(ProfilerRecorder counter) => counter.Valid && counter.LastValue > 0 ? counter.LastValue / BytesPerMB : -1;

        public void Dispose()
        {
            foreach (var counter in _render.Concat(_memory)) counter.Dispose();
            foreach (var pass in _passes) pass.enabled = false;
        }
    }
}

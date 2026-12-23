using System;
using System.Collections.Generic;
using System.Diagnostics;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// `-perfMarks`: a <see cref="FrameLog"/> of the main thread in a release player, which keeps no profiler markers. A
    /// mark goes in before each part of Unity's player loop, URP's work is marked per camera, and the game's systems mark
    /// themselves (<see cref="FrameMarks"/>). The loop is put back on Dispose.
    /// </summary>
    sealed class PerfMarks : IDisposable
    {
        /// <summary>frames made room for ahead: a 10 s window at 200 fps</summary>
        const int ReserveFrames = 2000;

        /// <summary>marks a loop system of ours, so its type names it in the loop</summary>
        struct Marker { }

        public readonly FrameLog Log;
        readonly PlayerLoopSystem _before;

        public PerfMarks()
        {
            Log = new FrameLog(Stopwatch.GetTimestamp, Stopwatch.Frequency / 1000.0, ThreadClock.Cycles,
                ThreadClock.CyclesPerMs(), ReserveFrames);
            _before = PlayerLoop.GetCurrentPlayerLoop();
            PlayerLoop.SetPlayerLoop(Marked(_before));
            RenderPipelineManager.beginContextRendering += BeginRender;
            RenderPipelineManager.endContextRendering += EndRender;
            FrameMarks.Log = Log;
        }

        public void Dispose()
        {
            FrameMarks.Log = null;
            RenderPipelineManager.beginContextRendering -= BeginRender;
            RenderPipelineManager.endContextRendering -= EndRender;
            PlayerLoop.SetPlayerLoop(_before);
        }

        void BeginRender(ScriptableRenderContext context, List<Camera> cameras) => Log.Enter("URP");
        void EndRender(ScriptableRenderContext context, List<Camera> cameras) => Log.Leave();

        /// <summary>
        /// The loop with a mark before each part of each stage: the first starts the frame, the last covers Unity's work
        /// outside the loop.
        /// </summary>
        PlayerLoopSystem Marked(PlayerLoopSystem loop)
        {
            var stages = (PlayerLoopSystem[])loop.subSystemList.Clone();
            bool first = true;
            for (int s = 0; s < stages.Length; s++)
            {
                var marked = new List<PlayerLoopSystem>();
                foreach (var part in stages[s].subSystemList ?? Array.Empty<PlayerLoopSystem>())
                {
                    string name = $"{stages[s].type?.Name}.{part.type?.Name}";
                    marked.Add(Mark(name, first));
                    marked.Add(part);
                    first = false;
                }
                if (s == stages.Length - 1) marked.Add(Mark("outside the player loop", false));
                stages[s].subSystemList = marked.ToArray();
            }
            loop.subSystemList = stages;
            return loop;
        }

        PlayerLoopSystem Mark(string name, bool startsFrame) => new PlayerLoopSystem
        {
            type = typeof(Marker),
            updateDelegate = startsFrame ? () => Log.Frame(name) : () => Log.Phase(name),
        };
    }
}

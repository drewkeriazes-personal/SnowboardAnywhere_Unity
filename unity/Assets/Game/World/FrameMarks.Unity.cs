using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// A system's mark on the main thread: `using var mark = FrameMarks.Of("roads");` at the top of its frame's work.
    /// Nothing but a null check unless a `-perfMarks` run is recording (PerfMarks). Main thread only.
    /// </summary>
    public static class FrameMarks
    {
        /// <summary>the log being recorded, or null</summary>
        public static FrameLog Log { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Log = null;

        public static Mark Of(string system)
        {
            Log?.Enter(system);
            return new Mark(Log);
        }

        public readonly struct Mark : IDisposable
        {
            readonly FrameLog _log;
            internal Mark(FrameLog log) => _log = log;
            public void Dispose() => _log?.Leave();
        }
    }
}

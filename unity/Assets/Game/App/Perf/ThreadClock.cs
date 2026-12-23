using System;
using System.Diagnostics;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System.Runtime.InteropServices;
#endif

namespace SnowboardAnywhere.Game.App
{
    /// <summary>How long the calling thread has run, by Windows' own count; elsewhere it does not say (0).</summary>
    static class ThreadClock
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);

        /// <summary>the cycles the calling thread has run for; they stand still while it waits or is off the core</summary>
        public static long Cycles() => QueryThreadCycleTime(GetCurrentThread(), out ulong cycles) ? (long)cycles : 0;

        /// <summary>cycles to the ms, from a few busy ms: the most seen, as an interruption only lowers it</summary>
        public static double CyclesPerMs()
        {
            double best = 0;
            for (int i = 0; i < 10; i++)
            {
                long t0 = Stopwatch.GetTimestamp(), c0 = Cycles();
                while (Stopwatch.GetTimestamp() - t0 < Stopwatch.Frequency / 500) { }
                best = Math.Max(best, (Cycles() - c0) * (Stopwatch.Frequency / 1000.0) / (Stopwatch.GetTimestamp() - t0));
            }
            return best;
        }
#else
        public static long Cycles() => 0;
        public static double CyclesPerMs() => 0;
#endif
    }
}

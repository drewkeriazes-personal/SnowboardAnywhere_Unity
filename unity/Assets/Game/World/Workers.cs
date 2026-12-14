using System;
using System.Collections.Concurrent;
using System.Threading;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// FEAT-430 (U-41): the background threads for tile decodes (PackStream) and terrain chunk builds. Fewer threads than
    /// cores and below normal priority, so Unity's main, render and job threads always get a core: on the shared thread
    /// pool (Task.Run) a burst of decodes and builds took every core and the main thread waited 35 to 170 ms for one
    /// while riding. Work runs in the order it is queued.
    /// </summary>
    public static partial class Workers
    {
        public static readonly int Count = Math.Max(1, Environment.ProcessorCount / 2 - 1);
        static readonly BlockingCollection<Action> queue = new BlockingCollection<Action>();

        /// <summary>a queued item threw, on its worker thread; the worker serves the next item</summary>
        public static event Action<Exception> Failed;

        static Workers()
        {
            for (int i = 0; i < Count; i++)
                new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = $"SBA worker {i}" }.Start();
        }

        static void Loop()
        {
            foreach (var a in queue.GetConsumingEnumerable())
            {
                try { a(); }
                catch (Exception e)
                {
                    Report(e);
                    try { Failed?.Invoke(e); } catch (Exception) { /* a handler's fault must not end the worker */ }
                }
            }
        }

        public static void Run(Action work) => queue.Add(work);

        /// <summary>the Unity log (Workers.Unity.cs); without Unity only <see cref="Failed"/> hears it</summary>
        static partial void Report(Exception e);
    }
}

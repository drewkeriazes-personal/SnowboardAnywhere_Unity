using System;
using System.Collections.Concurrent;
using System.Threading;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// The background threads for tile decodes (PackStream) and terrain chunk builds. Fewer threads than cores and below
    /// normal priority, so Unity's main, render and job threads always get a core: on the shared thread pool (Task.Run)
    /// a burst of decodes and builds took every core and the main thread waited 35 to 170 ms for one while riding.
    /// Work runs in the order it is queued.
    /// </summary>
    public static partial class Workers
    {
        public static readonly int Count = Math.Max(1, Environment.ProcessorCount / 2 - 1);

        /// <summary>
        /// one pool for the process, as the .NET thread pool is; it holds no game state, so it may outlive a Play session
        /// when domain reload is off
        /// </summary>
        static readonly WorkerPool Pool = new WorkerPool(Count, e => Report(e));

        public static void Run(Action work) => Pool.Run(work);

        /// <summary>the Unity log (Workers.Unity.cs); without Unity a failure goes unheard</summary>
        static partial void Report(Exception e);
    }

    /// <summary>Background threads serving one queue in order; an item that throws goes to the handler and its thread serves on.</summary>
    public sealed class WorkerPool : IDisposable
    {
        readonly BlockingCollection<Action> _queue = new BlockingCollection<Action>();
        readonly Action<Exception> _failed;

        /// <param name="failed">hears an item's exception, on its worker thread</param>
        public WorkerPool(int threads, Action<Exception> failed)
        {
            _failed = failed ?? throw new ArgumentNullException(nameof(failed));
            for (int i = 0; i < threads; i++)
                new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = $"SBA worker {i}" }.Start();
        }

        void Loop()
        {
            foreach (var a in _queue.GetConsumingEnumerable())
            {
                try { a(); }
                catch (Exception e)
                {
                    try { _failed(e); } catch (Exception) { /* a handler's fault must not end the worker */ }
                }
            }
        }

        /// <summary>queue work; throws InvalidOperationException once the pool is disposed</summary>
        public void Run(Action work) => _queue.Add(work);

        /// <summary>the threads finish what is queued, then end</summary>
        public void Dispose() => _queue.CompleteAdding();
    }
}

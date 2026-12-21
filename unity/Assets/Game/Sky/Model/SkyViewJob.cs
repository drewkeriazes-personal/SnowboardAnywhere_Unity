using System;
using System.Threading.Tasks;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The sky-view table built on a worker while the sun moves (about 10 ms a table, too long for a frame). One build runs
    /// at a time into its own buffers; the newest sun wanted waits for it and starts next, so a fast clock skips the suns in
    /// between. Nothing is shared with the main thread until <see cref="TryTake"/> copies a finished table out, so a light
    /// dropped mid-build (a resort switch, a destroyed rig) leaves the worker writing only into garbage.
    /// </summary>
    sealed class SkyViewJob
    {
        Task<float[]> running;
        Func<float[]> next;
        /// <summary>bumped by <see cref="Cancel"/>: a build started before it is thrown away</summary>
        int generation, runningGeneration;

        /// <summary>a table for a sun at <paramref name="elDeg"/> is wanted (replacing any wanted and not yet started)</summary>
        public void Want(double viewerAlt, double elDeg, Air air, TransmittanceTable trans)
        {
            next = () =>
            {
                var table = new float[Scattering.SkyW * Scattering.SkyH * 4];
                SkyLight.GradedSkyView(viewerAlt, elDeg, air, trans, new float[table.Length], table);
                return table;
            };
            StartNext();
        }

        /// <summary>drop what is wanted and what is running: a table built at once has replaced them</summary>
        public void Cancel()
        {
            next = null;
            generation++;
        }

        /// <summary>a finished table copied into <paramref name="into"/> (true), and the next wanted one started</summary>
        public bool TryTake(float[] into)
        {
            bool took = false;
            if (running != null && running.IsCompleted)
            {
                if (running.Status == TaskStatus.RanToCompletion && runningGeneration == generation)
                {
                    Array.Copy(running.Result, into, into.Length);
                    took = true;
                }
                running = null;
            }
            StartNext();
            return took;
        }

        /// <summary>true while a build runs or waits</summary>
        public bool Busy => running != null || next != null;

        void StartNext()
        {
            if (running != null || next == null) return;
            running = Task.Run(next);
            runningGeneration = generation;
            next = null;
        }
    }
}

using System;
using System.Threading.Tasks;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The sky-view table built on a worker while the sun moves (about 10 ms a table, too long for a frame). One build runs
    /// at a time into the job's own buffers, reused build to build so a running day makes no garbage; the newest sun wanted
    /// waits for it and starts next, so a fast clock skips the suns in between. Nothing is shared with the main thread until
    /// <see cref="TryTake"/> copies a finished table out, and the next build starts only after that, so a light dropped
    /// mid-build (a resort switch, a destroyed rig) leaves the worker writing only into garbage.
    /// </summary>
    sealed class SkyViewJob
    {
        readonly float[] table = new float[Scattering.SkyW * Scattering.SkyH * 4];
        readonly float[] lut = new float[Scattering.SkyW * Scattering.SkyH * 4];
        Task running;
        Action next;
        /// <summary>the first build that threw, kept so the engine side can log it once instead of the sky silently freezing</summary>
        public Exception Fault { get; private set; }
        /// <summary>bumped by <see cref="Cancel"/>: a build started before it is thrown away</summary>
        int generation, runningGeneration;

        /// <summary>a table for a sun at <paramref name="elDeg"/> is wanted (replacing any wanted and not yet started)</summary>
        public void Want(double viewerAlt, double elDeg, Air air, TransmittanceTable trans, double midday)
        {
            next = () => SkyLight.GradedSkyView(viewerAlt, elDeg, air, trans, midday, lut, table);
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
                    Array.Copy(table, into, into.Length);
                    took = true;
                }
                if (running.IsFaulted && Fault == null) Fault = running.Exception.GetBaseException();
                running = null;
            }
            StartNext();
            return took;
        }

        void StartNext()
        {
            if (running != null || next == null) return;
            running = Task.Run(next);
            runningGeneration = generation;
            next = null;
        }
    }
}

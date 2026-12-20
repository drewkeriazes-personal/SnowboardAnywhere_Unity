using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// The Outrun bursts on the GPU (TS world/Puffs.ts): <see cref="Ring"/> takes the bursts from anywhere in the frame,
    /// <see cref="Upload"/> sends the slots written since the last upload to the buffer the shader's Puffs pass reads, just
    /// before a camera renders, and the shader moves each particle from the clock. A frame with no burst uploads nothing,
    /// and nothing is drawn once the last particle is gone.
    /// </summary>
    public sealed class Puffs : IDisposable
    {
        public readonly GraphicsBuffer Buffer;
        public readonly PuffRing Ring;

        public Puffs(int seed = 0)
        {
            Ring = new PuffRing(seed);
            Buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, PuffRing.Max, Marshal.SizeOf<PuffRing.Record>());
            Buffer.SetData(Ring.Ring);
        }

        /// <summary>a particle is alive, so the pass draws</summary>
        public bool Live => Ring.Time < Ring.LiveUntil;

        /// <summary>the slots written since the last upload (one range, or two when the ring wrapped; all of it past a lap)</summary>
        public void Upload()
        {
            var (start, n) = Ring.Unsent;
            Ring.Sent();
            if (n == 0) return;
            int first = Math.Min(n, PuffRing.Max - start);
            Buffer.SetData(Ring.Ring, start, start, first);
            if (n > first) Buffer.SetData(Ring.Ring, 0, 0, n - first);
        }

        public void Dispose() => Buffer.Release();
    }
}

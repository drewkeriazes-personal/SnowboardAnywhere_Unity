using System;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// The board's snow spray on the GPU: <see cref="SprayEmitter"/> writes a spawn record per particle into its ring, and
    /// this uploads only the slots written each frame to the buffer SnowParticles.shader reads. The shader moves every live
    /// particle analytically from <see cref="Time"/>, so a frame costs a few hundred record writes while the board throws
    /// snow and nothing when it does not. <see cref="Emit"/> is the puff emitter other modules share (TS TreeBrush's
    /// PuffSink). All positions and velocities are Unity world.
    /// </summary>
    public sealed class Spray : IDisposable
    {
        public const int Max = SprayEmitter.Max;

        public readonly GraphicsBuffer Buffer;
        readonly SprayEmitter _emitter;
        /// <summary>the wind the clouds drift on (Unity world x, z; m/s), set from the weather</summary>
        public Vector2 Wind = new Vector2(0.6f, -0.2f);

        public Spray(int seed = 0)
        {
            _emitter = new SprayEmitter(seed);
            Buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Max, Marshal.SizeOf<SprayEmitter.Record>());
            Buffer.SetData(_emitter.Ring);
        }

        /// <summary>seconds since the ring was cleared: the shader's clock</summary>
        public float Time => _emitter.Time;
        /// <summary>particles spawned in the last update (for checks)</summary>
        public int Spawned => _emitter.Spawned;
        /// <summary>the ring the GPU reads, and the slot the next particle goes in</summary>
        public SprayEmitter.Record[] Records => _emitter.Ring;
        public int Head => _emitter.Head;

        /// <summary>
        /// One particle from outside the board's emitters (snow off a tree's boughs or brush, U-47): where, its velocity
        /// (m/s), life (s), size (m) and kind (0 a falling clump, 1 a hanging cloud), all Unity world. Call after this
        /// frame's <see cref="Update"/>, then <see cref="Commit"/>.
        /// </summary>
        public void Emit(Vector3 p, Vector3 v, float life, float size, float kind) =>
            _emitter.Emit(p.ToFloat3(), v.ToFloat3(), life, size, kind);
        /// <summary>upload what <see cref="Emit"/> wrote this frame</summary>
        public void Commit() => Flush();

        /// <summary>every particle gone and the clock back to 0 (a ride restarts: TS BUG-147)</summary>
        public void Clear()
        {
            _emitter.Clear();
            Buffer.SetData(_emitter.Ring);
        }

        /// <summary>per frame, after the sim step and the rider pose (TS Spray.update)</summary>
        public void Update(in BoardSnow b, float dt)
        {
            _emitter.Update(b, dt);
            Flush();
        }

        /// <summary>upload only the slots written since the last upload (one range, or two when the ring wrapped)</summary>
        void Flush()
        {
            var dirty = _emitter.Dirty;
            if (dirty == null) return;
            var (start, written) = dirty.Value;
            var ring = _emitter.Ring;
            int end = start + written;
            if (end <= Max) Buffer.SetData(ring, start, start, written);
            else
            {
                Buffer.SetData(ring, start, start, Max - start);
                Buffer.SetData(ring, 0, 0, end - Max);
            }
            _emitter.Flushed();
        }

        public void Dispose() => Buffer.Release();
    }
}

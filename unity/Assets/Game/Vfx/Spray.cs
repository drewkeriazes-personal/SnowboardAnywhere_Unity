using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// U-50: the board's snow spray, ported from TS world/Spray.ts (FEAT-044, FEAT-148, FEAT-152, FEAT-328). The CPU only
    /// writes a spawn record per particle (where it left the snow, its velocity, when, its life, size and kind) into a ring;
    /// SnowParticles.shader moves every live particle analytically from <see cref="Time"/>, so a frame costs a few hundred
    /// record writes while the board throws snow and nothing when it does not. Two kinds:
    /// wisps (groomers, ice, chop): small, fast, short-lived (0.3 to 0.6 s), high drag, a thin sheet off the engaged edge,
    /// more in a skid, a sheet thrown ahead of the board in a hockey stop;
    /// clouds (powder, slush): big, slow, long-lived (1.5 to 3 s), low drag, so they hang, grow and drift on the wind.
    /// A landing throws a burst of them. <see cref="Emit"/> is the puff emitter other modules share (TS TreeBrush's PuffSink).
    /// All positions and velocities are Unity world.
    /// </summary>
    public sealed class Spray : IDisposable
    {
        public const int Max = 8192;
        /// <summary>most particles spawned in one frame (a burst or a hard stop)</summary>
        const int PerFrameCap = 48;
        /// <summary>FEAT-152 deep powder: the bow wave from BowFrom m/s, full by BowFull, BowRate a second at full; SpillRate over the tail when slow</summary>
        const double BowFrom = 3, BowFull = 10, BowRate = 140, SpillRate = 30;
        /// <summary>FEAT-152 presses: a tail press lifts BowTail of the bow wave and throws a rooster tail; a nose press buries the nose (BowNose more)</summary>
        const double BowTail = 0.85, BowNose = 0.4, RoosterRate = 110;
        /// <summary>SnowCover.ts buryGate: loose snow sets the board down from 5 cm, fully by 10</summary>
        const double BuryFrom = 0.05, BuryFull = 0.1;

        [StructLayout(LayoutKind.Sequential)]
        public struct Record
        {
            public Vector3 p0, v0;
            /// <summary>spawn time, life (s), size (m), kind (0 wisp, 1 cloud)</summary>
            public Vector4 t;
            public float seed;
        }

        public readonly GraphicsBuffer Buffer;
        readonly Record[] ring = new Record[Max];
        readonly System.Random rnd;
        int n = Max, head, start = -1, written;
        double acc, deepAcc;
        bool prevGround = true;
        /// <summary>seconds since the ring was cleared: the shader's clock</summary>
        public float Time { get; private set; }
        /// <summary>particles spawned in the last update (for checks)</summary>
        public int Spawned;
        /// <summary>the wind the clouds drift on (Unity world x, z; m/s), set from the weather</summary>
        public Vector2 Wind = new Vector2(0.6f, -0.2f);
        /// <summary>how many particles the ring holds (TS quality: high 8192, medium 4096, low 2048)</summary>
        public int Count => n;

        public Spray(int seed = 0)
        {
            rnd = seed == 0 ? new System.Random() : new System.Random(seed);
            Buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Max, Marshal.SizeOf<Record>());
            Buffer.SetData(ring);
        }

        public void SetCount(int count) { n = Math.Max(64, Math.Min(Max, count)); if (head >= n) head = 0; }

        float R => (float)rnd.NextDouble();

        void Spawn(Vector3 p, Vector3 v, float life, float size, float kind)
        {
            int i = head;
            head = (i + 1) % n;
            if (start < 0) start = i;
            written = Math.Min(n, written + 1);
            ring[i] = new Record { p0 = p, v0 = v, t = new Vector4(Time, life, size, kind), seed = R };
            Spawned++;
        }

        /// <summary>
        /// One particle from outside the board's emitters (snow off a tree's boughs or brush, U-47): where, its velocity
        /// (m/s), life (s), size (m) and kind (0 a falling clump, 1 a hanging cloud), all Unity world. Call after this
        /// frame's <see cref="Update"/>, then <see cref="Commit"/>.
        /// </summary>
        public void Emit(Vector3 p, Vector3 v, float life, float size, float kind) => Spawn(p, v, life, size, kind);
        /// <summary>upload what <see cref="Emit"/> wrote this frame</summary>
        public void Commit() => Flush();

        /// <summary>a wisp or a cloud by the snow's softness: kind, life, size</summary>
        (float kind, float life, float size) Pick(double soft)
        {
            bool cloud = rnd.NextDouble() < soft;
            return cloud ? (1, 1.5f + R * 1.5f, 0.14f + R * 0.12f) : (0, 0.3f + R * 0.3f, 0.1f + R * 0.08f);
        }

        static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;

        /// <summary>per frame, after the sim step and the rider pose (TS Spray.update)</summary>
        public void Update(in BoardSnow b, float dt)
        {
            Time += dt;
            Spawned = 0;
            start = -1; written = 0;
            bool landed = b.OnGround && !prevGround;
            prevGround = b.OnGround;
            if (!b.Emitting) { acc = 0; return; }
            // FEAT-328: no snow comes off bare rock (scree keeps a little, from the snow between the stones)
            double snowLeft = 1 - Clamp01(b.Rock + 0.6 * b.Scree);
            if (snowLeft <= 0) { acc = 0; Flush(); return; }
            double soft = Clamp01(b.Powder + 0.7 * b.Slush + 0.4 * b.Chop), hard = Clamp01(b.Ice);
            double depthK = Math.Min(1, 0.3 + b.Depth / 0.3); // 0.38 on a groomer .. 1 in deep powder
            float sp = (float)Math.Max(1e-3, b.Speed);
            var dir = new Vector3(b.Velocity.x / sp, 0, b.Velocity.z / sp); // travel direction
            Vector3 g = b.Surface, f = b.Forward, right = b.Right;
            int budget = PerFrameCap;
            // a landing throws a burst of snow out from under the board, a cloud of it in powder
            if (landed && b.LandingShock > 0)
            {
                int k = Math.Min(budget, (int)Math.Round(b.LandingShock * 100 * (0.4 + 1.2 * soft) * (1 - 0.6 * hard) * snowLeft));
                for (int i = 0; i < k; i++)
                {
                    float along = (R - 0.5f) * 1.6f, side = (R - 0.5f) * 0.5f;
                    float ang = R * Mathf.PI * 2, @out = 1 + R * 3;
                    var (kind, life, size) = Pick(Math.Min(1, soft + 0.3));
                    var p = g + f * along + right * side; p.y = g.y + 0.05f;
                    var v = new Vector3(Mathf.Cos(ang) * @out, (1 + R * 2.5f) * (kind > 0 ? 0.6f : 1), Mathf.Sin(ang) * @out) + dir * sp * 0.2f;
                    Spawn(p, v, life * 1.2f, size * 1.3f, kind);
                }
                budget -= k;
            }
            if (!b.OnGround || budget <= 0) { acc = 0; Flush(); return; }
            // the edge: snow leaves the engaged edge on the outside of the turn; FEAT-148 a hard carve throws a heavier plume
            float edgeS = (float)Math.Sin(Math.Min(1.2, Math.Abs(b.Edge)));
            double rate = 30 * sp * (0.15 + edgeS) * depthK * (1 + 2 * Math.Min(1, b.Skid)) * (1 + 1.5 * b.HardCarve) * (1 - 0.7 * hard) * snowLeft;
            // a hockey stop scrapes a sheet off the whole edge, thrown on ahead of the board
            double sheetRate = b.Scrape * 350 * (0.5 + soft) * Math.Min(1, sp / 4) * (1 - 0.5 * hard) * snowLeft;
            acc += (rate + sheetRate) * dt;
            int m = Math.Min(budget, (int)Math.Floor(acc));
            acc -= m; budget -= m;
            if (acc > PerFrameCap) acc = PerFrameCap; // never bank a burst
            double sheetShare = sheetRate / Math.Max(1e-3, rate + sheetRate);
            int es = Math.Sign(b.Flip * b.Edge);
            float sideSign = es != 0 ? es : 1; // the engaged edge in the rig's frame
            float skid = (float)Math.Min(1, b.Skid), scrape = (float)b.Scrape;
            for (; m > 0; m--)
            {
                var (kind, life, size) = Pick(soft);
                if (rnd.NextDouble() < sheetShare)
                {
                    // a low sheet: on ahead of the board and out along it, not up
                    float along = (R - 0.5f) * 1.5f, throwV = sp * (0.9f + 0.5f * R) + 1, @out = (R - 0.5f) * 3;
                    var p = g + f * along + dir * 0.2f; p.y = g.y + 0.05f;
                    var v = dir * throwV + f * @out; v.y = (0.6f + 1.4f * R) * (0.5f + 0.5f * scrape) * (kind > 0 ? 0.5f : 1);
                    Spawn(p, v, life, size, kind);
                }
                else
                {
                    // along the engaged edge (spread along the board when carving, across the band in a skid)
                    float along = (R - 0.5f) * (1.3f - 0.6f * skid), off = 0.13f + 0.15f * skid * R;
                    float @out = (1 + R * 2.5f) * (0.4f + 0.6f * Mathf.Min(1, sp / 10)) * (0.5f + edgeS);
                    // a cloud of powder lifts less than a wisp is flung: it billows out low and hangs
                    float up = ((1.2f + 2.5f * R) * (0.5f + edgeS) + 1.5f * skid * R) * (kind > 0 ? 0.45f : 1);
                    var p = g + f * along + right * (sideSign * off); p.y = g.y + 0.05f;
                    var v = right * (sideSign * @out) + dir * (sp * 0.3f) + new Vector3((R - 0.5f) * 1.5f, 0, (R - 0.5f) * 1.5f); v.y = up;
                    Spawn(p, v, life, size, kind);
                }
            }
            DeepPowder(b, dt, g, right, sp, dir, budget);
            Flush();
        }

        /// <summary>
        /// FEAT-152: with the board set down in powder, a bow wave off the nose at speed, thrown up and back over the front
        /// foot, and when slow, snow spilling over the tail; a press moves them to the end that is down.
        /// </summary>
        void DeepPowder(in BoardSnow b, float dt, Vector3 g, Vector3 right, float sp, Vector3 dir, int budget)
        {
            double t = Clamp01((b.Depth - BuryFrom) / (BuryFull - BuryFrom)), gate = t * t * (3 - 2 * t);
            double deep = gate * Clamp01((b.Powder - 0.3) / 0.4) * Math.Min(1, b.Depth / 0.25) * (1 - Clamp01(b.Rock + 0.6 * b.Scree));
            if (deep <= 0 || budget <= 0) { deepAcc = 0; return; }
            double fwd = Math.Max(0, b.Lean), back = Math.Max(0, -b.Lean);
            double going = Clamp01((sp - BowFrom) / (BowFull - BowFrom));
            double bow = deep * going * (0.6 + 0.4 * Math.Min(1, sp / 20)) * (1 - BowTail * back) * (1 + BowNose * fwd);
            double spill = deep * Clamp01(sp / 1.5) * (1 - Clamp01((sp - 2) / 4));
            double rooster = deep * going * back;
            double bowRate = BowRate * bow, spillRate = SpillRate * spill, rate = bowRate + spillRate + RoosterRate * rooster;
            deepAcc = Math.Min(PerFrameCap, deepAcc + rate * dt);
            int m = Math.Min(budget, (int)Math.Floor(deepAcc));
            deepAcc -= m;
            double bowTo = bowRate / Math.Max(1e-3, rate), spillTo = bowTo + spillRate / Math.Max(1e-3, rate);
            float lift = 0.6f + 0.4f * Mathf.Min(1, sp / 15);
            for (; m > 0; m--)
            {
                var o = right * ((R - 0.5f) * 0.32f);
                double k = rnd.NextDouble();
                if (k < bowTo)
                {
                    // off the nose, out to its sides, up over the front foot
                    float at = 0.6f + 0.2f * R, keep = 0.45f + 0.3f * R, up = (1.4f + 2.2f * R) * lift;
                    var (kind, life, size) = Pick(0.75);
                    Spawn(At(g, dir * at + o, 0.04f), dir * (sp * keep) + o * 6 + Vector3.up * (up * (kind > 0 ? 0.7f : 1)), life, size, kind);
                }
                else if (k < spillTo)
                {
                    // small, low, falling back onto the board: over the tail, or over the nose on a nose press
                    float s = rnd.NextDouble() < fwd ? 1 : -1, at = 0.5f + 0.25f * R;
                    Spawn(At(g, dir * (s * at) + o, 0.03f), dir * (sp * 0.85f) + o * 2 + Vector3.up * (0.4f + 0.6f * R), 0.35f + 0.3f * R, 0.07f + 0.05f * R, 0);
                }
                else
                {
                    // a tail press's rooster tail: up off the buried tail and left behind it
                    float at = 0.7f + 0.15f * R, keep = 0.15f + 0.3f * R, up = (1.0f + 1.8f * R) * lift;
                    var (kind, life, size) = Pick(0.6);
                    Spawn(At(g, -dir * at + o, 0.04f), dir * (sp * keep) + o * 4 + Vector3.up * (up * (kind > 0 ? 0.7f : 1)), life, size, kind);
                }
            }
        }

        /// <summary>g moved horizontally by d, then h above g's height</summary>
        static Vector3 At(Vector3 g, Vector3 d, float h) => new Vector3(g.x + d.x, g.y + h, g.z + d.z);

        /// <summary>upload only the slots written this frame (one range, or two when the ring wrapped)</summary>
        void Flush()
        {
            if (start < 0) return;
            int end = start + written;
            if (end <= n) Buffer.SetData(ring, start, start, written);
            else { Buffer.SetData(ring, start, start, n - start); Buffer.SetData(ring, 0, 0, end - n); }
            start = -1; written = 0;
        }

        /// <summary>every particle gone and the clock back to 0 (TS BUG-147, a restart)</summary>
        public void Clear()
        {
            Array.Clear(ring, 0, ring.Length);
            Buffer.SetData(ring);
            head = 0; Time = 0; acc = 0; deepAcc = 0; prevGround = true; start = -1; written = 0;
        }

        public void Dispose() => Buffer.Release();
    }
}

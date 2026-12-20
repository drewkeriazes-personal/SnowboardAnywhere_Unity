using System;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// The board's snow spray without UnityEngine: per frame, the spawn records (where a particle left the snow, its
    /// velocity, when, its life, size and kind) written into a ring that <see cref="Spray"/> uploads for
    /// SnowParticles.shader. Wisps (groomers, ice, chop) are small, fast and short-lived; clouds (powder, slush) big,
    /// slow and long-lived; a landing throws a burst. Positions and velocities are Unity world. Port of
    /// game/src/world/Spray.ts.
    /// </summary>
    public sealed class SprayEmitter
    {
        public const int Max = 8192;
        /// <summary>most particles spawned in one frame (a burst or a hard stop)</summary>
        const int PerFrameCap = 48;
        /// <summary>deep powder: the bow wave from BowFrom m/s, full by BowFull, BowRate a second at full; SpillRate when slow</summary>
        const double BowFrom = 3, BowFull = 10, BowRate = 140, SpillRate = 30;
        /// <summary>a tail press lifts BowTail of the bow wave and throws a rooster tail; a nose press digs BowNose more in</summary>
        const double BowTail = 0.85, BowNose = 0.4, RoosterRate = 110;
        /// <summary>SnowCover.ts buryGate: loose snow sets the board down from 5 cm, fully by 10</summary>
        const double BuryFrom = 0.05, BuryFull = 0.1;

        /// <summary>one particle as the shader reads it: 2 x float3, float4, float (the GPU buffer's stride)</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct Record
        {
            public Float3 P0, V0;
            /// <summary>spawn time, life (s), size (m), kind (0 wisp, 1 cloud)</summary>
            public float Born, Life, Size, Kind;
            public float Seed;
        }

        readonly System.Random _rnd;
        int _start = -1, _written;
        double _acc, _deepAcc;
        bool _prevGround = true;

        public SprayEmitter(int seed = 0) => _rnd = seed == 0 ? new System.Random() : new System.Random(seed);

        /// <summary>the ring; slots <see cref="Dirty"/> names changed since the last <see cref="Flushed"/></summary>
        public Record[] Ring { get; } = new Record[Max];
        /// <summary>the slot the next particle goes in</summary>
        public int Head { get; private set; }
        /// <summary>seconds since the ring was cleared: the shader's clock</summary>
        public float Time { get; private set; }
        /// <summary>particles spawned since the last update began</summary>
        public int Spawned { get; private set; }

        /// <summary>the slots written since the last flush: from start, count of them (wrapping past the end), or none</summary>
        public (int start, int count)? Dirty => _start < 0 ? ((int, int)?)null : (_start, _written);

        /// <summary>the dirty slots are on the GPU</summary>
        public void Flushed()
        {
            _start = -1;
            _written = 0;
        }

        float R => (float)_rnd.NextDouble();

        void Spawn(Float3 p, Float3 v, float life, float size, float kind)
        {
            int i = Head;
            Head = (i + 1) % Max;
            if (_start < 0) _start = i;
            _written = Math.Min(Max, _written + 1);
            Ring[i] = new Record { P0 = p, V0 = v, Born = Time, Life = life, Size = size, Kind = kind, Seed = R };
            Spawned++;
        }

        /// <summary>one particle from outside the board's emitters (snow off a tree's boughs or brush), after this frame's update</summary>
        public void Emit(Float3 p, Float3 v, float life, float size, float kind) => Spawn(p, v, life, size, kind);

        /// <summary>every particle gone and the clock back to 0 (a ride restarts)</summary>
        public void Clear()
        {
            Array.Clear(Ring, 0, Max);
            Head = 0;
            _start = -1;
            _written = 0;
            _acc = _deepAcc = 0;
            _prevGround = true;
            Time = 0;
        }

        /// <summary>a wisp or a cloud by the snow's softness: kind, life, size</summary>
        (float kind, float life, float size) Pick(double soft)
        {
            bool cloud = _rnd.NextDouble() < soft;
            return cloud ? (1, Mad(1.5f, R, 1.5f), Mad(0.14f, R, 0.12f)) : (0, Mad(0.3f, R, 0.3f), Mad(0.1f, R, 0.08f));
        }

        static double Clamp01(double v) => Math.Clamp(v, 0, 1);

        /// <summary>
        /// Per frame, after the sim step and the rider pose (TS Spray.update). Starts a new dirty range: what the last
        /// frame wrote is on the GPU already.
        /// </summary>
        public void Update(in BoardSnow b, float dt)
        {
            Time += dt;
            Spawned = 0;
            _start = -1;
            _written = 0;
            bool landed = b.OnGround && !_prevGround;
            _prevGround = b.OnGround;
            if (!b.Emitting) { _acc = 0; return; }
            // no snow comes off bare rock (scree keeps a little, from the snow between the stones)
            double snowLeft = 1 - Clamp01(b.Rock + 0.6 * b.Scree);
            if (snowLeft <= 0) { _acc = 0; return; }
            double soft = Clamp01(b.Powder + 0.7 * b.Slush + 0.4 * b.Chop), hard = Clamp01(b.Ice);
            double depthK = Math.Min(1, 0.3 + b.Depth / 0.3); // 0.38 on a groomer .. 1 in deep powder
            float sp = (float)Math.Max(1e-3, b.Speed);
            var dir = new Float3(b.Velocity.X / sp, 0, b.Velocity.Z / sp); // travel direction
            Float3 g = b.Surface, f = b.Forward, right = b.Right;
            int budget = Landing(b, landed, soft, hard, snowLeft, sp, dir, g, f, right);
            if (!b.OnGround || budget <= 0) { _acc = 0; return; }
            budget = Edge(b, dt, soft, hard, snowLeft, depthK, sp, dir, g, f, right, budget);
            DeepPowder(b, dt, g, right, sp, dir, budget);
        }

        /// <summary>a landing throws a burst of snow out from under the board, a cloud of it in powder; the budget left</summary>
        int Landing(in BoardSnow b, bool landed, double soft, double hard, double snowLeft, float sp, Float3 dir, Float3 g, Float3 f,
            Float3 right)
        {
            int budget = PerFrameCap;
            if (!landed || b.LandingShock <= 0) return budget;
            // rounds half up, as JS Math.round does (Math.Round would round 2.5 to 2)
            int k = Math.Min(budget, (int)Math.Floor(b.LandingShock * 100 * (0.4 + 1.2 * soft) * (1 - 0.6 * hard) * snowLeft + 0.5));
            for (int i = 0; i < k; i++)
            {
                float along = Centred(R, 1.6f), side = Centred(R, 0.5f);
                float ang = (float)((double)R * UnityMath.PI * 2), @out = Mad(1, R, 3);
                var (kind, life, size) = Pick(Math.Min(1, soft + 0.3));
                var p = g + f * along + right * side;
                p.Y = g.Y + 0.05f;
                var v = new Float3(
                        UnityMath.Cos(ang) * @out, (float)((1 + (double)R * 2.5f) * (kind > 0 ? 0.6f : 1)), UnityMath.Sin(ang) * @out)
                    + dir * sp * 0.2f;
                Spawn(p, v, life * 1.2f, size * 1.3f, kind);
            }
            return budget - k;
        }

        /// <summary>
        /// The edge: snow leaves the engaged edge on the outside of the turn, a hard carve throws a heavier plume, and a
        /// hockey stop scrapes a sheet off the whole edge, thrown on ahead of the board. The budget left.
        /// </summary>
        int Edge(in BoardSnow b, float dt, double soft, double hard, double snowLeft, double depthK, float sp, Float3 dir, Float3 g,
            Float3 f, Float3 right, int budget)
        {
            float edgeS = (float)Math.Sin(Math.Min(1.2, Math.Abs(b.Edge)));
            double rate = 30 * (double)sp * (0.15 + edgeS) * depthK * (1 + 2 * Math.Min(1, b.Skid)) * (1 + 1.5 * b.HardCarve)
                * (1 - 0.7 * hard) * snowLeft;
            double sheetRate = b.Scrape * 350 * (0.5 + soft) * Math.Min(1, sp / 4) * (1 - 0.5 * hard) * snowLeft;
            _acc += (rate + sheetRate) * dt;
            int m = Math.Min(budget, (int)Math.Floor(_acc));
            _acc -= m;
            budget -= m;
            if (_acc > PerFrameCap) _acc = PerFrameCap; // never bank a burst
            double sheetShare = sheetRate / Math.Max(1e-3, rate + sheetRate);
            int es = Math.Sign(b.Flip * b.Edge);
            float sideSign = es != 0 ? es : 1; // the engaged edge in the rig's frame
            float skid = (float)Math.Min(1, b.Skid), scrape = (float)b.Scrape;
            for (; m > 0; m--)
            {
                var (kind, life, size) = Pick(soft);
                if (_rnd.NextDouble() < sheetShare)
                {
                    // a low sheet: on ahead of the board and out along it, not up
                    float along = Centred(R, 1.5f), throwV = (float)((double)sp * (0.9f + 0.5f * (double)R) + 1), @out = Centred(R, 3);
                    var p = g + f * along + dir * 0.2f;
                    p.Y = g.Y + 0.05f;
                    var v = dir * throwV + f * @out;
                    v.Y = (float)((0.6f + 1.4f * (double)R) * (0.5f + 0.5f * (double)scrape) * (kind > 0 ? 0.5f : 1));
                    Spawn(p, v, life, size, kind);
                }
                else
                {
                    // along the engaged edge (spread along the board when carving, across the band in a skid)
                    float along = (float)(((double)R - 0.5f) * (1.3f - 0.6f * (double)skid));
                    float off = (float)(0.13f + 0.15f * (double)skid * R);
                    float @out = (float)((1 + (double)R * 2.5f) * (0.4f + 0.6f * (double)UnityMath.Min(1, sp / 10))
                        * (0.5f + (double)edgeS));
                    // a cloud of powder lifts less than a wisp is flung: it billows out low and hangs
                    float up = (float)(((1.2f + 2.5f * (double)R) * (0.5f + (double)edgeS) + 1.5f * (double)skid * R)
                        * (kind > 0 ? 0.45f : 1));
                    var p = g + f * along + right * (sideSign * off);
                    p.Y = g.Y + 0.05f;
                    var v = right * (sideSign * @out) + dir * (sp * 0.3f) + new Float3(Centred(R, 1.5f), 0, Centred(R, 1.5f));
                    v.Y = up;
                    Spawn(p, v, life, size, kind);
                }
            }
            return budget;
        }

        /// <summary>
        /// With the board set down in powder, a bow wave off the nose at speed, thrown up and back over the front foot, and
        /// when slow, snow spilling over the tail; a press moves them to the end that is down.
        /// </summary>
        void DeepPowder(in BoardSnow b, float dt, Float3 g, Float3 right, float sp, Float3 dir, int budget)
        {
            double t = Clamp01((b.Depth - BuryFrom) / (BuryFull - BuryFrom)), gate = t * t * (3 - 2 * t);
            double deep = gate * Clamp01((b.Powder - 0.3) / 0.4) * Math.Min(1, b.Depth / 0.25) * (1 - Clamp01(b.Rock + 0.6 * b.Scree));
            if (deep <= 0 || budget <= 0) { _deepAcc = 0; return; }
            double fwd = Math.Max(0, b.Lean), back = Math.Max(0, -b.Lean);
            double going = Clamp01((sp - BowFrom) / (BowFull - BowFrom));
            double bow = deep * going * (0.6 + 0.4 * Math.Min(1, (double)sp / 20)) * (1 - BowTail * back) * (1 + BowNose * fwd);
            double spill = deep * Clamp01(sp / 1.5) * (1 - Clamp01(((double)sp - 2) / 4));
            double rooster = deep * going * back;
            double bowRate = BowRate * bow, spillRate = SpillRate * spill, rate = bowRate + spillRate + RoosterRate * rooster;
            _deepAcc = Math.Min(PerFrameCap, _deepAcc + rate * dt);
            int m = Math.Min(budget, (int)Math.Floor(_deepAcc));
            _deepAcc -= m;
            double bowTo = bowRate / Math.Max(1e-3, rate), spillTo = bowTo + spillRate / Math.Max(1e-3, rate);
            float lift = Mad(0.6f, UnityMath.Min(1, sp / 15), 0.4f);
            for (; m > 0; m--)
            {
                var o = right * Centred(R, 0.32f);
                double k = _rnd.NextDouble();
                if (k < bowTo)
                {
                    // off the nose, out to its sides, up over the front foot
                    float at = Mad(0.6f, R, 0.2f), keep = Mad(0.45f, R, 0.3f), up = (float)((1.4f + 2.2f * (double)R) * lift);
                    var (kind, life, size) = Pick(0.75);
                    var v = dir * (sp * keep) + o * 6 + Float3.Up * (up * (kind > 0 ? 0.7f : 1));
                    Spawn(At(g, dir * at + o, 0.04f), v, life, size, kind);
                }
                else if (k < spillTo)
                {
                    // small, low, falling back onto the board: over the tail, or over the nose on a nose press
                    float s = _rnd.NextDouble() < fwd ? 1 : -1, at = Mad(0.5f, R, 0.25f);
                    Spawn(At(g, dir * (s * at) + o, 0.03f), dir * (sp * 0.85f) + o * 2 + Float3.Up * Mad(0.4f, R, 0.6f),
                        Mad(0.35f, R, 0.3f), Mad(0.07f, R, 0.05f), 0);
                }
                else
                {
                    // a tail press's rooster tail: up off the buried tail and left behind it
                    float at = Mad(0.7f, R, 0.15f), keep = Mad(0.15f, R, 0.3f), up = (float)((1.0f + 1.8f * (double)R) * lift);
                    var (kind, life, size) = Pick(0.6);
                    var v = dir * (sp * keep) + o * 4 + Float3.Up * (up * (kind > 0 ? 0.7f : 1));
                    Spawn(At(g, -dir * at + o, 0.04f), v, life, size, kind);
                }
            }
        }

        /// <summary>
        /// a + x * k, and (x - 0.5) * k below, as Unity's Mono gives them: in double, rounded once to float (Mono widens a
        /// float formula; .NET would round after each operation and land an ulp away)
        /// </summary>
        static float Mad(float a, float x, float k) => (float)(a + (double)x * k);

        static float Centred(float x, float k) => (float)(((double)x - 0.5f) * k);

        /// <summary>g moved horizontally by d, then h above g's height</summary>
        static Float3 At(Float3 g, Float3 d, float h) => new Float3(g.X + d.X, g.Y + h, g.Z + d.Z);
    }
}

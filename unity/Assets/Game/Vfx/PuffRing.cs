using System;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// Small coloured particle bursts without UnityEngine (port of game/src/world/Puffs.ts): the Outrun monster's snow
    /// spray, the puff off a trunk it snaps, the eat sequence's snow, confetti and burp, the out of bounds yeti's exit
    /// cloud. Each <see cref="Emit"/> writes one spawn record per particle into a ring (the oldest overwritten, as TS);
    /// <see cref="Puffs"/> uploads the new slots and SnowParticles.shader moves them from the clock. Unity world.
    /// </summary>
    public sealed class PuffRing
    {
        public const int Max = 3000;
        /// <summary>TS Puffs.update's fall: 3 m/s^2 against each burst's drag</summary>
        public const float Gravity = 3;

        /// <summary>one particle as the shader reads it: 3 x float3, then born, life (s), drag (1/s)</summary>
        [StructLayout(LayoutKind.Sequential)]
        public struct Record
        {
            public Float3 P0, V0, Color;
            public float Born, Life, Drag;
        }

        readonly Random _rnd;

        public PuffRing(int seed = 0) => _rnd = seed == 0 ? new Random() : new Random(seed);

        public Record[] Ring { get; } = new Record[Max];
        /// <summary>the slot the next particle goes in</summary>
        public int Head { get; private set; }
        /// <summary>particles written since the ring was made, for the upload to find the new slots</summary>
        public long Emitted { get; private set; }
        long _sent;
        bool _cleared;
        /// <summary>seconds on the shader's clock</summary>
        public float Time { get; private set; }
        /// <summary>the clock when the last particle dies: nothing to draw after it</summary>
        public float LiveUntil { get; private set; } = -1;

        public void Advance(float dt) => Time += dt;

        /// <summary>
        /// the slots written since the last <see cref="Sent"/>: from start, count of them (wrapping past the end); the
        /// whole ring after a clear or more than a lap of particles
        /// </summary>
        public (int start, int count) Unsent
        {
            get
            {
                int n = _cleared ? Max : (int)Math.Min(Max, Emitted - _sent);
                return ((Head - n + Max) % Max, n);
            }
        }

        /// <summary>the unsent slots are on the GPU</summary>
        public void Sent()
        {
            _sent = Emitted;
            _cleared = false;
        }

        /// <summary>every particle gone (a new world: TS makes a new Puffs per world); the clock goes on</summary>
        public void Clear()
        {
            for (int i = 0; i < Max; i++) Ring[i].Life = 0;
            _cleared = true;
            LiveUntil = -1;
        }

        /// <summary>a particle is drawn <paramref name="t"/> s after its birth while its own life lasts (TS: until life &lt;= 0)</summary>
        public static bool IsAlive(in Record r, float t) => t >= 0 && t < r.Life;

        double R => _rnd.NextDouble();

        /// <summary>
        /// A burst at <paramref name="at"/> (TS Puffs.emit): <paramref name="n"/> particles (the burst's own count when
        /// negative) spread over a box `Spread` m across, thrown outward at `Speed` m/s (0.4 to 1.2 of it) plus `Up` m/s
        /// (0.5 to 1.5 of it), each a colour of the burst's, living `Life` s (0.6 to 1.4 of it).
        /// </summary>
        public void Emit(Float3 at, PuffBurst b, int n = -1)
        {
            if (n < 0) n = b.Count;
            if (b.Colors == null || b.Colors.Length == 0) return;
            for (int k = 0; k < n; k++)
            {
                double a = R * Math.PI * 2, e = (R - 0.5) * Math.PI, ce = Math.Cos(e);
                float px = (float)((R - 0.5) * b.Spread), py = (float)((R - 0.5) * b.Spread), pz = (float)((R - 0.5) * b.Spread);
                var p = new Float3(at.X + px, at.Y + py, at.Z + pz);
                double s = b.Speed * (0.4 + R * 0.8);
                var v = new Float3((float)(Math.Cos(a) * ce * s), (float)(Math.Sin(e) * s + b.Up * (0.5 + R)),
                    (float)(Math.Sin(a) * ce * s));
                var color = b.Colors[(int)Math.Floor(R * b.Colors.Length)];
                float life = (float)(b.Life * (0.6 + R * 0.8));
                Ring[Head] = new Record { P0 = p, V0 = v, Color = color, Born = Time, Life = life, Drag = b.Drag };
                Head = (Head + 1) % Max;
                Emitted++;
                LiveUntil = Math.Max(LiveUntil, Time + life);
            }
        }

        /// <summary>a burst at a pack point (metres)</summary>
        public void Emit(double x, double y, double z, PuffBurst b, int n = -1) => Emit(WorldFrame.Point(x, y, z), b, n);

        /// <summary>
        /// the snow off a trunk a monster snapped at pack (x, y): 2 to 5 m up it from <paramref name="ground"/>, or from the
        /// monster's height where the ground has none (NaN), as TS Monsters.update
        /// </summary>
        public void Tree(double x, double y, double ground, double monsterZ) =>
            Emit(x, y, (double.IsNaN(ground) ? monsterZ : ground) + 2 + R * 3, PuffBurst.Tree);

        /// <summary>the out of bounds yeti gone in a cloud 1.6 m over where it stood (pack metres, TS YetiEgg.end)</summary>
        public void YetiGone(double x, double y, double z) => Emit(x, y, z + 1.6, PuffBurst.YetiGone);

        /// <summary>
        /// where a particle is <paramref name="t"/> s after its birth: the closed form of TS's per-frame step
        /// (v *= exp(-drag dt), then v.y -= 3 dt), which the shader draws, so the motion does not depend on the frame rate
        /// </summary>
        public static Float3 At(in Record r, float t)
        {
            float k = Math.Max(r.Drag, 1e-3f), e = (1 - (float)Math.Exp(-k * t)) / k, fall = Gravity / k;
            return r.P0 + r.V0 * e - Float3.Up * (fall * (t - e));
        }
    }

    /// <summary>A burst's look and throw (TS Puffs.emit's arguments), one preset per place the TS game emits one.</summary>
    public sealed class PuffBurst
    {
        public readonly int Count;
        /// <summary>linear colours (three.js converts its sRGB hex the same way)</summary>
        public readonly Float3[] Colors;
        public readonly float Spread, Speed, Up, Life, Drag;

        public PuffBurst(int count, Float3[] colors, float spread, float speed, float up, float life, float drag)
        {
            Count = count; Colors = colors; Spread = spread; Speed = speed; Up = up; Life = life; Drag = drag;
        }

        static PuffBurst Of(int n, uint[] hex, float spread, float speed, float up, float life, float drag = 2)
        {
            var c = new Float3[hex.Length];
            for (int i = 0; i < hex.Length; i++) c[i] = Linear(hex[i]);
            return new PuffBurst(n, c, spread, speed, up, life, drag);
        }

        /// <summary>an sRGB hex colour to linear (three.js SRGBToLinear)</summary>
        public static Float3 Linear(uint hex)
        {
            float Ch(int shift)
            {
                double c = ((hex >> shift) & 0xff) / 255.0;
                return (float)(c < 0.04045 ? c * 0.0773993808 : Math.Pow(c * 0.9478672986 + 0.0521327014, 2.4));
            }
            return new Float3(Ch(16), Ch(8), Ch(0));
        }

        static readonly uint[] Snow = { 0xffffff, 0xeaf2ff };

        /// <summary>off the planted foot at each footfall; 10 + floor(speed) particles (TS MonsterView.updateChase)</summary>
        public static readonly PuffBurst Gallop = Of(10, Snow, 0.5f, 2.5f, 2.5f, 0.7f);
        /// <summary>another rider knocked down</summary>
        public static readonly PuffBurst Tumble = Of(24, Snow, 0.9f, 2, 1.2f, 0.9f);
        /// <summary>off a trunk a monster bounds past, 2 to 5 m up it, with a little green (TS Monsters.update)</summary>
        public static readonly PuffBurst Tree = Of(25, new uint[] { 0xffffff, 0xdde8f5, 0x9ec1a0 }, 1.2f, 1.5f, 1.0f, 1.2f, 1.5f);
        /// <summary>the out of bounds yeti gone, 1.6 m over where it stood (TS YetiEgg.end)</summary>
        public static readonly PuffBurst YetiGone = Of(60, new uint[] { 0xffffff, 0xe8eef7, 0xd0dcea }, 1.4f, 3, 2, 1.4f, 1.5f);
        /// <summary>the rip's snow, between the hands (TS Eat.update)</summary>
        public static readonly PuffBurst RipSnow = Of(60, Snow, 0.4f, 2.5f, 2.5f, 1.0f, 1.2f);
        /// <summary>the rip's confetti, with the snow</summary>
        public static readonly PuffBurst Confetti =
            Of(80, new uint[] { 0xff4d6d, 0xffd166, 0x06d6a0, 0x4cc9f0, 0xffffff, 0xf4a261 }, 0.3f, 4, 3, 1.8f, 0.8f);
        /// <summary>the burp's cloud, at the mouth</summary>
        public static readonly PuffBurst Burp = Of(70, new uint[] { 0xffffff, 0xdfe9f5 }, 0.4f, 2.5f, 1.5f, 1.6f, 1.0f);
        /// <summary>the spat board sticking in the snow</summary>
        public static readonly PuffBurst BoardLands = Of(20, new uint[] { 0xffffff }, 0.4f, 2, 1.5f, 0.8f);
    }
}

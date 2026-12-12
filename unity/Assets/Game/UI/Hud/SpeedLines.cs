using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// Faint speed lines at high speed (Settings > Speed lines): thin streaks fly outward from the edges of the view, the
    /// middle clear, fading in from <see cref="From"/> to <see cref="Full"/> m/s (about 40 to 60 mph). The streaks' model;
    /// SpeedLinesView draws them. Port of game/src/ui/SpeedLines.ts. Plain C#, no UnityEngine (SnowboardAnywhere.Hud.Tests).
    /// </summary>
    public sealed class SpeedLines
    {
        public const double From = 18, Full = 27;
        public const int Count = 48;
        /// <summary>a streak's start as a share of the half diagonal, and where it respawns past</summary>
        const double Inner = 0.42, Outer = 1.05;

        /// <summary>a streak: its angle (rad), its start along the half diagonal (share), its length (share) and speed</summary>
        public struct Streak
        {
            public double Angle, R, Length, Speed;
        }

        /// <summary>one stroke of a streak: from <see cref="R0"/> to <see cref="R1"/> along the half diagonal, in px</summary>
        public struct Stroke
        {
            public double Cos, Sin, R0, R1, Alpha, Width;
        }

        readonly Streak[] _streaks = new Streak[Count];
        readonly Rng _rng;

        /// <summary>the setting (and not Reduce motion)</summary>
        public bool Enabled { get; set; } = true;
        /// <summary>0..1 how strong the lines are this frame; 0 draws nothing</summary>
        public double Strength { get; private set; }

        public SpeedLines(uint seed)
        {
            _rng = new Rng(seed);
            Respawn();
        }

        /// <summary>start the streaks over from <paramref name="seed"/> (the checks draw the same lines)</summary>
        public void Seed(uint seed)
        {
            _rng.seed(seed);
            Respawn();
        }

        void Respawn()
        {
            for (int i = 0; i < Count; i++) Spawn(ref _streaks[i], _rng.next());
        }

        void Spawn(ref Streak s, double r = 0)
        {
            s.Angle = _rng.next() * Math.PI * 2;
            s.R = Inner + r * 0.5;
            s.Length = 0.05 + _rng.next() * 0.1;
            s.Speed = 0.9 + _rng.next() * 0.8;
        }

        /// <summary><paramref name="speed"/> in m/s; <paramref name="active"/> false hides them (free fly, a lift, on foot, the eat)</summary>
        public void Update(double speed, double dt, bool active)
        {
            Strength = Enabled && active ? Math.Max(0, Math.Min(1, (speed - From) / (Full - From))) : 0;
            if (Strength <= 0) return;
            for (int i = 0; i < Count; i++)
            {
                ref var s = ref _streaks[i];
                s.R += s.Speed * dt * (0.6 + speed / 30);
                if (s.R > Outer) Spawn(ref s);
            }
        }

        /// <summary>
        /// streak <paramref name="i"/>'s core stroke at this frame's strength over a half diagonal of
        /// <paramref name="radius"/> px; its dark edge is the same line <see cref="EdgeWidth"/> wider at <see cref="EdgeAlpha"/>
        /// </summary>
        public Stroke StrokeOf(int i, double radius)
        {
            var s = _streaks[i];
            double k = Strength;
            return new Stroke
            {
                Cos = Math.Cos(s.Angle), Sin = Math.Sin(s.Angle),
                R0 = s.R * radius, R1 = (s.R + s.Length * (0.5 + k)) * radius,
                Alpha = 0.3 * k * Math.Min(1, (s.R - Inner) * 6),
                Width = 1 + 1.5 * s.Length * 10 * k,
            };
        }

        /// <summary>the dark edge under each core, so a streak reads over bright snow and over sky: wider by this, at this share of the alpha</summary>
        public const double EdgeWidth = 1.5, EdgeAlpha = 0.45;
    }
}

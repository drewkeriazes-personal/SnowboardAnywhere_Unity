using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>what the goggle effects read off the rider each frame</summary>
    public struct GoggleRider
    {
        public double Speed, Skid, LandingShock;
        public double Rock, Scree, Groomed;
        public bool OnGround;
    }

    /// <summary>one snow flake drifting across the lens: where (share of the view), its speed (share a second), size (px), life (s)</summary>
    public struct Flake
    {
        public double X, Y, Vx, Vy, Size, Life;
    }

    /// <summary>
    /// The first person goggles' state (Settings > FP goggles and Goggle frame): how much of the frame shows, frost that
    /// creeps in from the corners in deep fast powder, snow spray drifting past at speed, and a short darken pulse on a
    /// hard landing. GoggleOverlay draws it. Port of the update half of game/src/ui/GoggleView.ts.
    /// </summary>
    public sealed class GoggleFx
    {
        /// <summary>at most this many flakes on the lens</summary>
        public const int MaxFlakes = 60;
        /// <summary>frost under this is not drawn; it never covers more than this</summary>
        public const double FrostShown = 0.02, FrostMax = 0.85;

        readonly List<Flake> _flakes = new List<Flake>();
        readonly Func<double> _random;
        double _lastShock;

        public GoggleFx(Func<double> random) { _random = random; }

        /// <summary>Settings > Goggle frame, 0..1: how much of the frame shows</summary>
        public double Strength { get; set; } = 0.6;
        /// <summary>the frame's opacity this frame (0 hides it)</summary>
        public double FrameOpacity { get; private set; }
        /// <summary>0..1 the corner frost</summary>
        public double Frost { get; private set; }
        /// <summary>0..0.55 the landing's darkening</summary>
        public double Dark { get; private set; }
        /// <summary>first person this frame: the lens effects draw</summary>
        public bool Shown { get; private set; }
        public IReadOnlyList<Flake> Flakes => _flakes;

        /// <summary>
        /// One frame. <paramref name="firstPerson"/>: the first person camera (the effects); <paramref name="show"/>: and FP
        /// goggles on (the frame); <paramref name="onLift"/>: riding a lift, which makes no frost or spray.
        /// </summary>
        public void Update(GoggleRider r, double dt, bool firstPerson, bool show, bool onLift)
        {
            FrameOpacity = show ? 0.5 + 0.5 * Strength : 0;
            if (!firstPerson)
            {
                if (Shown) { Shown = false; _flakes.Clear(); Frost = 0; Dark = 0; }
                return;
            }
            Shown = true;
            double hard = Math.Min(1, r.Rock + r.Scree);
            double powder = Math.Max(0, 1 - r.Groomed - hard);
            bool onSnow = r.OnGround && !onLift;
            UpdateFrost(r.Speed, powder, onSnow, dt);
            Emit(r, powder, onSnow, dt);
            Drift(dt);
            // a hard landing: a short darken pulse
            if (r.LandingShock > _lastShock + 0.2 && r.LandingShock > 0.4) Dark = Math.Min(0.55, r.LandingShock * 0.55);
            _lastShock = r.LandingShock;
            Dark *= Math.Exp(-dt * 5);
        }

        /// <summary>builds in deep, fast powder; clears slowly elsewhere</summary>
        void UpdateFrost(double speed, double powder, bool onSnow, double dt)
        {
            double target = onSnow ? Math.Min(1, powder * Math.Max(0, speed - 6) / 14) : 0;
            Frost += (target - Frost) * Math.Min(1, dt * (target > Frost ? 0.5 : 0.12));
        }

        /// <summary>flakes stream outward from the middle of the view, more with speed, spray and powder</summary>
        void Emit(GoggleRider r, double powder, bool onSnow, double dt)
        {
            double rate = onSnow ? Math.Max(0, r.Speed - 9) * (0.6 + r.Skid * 2 + powder * 1.5) : 0;
            double emit = rate * dt;
            while (emit > 0 && _flakes.Count < MaxFlakes)
            {
                if (emit < 1 && _random() > emit) break;
                emit -= 1;
                double a = _random() * Math.PI * 2, d = 0.05 + _random() * 0.25;
                double v = (0.25 + _random() * 0.5) * (r.Speed / 15);
                _flakes.Add(new Flake
                {
                    X = 0.5 + Math.Cos(a) * d, Y = 0.5 + Math.Sin(a) * d * 0.7,
                    Vx = Math.Cos(a) * v, Vy = Math.Sin(a) * v * 0.7 + 0.05,
                    Size = 1.5 + _random() * 3.5, Life = 0.4 + _random() * 0.5,
                });
            }
        }

        void Drift(double dt)
        {
            for (int i = _flakes.Count - 1; i >= 0; i--)
            {
                var f = _flakes[i];
                f.Life -= dt;
                double k = Perspective(f);
                f.X += f.Vx * dt * k;
                f.Y += f.Vy * dt * k;
                if (f.Life <= 0 || f.X < -0.05 || f.X > 1.05 || f.Y < -0.05 || f.Y > 1.05) { _flakes.RemoveAt(i); continue; }
                _flakes[i] = f;
            }
        }

        /// <summary>a flake speeds up and grows as it nears the edge (perspective)</summary>
        public static double Perspective(Flake f) => 1 + 2.5 * Math.Sqrt((f.X - 0.5) * (f.X - 0.5) + (f.Y - 0.5) * (f.Y - 0.5));

        /// <summary>a flake's centre opacity (its edge is clear)</summary>
        public static double Opacity(Flake f) => Math.Min(0.75, f.Life * 1.5);
    }
}

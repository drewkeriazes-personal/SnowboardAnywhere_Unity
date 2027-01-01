using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>What he makes of the ground ahead while the player pushes forward, kept between steps (<see cref="Skater"/>).</summary>
    public sealed class SkateSense
    {
        /// <summary>the player pushes forward, and on nothing else</summary>
        public bool Ahead { get; internal set; }
        /// <summary>the hill under him gets him going without a push</summary>
        public bool Hill { get; internal set; }
        /// <summary>he goes on up the climb he faces; and it is more than he can skate</summary>
        public bool Up { get; internal set; }
        public bool Steep { get; internal set; }
        /// <summary>the speed (m/s) that takes him over what is ahead, never slower than <see cref="SkateTune.Low"/> on the way</summary>
        public double Need { get; internal set; }
        /// <summary>he wants the foot out</summary>
        public bool Out { get; internal set; }
        /// <summary>fast enough for now, so no push</summary>
        public bool Glides { get; internal set; }
        /// <summary>since the thumb eased off, since he was carried, and until he may unclip again (s); steps to the next look</summary>
        internal double Eased, Carried, Rest;
        internal int LookIn;

        internal void Clear()
        {
            Ahead = Hill = Up = Steep = Out = Glides = false;
            Need = Eased = Carried = Rest = 0;
            LookIn = 0;
        }
    }

    /// <summary>
    /// Skating with the back foot out: on the held button (port of the skate step in game/src/sim/Rider.ts), and in Realistic on
    /// his own (no TS twin) when the player pushes forward and he would stall on what is ahead. The foot stays out through the
    /// glides between pushes and goes back in once the hill or his speed carries him. <see cref="Ride.Glide"/> makes the push.
    /// </summary>
    public static class Skater
    {
        /// <summary>pushed this far (0..1) he is sent ahead, down to `Keep` once he is, and for this long (s) under it</summary>
        const double Asked = 0.5, Keep = 0.25, Grace = 0.15;
        /// <summary>the look ahead: a height each `Stride` m, every `LookEvery` steps</summary>
        const double Stride = 4;
        const int LookEvery = 12, MostStrides = 50;
        /// <summary>
        /// he skates this much past the speed he needs, and clipped in lets it drop this much under it (m/s): clipping in costs him
        /// some, and at the top of a climb he rolls over rather than unclip again
        /// </summary>
        const double Spare = 0.3, Slack = 0.5;
        /// <summary>going up, he keeps at it this much further round, and on this much steeper (degrees)</summary>
        const double RoundMore = 10, SteepMore = 1;
        /// <summary>the snow under him is read this far round him (m): on a cat track the track, not the hillside it is cut in</summary>
        const double Under = 3;
        /// <summary>the stroke waits here between pushes, the boot off the snow half way through its swing</summary>
        public const double Waits = 0.72;

        /// <summary>
        /// Before each step, from the raw input (the one-footed one hides what he is asked): is he sent ahead, and does he need
        /// to skate for it. `r.SkateTune` off, it does nothing.
        /// </summary>
        internal static void Look(Rider r, Input raw, double dt)
        {
            var t = r.SkateTune;
            var s = r.SkateSense;
            if (!t.On) { if (s.Ahead) s.Clear(); return; }
            if (r.Grinding) r.EndSkate();
            bool toJib = r.Rail.HeadedAt >= 0 && r.Rail.HeadedAt >= r.Steps - 1;
            bool rides = r.OnGround && !r.Unstrapped && r.Crashed <= 0 && !r.Grinding && !r.InPipe && !toJib;
            // one trigger alone is a swing, and with the button held a spin; on Classic it is the tuck or the brake
            bool swings = Swing.On(r) && (raw.AcrossLeft > 0 != raw.AcrossRight > 0 || SnowSpin.Holds(r, raw));
            bool other = swings || raw.Brake || raw.JumpHeld || raw.Grab || raw.Squat || raw.PressButton != 0;
            s.Eased = raw.Ahead >= (s.Ahead ? Keep : Asked) ? 0 : s.Eased + dt;
            if (!rides || other || !(raw.Ahead >= Asked || s.Ahead && s.Eased <= Grace)) { s.Clear(); return; }
            s.Ahead = true;
            double spd = Geom2D.Length(r.Vx, r.Vy);
            if (--s.LookIn <= 0 && spd < SkateMax) { s.LookIn = LookEvery; Read(r, t, s, spd); }

            s.Rest = Math.Max(0, s.Rest - dt);
            if (r.Skate == SkateState.Unclip || r.Skate == SkateState.On)
            {
                s.Carried = s.Hill || s.Steep || spd >= s.Need + Spare ? s.Carried + dt : 0;
                s.Out = s.Carried < t.Settle;
            }
            else
            {
                s.Carried = 0;
                s.Out = !s.Hill && !s.Steep && spd < Math.Min(t.From, s.Need - Slack) && s.Rest <= 0;
            }
            s.Glides = !raw.Skate && spd >= (s.Glides ? Math.Min(t.Again, s.Need) : Math.Min(t.Top, s.Need + Spare));
        }

        /// <summary>the hill under him, and the speed what is straight ahead takes</summary>
        static void Read(Rider r, SkateTune t, SkateSense s, double spd)
        {
            Downhill.Hill(r, Under, r.Z, out double x, out double y);
            double slope = Geom2D.Length(x, y), drag = Ride.StraightDrag(r.Snow, Math.Max(spd, t.Low), r.Feel.Float);
            // off the pack's edge the heights are NaN: neither a hill nor steep, and the walk stops there too
            bool faces = Faces(r, x, y);
            s.Hill = G * slope / (1 + slope * slope) - drag > t.Pull && !faces;
            s.Steep = faces && !GoesUp(r, x, y);
            s.Need = NeedAhead(r, t, drag);
        }

        /// <summary>
        /// Walked back from <see cref="SkateTune.Ahead"/> m out: the least speed now that never drops under Low on the way, but
        /// where the hill itself gets him going. A straight line on the snow he is on: round a bend, the next look puts it right.
        /// </summary>
        static double NeedAhead(Rider r, SkateTune t, double drag)
        {
            double hx = Math.Sin(r.Heading), hy = Math.Cos(r.Heading);
            int n = Math.Min(MostStrides, (int)(t.Ahead / Stride)), far = 0;
            Span<double> z = stackalloc double[MostStrides + 1];
            z[0] = r.Pack.groundHeight(r.X, r.Y, r.Z);
            for (; far < n; far++)
            {
                double d = (far + 1) * Stride, h = r.Pack.groundHeight(r.X + hx * d, r.Y + hy * d, z[far]);
                if (double.IsNaN(h)) break;
                z[far + 1] = h;
            }
            double least = t.Low * t.Low, v2 = least;
            for (; far > 0; far--)
            {
                double drop = (z[far - 1] - z[far]) / Stride;
                bool falls = G * drop / (1 + drop * drop) - drag > t.Pull;
                v2 = Math.Max(falls ? 0 : least, JumpGlide.Up(v2, drop, drag, Stride));
            }
            return Math.Sqrt(v2);
        }

        /// <summary>he faces up the hill that falls to (x, y), not across it</summary>
        static bool Faces(Rider r, double x, double y)
        {
            double off = Math.Abs(RiderMath.Wrap(Math.Atan2(-x, -y) - r.Heading));
            return off < (r.SkateTune.Up + (r.SkateSense.Up ? RoundMore : 0)) * D2R;
        }

        /// <summary>sent ahead facing up a hill he can skate, falling to (x, y), he goes on up it and does not turn round</summary>
        internal static bool GoesUp(Rider r, double x, double y)
        {
            var s = r.SkateSense;
            if (!s.Ahead) return false;
            double most = r.SkateTune.Climb + (s.Up ? SteepMore : 0);
            return s.Up = Faces(r, x, y) && Geom2D.Length(x, y) < Math.Tan(most * D2R);
        }

        /// <summary>the small push off from a stop (<see cref="Ride.Glide"/>) is for where the hill then has him; elsewhere he skates</summary>
        internal static bool Nudges(Rider r) => !r.SkateSense.Ahead || r.SkateSense.Hill;

        /// <summary>One-footed the riding inputs are off: a weak steer only.</summary>
        internal static Input OneFooted(Rider r, Input raw, Input skate)
        {
            skate.Steer = raw.Steer * SkateSteer; skate.Skate = raw.Skate && !SnowSpin.Holds(r, raw);
            return skate;
        }

        /// <summary>The back foot out and back in (skis have no binding to open: they skate while asked)</summary>
        internal static void Step(Rider r, double dt, Input input)
        {
            var sense = r.SkateSense;
            var t = r.SkateTune;
            double spd = Geom2D.Length(r.Vx, r.Vy);
            bool can = (input.Skate || sense.Out) && r.OnGround && r.SlopeDeg < SkateSlope;
            bool keep = can && spd < SkateMax, start = can && spd < SkateMax - SkateHyst;
            if (r.Discipline != Discipline.Board)
            {
                if (!keep || sense.Glides) Done(r);
                else if (r.Skate != SkateState.On) { r.Skate = SkateState.On; r.SkatePhase = 0; }
                return;
            }
            var s = r.Skate;
            if (s == SkateState.None) { if (start) { r.Skate = SkateState.Unclip; r.SkateT = 0; } return; }
            r.SkateT += dt;
            if (s == SkateState.Unclip)
            {
                if (!keep) ClipIn(r, (1 - Math.Min(1, r.SkateT / t.Unclip)) * t.Clip);
                else if (r.SkateT >= t.Unclip) { r.Skate = SkateState.On; r.SkateT = 0; r.SkatePhase = 0; r.RaiseSkateStroked(); }
            }
            else if (s == SkateState.On)
            {
                if (!keep) ClipIn(r, 0);
            }
            else if (start) { r.Skate = SkateState.Unclip; r.SkateT = Math.Max(0, 1 - r.SkateT / t.Clip) * t.Unclip; }
            else if (r.SkateT >= t.Clip) Done(r);
        }

        static void ClipIn(Rider r, double at)
        {
            r.Skate = SkateState.Clip; r.SkateT = at;
            if (r.SkateSense.Ahead) r.SkateSense.Rest = r.SkateTune.Rest;
        }

        internal static void Done(Rider r) { r.Skate = SkateState.None; r.SkateT = 0; r.SkatePhase = 0; }

        /// <summary>
        /// One step of the stroke, a push every SkatePeriod s; returns how hard the boot pushes now, 0..1. In a glide it finishes the
        /// push it is on and waits.
        /// </summary>
        internal static double Stroke(Rider r, double dt)
        {
            double was = r.SkatePhase, next = was + dt / SkatePeriod;
            if (r.SkateSense.Glides && was <= Waits && next > Waits) { r.SkatePhase = Waits; return 0; }
            r.SkatePhase = next % 1;
            if (r.SkatePhase < was) r.RaiseSkateStroked(); // the boot plants
            return r.SkatePhase < SkatePush ? Math.Sin(Math.PI * r.SkatePhase / SkatePush) : 0;
        }

        /// <summary>the foot is out and waits off the snow between two pushes</summary>
        internal static bool Waiting(Rider r) => r.Skate == SkateState.On && r.SkateSense.Glides && r.SkatePhase == Waits;
    }
}

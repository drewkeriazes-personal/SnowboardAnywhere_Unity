using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The pump, Realistic only: where the snow curves up at him it pushes back, and legs that stand against that push do work
    /// that goes into his speed; folding there costs the same, and over a crest it is the other way round. He does a little by
    /// himself (<see cref="PumpLegs"/>), and the player's squat adds its own. The physics is the pumping paper's
    /// (arxiv.org/html/2312.17671v1). It reads the snow's shape alone, so a park's roller, a natural one and a side hit are the
    /// same; a pipe gives its own curve (<see cref="PipeRide"/>). Unity-only (no TS twin).
    /// </summary>
    internal static class Pump
    {
        /// <summary>the hardest push his own legs and open snow work against (g)</summary>
        const double Most = 2;
        /// <summary>the speeds between which his own pump comes in (m/s)</summary>
        const double From = 2, All = 4;

        /// <summary>one step on open snow: the push goes into the step's acceleration</summary>
        internal static void Step(Rider r, RideStep c, double dt, Input input)
        {
            var tune = r.PumpTune;
            if (!(tune.Auto > 0 || tune.Timed > 0) || !(c.Spd > 0.01)) return;
            var shape = r.Under;
            shape.Read(r.Pack, r.X, r.Y, r.Z, r.Vx / c.Spd, r.Vy / c.Spd);
            double along = Math.Sqrt(1 + shape.Slope * shape.Slope), v = c.Spd * along;
            Work(r, c, dt, input, v, Push(shape.Curve, v, along), shape.Next, tune.Timed, 0);
        }

        /// <summary>
        /// how hard snow of `curve` pushes on him at `v` m/s along it (m/s^2): nothing where it is straight, and it can't pull, so
        /// over a crest no more than his weight goes. `along` is the length of the slope for a metre of the map
        /// </summary>
        internal static double Push(double curve, double v, double along) => Math.Clamp(curve * v * v, -G / along, Most * G);

        /// <summary>
        /// His legs this step at `v` m/s along the snow, and the work they and the squat do against its `push` (m/s^2) into his
        /// speed. `next` is the curve he moves for, `timed` how far the squat moves him (m), `ready` as
        /// <see cref="PumpLegs.Ride"/>. A held jump keeps his legs bent for its pop. A pump timed wrong can stop him, never
        /// throw him back.
        /// </summary>
        internal static void Work(Rider r, RideStep c, double dt, Input input, double v, double push, double next, double timed,
            double ready)
        {
            if (r.JumpMode == JumpMode.Arcade) return;
            double auto = r.PumpTune.Auto;
            double moved = auto > 0 ? r.Legs.Ride(next, v * dt, dt, Able(r, input, v), ready) : 0;
            if (input.JumpHeld) return;
            double k = Math.Max((Math.Min(push, Most * G) * auto * moved / dt - push * timed * r.SquatRate) / (v * v), -1 / dt);
            c.Ax += r.Vx * k; c.Ay += r.Vy * k;
        }

        /// <summary>
        /// how free his legs are to pump by themselves (0..1): not loading a jump or on one foot, and less with the board across
        /// his travel or his weight over one end
        /// </summary>
        static double Able(Rider r, Input input, double v) => input.JumpHeld || r.Skate != SkateState.None ? 0
            : Own(v, r.Squat) * (1 - Math.Min(1, r.BrakeAmt)) * (1 - Math.Min(1, Math.Abs(r.Lean)));

        /// <summary>how much of his own pump he does at `v` m/s with this much `squat`: none from a stand, none down in it</summary>
        internal static double Own(double v, double squat) => Geom2D.SmoothStep(v, From, All) * (1 - squat);
    }
}

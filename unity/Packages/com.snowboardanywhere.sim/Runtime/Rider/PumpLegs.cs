using System;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// His legs as he pumps: they fold over a crest and stand into the dip after it. One number moves his speed
    /// (<see cref="Pump"/>) and his drawn hips, so what is seen is what he gets.
    /// </summary>
    public struct PumpLegs
    {
        /// <summary>the slope (rad) off the hill's own that has his legs most of the way folded or long</summary>
        const double Full = 0.13;
        /// <summary>
        /// the way over which a slope becomes the hill's own, and over which he stands up out of the stance (m). In a pipe he
        /// must sink again within its flat, or his legs are still long from the last wall and have nothing to stand up with
        /// </summary>
        const double Leak = 8, PipeLeak = 1.5, StanceWay = 15;
        /// <summary>how fast his legs follow, and come to rest with no snow to work on (s)</summary>
        const double Follow = 0.05, RestTime = 0.15;
        /// <summary>the drawn hips (m): how far they move from the middle, and how low the middle is, for room both ways</summary>
        const double Travel = 0.19, Stance = 0.16;

        /// <summary>the slope he has come onto, up +, with the long hill taken out (rad)</summary>
        double _slope;
        double _stance, _able;
        bool _rode;

        /// <summary>-1 folded, 0 the middle, 1 long</summary>
        public double At { get; private set; }
        /// <summary>the drawn hips off the riding pose (m, + up); a replay puts the recorded one here</summary>
        public double Hips;

        /// <summary>
        /// One step over `way` m of snow that curves by `curve` (1/m, a dip +), as far as he is `able` to pump (0..1). `ready`: the
        /// least of the pumping stance he keeps, 1 in a pipe. Returns how far his legs moved, of <see cref="At"/>.
        /// </summary>
        internal double Ride(double curve, double way, double dt, double able, double ready)
        {
            _rode = true;
            _slope = (_slope + curve * way) * Math.Exp(-way / (Leak + (PipeLeak - Leak) * ready));
            double was = At, follow = 1 - Math.Exp(-dt / Follow);
            At += (Math.Tanh(_slope / Full) * able - At) * follow;
            _able += (able - _able) * follow;
            _stance = Math.Max(Math.Abs(At), _stance + (ready - _stance) * (1 - Math.Exp(-way / StanceWay)));
            Draw();
            return At - was;
        }

        /// <summary>the end of a step: with no snow ridden in it his legs come to rest</summary>
        internal void EndStep(double dt)
        {
            if (!_rode)
            {
                double keep = Math.Exp(-dt / RestTime);
                _slope *= keep; At *= keep; _able *= keep; _stance *= keep;
                Draw();
            }
            _rode = false;
        }

        void Draw() => Hips = Travel * At - Stance * _stance * _able;
    }
}

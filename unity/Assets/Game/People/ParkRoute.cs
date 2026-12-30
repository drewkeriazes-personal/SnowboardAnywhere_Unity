using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// A place on a route where a rider makes up his mind: over the next jump, or the next few where they stand too close to leave
    /// the line between them, or round. Distances are along the route's guide (m).
    /// </summary>
    public sealed class ParkStop
    {
        /// <summary>the jumps he takes in one go, from the top</summary>
        public readonly List<JumpShape> Jumps = new List<JumpShape>();
        /// <summary>where each jump's run-in starts</summary>
        public readonly List<double> Starts = new List<double>();
        /// <summary>which of the route's jumps the first is</summary>
        public int First;
        /// <summary>where he decides, and where the last landing ends</summary>
        public double At, End;
        /// <summary>
        /// the speeds at the first lip that land him on every one of its jumps with room; and at the decision, what glides to them.
        /// None where no speed does (then everybody goes round)
        /// </summary>
        public double LeastLip, MostLip, Least, Most;
        public bool Rideable => MostLip > LeastLip;
        /// <summary>
        /// the way round: m right of the guide at each step from step <see cref="RoundFrom"/>, and where it is back on the line
        /// </summary>
        public double[] Round;
        public int RoundFrom;
        public double RoundEnd;
    }

    /// <summary>
    /// One way down a park for another rider: from its top over its jumps, with a way round each (<see cref="ParkRoutes"/>).
    /// </summary>
    public sealed class ParkRoute
    {
        public string Name;
        /// <summary>straight down each jump's axis and smooth between them; what is built beside it is passed by the offsets</summary>
        public CrowdLine Guide;
        /// <summary>where riders come in, where they wait, and where the route is over (m along the guide)</summary>
        public double Top, Start, End;
        public readonly List<ParkStop> Stops = new List<ParkStop>();
        /// <summary>at each step of the guide: how far right of it the line runs, and how wide the turns there can be (m)</summary>
        public double[] Line, Sway;

        /// <summary>
        /// The point `s` m down the route and the unit way it goes: on the line, or on the way round `round`; `aside` m further right
        /// </summary>
        public void At(double s, ParkStop round, double aside, out double x, out double y, out double hx, out double hy)
        {
            const double either = 1;
            Place(s, round, aside, out x, out y);
            Place(s - either, round, aside, out double bx, out double by);
            Place(s + either, round, aside, out double ax, out double ay);
            double l = Geom2D.Length(ax - bx, ay - by);
            hx = l > 1e-6 ? (ax - bx) / l : 0;
            hy = l > 1e-6 ? (ay - by) / l : 1;
        }

        /// <summary>how far a rider goes for each metre along the guide</summary>
        public double Stretch(double s, ParkStop round, double aside)
        {
            Place(s - 1, round, aside, out double bx, out double by);
            Place(s + 1, round, aside, out double ax, out double ay);
            return Math.Max(0.5, Geom2D.Length(ax - bx, ay - by) / 2);
        }

        void Place(double s, ParkStop round, double aside, out double x, out double y)
        {
            Guide.At(s, out x, out y, out _, out _);
            // the guide is a chain of metre-long pieces: its direction over a few of them, so an offset never jumps
            const double over = 2;
            Guide.At(s - over, out double bx, out double by, out double tx, out double ty);
            Guide.At(s + over, out double ax, out double ay, out _, out _);
            double l = Geom2D.Length(ax - bx, ay - by);
            if (l > 1e-6) { tx = (ax - bx) / l; ty = (ay - by) / l; }
            double off = aside + (round != null && s < round.RoundEnd
                ? WayFinder.Between(round.Round, round.RoundFrom, s) : WayFinder.Between(Line, 0, s));
            x += ty * off; // (ty, -tx) is right of travel
            y -= tx * off;
        }
    }
}

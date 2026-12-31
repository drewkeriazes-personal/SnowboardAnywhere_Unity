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
        /// <summary>the fastest lip speed that lands each of them well (m/s)</summary>
        public readonly List<double> Tops = new List<double>();
        /// <summary>which of the route's jumps the first is, and which of its stops this is</summary>
        public int First, Index;
        /// <summary>where he decides, and where the last landing ends</summary>
        public double At, End;
        /// <summary>
        /// the speeds at the first lip that land him on every one of its jumps with room; and at the decision, what glides to them.
        /// None where no speed does (then everybody goes round)
        /// </summary>
        public double LeastLip, MostLip, Least, Most;
        public bool Rideable => MostLip > LeastLip;
        /// <summary>the speeds at the decision, within those, that leave him fit for the next stop as well</summary>
        public double FlowLeast, FlowMost;
        /// <summary>
        /// at each step above the decision, what the snow takes from there to it (m²/s² of squared speed): on the flat before a jump he
        /// needs more than he decides with
        /// </summary>
        public double[] Costs = { 0 };
        /// <summary>
        /// the way round: m right of the guide at each step from step <see cref="RoundFrom"/>, and where it is back on the line
        /// </summary>
        public double[] Round;
        public int RoundFrom;
        public double RoundEnd;
        /// <summary>
        /// the stop as he meets it off this way round when that comes back just above its run-in: he decides on his way there. Null: he
        /// is back in time to decide as everybody does, or past it
        /// </summary>
        public ParkStop After;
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
        /// <summary>seconds from setting off to each step of the guide, as far as the first landing's end (0 above the start)</summary>
        public double[] Clock;
        double _minX, _minY, _maxX = double.NegativeInfinity, _maxY;

        /// <summary>how far down the route (x, y) is, and how far off its line; infinite when that is more than `reach` m</summary>
        public double Near(double x, double y, double reach, out double off)
        {
            const double wide = WayFinder.Side * WayFinder.Across;
            if (double.IsNegativeInfinity(_maxX))
            {
                (_minX, _minY, _maxY) = (double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity);
                for (double s = Top; s <= End; s += WayFinder.Step)
                {
                    Guide.At(s, out double gx, out double gy, out _, out _);
                    _minX = Math.Min(_minX, gx); _maxX = Math.Max(_maxX, gx);
                    _minY = Math.Min(_minY, gy); _maxY = Math.Max(_maxY, gy);
                }
            }
            off = double.PositiveInfinity;
            double far = reach + wide;
            if (x < _minX - far || x > _maxX + far || y < _minY - far || y > _maxY + far) return 0;
            double at = Guide.Nearest(x, y, out _);
            Place(at, null, 0, out double lx, out double ly);
            off = Geom2D.Length(x - lx, y - ly);
            if (off > reach) off = double.PositiveInfinity;
            return at;
        }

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
            double off = aside + (round != null && (s < round.RoundEnd || round.RoundEnd >= End)
                ? WayFinder.Between(round.Round, round.RoundFrom, s) : WayFinder.Between(Line, 0, s));
            x += ty * off; // (ty, -tx) is right of travel
            y -= tx * off;
        }
    }
}

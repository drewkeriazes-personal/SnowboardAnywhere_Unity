using System;
using System.Collections.Generic;
using System.Globalization;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The speeds down a route, by the jumps' own numbers (<see cref="JumpShape.Fly"/>) and a glide on the snow between them: what lands
    /// him at a stop, what leaves him fit for the next, and whether he can have it by then at all.
    /// </summary>
    sealed class ParkSpeeds
    {
        /// <summary>a jump is landed this far inside its straight landing (m), and at most this far down it (share)</summary>
        const double LandSpare = 0.7, LandShare = 0.76;
        /// <summary>he checks his speed no harder than this, and pushes along this hard (m/s²) up to SkateMost for a jump (m/s)</summary>
        public const double Check = 3, Skate = 0.7, SkateMost = 7;
        const double Step = WayFinder.Step;

        readonly ParkRoute _route;
        readonly IGround _ground;

        public ParkSpeeds(ParkRoute route, IGround ground) { _route = route; _ground = ground; }

        /// <summary>every stop's speeds, and the clock from the start; what nobody can reach into `problems`</summary>
        public void Work(List<string> problems)
        {
            for (int k = _route.Stops.Count - 1; k >= 0; k--)
            {
                var stop = _route.Stops[k];
                var next = k + 1 < _route.Stops.Count ? _route.Stops[k + 1] : null;
                Costs(stop);
                Flow(stop, next);
                if (stop.After == null) continue;
                Costs(stop.After);
                Flow(stop.After, stop.After.Index + 1 < _route.Stops.Count ? _route.Stops[stop.After.Index + 1] : null);
            }
            Time();
            Reach(problems);
        }

        /// <summary>the lip speeds that put him on every landing of `stop` with room, and what glides to them from its decision</summary>
        public static void Band(ParkStop stop, IGround ground)
        {
            var jump = stop.Jumps[0];
            Widest(jump, lip => Lands(stop, lip, 1, ground), out stop.LeastLip, out stop.MostLip);
            if (!stop.Rideable) return;
            double back = stop.Starts[0] - stop.At;
            stop.FlowLeast = stop.Least = jump.SpeedAbove(stop.LeastLip, back, ground);
            stop.FlowMost = stop.Most = jump.SpeedAbove(stop.MostLip, back, ground);
        }

        /// <summary>the widest run of a jump's lip speeds that `lands`; from and to alike where none does</summary>
        static void Widest(JumpShape jump, Func<double, bool> lands, out double least, out double most)
        {
            const int tries = 40;
            least = most = 0;
            double step = (jump.MostSpeed - jump.LeastSpeed) / tries, from = double.NaN;
            for (int i = 0; i <= tries + 1; i++)
            {
                double lip = jump.LeastSpeed + i * step;
                bool good = i <= tries && lands(lip);
                if (good && double.IsNaN(from)) from = lip;
                if (good || double.IsNaN(from)) continue;
                if (lip - step - from > most - least) (least, most) = (from, lip - step);
                from = double.NaN;
            }
        }

        /// <summary>where the last of them are down (m along the jump)</summary>
        public static double Furthest(JumpShape jump) => jump.LandingS + LandShare * jump.LandingLength;

        static bool Well(JumpShape jump, JumpFlight fly) =>
            fly.Lands(jump, LandSpare) && fly.DownS <= Furthest(jump);

        /// <summary>the fastest lip speed that still lands him well on a jump</summary>
        public static double Top(JumpShape jump)
        {
            double top = jump.ClearSpeed;
            while (Well(jump, jump.Fly(top + 0.1))) top += 0.1;
            return top;
        }

        /// <summary>
        /// whether `lip` m/s at the first lip of `stop` lands him well on each of its jumps; `place`: how high in the next ones' speeds he
        /// keeps himself, 0 to 1
        /// </summary>
        public static bool Lands(ParkStop stop, double lip, double place, IGround ground)
        {
            for (int i = 0; i < stop.Jumps.Count; i++)
            {
                var fly = stop.Jumps[i].Fly(lip);
                if (!Well(stop.Jumps[i], fly)) return false;
                if (i + 1 < stop.Jumps.Count) lip = LipAfter(stop, i, fly, place, ground);
            }
            return true;
        }

        /// <summary>
        /// the speed at the next lip after landing `fly` off jump `i` of `stop`: what the glide gives, checked on the run-out down to his
        /// place in that jump's speeds
        /// </summary>
        public static double LipAfter(ParkStop stop, int i, JumpFlight fly, double place, IGround ground)
        {
            var jump = stop.Jumps[i + 1];
            double above = stop.Starts[i + 1] - stop.Starts[i] - fly.DownS, lip = jump.LipFrom(-above, fly.After, ground);
            double aim = jump.ClearSpeed + Math.Max(0, stop.Tops[i + 1] - jump.ClearSpeed) * place;
            return lip <= aim ? lip : Math.Max(aim, Math.Sqrt(Math.Max(0, lip * lip - 2 * Check * Math.Max(0, above))));
        }

        /// <summary>over every jump of `stop` from `lip` m/s: his speed once down off the last, and where that is</summary>
        (double v, double s) Over(ParkStop stop, double lip)
        {
            for (int i = 0; ; i++)
            {
                var fly = stop.Jumps[i].Fly(lip);
                if (i + 1 == stop.Jumps.Count) return (fly.After, stop.Starts[i] + fly.DownS);
                lip = LipAfter(stop, i, fly, 1, _ground);
            }
        }

        /// <summary>which of the speeds that land him at `stop` bring him to `next` with one that does there</summary>
        void Flow(ParkStop stop, ParkStop next)
        {
            if (!stop.Rideable || next == null || !next.Rideable) return;
            const int tries = 12;
            double least = double.NaN, most = double.NaN;
            for (int i = 0; i <= tries; i++)
            {
                double lip = stop.LeastLip + (stop.MostLip - stop.LeastLip) * i / tries;
                var (v, s) = Over(stop, lip);
                double there = Glide(v, s, next.At, 0), most2 = next.Most * next.Most + 2 * Check * Math.Max(0, next.At - s);
                if (there < next.FlowLeast + 0.1 || there * there > most2) continue;
                if (double.IsNaN(least)) least = lip;
                most = lip;
            }
            if (double.IsNaN(least)) return;
            double back = stop.Starts[0] - stop.At;
            stop.FlowLeast = stop.Jumps[0].SpeedAbove(least, back, _ground);
            stop.FlowMost = stop.Jumps[0].SpeedAbove(most, back, _ground);
        }

        /// <summary>what the snow above `stop` takes from a rider who comes to it in the middle of its speeds</summary>
        void Costs(ParkStop stop)
        {
            const int most = 50; // steps: a rider sees no further ahead
            if (!stop.Rideable) return;
            double there = (stop.Least + stop.Most) / 2, v2 = there * there;
            int steps = Math.Min(most, (int)((stop.At - _route.Start) / Step));
            stop.Costs = new double[Math.Max(0, steps) + 1];
            _route.At(stop.At, null, 0, out double x, out double y, out _, out _);
            double z = _ground.groundHeight(x, y);
            for (int i = 1; i < stop.Costs.Length; i++)
            {
                _route.At(stop.At - i * Step, null, 0, out double ax, out double ay, out _, out _);
                double az = _ground.groundHeight(ax, ay), l = Math.Max(0.01, Geom2D.Length(ax - x, ay - y));
                v2 = Math.Max(0, JumpGlide.Up(v2, (az - z) / l, JumpGlide.Snow, l));
                stop.Costs[i] = Math.Max(0, v2 - there * there);
                (x, y, z) = (ax, ay, az);
            }
        }

        /// <summary>his speed at `to` m along the route's line gliding from `v` at `from`; `push`: he skates along up to that</summary>
        double Glide(double v, double from, double to, double push)
        {
            _route.At(from, null, 0, out double x, out double y, out _, out _);
            double z = _ground.groundHeight(x, y);
            for (double s = from; s < to;)
            {
                s = Math.Min(to, s + Step);
                _route.At(s, null, 0, out double bx, out double by, out _, out _);
                double bz = _ground.groundHeight(bx, by), l = Math.Max(0.01, Geom2D.Length(bx - x, by - y));
                double glides = Math.Sqrt(JumpGlide.Over(v * v, (z - bz) / l, l));
                v = Math.Max(glides, Math.Min(push, Math.Sqrt(v * v + 2 * Skate * l)));
                (x, y, z) = (bx, by, bz);
            }
            return v;
        }

        /// <summary>when a rider who sets off from the start is at each step, down to the first landing's end</summary>
        void Time()
        {
            var stop = _route.Stops[0];
            _route.Clock = new double[(int)(stop.End / Step) + 2];
            double v = 0.5, t = 0, most = stop.Rideable ? stop.Most : SkateMost;
            for (int i = 0; i < _route.Clock.Length; i++)
            {
                double s = i * Step;
                if (s - Step >= _route.Start)
                {
                    double on = v; // near enough over the jump
                    if (s <= stop.At + Step)
                        on = Math.Min(Glide(v, s - Step, s, SkateMost), Math.Sqrt(most * most + Check * Math.Max(0, stop.At - s)));
                    t += 2 * Step / (v + on);
                    v = on;
                }
                _route.Clock[i] = t;
            }
        }

        /// <summary>
        /// the fastest he can come to each stop, with the best landing at the one before: one he is too slow for is ridden by nobody
        /// </summary>
        void Reach(List<string> problems)
        {
            double v = Glide(0.5, _route.Start, _route.Stops[0].At, SkateMost);
            for (int k = 0; k < _route.Stops.Count; k++)
            {
                var stop = _route.Stops[k];
                double from = stop.At;
                string why = !stop.Rideable ? "no speed lands it and what comes with it" : v >= stop.Least ? null
                    : string.Format(CultureInfo.InvariantCulture, "he comes to it at {0:F1} m/s and it takes {1:F1}", v, stop.Least);
                if (why != null)
                    problems.Add(string.Format(CultureInfo.InvariantCulture, "{0}: nobody rides jump {1}, {2}", _route.Name,
                        stop.First + 1, why));
                else
                {
                    double lip = stop.Jumps[0].LipFrom(stop.At - stop.Starts[0], Math.Min(v, stop.FlowMost), _ground);
                    (v, from) = Over(stop, lip);
                }
                if (k + 1 < _route.Stops.Count) v = Glide(v, from, _route.Stops[k + 1].At, SkateMost);
            }
        }
    }
}

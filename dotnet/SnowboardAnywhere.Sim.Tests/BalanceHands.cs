using System;
using System.Collections.Generic;
using System.Linq;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// A thumb that balances: it sees the meter `Late` s ago, how fast it moves, leaves it be within `Dead`, and is never quite
    /// steady. A person's reaction to a needle is 0.2 to 0.3 s; one who knows what comes is nearer 0.15.
    /// </summary>
    sealed class Balancer
    {
        public static readonly Balancer Sloppy = new Balancer("sloppy", 0.3, 5, 0, 0.25, 0.15), Good = new Balancer("good", 0.22, 4, 0.4, 0.1, 0.1),
            Expert = new Balancer("expert", 0.16, 3.5, 0.9, 0.04, 0.05);
        public static readonly Balancer[] All = { Sloppy, Good, Expert };

        public readonly string Name;
        readonly double _late, _pull, _damp, _dead, _shake;
        readonly List<double> _seen = new List<double>();
        double _at;

        Balancer(string name, double late, double pull, double damp, double dead, double shake)
        {
            Name = name; _late = late; _pull = pull; _damp = damp; _dead = dead; _shake = shake;
        }

        public Balancer Fresh() => new Balancer(Name, _late, _pull, _damp, _dead, _shake);

        /// <summary>the stick one step on (1/120 s) for the balance now, no faster than a thumb goes</summary>
        public double Push(double balance)
        {
            _seen.Add(balance);
            int n = _seen.Count - 1, i = Math.Max(0, n - (int)Math.Round(_late / DT)), j = Math.Max(0, i - 6);
            double b = _seen[i], v = i > j ? (b - _seen[j]) / ((i - j) * DT) : 0, t = n * DT;
            double want = Math.Abs(b) < _dead && Math.Abs(v) < 2 * _dead ? 0 : -_pull * b - _damp * v;
            want = Math.Max(-1, Math.Min(1, want + _shake * (Math.Sin(7.3 * t) + Math.Sin(11.9 * t + 1))));
            _at += Math.Max(-SwingHands.Thumb * DT, Math.Min(SwingHands.Thumb * DT, want - _at));
            return _at;
        }

        public static double Median(IEnumerable<double> a) { var s = a.OrderBy(x => x).ToArray(); return s[s.Length / 2]; }

        /// <summary>
        /// how long he keeps a nose press, or a butter swung to and fro 40 degrees (s, `most` at the longest), short hops and all, until it
        /// slams, drops or a bump throws him off it: at `v` m/s down 15 degrees, the median over nine lines. Over bumps he is pressed
        /// before the first one, and the time runs from there
        /// </summary>
        public double Holds(double v, On on, bool butter, double most = 20, PressMode press = PressMode.On, double end = 1, double bumps = 0.5) =>
            Median(Enumerable.Range(0, 9).Select(line => Hold(line, v, on, butter, most, press, end, bumps).t));

        public (double t, SwingHands h) Hold(int line, double v, On on, bool butter, double most = 20, PressMode press = PressMode.On, double end = 1, double bumps = 0.5)
        {
            var thumb = Fresh();
            var h = new SwingHands(v, SnowTriggers.Dig, on, press, seed: 1 + line * 7,
                ground: on == On.Moguls ? new MogulPlane(SwingHands.Slope, bumps, MogulShape.Default) : null);
            h.R.X = line * 1.7; h.R.Y = on == On.Moguls ? 1.1 * v - 10 : -20; h.R.Z = h.R.Pack.groundHeight(h.R.X, h.R.Y);
            h.Raw = true;
            double from = double.NaN, side = 1;
            bool lost = false;
            h.R.PressEnded += e => lost |= e.How != PressEnd.Clean;
            while (h.T < most + 3)
            {
                double k = v / Math.Max(1, Geom2D.Length(h.R.Vx, h.R.Vy));
                h.R.Vx *= k; h.R.Vy *= k;
                h.Press(h.T > 0.3 ? end : 0);
                bool pressing = h.R.Pressing;
                if (pressing && double.IsNaN(from) && (on != On.Moguls || h.R.Y < -15)) from = h.T;
                if (!double.IsNaN(from) && !pressing) lost = true;
                if (lost || h.R.Crashed > 0 || h.R.PressLock != 0 || h.T - from >= most) return (h.T - from, h);
                h.Y = pressing ? thumb.Push(h.R.PressBalance) : 0;
                if (h.R.Triggers.Turned / D * side > 40) side = -side;
                h.R2 = butter && pressing && side > 0 ? 0.6 : 0; h.L2 = butter && pressing && side < 0 ? 0.6 : 0;
                h.Step();
            }
            return (0, h);
        }
    }
}

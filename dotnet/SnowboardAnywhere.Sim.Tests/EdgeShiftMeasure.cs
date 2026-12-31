using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The numbers a change of edge is tuned by, beside `-edge off` (no limit on his weight) and Classic's, which rolls as the TS game does; run by name.</summary>
    [Explicit("prints tables")]
    public class EdgeShiftMeasure
    {
        internal static readonly double[] Speeds = { 5, 10, 15, 20, 25 };
        static readonly On[] Snows = { On.Groomer, On.Ice, On.Powder, On.Moguls };

        static readonly (string Name, SnowTriggers How, EdgeTune Tune)[] Laws =
        {
            ("Classic", SnowTriggers.Classic, EdgeTune.Off), ("off", SnowTriggers.Dig, EdgeTune.Off), ("now", SnowTriggers.Dig, EdgeTune.Real),
        };

        internal sealed class Change
        {
            /// <summary>from the stick's first move (s): his weight past the middle, the edge past flat, 90% of the way over, the turn reversed</summary>
            public double Weight = double.NaN, Flat = double.NaN, Edge = double.NaN, Board = double.NaN;
            /// <summary>1 m and 2 m off the line he was carving (s)</summary>
            public double OneMetre = double.NaN, TwoMetres = double.NaN;
            /// <summary>the edge he had, the fastest it rolled (deg/s), and the biggest change of that in a step</summary>
            public double From, Fastest, Kink;
            public bool Fell;
        }

        /// <summary>set on a full edge for `held` s (at `deg` of it, or as far as he can), then the stick thrown across in `sweep` s</summary>
        internal static Change Over(double v, SnowTriggers how, On on, double sweep, double held = 0.8, double full = 1, double from = 1,
            EdgeTune tune = null)
        {
            var h = new SwingHands(v, how, on) { Raw = true };
            var stay = new SwingHands(v, how, on) { Raw = true };
            h.R.EdgeTune = stay.R.EdgeTune = tune ?? EdgeTune.Real;
            stay.Ride(held, s => s.X = from * full);
            h.Ride(held, s => s.X = from * full);
            var r = h.R; var c = new Change { From = Math.Abs(r.Edge) / D };
            double e0 = r.Edge, last = r.Edge, was = 0, turn0 = Math.Sign(r.TurnRate), h0 = Math.Atan2(r.Vx, r.Vy), sx = Math.Cos(h0), sy = -Math.Sin(h0);
            h.T = stay.T = 0;
            h.Each = s => s.X = from * full * Math.Max(-1, 1 - 2 * (s.T + DT) / sweep);
            while (h.T < 1.6)
            {
                h.Step(); stay.Step();
                double rate = (r.Edge - last) / DT / D; last = r.Edge;
                c.Fastest = Math.Max(c.Fastest, Math.Abs(rate)); c.Kink = Math.Max(c.Kink, Math.Abs(rate - was)); was = rate;
                Mark(ref c.Weight, r.WeightAcross.At * from < 0); Mark(ref c.Flat, r.Edge * e0 < 0);
                Mark(ref c.Edge, r.Edge * -from > 0.9 * Math.Abs(e0)); Mark(ref c.Board, Math.Sign(r.TurnRate) == -turn0 && Math.Abs(r.TurnRate) > 0.1);
                double off = Math.Abs((r.X - stay.R.X) * sx + (r.Y - stay.R.Y) * sy);
                Mark(ref c.OneMetre, off > 1); Mark(ref c.TwoMetres, off > 2);
            }
            c.Fell = h.Falls.Count > 0;
            return c;
            void Mark(ref double at, bool now) { if (now && double.IsNaN(at)) at = h.T; }
        }

        static string Ms(double s) => double.IsNaN(s) ? "  -" : $"{s * 1000,3:F0}";

        /// <summary>the card's table: about 10 degrees, half and a full lay-over from side to side, with no limit and as it is</summary>
        [Test]
        public void Swings()
        {
            foreach (var (size, steer) in new[] { ("10 deg", 0.233), ("half", 0.442), ("full", 0.7613) })
                foreach (var on in Snows)
                    foreach (var v in new[] { 5.0, 15, 25 })
                    {
                        string row = $"{size,-6} {on,-8}{v,3} |";
                        foreach (var law in Laws.Skip(1))
                        {
                            var c = Over(v, law.How, on, DT, 0.8, steer, 1, law.Tune);
                            row += $" {law.Name,-3} {c.From,2:F0}' weight {Ms(c.Weight)} flat {Ms(c.Flat)} turn {Ms(c.Board)} edge {Ms(c.Edge)} 1m {Ms(c.OneMetre)} 2m {Ms(c.TwoMetres)}{(c.Fell ? " FELL" : "")} |";
                        }
                        TestContext.WriteLine(row);
                    }
        }

        /// <summary>what each knob does to a full lay-over and to a correction at 15 m/s on a groomer</summary>
        [Test]
        public void Knobs()
        {
            foreach (string knobs in new[] { "off", "push=60", "push=45", "push=36", "push=28", "", "push=20", "ankle=0.1", "ankle=0.4" })
            {
                var tune = EdgeTune.Parse(knobs, JumpMode.Real);
                Change full = Over(15, SnowTriggers.Dig, On.Groomer, DT, 0.8, 0.7613, 1, tune), small = Over(15, SnowTriggers.Dig, On.Groomer, DT, 0.8, 0.233, 1, tune);
                TestContext.WriteLine($"{tune,-20} | full: weight {Ms(full.Weight)} flat {Ms(full.Flat)} turn {Ms(full.Board)} edge {Ms(full.Edge)} 1m {Ms(full.OneMetre)} | 10 deg: edge {Ms(small.Edge)} 1m {Ms(small.OneMetre)}");
            }
        }

        [Test]
        public void Changes()
        {
            foreach (var sweep in new[] { 1.0 / 60, 0.17, 0.6 })
                foreach (var on in Snows)
                    foreach (var v in Speeds)
                    {
                        string row = $"{sweep:F2}s {on,-8}{v,3} |";
                        foreach (var law in Laws)
                        {
                            var c = Over(v, law.How, on, sweep, 0.8, 0.7613, 1, law.Tune);
                            row += $" {law.Name,-7} {c.From,2:F0}' weight {Ms(c.Weight)} flat {Ms(c.Flat)} edge {Ms(c.Edge)} turn {Ms(c.Board)} 1m {Ms(c.OneMetre)} 2m {Ms(c.TwoMetres)} max {c.Fastest,3:F0} kink {c.Kink,3:F0}{(c.Fell ? " FELL" : "")} |";
                        }
                        TestContext.WriteLine(row);
                    }
        }

        /// <summary>small moves: from flat to a share of the stick, and a little more on the edge he has</summary>
        [Test]
        public void Corrections()
        {
            foreach (var v in new[] { 15.0 })
                foreach (var (a, b) in new[] { (0.0, 0.2), (0.0, 0.5), (0.0, 1.0), (0.2, -0.2), (0.5, 0.7), (0.7, 0.3), (0.4, 1.0) })
                {
                    string row = $"{v,3} {a,4} -> {b,4} |";
                    foreach (var law in Laws)
                    {
                        var h = new SwingHands(v, law.How) { Raw = true };
                        h.R.EdgeTune = law.Tune; h.Ride(0.8, s => s.X = a);
                        double e0 = h.R.Edge, t90 = double.NaN, end; h.T = 0; h.Each = s => s.X = b;
                        var es = new List<double>(); while (h.T < 0.8) { h.Step(); es.Add(h.R.Edge); }
                        end = es.Last(); int k = es.FindIndex(e => Math.Abs(e - e0) > 0.9 * Math.Abs(end - e0)); t90 = (k + 1) * DT;
                        row += $" {law.Name,-7} {e0 / D,4:F0} to {end / D,4:F0} in {Ms(t90)} |";
                    }
                    TestContext.WriteLine(row);
                }
        }

        /// <summary>
        /// A rider steering for gates set side to side, by eye: he looks `look` s ahead, sees and moves with a hand's delay.
        /// Mean miss (m), and the runs that missed one by more than 1.5 m or fell.
        /// </summary>
        internal static (double miss, int bad, int runs) Weave(double v, SnowTriggers how, On on, double gap, double width, double look, double late,
            EdgeTune tune)
        {
            double sum = 0; int n = 0, bad = 0, runs = 0;
                    for (int seed = 1; seed <= 3; seed++)
                    {
                        var h = new SwingHands(v, how, on, PressMode.On, seed, 12);
                        h.R.EdgeTune = tune;
                        double down = on == On.Moguls ? -1 : 1, worst = 0; int gate = 1; var seen = new Queue<double>();
                        double At(int k) => k == 0 ? 0 : (k % 2 == 0 ? -1 : 1) * width / 2;
                        h.Each = s =>
                        {
                            var r = s.R; double y = r.Y * down, x = r.X * down;
                            while (y > gate * gap) { double m = Math.Abs(x - At(gate)); sum += m; n++; worst = Math.Max(worst, m); gate++; }
                            // the line is a sine through the gates; he aims at it `look` s on
                            double ya = y + Math.Max(3, r.Speed * look), u = ya / gap;
                            double xa = width / 2 * Math.Sin(Math.PI * (u - 0.5) + Math.PI * 0) * (u > 0 ? 1 : 0);
                            xa = width / 2 * -Math.Cos(Math.PI * u);
                            double aim = Math.Atan2(xa - x, ya - y), off = wrap(aim - (Math.Atan2(r.Vx * down, r.Vy * down)));
                            seen.Enqueue(Math.Max(-1, Math.Min(1, 3.2 * off)));
                            s.X = seen.Count > late / DT ? seen.Dequeue() : 0;
                        };
                        while (gate <= 8 && h.T < 30 && h.Falls.Count == 0) h.Step();
                        runs++; if (h.Falls.Count > 0 || worst > 1.5) bad++;
                    }
            return (sum / Math.Max(1, n), bad, runs);
        }

        [Test]
        public void Weaves()
        {
            foreach (var on in Snows)
                foreach (var (v, gap, width) in new[] { (5.0, 7.0, 3.0), (8, 9, 4), (8, 7, 3), (12, 14, 5), (12, 11, 3), (18, 24, 7), (25, 38, 9) })
                {
                    string row = $"{on,-8}{v,3} gates {gap,2} m, {width} m wide |";
                    foreach (var law in Laws)
                    {
                        row += $" {law.Name,-7}";
                        foreach (var (look, late) in new[] { (0.45, 0.1), (0.6, 0.1), (0.8, 0.1), (0.6, 0.2), (0.8, 0.2) })
                            row += $" {Weave(v, law.How, on, gap, width, look, late, law.Tune).miss:F2}";
                        row += " |";
                    }
                    TestContext.WriteLine(row);
                }
        }

        /// <summary>linked turns, the thumb thrown across every `half` s: the catch's chance over 10 s of it, the falls, and how far he swings from side to side</summary>
        /// <summary>dodges in moguls at one speed after another, since where the bumps are decides a single one: the middle time and the slowest</summary>
        [Test]
        public void Bumps()
        {
            foreach (var law in Laws)
                foreach (var (lo, hi) in new[] { (5.0, 10.0), (10.0, 15.0) })
                {
                    var one = new List<double>(); var two = new List<double>(); int fell = 0;
                    for (double v = lo; v < hi; v += 0.25)
                        foreach (var side in new[] { 1, -1 })
                        {
                            var c = Over(v, law.How, On.Moguls, DT, 0.8, 0.7613, side, law.Tune);
                            one.Add(double.IsNaN(c.OneMetre) ? 9 : c.OneMetre); two.Add(double.IsNaN(c.TwoMetres) ? 9 : c.TwoMetres); if (c.Fell) fell++;
                        }
                    one.Sort(); two.Sort();
                    TestContext.WriteLine($"{law.Name,-7} {lo} to {hi} m/s | 1 m {Ms(one[one.Count / 2])}, worst {Ms(one[one.Count - 1])} | 2 m {Ms(two[two.Count / 2])}, worst {Ms(two[two.Count - 1])} | {fell}/{one.Count} fell");
                }
        }

        [Test]
        public void Linked()
        {
            foreach (var on in Snows)
                foreach (var half in new[] { 0.35, 0.5, 0.8, 1.2 })
                {
                    string row = $"{on,-8} every {half:F2} s |";
                    foreach (var law in Laws)
                    {
                        double risk = 0, lost = 0; int falls = 0, runs = 0;
                        foreach (var v in Speeds)
                            for (int seed = 1; seed <= 6; seed++)
                            {
                                var h = new SwingHands(v, law.How, on, PressMode.On, seed, 12);
                                h.R.EdgeTune = law.Tune;
                                h.Ride(6, s => { s.X = (int)((s.T + half / 2) / half) % 2 == 0 ? 1 : -1; risk += s.R.CatchRisk * DT; });
                                runs++; if (h.Falls.Count > 0) falls++; lost += h.R.Speed;
                            }
                        row += $" {law.Name,-7} catches due {risk / runs:F3} a run, {falls}/{runs} fell, ends at {lost / runs:F1} m/s |";
                    }
                    TestContext.WriteLine(row);
                }
        }

        /// <summary>the edge step by step through a full change at 15 m/s</summary>
        [Test]
        public void Track()
        {
            foreach (var law in Laws)
            {
                var h = new SwingHands(15, law.How) { Raw = true };
                h.R.EdgeTune = law.Tune; h.Ride(0.8, s => s.X = 1);
                h.T = 0; h.Each = s => s.X = -1;
                for (int i = 0; i < 12; i++)
                {
                    TestContext.WriteLine($"{law.Name,-7} {h.T * 1000,4:F0} ms weight {h.R.WeightAcross.At,5:F2} edge {h.R.Edge / D,4:F0} turn {h.R.TurnRate,5:F2}");
                    for (int k = 0; k < 4; k++) h.Step();
                }
            }
        }
    }
}

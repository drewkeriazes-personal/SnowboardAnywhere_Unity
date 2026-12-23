using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Where the swing could feel apart from the rider, printed: the finger to the board, the chest to the board, and the hand-overs.</summary>
    [Explicit("prints tables")]
    public class SwingFeel
    {
        static readonly SnowTriggers[] Both = { SnowTriggers.Swing, SnowTriggers.Dig };

        /// <summary>the board as RiderView draws it, `BoardLag` behind, and the chest as its twist holds it down the hill, at `rate` per s</summary>
        static (double lag10, double lag90, double over) Finger(SnowTriggers how, double travel, double lag, double rate)
        {
            double drawn = 0, twist = 0, chest = 0, most = 0, t10 = double.NaN, t90 = double.NaN;
            var ends = new SwingHands(15, how).Ride(1, s => s.R2 = travel);
            double end = ends.Off;
            new SwingHands(15, how).Ride(1, s =>
            {
                s.R2 = travel;
                if (s.T == 0) return;
                double off = s.Off;
                if (double.IsNaN(t10) && off > 0.1 * end) t10 = s.T;
                if (double.IsNaN(t90) && off > 0.9 * end) t90 = s.T;
                drawn += (off - drawn) * (1 - Math.Exp(-DT / lag));
                twist += (Math.Min(off * 0.7, 60) - twist) * (1 - Math.Exp(-DT * rate));
                chest = drawn - twist; most = Math.Max(most, chest);
            });
            return (t10 * 1000, t90 * 1000, most - chest);
        }

        [Test]
        public void FingerBoardAndChest()
        {
            foreach (var how in Both)
                foreach (double travel in new[] { 0.35, 0.5, 0.72, 1 })
                {
                    var a = Finger(how, travel, 0.08, 6);
                    var b = Finger(how, travel, 0.04, 14);
                    TestContext.WriteLine($"{how,-6}{travel,-5} | board 10% at {f(a.lag10, 0)} ms, 90% at {f(a.lag90, 0)} ms | chest dragged round and back {f(a.over, 0)}' (twist 6/s), {f(b.over, 0)}' (14/s, lag 0.04)");
                }
        }

        /// <summary>the biggest change of turn rate and of braking from one frame to the next, as a swing begins in a carve and is let go</summary>
        [Test]
        public void HandOvers()
        {
            foreach (var how in Both)
                foreach (double v in new[] { 10.0, 20 })
                    foreach (double steer in new[] { 0.6, 1 })
                        foreach (double side in new[] { 1, -1 })
                        {
                            var rate = new List<(double t, double w, double a)>();
                            double way = 0, speed = v;
                            var h = new SwingHands(v, how).Ride(3, s =>
                            {
                                s.X = s.T < 0.9 || side > 0 || s.T > 1.7 ? steer : 0;
                                s.R2 = side > 0 && s.T > 1 && s.T < 1.6 ? 0.6 : 0; s.L2 = side < 0 && s.T > 1 && s.T < 1.6 ? 0.6 : 0;
                                rate.Add((s.T, angle((s.Turned - way) * D) / DT, (speed - s.R.Speed) / DT)); way = s.Turned; speed = s.R.Speed;
                            });
                            string At(double from, double to) => string.Join(" ", rate.Where((r, i) => r.t >= from && r.t < to && i % 6 == 0).Select(r => f(r.w, 0)));
                            double Jump(double from, double to) => rate.Zip(rate.Skip(1), (p, q) => (p, q)).Where(x => x.p.t >= from && x.p.t < to).Max(x => Math.Abs(x.q.w - x.p.w));
                            TestContext.WriteLine($"{how,-6}{v,3} steer {steer} {(side > 0 ? "into" : "against"),-7} | turning deg/s each 0.1 s: carve {At(0.8, 1)} | swing {At(1, 1.6)} | let go {At(1.6, 2.4)} | biggest jump {f(Jump(1, 1.6), 0)}, {f(Jump(1.6, 2.4), 0)}");
                        }
        }

        /// <summary>the braking held at each depth: is there a step where the dig starts?</summary>
        [Test]
        public void ByDepth()
        {
            foreach (var how in Both)
                TestContext.WriteLine($"{how,-6} | " + string.Join("  ", Enumerable.Range(1, 20).Select(k => k / 20.0).Select(t =>
                {
                    var h = new SwingHands(20, how).Ride(0.6, s => s.R2 = t);
                    double v = h.R.Speed; h.Ride(0.1);
                    return $"{t}:{f((v - h.R.Speed) / 0.1, 1)}";
                })));
        }

        /// <summary>a trigger thrown to the end, held `hold` s from the first touch and let go: the speed it costs, and a stop from 15 m/s</summary>
        [Test]
        public void Careless()
        {
            foreach (var how in Both)
                foreach (double v in new[] { 8.0, 15, 25 })
                {
                    double coast = new SwingHands(v, how).Ride(1.2).R.Speed;
                    TestContext.WriteLine($"{how,-6}{v,3} | " + string.Join(" | ", new[] { 0.15, 0.3, 0.5 }.Select(hold =>
                    {
                        double most = 0, was = v;
                        var h = new SwingHands(v, how).Ride(1.2, s =>
                        {
                            s.R2 = s.T < hold ? 1 : 0; most = Math.Max(most, (was - s.R.Speed) / DT); was = s.R.Speed;
                        });
                        return $"{hold} s: lost {f(coast - h.R.Speed, 1)}, hardest {f(most, 1)}";
                    })));
                }
            foreach (var how in Both)
                foreach (bool eased in new[] { false, true })
                {
                    var h = new SwingHands(15, how) { Raw = eased }; double y = h.R.Y;
                    while (h.R.Speed > 0.5 && h.T < 5) { h.R2 = eased ? Math.Min(1, h.T / 0.4) : 1; h.Step(); }
                    TestContext.WriteLine($"stop from 15, {how,-6}{(eased ? "squeezed in 0.4 s" : "slammed"),-18} | {f(h.T)} s, {f(h.R.Y - y, 1)} m");
                }
        }

        /// <summary>R1 or L1 pressed: when the lean is 10, 50 and 90% there, and how soon a butter begun with both turns 90 and 180</summary>
        [Test]
        public void Pressing()
        {
            foreach (double end in new[] { 1.0, -1 })
            {
                var at = new double[3];
                new SwingHands(8, SnowTriggers.Dig).Ride(1.5, s =>
                {
                    s.Now.PressNose = end > 0 ? 1 : 0; s.Now.PressTail = end < 0 ? 1 : 0;
                    for (int k = 0; k < 3; k++) if (at[k] == 0 && Math.Abs(s.R.Lean) >= new[] { 0.1, 0.5, 0.9 }[k]) at[k] = s.T;
                });
                double q = 0, h = 0, brake = 0;
                new SwingHands(8, SnowTriggers.Dig).Ride(2.5, s =>
                {
                    s.Now.PressNose = end > 0 ? 1 : 0; s.Now.PressTail = end < 0 ? 1 : 0; s.R2 = 1;
                    double t = Math.Abs(s.R.Triggers.Turned) / D;
                    if (q == 0 && t > 90) q = s.T; if (h == 0 && t > 178) h = s.T;
                    if (q == 0) brake = Math.Max(brake, s.R.BrakeAmt);
                });
                TestContext.WriteLine($"{(end > 0 ? "nose" : "tail")} | 10% {f(at[0] * 1000, 0)} ms, 50% {f(at[1] * 1000, 0)} ms, 90% {f(at[2] * 1000, 0)} ms | with a trigger at once: 90' at {f(q)} s, 180' at {f(h)} s, brake first {f(brake)}");
            }
        }

        /// <summary>a full squeeze: when the sim's board and the drawn one are 10, 50 and 90% across</summary>
        [Test]
        public void Drawn()
        {
            foreach (var (name, lag, second) in new[] { ("two smoothings", 0.08, 30.0), ("held", 0.02, 0) })
            {
                double yaw = 0, drawn = 0; var sim = new double[3]; var seen = new double[3];
                new SwingHands(15, SnowTriggers.Dig).Ride(1, s =>
                {
                    s.R2 = 1; double off = Math.Abs(s.Off);
                    yaw += (off - yaw) * (1 - Math.Exp(-DT / lag)); drawn = second > 0 ? drawn + (yaw - drawn) * (1 - Math.Exp(-DT * second)) : yaw;
                    for (int k = 0; k < 3; k++)
                    {
                        double to = new[] { 9.0, 45, 81 }[k];
                        if (sim[k] == 0 && off >= to) sim[k] = s.T; if (seen[k] == 0 && drawn >= to) seen[k] = s.T;
                    }
                });
                TestContext.WriteLine($"{name} | sim {string.Join(" / ", sim.Select(t => f(t * 1000, 0)))} ms, drawn {string.Join(" / ", seen.Select(t => f(t * 1000, 0)))} ms at 10 / 50 / 90%");
            }
        }

        /// <summary>the finger thrown to 80% and held: when the board is half and nine tenths across; and what each depth past it does, held</summary>
        [Test]
        public void Top()
        {
            foreach (var how in Both)
            {
                double t50 = 0, t90 = 0; double end = new SwingHands(15, how).Ride(1.5, s => s.R2 = 0.8).Off;
                new SwingHands(15, how).Ride(1.5, s =>
                {
                    s.R2 = 0.8;
                    if (t50 == 0 && s.Off > 0.5 * end) t50 = s.T; if (t90 == 0 && s.Off > 0.9 * end) t90 = s.T;
                });
                TestContext.WriteLine($"{how,-6} | 80% pull: half across {f(t50 * 1000, 0)} ms, nine tenths {f(t90 * 1000, 0)} ms, {f(end, 0)}' | "
                    + string.Join("  ", new[] { 0.7, 0.75, 0.8, 0.85, 0.9, 0.95, 1 }.Select(t =>
                {
                    var h = new SwingHands(20, how).Ride(0.8, s => s.R2 = s.T < 0.4 ? 0.8 : t);
                    double v = h.R.Speed, off = h.Off; h.Ride(0.1);
                    double lost = 20 - new SwingHands(20, how).Ride(1, s => s.R2 = t).R.Speed;
                    return $"{t}: {f((v - h.R.Speed) / 0.1, 1)} m/s2 {f(off, 0)}' (1 s: {f(lost, 1)})";
                })));
            }
        }

        /// <summary>held at the top and pulsed between 80 and 100%: how far the braking swings, how far behind the finger, and what the board does</summary>
        [Test]
        public void Pulses()
        {
            foreach (var how in Both)
                foreach (double hz in new[] { 1.0, 2, 3 })
                {
                    var brake = new List<double>(); var finger = new List<double>(); var yaw = new List<double>(); double was = 0;
                    new SwingHands(28, how).Ride(2.2, s =>
                    {
                        if (s.T > 0.8) { brake.Add((was - s.R.Speed) / DT); yaw.Add(s.Off); finger.Add(s.Now.AcrossRight); }
                        was = s.R.Speed;
                        s.R2 = s.T < 0.7 ? 0.8 : 0.9 - 0.1 * Math.Cos(2 * Math.PI * hz * (s.T - 0.7));
                    });
                    double fit = double.NegativeInfinity; int lag = 0; double bm = brake.Average(), fm = finger.Average();
                    for (int k = 0; k < 40; k++)
                    {
                        double c = 0;
                        for (int i = 40; i < brake.Count; i++) c += (brake[i] - bm) * (finger[i - k] - fm);
                        if (c > fit) { fit = c; lag = k; }
                    }
                    TestContext.WriteLine($"{how,-6} {hz} Hz | braking {f(brake.Min(), 1)} to {f(brake.Max(), 1)} m/s2, {f(lag * DT * 1000, 0)} ms behind, board {f(yaw.Min(), 1)} to {f(yaw.Max(), 1)}'");
                }
        }

        /// <summary>a full-stick carve of a second, then a trigger against it for another: his speed then (m/s) by the pull, 0 the carve alone</summary>
        [Test]
        public void Against()
        {
            foreach (var how in Both)
                foreach (double side in new[] { -1.0, 1 }) foreach (double v in new[] { 10.0, 15, 20, 25 })
                    TestContext.WriteLine($"{how,-6}{(side < 0 ? "against" : "into")} {v,3} | " + string.Join("  ", new[] { 0, 0.3, 0.5, 0.65, 0.8, 0.9, 1 }.Select(pull =>
                    {
                        var h = new SwingHands(v, how).Ride(2, s => { s.X = 1; double p = s.T > 1 ? pull : 0; s.L2 = side < 0 ? p : 0; s.R2 = side > 0 ? p : 0; });
                        return $"{pull}: {f(h.R.Speed, 1)}{(h.Falls.Count > 0 ? " falls" : "")}, turned {f(h.Turned, 0)}'";
                    })));
        }

        /// <summary>stick and trigger together for a second and a half: how far his line went the stick's way (degrees), the speed left, the board's angle, falls</summary>
        [Test]
        public void Together()
        {
            foreach (var on in new[] { On.Groomer, On.Ice, On.Powder })
                foreach (double v in new[] { 5.0, 10, 15, 25 })
                    foreach (double steer in new[] { 0.5, 1 })
                    {
                        string One(double pull, double side)
                        {
                            var h = new SwingHands(v, SnowTriggers.Dig, on).Ride(1.5, s =>
                            {
                                s.X = s.T > 0.2 ? steer : 0; s.R2 = s.T > 0.5 && side > 0 ? pull : 0; s.L2 = s.T > 0.5 && side < 0 ? pull : 0;
                            });
                            return h.Falls.Count > 0 ? "FELL " + h.Falls[0] : $"{f(h.Turned, 0)}' {f(h.R.Speed, 0)}m/s {f(h.Off, 0)}'";
                        }
                        TestContext.WriteLine($"{on,-8}{v,3} stick {steer,-4}| alone {One(0, 1),-15} | same .5 {One(0.5, 1),-15} .8 {One(0.8, 1),-15} 1 {One(1, 1),-15}"
                            + $" | opposite .5 {One(0.5, -1),-15} .8 {One(0.8, -1),-15} 1 {One(1, -1),-15}");
                    }
        }
    }
}

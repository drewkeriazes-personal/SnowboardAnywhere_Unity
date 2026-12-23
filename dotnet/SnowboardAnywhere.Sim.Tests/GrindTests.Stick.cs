using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// What leaning on the stick does to the balance, in Realistic: on a rail the steer, in a press or a butter the stick's
    /// fore-aft. It throws him off if he holds it, and a tap or half a stick leaves time to catch it.
    /// </summary>
    public partial class GrindTests
    {
        /// <summary>
        /// from balanced on a long flat rail at 6 m/s, `stick` held to the right for `held` s: how long till he tips off (NaN: he
        /// does not in 6 s), and the balance after 0.1, 0.25 and 0.5 s
        /// </summary>
        static (double off, double at1, double at25, double at5) StickPull(double stick, double held = 9, double turn = 0, double end = 0,
            double from = 0, double drift = 1)
        {
            var run = Drop(FlatRail(80), 2, 0, turn: turn, set: r => { r.PressDir = 0; r.Lean = r.LeanTarget = end; });
            var g = run.R.Rail;
            var steer = Save();
            Ride(run, 0.6, r => { var i = steer(r); i.Lean = end; i.PressButton = end; return i; });
            Assert.That(run.R.Grinding, "still on");
            g.Balance = from; g.Corr = 0; g.DriftSign = drift; g.Time = 0.6;
            var inp = new Input { Lean = end, PressButton = end };
            double t = 0, a = 0, b = 0, c = 0;
            Ride(run, 6, r => { inp.Steer = t < held ? stick : 0; return inp; }, r =>
            {
                t += DT;
                if (!r.Grinding) return true;
                if (t <= 0.1) a = g.Balance;
                if (t <= 0.25) b = g.Balance;
                if (t <= 0.5) c = g.Balance;
                return false;
            });
            return (run.R.Grinding ? double.NaN : t, a, b, c);
        }

        [Test, Explicit]
        public void StickNumbers()
        {
            foreach (var (name, turn, end) in new[] { ("50-50", 0, 0), ("boardslide", 85, 0), ("nose press", 0, 1), ("tailslide", 85, -1) })
                foreach (double stick in new[] { 0, 0.25, 0.5, 1, -1 })
                {
                    var p = StickPull(stick, turn: turn, end: end);
                    TestContext.WriteLine($"{name} stick {stick}: off {p.off:0.00} s; at .1 {p.at1:0.00} .25 {p.at25:0.00} .5 {p.at5:0.00}");
                }
            foreach (double tap in new[] { 0.1, 0.2, 0.3, 0.5 }) TestContext.WriteLine($"tap {tap}: off {StickPull(1, tap).off:0.00}");
            foreach (double b in new[] { 0.5, 0.7, 0.8, 0.9, 0.95 })
                TestContext.WriteLine($"from {b} full against: off {StickPull(-1, from: b, held: 0.6).off:0.00} .25 {StickPull(-1, from: b).at25:0.00} .5 {StickPull(-1, from: b).at5:0.00}; no hand off {StickPull(0, from: b).off:0.00}");
            foreach (double end in new[] { 1.0, -1 })
                foreach (double y in new[] { 0, 0.5, 1, -1 })
                    foreach (bool butter in new[] { false, true })
                    {
                        var h = new SwingHands(8, SnowTriggers.Dig, slope: 8);
                        h.Press(end); h.Y = 0;
                        while (!h.R.Pressing && h.T < 2) h.Step();
                        double from = h.T; h.Y = y; h.R2 = butter ? 0.6 : 0;
                        double[] at = new double[3];
                        string how = "still on";
                        double left = 0;
                        while (h.T < from + 6)
                        {
                            h.Step(); double s = h.T - from;
                            if (!h.R.Pressing) { how = h.R.Crashed > 0 ? "slam" : "flat"; left = s; break; }
                            if (s <= 0.1) at[0] = h.R.PressBalance;
                            if (s <= 0.25) at[1] = h.R.PressBalance;
                            if (s <= 0.5) at[2] = h.R.PressBalance;
                        }
                        TestContext.WriteLine($"{(butter ? "butter" : "press")} end {end} stickY {y}: {how} {left:0.00} s; {at[0]:0.00} {at[1]:0.00} {at[2]:0.00}");
                    }
        }
    }
}

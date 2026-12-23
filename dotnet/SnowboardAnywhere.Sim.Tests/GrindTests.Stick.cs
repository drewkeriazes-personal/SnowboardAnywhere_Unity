using System;
using System.Linq;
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
        /// <summary>balanced on a long flat rail with nothing else tipping him, the stick as given each step: his weight and the balance</summary>
        static (double at, double weight, double balance)[] Leant(Func<double, double> stick, double from = 0, double secs = 0.6, JumpMode mode = JumpMode.Real)
        {
            var run = Drop(FlatRail(80), 2, 0, mode: mode);
            Ride(run, 0.6, Save());
            var g = run.R.Rail;
            g.Balance = from; g.Corr = run.R.LeanRate = 0;
            var o = new System.Collections.Generic.List<(double, double, double)>();
            double t = 0;
            Ride(run, secs, r => { g.DriftSign = 0; return new Input { Steer = stick(t) }; }, r =>
            {
                t += DT;
                if (r.Grinding) o.Add((t, g.Corr, g.Balance));
                return !r.Grinding;
            });
            return o.ToArray();
        }

        [Test]
        public void TheStickMovesHisWeightAndHisWeightTheBalance()
        {
            var r = Leant(_ => 1);
            TestContext.WriteLine($"each to a tenth: {1000 * r.First(s => s.weight > 0.1).at:0}, {1000 * r.First(s => s.balance > 0.1).at:0} ms");
            double weight = r.First(s => s.weight > 0.5).at, balance = r.First(s => s.balance > 0.1).at;
            var was = Leant(_ => 1, mode: JumpMode.Arcade);
            TestContext.WriteLine($"Arcade: {1000 * was.First(s => s.weight > 0.5).at:0} ms, {1000 * was.First(s => s.balance > 0.1).at:0} ms");
            TestContext.WriteLine($"stick to half his weight {1000 * weight:0} ms, to a tenth of the balance {1000 * balance:0} ms");
            Assert.That(weight, Is.InRange(0.05, 0.1), "a body, but a quick one");
            Assert.That(balance - r.First(s => s.weight > 0.1).at, Is.InRange(0.02, 0.08), "the balance after it, and no later than he can tell");
        }

        [Test]
        public void AFlickShiftsHimAndComesBack()
        {
            var r = Leant(t => t < 0.08 ? 1 : 0, secs: 0.35);
            double most = r.Max(s => s.balance), end = r[r.Length - 1].balance;
            TestContext.WriteLine($"a flick of 80 ms: {most:0.000} at {1000 * r.First(s => s.balance == most).at:0} ms, then {end:0.000}");
            Assert.That(most, Is.GreaterThan(0.08), "seen");
            Assert.That(end, Is.LessThan(0.85 * most), "his weight home again gives some of it back");
            Assert.That(Math.Abs(r[r.Length - 1].weight), Is.LessThan(0.02));
        }

        [Test]
        public void AHeldLeanPullsHarderTheFurtherOver()
        {
            double Rate(double stick) { var r = Leant(_ => stick, secs: 0.3); return (r[r.Length - 1].balance - r[r.Length - 13].balance) / (12 * DT); }
            Assert.That(Rate(1), Is.GreaterThan(2.4 * Rate(0.5)));
            var on = Leant(_ => 0.5, secs: 0.9);
            Assert.That(on[on.Length - 1].balance - on[on.Length - 25].balance, Is.GreaterThan(1.2 * (on[47].balance - on[23].balance)), "and keeps on");
        }

        [Test]
        public void PushedBackLateHeIsSaved() =>
            Assert.That(Leant(_ => -1, from: 0.85).Last().balance, Is.LessThan(0.6));

        [Test]
        public void ArcadesStickIsAsItWas()
        {
            double w = 0;
            foreach (var s in Leant(_ => 1, mode: JumpMode.Arcade).Take(20)) Assert.That(s.weight, Is.EqualTo(w += (1 - w) * DT / 0.15).Within(1e-9));
        }

        /// <summary>
        /// the share of ten landings, off by up to 0.15 m and 0.4 m/s across, that `thumb` rides to the end of a jib, `turn` degrees across
        /// it and `end` pressed
        /// </summary>
        static double Finishes(Balancer thumb, JibShape j, double turn, double end, double v = 8)
        {
            int made = 0;
            for (int i = 0; i < 10; i++)
            {
                var t = thumb.Fresh();
                var run = Drop(j, 0.5, 0.15 * Math.Sin(i * 2.4), v: v, across: 0.4 * Math.Cos(i * 1.7), turn: turn,
                    set: r => { r.Lean = end; r.Rng.seed(i + 1); });
                var inp = new Input { Lean = end, PressButton = end };
                Ride(run, 8, r => { inp.Steer = t.Push(r.Rail.Balance); return inp; }, _ => run.Ends.Count > 0);
                if (run.Ends.Count > 0 && run.Ends[0].How == GrindExit.End) made++;
            }
            return made / 10.0;
        }

        static readonly (string name, double turn, double end)[] OnIt = { ("50-50", 0, 0), ("boardslide", 85, 0), ("noseslide", 85, 1), ("nose press", 0, 1) };
        static readonly (string name, Func<double, JibShape> of)[] Park =
        {
            ("wide box", l => Sized(JibType.Box, 1.2, length: l)), ("box", l => Sized(JibType.Box, 0, length: l)),
            ("flat bar", l => Sized(JibType.Rail, 0, RailTop.FlatBar, length: l)), ("tube", l => Sized(JibType.Rail, 0, RailTop.Tube, length: l)),
            ("kinked rail", l => Sized(JibType.Rail, 0, profile: JibProfile.DownFlatDown, length: l)),
            ("rainbow", l => Sized(JibType.Rail, 0, profile: JibProfile.Rainbow, length: l)),
        };

        static readonly (string name, Tests.On on, double bumps)[] Snows =
        {
            ("groomer", Tests.On.Groomer, 0), ("powder", Tests.On.Powder, 0), ("ice", Tests.On.Ice, 0),
            ("small bumps", Tests.On.Moguls, 0.15), ("moguls", Tests.On.Moguls, 0.5),
        };

        [Test]
        public void AnExpertFinishesEveryJibThePacksHave([ValueSource(nameof(JibNames))] string jib)
        {
            var of = Park.First(p => p.name == jib).of;
            foreach (var (name, turn, end) in OnIt)
                foreach (double l in new[] { 6.0, 10, 15 })
                    Assert.That(Finishes(Balancer.Expert, of(l), turn, end), Is.GreaterThanOrEqualTo(0.9), $"{name} on {l} m");
        }

        static string[] JibNames => Park.Select(p => p.name).ToArray();

        [Test]
        public void TheTrickAndTheSteelMakeAGrindHarder()
        {
            double Hard(JibShape j, double turn, double end, double v = 8)
            {
                var run = Drop(j, 0.5, 0, v: v, turn: turn, set: r => r.Lean = end);
                var steer = Save();
                Ride(run, 0.8, r => { var i = steer(r); i.Lean = i.PressButton = end; return i; });
                return run.R.Grinding ? run.R.Difficulty : double.NaN;
            }
            JibShape Rail(RailTop top = RailTop.Round) => Sized(JibType.Rail, 0, top, length: 30);
            var wide = Sized(JibType.Box, 1.2, length: 30);
            Assert.That(Hard(wide, 0, 0), Is.LessThan(1.1), "a 50-50 on a wide box is as easy as it was");
            Assert.That(Hard(Rail(), 0, 0), Is.GreaterThan(1.2 * Hard(wide, 0, 0)));
            Assert.That(Hard(Rail(), 85, 0), Is.GreaterThan(1.15 * Hard(Rail(), 0, 0)), "a boardslide");
            Assert.That(Hard(Rail(), 85, 1), Is.GreaterThan(1.15 * Hard(Rail(), 85, 0)), "a noseslide");
            Assert.That(Hard(Rail(), 0, 0, 14), Is.GreaterThan(1.15 * Hard(Rail(), 0, 0, 6)), "speed");
            Assert.That(Hard(Rail(), 85, 1, 14), Is.LessThanOrEqualTo(BalanceTask.Most));
        }

        /// <summary>the tables the difficulty was tuned on: seconds held, and percent of landings ridden off the end of 6, 10 and 15 m</summary>
        [Test, Explicit]
        public void HoldNumbers()
        {
            foreach (bool butter in new[] { false, true })
                foreach (var (name, on, bumps) in Snows)
                    foreach (double v in new[] { 5.0, 10, 15, 22 })
                        TestContext.Out.WriteLine($"| {(butter ? "butter" : "press")} | {name} | {v} | "
                            + string.Join(" | ", Balancer.All.Select(t => f(t.Holds(v, on, butter, bumps: bumps), 1))) + " |");
            foreach (var (jib, of) in Park)
                foreach (var (name, turn, end) in OnIt)
                    TestContext.Out.WriteLine($"| {jib} | {name} | " + string.Join(" | ", new[] { 6.0, 10, 15 }.Select(l =>
                        string.Join(" / ", Balancer.All.Select(t => f(100 * Finishes(t, of(l), turn, end), 0))))) + " |");
        }
    }
}

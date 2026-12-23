using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The board held by the steel in Realistic: it starts round at once and stops dead, a finger that wavers moves it
    /// nowhere, and across the jib it costs speed, but never the ride to the end.
    /// </summary>
    public partial class GrindTests
    {
        static double Turned(Rider r) => Math.Abs(angle(r.BoardYaw - r.TravelYaw));

        /// <summary>the board's angle after each step of `seconds` with the trigger as deep as `depth` says (s since the start)</summary>
        static List<double> Turning(Run run, double seconds, Func<double, double> depth)
        {
            var all = new List<double>();
            double t = 0;
            Ride(run, seconds, _ => Across(new Input(), 1, depth(t += DT)), r => { all.Add(Turned(r)); return false; });
            Assert.That(run.R.Grinding, "still on it");
            return all;
        }

        static Run OnALongRail(double v = 12, double length = 40) => Drop(FlatRail(length), 1, 0, v: v, press: PressMode.Off);

        [Test]
        public void TheBoardStartsAtOnceAndStopsDead([Values] bool back)
        {
            var run = OnALongRail();
            if (back) Turning(run, 0.5, _ => 1);
            double from = Turned(run.R);
            var gone = Turning(run, 0.5, _ => back ? 0 : 1).Select(a => Math.Abs(a - from)).ToList();
            double When(double deg) => (gone.FindIndex(a => a >= deg) + 1) * DT;
            TestContext.Out.WriteLine($"10% {When(9):F3} s, 50% {When(45):F3} s, 90% {When(81):F3} s, all of it {When(89.99):F3} s");
            Assert.That(When(9), Is.LessThan(0.03), "it answers the trigger");
            Assert.That(When(45), Is.LessThan(0.1), "quicker off the mark than it arrives");
            Assert.That(When(89.99), Is.InRange(0.17, 0.23), "about as long as it always took");
            int last = gone.FindIndex(a => a >= 89.99);
            Assert.That((gone[last - 1] - gone[last - 2]) / DT, Is.GreaterThan(250), "deg/s in the last whole step: no soft arrival");
        }

        /// <summary>
        /// the same finger on a rail and on the snow: when the board is 10, 50 and 90% of the way it goes and there, how fast it is
        /// still turning as it gets there, and the same let go. The snow's extra 0.08 s is a lone trigger waiting for the other
        /// </summary>
        [Test, Explicit("a table to read after a change to how fast the board comes round")]
        public void TheSamePullOnARailAndOnSnow()
        {
            var pulls = new (string Name, double Top, double Rate)[] { ("slow, 1 s to the end", 1, 1), ("half", 0.65, 12), ("quick to 80%", 0.8, 12), ("full", 1, 12) };
            foreach (var (name, top, rate) in pulls)
                foreach (double v in new[] { 5.0, 10, 15, 25 })
                {
                    double Travel(double t) => t < 1.5 ? Math.Min(top, rate * t) : Math.Max(0, top - rate * (t - 1.5));
                    var rail = Turning(OnALongRail(v, 90), 3, t => Math.Max(0, (Travel(t) - TriggerDead) / (1 - TriggerDead)));
                    TestContext.Out.WriteLine($"{name} {v} m/s | rail  {Shape(rail, 0)} | back {Shape(rail, 180)}");
                    foreach (var how in new[] { SnowTriggers.Swing, SnowTriggers.Dig })
                    {
                        var snow = new List<double>();
                        var h = new SwingHands(v, how) { Raw = true };
                        h.Ride(3, s => { s.R2 = Travel(s.T + DT); if (s.T > DT / 2) snow.Add(Math.Abs(s.Off)); });
                        snow.Add(Math.Abs(h.Off));
                        TestContext.Out.WriteLine($"{name} {v} m/s | {how,-5} {Shape(snow, 0)} | back {Shape(snow, 180)}");
                    }
                }
        }

        static string Shape(List<double> off, int from)
        {
            var part = off.Skip(from).Take(180).ToList();
            double a = from == 0 ? 0 : part[0], b = part.Last(), all = Math.Abs(b - a);
            if (all < 1) return "still";
            int At(double k) => part.FindIndex(o => Math.Abs(o - a) >= k * all - 0.02);
            int end = At(1);
            double last = end > 1 ? Math.Abs(part[end - 1] - part[end - 2]) / DT : 0;
            return $"{b,3:F0}' at {string.Join(" / ", new[] { 0.1, 0.5, 0.9, 1 }.Select(k => $"{(At(k) + 1) * DT * 1000:F0}"))} ms, arrives at {last:F0} deg/s";
        }

        /// <summary>a finger resting `rest` deep and moving 0.028 either way, 0.02 of the trigger's travel</summary>
        [Test]
        public void AFingerThatWaversMovesNothing([Values(0.15, 0.3, 0.45, 0.6, 0.9)] double rest)
        {
            var held = Turning(OnALongRail(), 1.5, t => rest + (t > 0.4 ? 0.028 * Math.Sin(19 * t) : 0)).Skip(90).ToList();
            Assert.That(held.Max() - held.Min(), Is.LessThan(0.01), $"about {held[0]:F0} deg");
        }

        [Test]
        public void TheBoardStaysSquareUntilTheFingerMeansToLetUp()
        {
            var run = OnALongRail();
            Turning(run, 0.4, _ => 1);
            Assert.That(Turning(run, 0.3, _ => 0.48).Last(), Is.EqualTo(90).Within(0.01), "part way up it holds");
            Assert.That(Turning(run, 0.3, _ => 0.3).Last(), Is.EqualTo(54).Within(0.5), "further up it comes round with the finger");
            Assert.That(Turning(run, 0.3, _ => 0.02).Last(), Is.EqualTo(0).Within(0.01), "and lies along the rail before the last of it");
        }

        [Test]
        public void SwungInTheAirItLandsSquareAndDoesNotCreep()
        {
            var after = new List<double>();
            Hopped(Jib(length: 14), Ask(1, from: 0), until: r => { if (r.Grinding) after.Add(Turned(r)); return r.Rail.Time > 0.4; });
            int square = after.FindIndex(a => a > 89.99);
            Assert.That(square, Is.InRange(0, 30));
            var steps = after.Zip(after.Skip(1), (a, b) => b - a).Take(square - 1);
            Assert.That(steps, Has.All.GreaterThan(250 * DT), "no slow last few degrees");
            Assert.That(after.Skip(square), Has.All.EqualTo(90).Within(0.01));
        }

        /// <summary>the speed he leaves the end with (NaN when he never gets there), the board along it or across</summary>
        static double Exit(JibShape j, double v, bool slide)
        {
            var run = Drop(j, 0.3, 0, v: v, press: PressMode.Off, over: 0.03);
            double speed = double.NaN;
            Ride(run, 20, _ => Across(new Input(), 1, slide ? 1 : 0), r => { if (r.Grinding) speed = r.Rail.Speed; return !r.Grinding; });
            return run.Ends.Count == 1 && run.Ends[0].How == GrindExit.End ? speed : double.NaN;
        }

        [Test]
        public void ASlideCostsSomeSpeed([Values(10.0, 12, 14)] double v, [Values] JibType type)
        {
            double lost = Exit(Jib(type, JibProfile.Flat, 10), v, false) - Exit(Jib(type, JibProfile.Flat, 10), v, true);
            Assert.That(lost, Is.InRange(0.4, 1.2), "m/s against a 50-50");
        }

        /// <summary>every shape 15 m long, the longest of any pack: a slide goes the distance at every speed a 50-50 does</summary>
        [Test]
        public void ASlideRidesOutWhereverAFiftyFiftyDoes([Values] JibType type, [ValueSource(nameof(Profiles))] JibProfile profile,
            [Values(6.0, 15)] double hill) => Assert.Multiple(() =>
        {
            int rode = 0;
            for (double v = 2; v < 14; v += 0.1)
            {
                var j = Jib(type, profile, 15, hill);
                if (double.IsNaN(Exit(j, v, false))) continue;
                rode++;
                Assert.That(Exit(j, v, true), Is.Not.NaN, $"{v:F1} m/s");
            }
            Assert.That(rode, Is.GreaterThan(10));
        });

        [Test]
        public void ArcadesSlideDoesNotScrape()
        {
            var run = Drop(FlatRail(20), 1, 0, v: 12, mode: JumpMode.Arcade, press: PressMode.Off, turn: 0,
                set: r => { r.Heading = r.BoardYaw = Math.PI / 2; });
            Assert.That((run.R.Rail.Style, run.R.BrakeAmt), Is.EqualTo((GrindStyle.Boardslide, 1.0)));
            Assert.That((Grind.Scrape(run.R), Grind.Squared(run.R), GrindTune.Arcade.Bite), Is.EqualTo((0.0, false, 0.0)));
        }
    }
}

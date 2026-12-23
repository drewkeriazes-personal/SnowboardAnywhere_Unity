using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// What the meter, the pad, the body and the sound are told of his balance: the red comes while it can still be saved, and only on
    /// an end that he then falls over.
    /// </summary>
    public sealed class TippingTests
    {
        public enum Act { Press, Rail, Slide }

        /// <summary>how long after the red he pushes back (s): a slow reaction to a needle</summary>
        const double Late = 0.25;
        const int Lines = 9;

        static SwingHands Set(Act act, double v, On on, int line, PressMode press, bool sw)
        {
            if (act == Act.Press)
            {
                var g = on == On.Moguls ? new MogulPlane(SwingHands.Slope, 0.15, MogulShape.Default) :
                    (IGround)new PlaneGround(SwingHands.Slope);
                var p = new SwingHands(v, SnowTriggers.Dig, on, press, line, ground: g);
                p.R.X = line * 1.7; p.R.Y = on == On.Moguls ? 0 : -line * 3.1; p.R.Z = g.groundHeight(p.R.X, p.R.Y); p.R.Switch = sw;
                return p;
            }
            const double y = 12;
            var ground = ParkPlane.Falling(SwingHands.Slope);
            var h = new SwingHands(v, SnowTriggers.Dig, on, press, line, ground: ground);
            var jib = JibShape.Build(JibType.Rail, JibProfile.Down, 95, 0, y, 0, SwingHands.Slope, -Math.Tan(SwingHands.Slope * D) * y);
            ground.Edits = new TerrainEdits(); ground.Edits.Add(jib);
            h.R.Jibs = new[] { jib }; h.R.X = 0.02 * (line - 2); h.R.Switch = sw;
            return h;
        }

        /// <summary>
        /// one ride with no hands until the red would start on that side: how long is left then (s), and whether the stick all the way
        /// back a reaction later saves it
        /// </summary>
        static (double left, bool saved) Run(Act act, double v, On on, int line, PressMode press, bool save)
        {
            var h = Set(act, v, on, line, press, false);
            double red = double.NaN, side = 0;
            int end = line % 2 == 0 ? 1 : -1;
            while (h.T < 20)
            {
                if (act == Act.Press) h.Press(h.T > 0.2 ? end : 0);
                if (act == Act.Slide) h.R2 = h.R.Grinding ? 1 : 0;
                var t = Tipping.Held(h.R);
                if (!double.IsNaN(red) && !t.On) return (h.T - red, false);
                if (double.IsNaN(red) && t.On && Math.Abs(t.At) >= t.Red) { red = h.T; side = Math.Sign(t.At); }
                if (save && !double.IsNaN(red))
                {
                    if (t.At * side < t.Safe) return (h.T - red, true);
                    if (h.T - red > Late) { if (act == Act.Press) h.Y = -side; else h.X = -side; }
                }
                else if (Math.Abs(t.At) < t.Safe) red = double.NaN;
                h.Step();
            }
            return (99, true);
        }

        /// <summary>`saves`: how many of the nine lines a slow hand must save. The hardest are for a quick one</summary>
        [TestCase(Act.Press, 5, false, PressMode.On, 9)]
        [TestCase(Act.Press, 12, false, PressMode.On, 9)]
        [TestCase(Act.Press, 22, false, PressMode.On, 8)]
        [TestCase(Act.Press, 5, false, PressMode.Hard, 8)]
        [TestCase(Act.Press, 12, false, PressMode.Hard, 8)]
        [TestCase(Act.Press, 12, true, PressMode.On, 6)]
        [TestCase(Act.Press, 22, true, PressMode.On, 6)]
        [TestCase(Act.Rail, 5, false, PressMode.On, 9)]
        [TestCase(Act.Rail, 12, false, PressMode.On, 9)]
        [TestCase(Act.Rail, 22, false, PressMode.On, 9)]
        [TestCase(Act.Rail, 12, false, PressMode.Hard, 9)]
        [TestCase(Act.Slide, 5, false, PressMode.On, 9)]
        [TestCase(Act.Slide, 12, false, PressMode.On, 9)]
        public void TheRedComesWhileItCanStillBeSaved(Act act, double v, bool moguls, PressMode press, int saves)
        {
            var on = moguls ? On.Moguls : On.Groomer;
            var left = Enumerable.Range(1, Lines).Select(l => Run(act, v, on, l, press, false).left).OrderBy(t => t).ToArray();
            int saved = Enumerable.Range(1, Lines).Count(l => Run(act, v, on, l, press, true).saved);
            Console.WriteLine($"{act} {v} m/s {on} {press}: {left[0]:F2} to {left[^1]:F2} s, middle {left[Lines / 2]:F2}; " +
                $"saved {saved}/{Lines}");
            Assert.That(saved, Is.GreaterThanOrEqualTo(saves));
        }

        /// <summary>lost over either end, on a press, a rail and a slide: he falls when it said so, and only then</summary>
        [Test]
        public void HeFallsWhereItSaidHeWould([Values] Act act, [Values(-1, 1)] int side, [Values] bool sw, [Values(-1, 1)] int way)
        {
            var h = Set(act, 9, On.Groomer, 1, PressMode.On, sw);
            var r = h.R;
            double from = double.NaN, fell = 0;
            var said = TipEnd.Off;
            r.Fell += _ => fell++;
            while (h.T < 6 && !(h.T - from > 1.5))
            {
                h.Press(act == Act.Press && h.T > 0.2 && double.IsNaN(from) ? way : 0);
                h.R2 = act == Act.Slide && r.Grinding && way > 0 ? 1 : 0; h.L2 = act == Act.Slide && r.Grinding && way < 0 ? 1 : 0;
                var t = Tipping.Held(r);
                if (t.On)
                {
                    if (h.T > 1) { h.X = act == Act.Press ? 0 : side; h.Y = act == Act.Press ? side : 0; }
                    said = side < 0 ? t.Minus : t.Plus;
                }
                h.Step();
                if (double.IsNaN(from) && r.LostAgo < 0.1)
                {
                    from = h.T; h.X = h.Y = 0;
                    Assert.That((r.LostEnd, r.LostTo), Is.EqualTo(((double)side, said)));
                }
            }
            Assert.That(from, Is.LessThan(6), "it went over");
            if (act == Act.Press) Assert.That(said, Is.EqualTo(side == way ? TipEnd.Fall : TipEnd.Off), "the loaded end catches");
            else if (act == Act.Rail) Assert.That(said, Is.EqualTo(TipEnd.Off), "a 50-50 has no side that crashes");
            Assert.That(fell > 0, Is.EqualTo(said == TipEnd.Fall));
        }

        [Test]
        public void OneSideOfASwitchSlideIsAFall([Values(-1, 1)] int way)
        {
            var h = Set(Act.Slide, 9, On.Groomer, 1, PressMode.On, true);
            bool one = false;
            h.Ride(2.5, s =>
            {
                s.R2 = h.R.Grinding && way > 0 ? 1 : 0; s.L2 = h.R.Grinding && way < 0 ? 1 : 0;
                var t = Tipping.Held(h.R);
                Assert.That(t.Minus == TipEnd.Fall && t.Plus == TipEnd.Fall, Is.False);
                one |= t.Minus == TipEnd.Fall || t.Plus == TipEnd.Fall;
            });
            Assert.That(one, Is.EqualTo(way < 0), "only with the heel edge leading");
        }

        [Test]
        public void ItGrowsFromTheGreenToTheEnd()
        {
            Tipping At(double b, TipEnd end = TipEnd.Fall) => new Tipping(true, b, end, end);
            var t = At(0);
            Assert.That((At(t.Safe).Near, At(-t.Red).Near, At(1).Near), Is.EqualTo((0.0, 0.5, 1.0)).Within(1e-9));
            double was = 0;
            for (double b = t.Safe + 0.01; b < 1; b += 0.01) { Assert.That(At(b).Near, Is.GreaterThan(was)); was = At(b).Near; }
            Assert.That(At(0.9, TipEnd.Off).Alarm, Is.InRange(0.3, 0.8 * At(0.9).Alarm), "less to lose, less alarm");
            Assert.That((At(double.NaN).On, At(double.NaN).Near), Is.EqualTo((false, 0.0)));
        }

        [Test]
        public void SlowAPressOnlyStopsAndArcadeFeelsNothing()
        {
            var r = Set(Act.Press, 9, On.Groomer, 1, PressMode.On, false).R;
            r.Pressing = true; r.PressDir = 1; r.PressBalance = 0.9;
            Assert.That((Tipping.Held(r).End, r.BodyWeight.Near, BodyWeight.Of(r).Near > 0.5), Is.EqualTo((TipEnd.Fall, 0.0, true)));
            r.Speed = 2;
            Assert.That(Tipping.Held(r).End, Is.EqualTo(TipEnd.Sketchy));
            r.JumpMode = JumpMode.Arcade;
            var t = Tipping.Held(r);
            Assert.That((t.On, t.Near, t.Alarm), Is.EqualTo((true, 0.0, 0.0)));
        }
    }
}

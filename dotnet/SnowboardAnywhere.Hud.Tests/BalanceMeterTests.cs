using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>The one balance meter over his head: which balance it has, and that it is there, whole, whenever there is one.</summary>
    public class BalanceMeterTests
    {
        const double Frame = 1 / 60.0;
        /// <summary>from the amber to the hand's push (s)</summary>
        const double Reaction = 0.25;
        static Tipping Press(double at) => new Tipping(false, at, TipEnd.Off, TipEnd.Fall);
        static Tipping Rail(double at, TipEnd left = TipEnd.Off, double hard = Tipping.Usual) => new Tipping(true, at, left,
            TipEnd.Off, hard);

        static BalanceMeterState After(params (double Seconds, Tipping Now)[] spells)
        {
            var m = new BalanceMeterState();
            foreach (var (seconds, now) in spells)
                for (double t = 0; t < seconds; t += Frame) m.Update(Frame, now);
            return m;
        }

        /// <summary>leaning a way he cannot go over, however far, the dot goes out there and stays good</summary>
        [Test]
        public void AWayHeCannotGoOverIsNeverAmber()
        {
            var m = After((0.5, new Tipping(false, -0.9, TipEnd.None, TipEnd.Fall)));
            Assert.That((m.DotY, m.Hold, m.Warm), Is.EqualTo((-0.9, Hold.Good, 0.0)));
            Assert.That(new Tipping(false, -0.9, TipEnd.None, TipEnd.Fall).Alarm, Is.Zero);
        }

        public enum Way { Press, Butter, HalfButter, AcrossButter, RoundButter, Air, AirPressed, AirSwitch }

        /// <summary>
        /// he rides or drops onto a rail each way there is, and goes off its end: on every frame with a balance the meter is up, and
        /// it neither blinks nor jumps as one balance gives over to the other
        /// </summary>
        [Test]
        public void TheMeterIsThereEveryWayOntoARail([Values] Way way, [Values(-1, 1)] int end, [Values] JibType type)
        {
            const double y = 18;
            var ground = ParkPlane.Falling(15);
            var jib = JibShape.Build(type, JibProfile.Down, 10, 0, y, 0, 15, -Math.Tan(15 * D) * y);
            ground.Edits = new TerrainEdits();
            ground.Edits.Add(jib);
            var h = new SwingHands(9, SnowTriggers.Dig, ground: ground);
            var r = h.R;
            r.Jibs = new[] { jib };
            bool air = way >= Way.Air, pressed = way != Way.Air && way != Way.AirSwitch;
            if (way == Way.AirSwitch) { r.TurnRound(); r.Heading = r.TravelYaw = 0; r.BoardYaw = 0; }
            if (air)
            {
                r.X = 0.1; r.Y = y + 2;
                r.Z = jib.TopAt(2, out _) + 0.5;
                r.OnGround = false;
            }
            double swing = way switch
            {
                Way.Butter => 1.6, Way.HalfButter => 1.4, Way.AcrossButter => 1.2, Way.RoundButter => 0.8, _ => 99,
            };

            var m = new BalanceMeterState();
            bool grind = false, butter = false, up = false, lost = false;
            int step = 0, blinks = 0;
            double x = 0, y0 = 0, most = 0;
            h.Ride(3.5, s =>
            {
                s.Press(pressed && s.T > 0.4 - (air ? 1 : 0) ? end : 0);
                s.R2 = s.T > swing ? 1 : 0;
                butter |= r.Triggers.Buttering && !r.Grinding;
                grind |= r.Grinding;
                if (step++ % 2 != 0) return; // two sim steps a frame
                var now = Tipping.Of(r);
                if (r.Grinding || r.Pressing) Assert.That(now.On, $"{s.T:F2}: a balance and no meter");
                m.Update(Frame, now);
                if (now.On) Assert.That(m.Visible);
                if (up && !m.Visible && r.Grinding) blinks++;
                if (up && m.Visible && !lost)
                    most = Math.Max(most, Geom2D.Length(m.DotX - x, m.DotY - y0)); // out of the red a new balance starts, from its end
                lost = now.Lost; up = m.Visible; x = m.DotX; y0 = m.DotY;
            });
            Assert.That((grind, butter), Is.EqualTo((true, swing < 99)), "he got on, the way he meant to");
            Assert.That(blinks, Is.Zero);
            Assert.That(most, Is.LessThan(0.25), "the dot goes over, it does not jump");
        }

        [Test]
        public void APressAndALoadedJumpAreEndToEnd([Values] bool loading, [Values(-1, 1)] int end)
        {
            var r = new SwingHands(9, SnowTriggers.Dig).R;
            Assert.False(Tipping.Of(r).On, "nothing to hold");
            r.Pressing = true; r.Loading = loading; r.PressDir = end; r.PressBalance = 0.4;
            var b = Tipping.Of(r);
            Assert.That((b.On, b.Across, b.At, b.End), Is.EqualTo((true, false, 0.4, end > 0 ? TipEnd.Fall : TipEnd.Off)));
        }

        [Test]
        public void TheHarderTheTrickTheHarderItReads()
        {
            double Hard(double v)
            {
                var h = new SwingHands(v, SnowTriggers.Dig);
                h.Ride(1, s => s.Press(1));
                var b = Tipping.Of(h.R);
                Assert.That(b.On);
                return b.Hard;
            }
            Assert.That(Hard(5), Is.EqualTo(Tipping.Usual).Within(0.05), "a slow one on a groomer");
            Assert.That(Hard(22), Is.InRange(Hard(5) + 0.15, 1), "at 50 mph");
        }

        [Test]
        public void ArcadesRailHasOnlyThePress()
        {
            var r = new SwingHands(9, SnowTriggers.Dig).R;
            r.JumpMode = JumpMode.Arcade;
            r.Rail.Jib = JibShape.Build(JibType.Rail, JibProfile.Down, 10, 0, 18, 0, 15, 0);
            Assert.That((r.Grinding, Tipping.Of(r).On), Is.EqualTo((true, false)), "its grind gives no cues");
            r.Pressing = true; r.PressDir = -1; r.PressBalance = 0.4;
            var b = Tipping.Of(r);
            Assert.That((b.Across, b.At, b.Minus, b.Plus), Is.EqualTo((false, 0.4, TipEnd.Fall, TipEnd.Off)));
            Assert.That(b.Near, Is.Zero, "and only the meter tells him");
        }

        [Test]
        public void ItStaysUpThroughAGapAndGoesAfterIt()
        {
            Assert.True(After((0.2, Press(0.4)), (0.1, default)).Visible, "let go at the lock");
            var m = After((0.2, Press(0.4)), (0.5, default));
            Assert.That((m.Visible, m.DotX, m.DotY), Is.EqualTo((false, 0.0, 0.4)), "it fades where the balance was lost");
            m.Update(Frame, Rail(-0.5));
            Assert.That((m.Visible, m.DotX, m.DotY), Is.EqualTo((true, -0.5, 0.0)), "a new one starts where it is");
        }

        [Test]
        public void ItsEndsComeSoonerTheHarderItIs()
        {
            var m = After((0.5, Rail(0.3)));
            Assert.That(m.Hold, Is.EqualTo(Hold.Good));
            double safe = m.Safe, red = m.Red;
            m.Update(Frame, Rail(0.25, hard: 1));
            Assert.That(m.Hold, Is.EqualTo(Hold.Near));
            Assert.That((safe, m.Safe), Is.EqualTo((0.45 - 0.25 / 3, 0.2)).Within(1e-9));
            Assert.That(m.Red, Is.InRange(m.Safe + 0.09, red - 0.1), "some amber always comes first");
            Assert.That(After((0.1, Rail(-3))).DotX, Is.EqualTo(-BalanceMeterState.Clamp), "a runaway stops just past the end");
        }

        [Test]
        public void OnlyAnEndHeFallsOverIsRedBeforeItIsLost([Values(TipEnd.Off, TipEnd.Sketchy, TipEnd.Fall)] TipEnd left)
        {
            var m = After((0.5, Rail(-0.9, left)));
            Assert.That((m.Hold, m.End), Is.EqualTo((left == TipEnd.Fall ? Hold.Going : Hold.Near, left)));
            m = After((0.5, Rail(0.9, left)));
            Assert.That((m.Hold, m.End), Is.EqualTo((Hold.Near, TipEnd.Off)), "never on the side that costs nothing");
        }

        /// <summary>
        /// the stick all the way to a side for a third of a second, through the game's own mapping: the dot goes where he puts his weight,
        /// so the way back is the stick away from it, whichever way he stands
        /// </summary>
        [Test]
        public void TheDotGoesTheWayOfTheStick([Values] bool rail, [Values(-1, 1)] int stick, [Values] bool goofy, [Values] bool sw,
            [Values(-1, 1)] int end)
        {
            var (h, m) = Held(rail, goofy, sw, end);
            double x = m.DotX, y = m.DotY;
            for (int i = 0; i < 40; i++)
            {
                if (rail) h.X = stick; else h.Y = stick;
                h.Press(rail ? 0 : end); h.Step();
                if (i % 2 == 0) m.Update(Frame, Tipping.Of(h.R));
            }
            Assert.That((rail ? m.DotX - x : m.DotY - y) * stick, Is.GreaterThan(0.1));
            Assert.That(rail ? m.DotY : m.DotX, Is.Zero);
        }

        /// <summary>a press's red is on the end he loads, and no way of a plain 50-50 has any</summary>
        [Test]
        public void TheRedSliceIsTheWayHeFalls([Values] bool rail, [Values] bool goofy, [Values] bool sw, [Values(-1, 1)] int end)
        {
            var m = Held(rail, goofy, sw, end).m;
            for (int way = 0; way < BalanceMeterState.Ways; way++)
                Assert.That(m.Falls(way), Is.EqualTo(!rail && way == (end > 0 ? 0 : 2) ? 1 : 0).Within(1e-9), $"way {way}");
            var worse = After((0.3, Rail(0, TipEnd.Fall)));
            Assert.That((worse.Falls(3), worse.Falls(1)), Is.EqualTo((1.0, 0.0)), "a slide's worse side, his left");
            worse.Update(Frame, Rail(0));
            Assert.That(worse.Falls(3), Is.InRange(0.5, 0.99), "it goes as the board comes round, it does not blink");
        }

        /// <summary>a third of a second into a press toward `end`, or a 50-50</summary>
        static (SwingHands h, BalanceMeterState m) Held(bool rail, bool goofy, bool sw, int end)
        {
            var ground = ParkPlane.Falling(15);
            var h = new SwingHands(8, SnowTriggers.Dig, ground: ground);
            var r = h.R;
            r.Goofy = goofy; r.Switch = sw;
            if (rail)
            {
                const double y = 2;
                var jib = JibShape.Build(JibType.Rail, JibProfile.Down, 80, 0, y, 0, 15, -Math.Tan(15 * D) * y);
                ground.Edits = new TerrainEdits();
                ground.Edits.Add(jib);
                r.Jibs = new[] { jib };
            }
            var m = new BalanceMeterState();
            for (int i = 0, on = 0; on < 40; i++)
            {
                Assert.That(i, Is.LessThan(400), "he gets into it");
                h.Press(rail ? 0 : end); h.Step();
                if (!(r.Grinding || r.Pressing)) continue;
                if (on++ % 2 == 0) m.Update(Frame, Tipping.Of(r));
            }
            return (h, m);
        }

        /// <summary>a rider who does nothing on a press or a rail until the balance goes, and one who pushes back once he has seen the
        /// amber, a reaction later</summary>
        [Test]
        public void ItIsGreenThenAmberWithTimeToSaveItThenRedAsHeLosesIt([Values] bool saves, [Values] bool rail, [Values(-1, 1)] int end,
            [Values(5, 12, 22)] double v, [Values(1, 2, 3)] int seed)
        {
            var ground = ParkPlane.Falling(15);
            var h = new SwingHands(v, SnowTriggers.Dig, seed: seed, ground: ground);
            var r = h.R;
            if (rail)
            {
                const double y = 12;
                var jib = JibShape.Build(JibType.Rail, JibProfile.Down, 80, 0, y, 0, 15, -Math.Tan(15 * D) * y);
                ground.Edits = new TerrainEdits();
                ground.Edits.Add(jib);
                r.Jibs = new[] { jib };
            }
            var m = new BalanceMeterState();
            double green = 0, near = 0, lost = 0, last = 0, seen = 0;
            int saved = 0;
            int step = 0;
            bool held = false, was = false;
            h.Ride(20, s =>
            {
                s.Press(!rail && lost == 0 ? end : 0);
                seen = m.Visible && m.Hold != Hold.Good ? seen + DT : 0;
                double push = saves && seen > Reaction ? -Math.Sign(last) : 0;
                if (rail) s.X = push; else s.Y = push;
                if (step++ % 2 != 0) return;
                if (r.Pressing || r.Grinding) last = r.Grinding ? r.Rail.Balance : r.PressBalance;
                held |= r.Pressing || r.Grinding;
                m.Update(Frame, Tipping.Of(r));
                if (!m.Visible) return;
                if (was && m.Hold == Hold.Good && (r.Pressing || r.Grinding)) saved++;
                was = m.Hold == Hold.Near || m.Hold == Hold.Going;
                if (m.Hold != Hold.Lost)
                {
                    Assert.That(lost, Is.Zero, "red last");
                    if (m.Hold == Hold.Good) green += Frame; else near += Frame;
                    return;
                }
                Assert.That(r.Pressing || r.Grinding, Is.False, "red only once it is over");
                Assert.That(Math.Sign(rail ? m.DotX : m.DotY), Is.EqualTo(Math.Sign(last)), "where he went over");
                lost += Frame;
            });
            Assert.That(held);
            Assert.That(green, Is.GreaterThan(0.2));
            if (saves)
            {
                if (rail || v < 20) Assert.That(saved, Is.GreaterThan(0), "time to save it"); // flat out a press may be gone sooner
                return;
            }
            Assert.That(near, Is.GreaterThan(0.35));
            Assert.That(lost, Is.EqualTo(Tipping.LostFor).Within(0.04));
        }

        [Test]
        public void ItIsNotRedForLettingGoRidingOffTheEndOrAFallOfAnotherKind()
        {
            foreach (var how in new[] { PressEnd.Clean, (PressEnd?)null })
            {
                var r = new SwingHands(9, SnowTriggers.Dig).R;
                r.Pressing = true; r.PressDir = 1; r.PressBalance = 0.9; r.PressT = 2;
                SnowboardAnywhere.Sim.Press.EndPress(r, how);
                Assert.False(Tipping.Of(r).On);
            }
        }

        [Test]
        public void ItDoesNotFlickerAtTheEnds()
        {
            var m = After((0.2, Rail(0)));
            int turns = 0;
            var was = m.Hold;
            for (int i = 0; i < 300; i++)
            {
                m.Update(Frame, Rail(0.37 + 0.03 * Math.Sin(i * 1.7)));
                if (m.Hold != was) turns++;
                was = m.Hold;
            }
            Assert.That(turns, Is.EqualTo(1));
            m.Update(Frame, Rail(0.25));
            Assert.That(m.Hold, Is.EqualTo(Hold.Good));
            Assert.That(m.Warm, Is.InRange(0.5, 0.99), "a short blend, not a jump");
        }

        [Test]
        public void ItFollowsHisHeadAndStaysOnScreen()
        {
            var m = After((0.1, Press(0)));
            m.Place(Frame, 900, 500, 120, 120, 1920, 1080);
            Assert.That((m.X, m.Y), Is.EqualTo((900.0, 500.0)), "over his head at once as it comes up");
            m.Place(Frame, 940, 500, 120, 120, 1920, 1080);
            Assert.That(m.X, Is.InRange(905, 935), "it eases after a shake");
            for (int i = 0; i < 60; i++) m.Place(Frame, 2500, 20, 120, 120, 1920, 1080);
            Assert.That((m.X, m.Y), Is.EqualTo((1860.0, 120.0)).Within(0.01), "all of it in the panel");
            m.Place(Frame, double.NaN, double.NaN, 120, 120, double.NaN, double.NaN);
            Assert.That(m.X, Is.EqualTo(1860).Within(0.01), "no layout yet: it stays");
        }
    }
}

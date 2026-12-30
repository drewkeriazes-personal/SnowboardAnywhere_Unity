using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The skate button and a trigger on the snow: the board spun flat, with a player's hands.</summary>
    public class SnowSpinTests
    {
        /// <summary>the hands let the trigger go this far before where they want the board (deg)</summary>
        const double Early = 12;

        static SwingHands Hands(double v, On on = On.Groomer, SnowTriggers how = SnowTriggers.Dig, PressMode press = PressMode.On) =>
            new SwingHands(v, how, on, press);

        static void Pull(SwingHands h, double side, double depth) { h.L2 = side < 0 ? depth : 0; h.R2 = side > 0 ? depth : 0; }

        /// <summary>O and a trigger from 0.3 s, the trigger up at `aim` degrees and O a moment later; the stick held all the way through</summary>
        static SwingHands Spin(SwingHands h, double side, double aim, double depth = 1, double stick = 0, double seconds = 4)
        {
            bool up = false; double upAt = 0;
            return h.Ride(seconds, s =>
            {
                if (!up && Math.Abs(s.R.Triggers.Turned) > (aim - Early) * D) { up = true; upAt = s.T; }
                s.X = up ? 0 : stick;
                s.Now.Skate = s.T > 0.3 && !(up && s.T > upAt + 0.2) ? 1 : 0;
                Pull(s, side, s.T > 0.3 && !up ? depth : 0);
            });
        }

        /// <summary>spinning with the board `at` degrees round and the trigger still down</summary>
        static SwingHands Mid(double at, double v = 8, double side = 1, PressMode press = PressMode.On)
        {
            var h = Hands(v, press: press);
            h.Each = s => { s.Now.Skate = 1; Pull(s, side, 1); };
            while (Math.Abs(h.R.Triggers.Turned) < at * D && h.T < 3) h.Step();
            Assert.That(h.R.Triggers.Flat, "he spins");
            return h;
        }

        /// <summary>the board has no front: how far it turned in the step, a half turn being the same board (deg)</summary>
        static Action<SwingHands> NoSnap(Action<SwingHands> then)
        {
            double last = double.NaN;
            return s =>
            {
                double now = s.R.BoardYaw * 2;
                if (!double.IsNaN(last)) Assert.That(Math.Abs(angle(now - last)) / 2, Is.LessThan(8), $"degrees in a step at {s.T:F2} s");
                last = now;
                then(s);
            };
        }

        [Test]
        public void FlatItGoesRoundAndHeRidesAway([Values(-1, 1)] int side, [Values(180, 360)] int deg, [Values(6, 10, 18)] double v)
        {
            double most = 0;
            var h = Hands(v);
            h.R.OnStep += () => most = Math.Max(most, h.R.Triggers.Hang);
            Spin(h, side, deg);
            Assert.That(h.Falls, Is.Empty);
            Assert.That(h.Tricks, Is.EqualTo(new[] { deg == 180 ? "Surface 180 to switch" : "Surface 360" }));
            Assert.That((h.R.Switch, h.R.BrakeAmt, most), Is.EqualTo((deg == 180, 0.0, 0.0)));
            Assert.That(Math.Abs(h.Turned), Is.LessThan(3), "his line goes on");
            Assert.That(h.R.Rail.Quarters, Is.InRange(deg / 90 - 1, deg / 90), "the pad ticks each quarter");
        }

        [Test]
        public void FromSwitchItIsToRegular()
        {
            var h = Hands(8);
            h.R.Switch = true;
            Assert.That(Spin(h, 1, 180).Tricks, Is.EqualTo(new[] { "Surface 180 to regular" }));
        }

        /// <summary>against the turn the leading edge is down in the first half, with it in the second</summary>
        [Test]
        public void FastOnAHeldEdgeItCatches([Values(-1, 1)] int side)
        {
            foreach (var (deg, stick) in new[] { (180, -1), (360, -1), (360, 1) })
            {
                var h = Spin(Hands(16), side, deg, stick: stick * side);
                Assert.That(h.Falls, Is.EqualTo(new[] { FallReason.Catch }), $"{deg}, stick {stick}");
                Assert.That((h.R.LostTo, h.R.LostOnRail), Is.EqualTo((TipEnd.Fall, false)));
            }
            Assert.That(Spin(Hands(16), side, 180, stick: side).Falls, Is.Empty, "leaning the way he turns, he is on the safe edge");
        }

        /// <summary>the most the meter reads in a 360 and how he came out, for the numbers in the PR</summary>
        static double Worst(double v, double stick, double depth = 1, On on = On.Groomer)
        {
            double most = 0;
            var h = Hands(v, on);
            h.R.OnStep += () => most = Math.Max(most, h.R.Triggers.Hang);
            Spin(h, 1, 180, depth, -stick);
            return h.Falls.Count > 0 ? 1 : most;
        }

        [Test]
        public void FasterMoreStickSlowerRoundIceAndBumpsAreEachWorse()
        {
            foreach (double v in new[] { 6.0, 10, 14, 18 })
                TestContext.WriteLine($"{v,3} m/s | " + string.Join("  ", new[] { 0.3, 0.5, 0.7, 1 }.Select(x =>
                    $"stick {x}: quick {Worst(v, x):F2} slow {Worst(v, x, 0.7):F2} ice {Worst(v, x, 1, On.Ice):F2}")));
            double plain = Worst(8, 0.6);
            Assert.That(plain, Is.InRange(0.1, 0.8));
            Assert.That(Worst(12, 0.6), Is.GreaterThan(plain), "speed");
            Assert.That(Worst(8, 0.8), Is.GreaterThan(plain), "stick");
            Assert.That(Worst(8, 0.6, 0.7), Is.GreaterThan(plain), "slow round");
            var calm = Mid(20, 11); var ice = Mid(20, 11);
            ice.R.SnowPatch = new OneSnow(new SnowFeel(0.5, 0.04, 0, 1, 0.4, 0.004));
            calm.Step(); ice.Step(); calm.Step(); ice.Step();
            Assert.That(ice.R.Difficulty, Is.GreaterThan(calm.R.Difficulty * 1.1), "ice");
        }

        [Test]
        public void BumpsAreWorse()
        {
            double Hardest(On on)
            {
                double most = 0;
                Hands(8, on).Ride(2, s => { s.Now.Skate = 1; s.R2 = 0.6; if (s.R.Triggers.Flat) most = Math.Max(most, s.R.Difficulty); });
                return most;
            }
            Assert.That(Hardest(On.Moguls), Is.GreaterThan(Hardest(On.Groomer) * 1.1));
        }

        /// <summary>he sees the red a quarter of a second late, lets O go, and rides away</summary>
        [Test]
        public void WarnedHeLetsGoInTime([Values(-1, 1)] int side)
        {
            double amber = -1, red = -1; bool cue = false;
            var h = Hands(12);
            h.Ride(3, s =>
            {
                var t = Tipping.Held(s.R);
                if (t.On && t.Near > 0) { if (amber < 0) amber = s.T; cue |= s.R.BodyWeight.Near > 0 && t.Alarm > 0 && t.End == TipEnd.Fall; }
                if (red < 0 && t.On && t.Near >= 0.5) red = s.T;
                bool gone = amber >= 0 && s.T > amber + 0.25;
                s.X = gone ? 0 : -0.75 * side; s.Now.Skate = gone ? 0 : 1;
                Pull(s, side, gone ? 0 : 0.75);
            });
            Assert.That(amber, Is.GreaterThan(0));
            Assert.That((cue, h.Falls.Count), Is.EqualTo((true, 0)));
            var on = Hands(12).Ride(3, s => { s.X = -0.75 * side; s.Now.Skate = 1; Pull(s, side, 0.75); });
            Assert.That(on.Falls, Is.EqualTo(new[] { FallReason.Catch }), "had he held on");
        }

        [Test]
        public void TheSameHandsFallTheSameWhateverTheSeed()
        {
            int Fell(double seed)
            {
                int n = 0;
                var h = new SwingHands(14, SnowTriggers.Dig, On.Ice, seed: seed) { Each = s => { s.X = -0.8; s.Now.Skate = 1; s.R2 = 0.8; } };
                while (h.Falls.Count == 0 && n++ < 500) h.Step();
                return n;
            }
            Assert.That(new[] { 2.0, 3, 4, 5 }.Select(Fell), Is.All.EqualTo(Fell(1)));
        }

        /// <summary>slipping sideways too slowly for his heading to be his line: a straight board has a chance to catch there</summary>
        [Test]
        public void NoChanceInItSlippingSideways()
        {
            double Risk(float skate)
            {
                var h = new SwingHands(2.4, SnowTriggers.Dig, slope: 0);
                h.R.Heading = h.R.BoardYaw = 80 * D;
                double most = 0;
                h.R.OnStep += () => { if (skate == 0 || h.R.Triggers.Flat) most = Math.Max(most, h.R.CatchRisk); };
                h.Ride(0.1, s => { s.Now.Skate = skate; s.R2 = skate; });
                return most;
            }
            Assert.That((Risk(0) > 0, Risk(1)), Is.EqualTo((true, 0.0)));
        }

        [Test]
        public void TheTriggerUpItStaysAndCostsSpeedAcross()
        {
            var h = Mid(75);
            h.Ride(0.15, s => Pull(s, 1, 0));
            double at = h.R.Triggers.Turned, v = h.R.Speed;
            h.Ride(0.8);
            Assert.That(h.R.Triggers.Turned / D, Is.EqualTo(at / D).Within(1.5));
            Assert.That(h.R.Skate, Is.EqualTo(SkateState.None));
            double coast = Hands(v).Ride(0.8).R.Speed;
            Assert.That(h.R.Speed, Is.LessThan(coast - 1));
        }

        [Test]
        public void ALightSqueezeTurnsItSlower() =>
            Assert.That(Math.Abs(Hands(8).Ride(0.6, s => { s.Now.Skate = 1; s.R2 = 0.6; }).R.Triggers.Turned),
                Is.LessThan(0.6 * Math.Abs(Hands(8).Ride(0.6, s => { s.Now.Skate = 1; s.R2 = 1; }).R.Triggers.Turned)).And.GreaterThan(0.1));

        [Test]
        public void OfBothTheLaterOneTurnsItAndNobodyTucks()
        {
            var h = Mid(30);
            h.Ride(0.5, s => { s.L2 = s.R2 = 1; });
            Assert.That(h.R.Triggers.TurnRate, Is.LessThan(-5));
            Assert.That((h.R.Triggers.Tucked, h.R.Triggers.Side), Is.EqualTo((false, 0.0)));
        }

        [Test]
        public void OLetGoTheTriggerBrakesAsToday([Values(60, 150, 200)] double at)
        {
            var h = Mid(at);
            h.Ride(0.8, NoSnap(s => s.Now.Skate = 0));
            Assert.That((h.R.Triggers.Flat, h.R.Triggers.Swung, h.R.BrakeAmt, h.Falls.Count), Is.EqualTo((false, true, 1.0, 0)));
        }

        [Test]
        public void FromASwingItStartsWhereTheBoardIs()
        {
            var h = Hands(8).Ride(0.8, s => s.R2 = 0.8);
            double off = h.Off;
            Assert.That(off, Is.GreaterThan(60));
            h.Ride(0.1, NoSnap(s => s.Now.Skate = 1));
            Assert.That(h.R.Triggers.Flat);
            Assert.That(h.R.Triggers.Turned / D, Is.InRange(off - 3, off + 40));
        }

        [Test]
        public void AJumpAPressOrTheBrakeEndsIt([Values(0, 1, 2)] int which)
        {
            var h = Mid(40);
            var i = h.Map.Input;
            h.Each = null; h.R2 = 1; h.Now.Skate = 1;
            if (which == 0) h.Now.Jump = 1; else if (which == 1) h.Press(1);
            if (which == 2) { i.Skate = true; i.Brake = true; i.AcrossRight = 0; h.R.Update(DT, i); }
            else h.Ride(0.05);
            Assert.That(h.R.Triggers.Flat, Is.False);
        }

        [Test]
        public void ABumpIntoTheAirNamesItOnceAndGivesTheAirOnlyTheRest()
        {
            var h = Mid(200);
            double turned = h.R.Triggers.Turned / D;
            h.R.Vz += 3; h.R.OnGround = false;
            h.Step();
            Assert.That(h.Tricks, Is.EqualTo(new[] { "Surface 180 to switch" }));
            Assert.That((h.R.Triggers.Buttering, h.R.Triggers.Flat), Is.EqualTo((false, false)));
            Assert.That(h.R.Spin / D, Is.EqualTo(turned - 180).Within(6));
        }

        /// <summary>down with the board across, O and a trigger held: it goes on from there, and nothing fills as the landing settles</summary>
        [Test]
        public void ALandingSettlesFirst()
        {
            var h = Mid(30, 14);
            var r = h.R;
            r.Vz += 3; r.OnGround = false;
            h.Ride(0.1, s => { s.Now.Skate = 1; s.X = -1; s.R2 = 1; });
            while (!r.OnGround) h.Step();
            double most = 0;
            h.Ride(0.3, s => { s.Now.Skate = 1; s.X = -1; s.R2 = 1; most = Math.Max(most, r.Triggers.Hang); });
            Assert.That((most, r.Triggers.Flat, h.Falls.Count), Is.EqualTo((0.0, true, 0)));
            h.Ride(1.5);
            Assert.That(h.Falls, Is.EqualTo(new[] { FallReason.Catch }), "then the edge counts again");
        }

        [Test]
        public void AFallAResetAndATeleportEndIt([Values(0, 1, 2)] int which)
        {
            var h = Mid(90);
            if (which == 0) h.R.Crash(1); else if (which == 1) h.R.Reset(0, 0, 0); else h.R.X += 50;
            h.Now.Skate = 0; h.Each = null; h.R2 = 0; h.Now.AcrossRight = 0;
            h.Step();
            Assert.That((h.R.Triggers.Flat, h.R.Triggers.Turned, h.R.Triggers.Hang, h.Tricks.Count), Is.EqualTo((false, 0.0, 0.0, 0)));
        }

        [Test]
        public void StandingStillHeTurnsWhereHeStands()
        {
            var h = new SwingHands(0, SnowTriggers.Dig, slope: 0);
            h.R.Heading = h.R.BoardYaw = h.R.TravelYaw = 2;
            Spin(h, 1, 180, seconds: 2);
            Assert.That(h.Tricks, Is.EqualTo(new[] { "Surface 180 to switch" }));
            Assert.That(angle(h.R.Heading - 2), Is.EqualTo(0).Within(3), "he faces the way he faced");
            Assert.That(Geom2D.Length(h.R.X, h.R.Y), Is.LessThan(0.5));
        }

        [Test]
        public void AssistedNothingCatches()
        {
            var h = Hands(16);
            double most = 0;
            h.R.FallLine = 0.5;
            h.R.OnStep += () => most = Math.Max(most, h.R.Triggers.Soon);
            Assert.That(Spin(h, 1, 360, stick: -1).Falls, Is.Empty);
            Assert.That(most, Is.Zero, "nor warns");
        }

        [Test]
        public void WithPressBalanceOffSpeedStillCounts() =>
            Assert.That(Mid(40, 18, press: PressMode.Off).R.Difficulty, Is.GreaterThan(1.1 * Mid(40, 6, press: PressMode.Off).R.Difficulty));

        [Test]
        public void SkatingHeClipsInThenSpinsAndDoesNotSkateAgainTillOIsPressedAnew()
        {
            var h = new SwingHands(2, SnowTriggers.Dig, slope: 0);
            h.R.SkateTune = SkateTune.Real;
            h.Ride(1.5, s => s.Now.Skate = 1);
            Assert.That(h.R.Skate, Is.EqualTo(SkateState.On), "O alone skates");
            h.Ride(1, s => s.R2 = 0.7);
            Assert.That((h.R.Skate, h.R.Triggers.Flat), Is.EqualTo((SkateState.None, true)));
            h.Ride(1, s => { s.R2 = 0; s.Y = 1; });
            Assert.That((h.R.Skate, h.R.Triggers.Flat), Is.EqualTo((SkateState.None, true)), "nor by pushing forward");
        }

        /// <summary>Arcade, Classic and skis: the trigger does what it does with no button held, fast enough that O skates nobody</summary>
        [Test]
        public void ElsewhereOChangesNothing([Values(0, 1, 2)] int which)
        {
            Rider Go(float skate)
            {
                var h = Hands(12, how: which == 1 ? SnowTriggers.Classic : SnowTriggers.Dig);
                if (which == 0) h.R.JumpMode = JumpMode.Arcade;
                if (which == 2) h.R.Discipline = Discipline.Ski;
                return h.Ride(0.6, s => { s.Now.Skate = skate; s.R2 = 1; s.X = 0.4; }).R;
            }
            Rider a = Go(0), b = Go(1);
            Assert.That((b.X, b.Y, b.BoardYaw, b.Edge, b.Triggers.Flat), Is.EqualTo((a.X, a.Y, a.BoardYaw, a.Edge, false)));
        }

        [Test]
        public void ElsewhereOStillSkatesWithATriggerDown([Values] bool arcade)
        {
            var h = new SwingHands(2, arcade ? SnowTriggers.Dig : SnowTriggers.Classic, slope: 0);
            if (arcade) h.R.JumpMode = JumpMode.Arcade;
            h.Ride(1.5, s => { s.Now.Skate = 1; s.R2 = 1; });
            Assert.That(h.R.Skate, Is.EqualTo(SkateState.On));
        }

        [Test]
        public void HowQuickItTurnsMakesItNoHarder()
        {
            var h = Mid(20);
            double turning = h.R.Difficulty;
            h.Ride(0.1, s => s.R2 = 0);
            Assert.That(h.R.Difficulty, Is.EqualTo(turning).Within(0.06));
        }

        [Test]
        public void ATriggerThatReadsNothingIsNotHeld()
        {
            var h = Hands(12);
            h.Raw = true;
            h.Ride(0.3, s => { s.Now.Skate = 1; s.R2 = double.NaN; });
            Assert.That((h.R.Triggers.Flat, double.IsNaN(h.R.BoardYaw)), Is.EqualTo((false, false)));
        }

        [Test]
        public void OntoARailItIsTheRails()
        {
            const double y = 14;
            var g = ParkPlane.Falling(15);
            var jib = JibShape.Build(JibType.Rail, JibProfile.Down, 10, 0, y, 0, 15, -Math.Tan(15 * D) * y);
            g.Edits = new TerrainEdits();
            g.Edits.Add(jib);
            var h = new SwingHands(9, SnowTriggers.Dig, ground: g);
            h.R.Jibs = new[] { jib };
            bool on = false, was = false;
            h.Ride(3, s =>
            {
                was |= s.R.Triggers.Flat;
                s.Now.Skate = 1; s.R2 = s.T > 0.6 && Math.Abs(s.R.Triggers.Turned) < 70 * D && !on ? 1 : 0;
                if (s.R.Grinding) { on = true; Assert.That(s.R.Triggers.Flat, Is.False); }
            });
            Assert.That((was, on), Is.EqualTo((true, true)));
        }
    }
}

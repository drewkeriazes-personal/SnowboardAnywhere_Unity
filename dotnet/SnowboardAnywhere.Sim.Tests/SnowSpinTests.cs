using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>The skate button and a trigger on the snow: the board spun flat, with a player's hands.</summary>
    public partial class SnowSpinTests
    {
        /// <summary>the trigger goes up this far before where they want the board, as the turn runs on, and O this far (deg)</summary>
        const double Early = 40, Lands = 8;
        /// <summary>the thumb starts over to the other edge this long before the board is in line (s)</summary>
        const double Over = 0.2;
        /// <summary>how he tips the board: up the hill each half turn, not at all, or onto the edge that leads</summary>
        public enum Tip { Right, Flat, Wrong }

        static SwingHands Hands(double v, On on = On.Groomer, SnowTriggers how = SnowTriggers.Dig, PressMode press = PressMode.On) =>
            new SwingHands(v, how, on, press);

        static void Pull(SwingHands h, double side, double depth) { h.L2 = side < 0 ? depth : 0; h.R2 = side > 0 ? depth : 0; }

        /// <summary>the stick for the edge he wants, by where the board is in `Over`: the other way each half turn</summary>
        static double Stick(Rider r, double side, Tip tip, double how)
        {
            double at = Math.Abs(r.Triggers.Turned) / D + Math.Abs(r.Triggers.TurnRate) / D * Over;
            return tip == Tip.Flat ? 0 : how * side * ((int)(at / 180) % 2 == 0 ? 1 : -1) * (tip == Tip.Right ? 1 : -1);
        }

        /// <summary>O and a trigger from 0.2 s, round to `aim` degrees and set down in line there, flat</summary>
        static SwingHands Spin(SwingHands h, double side, double aim, Tip tip = Tip.Right, double how = 0.6, double depth = 1,
            double seconds = 2.6)
        {
            bool up = false, down = false;
            return h.Ride(seconds, s =>
            {
                double t = Math.Abs(s.R.Triggers.Turned) / D;
                up |= t > aim - Early; down |= t > aim - Lands;
                bool flat = down || t + Math.Abs(s.R.Triggers.TurnRate) / D * Over > aim - 15;
                s.X = s.T <= 0.2 || flat ? 0 : Stick(s.R, side, tip, how);
                s.Now.Skate = s.T > 0.2 && !down ? 1 : 0;
                Pull(s, side, s.T > 0.2 && !up ? depth : 0);
            });
        }

        /// <summary>
        /// the board brought `at` degrees round (0 or more half turns first) and still, tipped as `tip` says, O still held. `fell` and
        /// `warned` are when, or -1
        /// </summary>
        static SwingHands Across(double v, double at, Tip tip, double how = 0.6, double side = 1,
            double slope = SwingHands.Slope)
        {
            var h = new SwingHands(v, SnowTriggers.Dig, slope: slope);
            bool up = false;
            h.Each = s =>
            {
                up |= Math.Abs(s.R.Triggers.Turned) / D > at - 36;
                s.Now.Skate = 1; Pull(s, side, up ? 0 : 1);
                s.X = Stick(s.R, side, up || at < 100 ? tip : Tip.Right, how);
            };
            while (h.Falls.Count == 0 && h.T < 3 && !(up && h.R.Triggers.TurnRate == 0)) h.Step();
            Assert.That(h.Falls, Is.Empty, "still up with the board across");
            Assert.That(Math.Abs(h.R.Triggers.Turned) / D, Is.EqualTo(at).Within(12));
            return h;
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

        /// <summary>tipped up the hill, flat as it comes in line, tipped the other way</summary>
        [Test]
        public void OnTheRightEdgeItGoesRoundAndHeRidesAway([Values(-1, 1)] int side, [Values(180, 360)] int deg,
            [Values(6, 12, 18)] double v, [Values(0.35, 1)] double how)
        {
            double most = 0, line = 0, left = 0;
            var h = Hands(v);
            h.R.OnStep += () =>
            {
                most = Math.Max(most, h.R.Triggers.Hang);
                if (h.R.Triggers.Flat) { line = Math.Max(line, Math.Abs(h.Turned)); left = h.R.Speed; }
            };
            Spin(h, side, deg, how: how);
            Assert.That(h.Falls, Is.Empty);
            Assert.That(h.Tricks, Is.EqualTo(new[] { deg == 180 ? "Surface 180 to switch" : "Surface 360" }));
            Assert.That((h.R.Switch, h.R.BrakeAmt), Is.EqualTo((deg == 180, 0.0)));
            Assert.That(most, Is.LessThan(0.35), "never near a catch");
            Assert.That(line, Is.LessThan(9), "his line goes on");
            Assert.That(left, Is.GreaterThan(0.6 * v), "and most of his speed");
            Assert.That(h.R.Rail.Quarters, Is.InRange(deg / 90 - 1, deg / 90), "the pad ticks each quarter");
        }

        /// <summary>the board's own edges, whichever way he stands: toe or heel, regular, goofy or switch</summary>
        [Test]
        public void HisStanceChangesNothing([Values] bool goofy, [Values] bool fakie)
        {
            foreach (double side in new[] { -1.0, 1 })
            {
                var h = Hands(12);
                h.R.Goofy = goofy; h.R.Switch = fakie;
                Assert.That(Spin(h, side, 360).Falls, Is.Empty);
                var w = Hands(12);
                w.R.Goofy = goofy; w.R.Switch = fakie;
                Assert.That(Spin(w, side, 360, Tip.Wrong).Falls, Is.EqualTo(new[] { FallReason.Catch }));
            }
        }

        [Test]
        public void FromSwitchItIsToRegular()
        {
            var h = Hands(8);
            h.R.Switch = true;
            Assert.That(Spin(h, 1, 180).Tricks, Is.EqualTo(new[] { "Surface 180 to regular" }));
        }

        /// <summary>held across, when he is warned and when he falls (s after the board is across), -1 for never</summary>
        static (double warned, double fell) Hold(double v, Tip tip, double side = 1, On on = On.Groomer)
        {
            double warned = -1, fell = -1;
            var h = Hands(v, on);
            h.Ride(2, s =>
            {
                bool there = Math.Abs(s.R.Triggers.Turned) > 54 * D;
                s.Now.Skate = 1; Pull(s, side, there ? 0 : 1); s.X = Stick(s.R, side, tip, 0.7);
                var t = Tipping.Held(s.R);
                if (warned < 0 && t.Near > 0 && t.Alarm > 0 && t.End == TipEnd.Fall && s.R.BodyWeight.Near > 0) warned = s.T;
                if (fell < 0 && s.Falls.Count > 0) fell = s.T;
            });
            if (fell > 0) Assert.That((h.Falls[0], h.R.LostTo, h.R.LostOnRail), Is.EqualTo((FallReason.Catch, TipEnd.Fall, false)));
            return (warned, fell);
        }

        [Test]
        public void HeldFlatAcrossHeCatchesWarnedAndSoonerOnTheWrongEdge([Values(-1, 1)] int side, [Values(12, 18)] double v)
        {
            var flat = Hold(v, Tip.Flat, side);
            var wrong = Hold(v, Tip.Wrong, side);
            TestContext.WriteLine($"{v} m/s: flat warned {flat.warned:F2} fell {flat.fell:F2}, "
                + $"wrong warned {wrong.warned:F2} fell {wrong.fell:F2}");
            Assert.That(flat.fell, Is.GreaterThan(0));
            Assert.That(flat.fell - flat.warned, Is.GreaterThanOrEqualTo(0.25), "in time to act");
            Assert.That(wrong.fell, Is.InRange(0.05, flat.fell - 0.05));
            Assert.That(wrong.warned, Is.InRange(0, wrong.fell - 0.1));
            Assert.That(Hold(v, Tip.Right, side).fell, Is.EqualTo(-1), "on the right one he stands on it");
        }

        /// <summary>the warning looks ahead at where his edge goes, so it eases as he answers it and not once the board is over</summary>
        [Test]
        public void TheWarningEasesAsHeTipsIt()
        {
            double Soon(double stick)
            {
                var h = Mid(60, 11);
                h.Ride(2 * DT, s => { s.Now.Skate = 1; s.R2 = 0; s.X = stick; });
                Assert.That(h.R.Edge, Is.LessThan(3 * D), "not over yet");
                return h.R.Triggers.Soon - h.R.Triggers.Hang;
            }
            Assert.That(Soon(0), Is.GreaterThan(0.1));
            Assert.That(Soon(1), Is.Zero);
        }

        /// <summary>what he leans against: the snow's force, from the side the board has turned to</summary>
        [Test]
        public void HeLeansIntoTheHill([Values(-1, 1)] int side, [Values(90, 270)] double at)
        {
            var h = Across(12, at, Tip.Right, 1, side);
            h.Ride(0.3);
            Assert.That(h.R.BrakeAcc, Is.GreaterThan(8));
            Assert.That(h.R.BrakeSide, Is.EqualTo(Math.Sign(h.R.Edge)), "over the edge that holds him");
        }

        /// <summary>his chest and head go first and the board after them; nothing of it is left once the board is still</summary>
        [Test]
        public void HisChestAndHeadLeadTheTurn([Values(-1, 1)] int side)
        {
            var h = Hands(8);
            h.Ride(0.15, s => { s.Now.Skate = 1; Pull(s, side, 1); });
            var lead = h.R.BodyLead;
            Assert.That(lead.Chest * side, Is.GreaterThan(Math.Abs(h.R.Triggers.Turned)), "further than the board has come");
            Assert.That(lead.Head * side, Is.GreaterThan(0.1));
            h = Across(8, 90, Tip.Right, side: side);
            Assert.That((h.R.BodyLead.Chest, h.R.BodyLead.Head), Is.EqualTo((0.0, 0.0)));
        }

        [Test]
        public void SquattingMakesNoHardCarveOfIt()
        {
            var h = Across(12, 90, Tip.Right, 1);
            h.Ride(0.5, s => s.Now.Squat = 1);
            Assert.That((h.R.Squat > 0.5, h.R.HardCarve), Is.EqualTo((true, 0.0)));
        }

        /// <summary>
        /// the thumb over once the board is `at` degrees round: how far off in line (deg, under 0 early) the board was as the edge
        /// went over, and the most the meter read
        /// </summary>
        static (double off, double most) Swaps(double at, double v = 18)
        {
            double off = double.NaN, most = 0;
            bool over = false;
            var h = Hands(v);
            h.R.OnStep += () => most = Math.Max(most, h.R.Triggers.Hang);
            h.Ride(1.05, s =>
            {
                double t = s.R.Triggers.Turned / D;
                over |= t >= at;
                s.Now.Skate = 1; s.R2 = t > 270 ? 0 : 1; s.X = over ? -0.6 : 0.6;
                if (over && double.IsNaN(off) && s.R.Edge < 0) off = t - 180;
            });
            return (off, h.Falls.Count > 0 ? 1 : most);
        }

        /// <summary>the time to change edges is as the board comes in line; as far off it early costs less than late</summary>
        [Test]
        public void ChangingEdgesEarlyIsForgivenMoreThanLate()
        {
            foreach (double at in new[] { 40.0, 60, 80, 120, 160, 180, 200, 220 })
                TestContext.WriteLine($"18 m/s, edge over {Swaps(at).off:F0} deg from in line: {Swaps(at).most:F2}");
            foreach (double at in new[] { 100.0, 130, 160 }) Assert.That(Swaps(at).most, Is.LessThan(0.02), "in time");
            var early = Swaps(60); var late = Swaps(200);
            Assert.That(early.off, Is.EqualTo(-late.off).Within(4), "as far off");
            Assert.That(early.most, Is.InRange(0.2, 0.8 * late.most));
            Assert.That(Swaps(40).most, Is.LessThan(0.9), "very early he is warned");
            Assert.That(Swaps(220).most, Is.EqualTo(1), "as late, he falls");
        }

        [Test]
        public void SlowNothingCatches([Values] Tip tip) => Assert.That(Hold(3.5, tip), Is.EqualTo((-1.0, -1.0)));

        /// <summary>the most the meter reads in a flat 180</summary>
        static double Worst(double v, double depth = 1)
        {
            double most = 0;
            var h = Hands(v);
            h.R.OnStep += () => most = Math.Max(most, h.R.Triggers.Hang);
            Spin(h, 1, 180, Tip.Flat, depth: depth);
            return h.Falls.Count > 0 ? 1 : most;
        }

        [Test]
        public void FasterSlowerRoundAndIceAreEachWorse()
        {
            foreach (double v in new[] { 6.0, 9, 12, 15, 18 })
                TestContext.WriteLine($"{v,3} m/s flat 180: quick {Worst(v):F2} slow {Worst(v, 0.65):F2}");
            double plain = Worst(9);
            Assert.That(plain, Is.InRange(0.1, 0.6));
            Assert.That(Worst(12), Is.GreaterThan(plain), "speed");
            Assert.That(Worst(9, 0.65), Is.GreaterThan(plain), "slow round");
            var calm = Mid(50, 11); var ice = Mid(50, 11);
            ice.R.SnowPatch = new OneSnow(new SnowFeel(0.5, 0.04, 0, 1, 0.4, 0.004));
            calm.Step(); ice.Step(); calm.Step(); ice.Step();
            Assert.That(ice.R.Difficulty, Is.GreaterThan(calm.R.Difficulty * 1.1), "ice");
            Assert.That(ice.R.Triggers.Hang, Is.GreaterThan(calm.R.Triggers.Hang));
        }

        [Test]
        public void ItBuildsAndRunsOnLikeAButter()
        {
            var h = Hands(6);
            h.Ride(0.06, s => { s.Now.Skate = 1; s.R2 = 1; });
            Assert.That(h.R.Triggers.TurnRate / (2 * Math.PI), Is.InRange(0.05, 0.6), "still building");
            h.Ride(0.3);
            Assert.That(h.R.Triggers.TurnRate / (2 * Math.PI), Is.EqualTo(1).Within(0.02));
            double at = h.R.Triggers.Turned;
            h.Ride(0.5, s => s.R2 = 0);
            Assert.That((h.R.Triggers.Turned - at) / D, Is.InRange(25, 65), "runs on");
            Assert.That(h.R.Triggers.TurnRate, Is.Zero);
        }

        [Test]
        public void PushedForwardTheStickIsStillHisEdge()
        {
            var h = Across(12, 90, Tip.Right);
            double edge = h.R.Edge;
            h.Ride(0.4, s => s.Y = 1);
            Assert.That(h.Falls, Is.Empty);
            Assert.That(h.R.Edge / D, Is.EqualTo(edge / D).Within(6));
        }

        [Test]
        public void TheKnobsMoveIt()
        {
            double Meter(string knobs)
            {
                var h = Hands(12);
                h.R.SpinTune = SpinTune.Parse(knobs, JumpMode.Real);
                h.Ride(0.35, s => { s.Now.Skate = 1; s.R2 = 1; });
                return h.R.Triggers.Hang;
            }
            Assert.That(Meter("flat=1"), Is.LessThan(0.6 * Meter("")));
            Assert.That(SpinTune.Parse(null, JumpMode.Real), Is.SameAs(SpinTune.Real));
            Assert.Throws<FormatException>(() => SpinTune.Parse("spin=1", JumpMode.Real));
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

        /// <summary>he sees the amber a quarter of a second late, tips the board up the hill, and rides away</summary>
        [Test]
        public void WarnedHeTipsItInTime([Values(-1, 1)] int side)
        {
            double amber = -1;
            void Go(SwingHands s, bool acts)
            {
                bool there = Math.Abs(s.R.Triggers.Turned) > 54 * D;
                if (amber < 0 && Tipping.Held(s.R).Near > 0) amber = s.T;
                s.Now.Skate = 1; Pull(s, side, there ? 0 : 1);
                s.X = acts && amber >= 0 && s.T > amber + 0.25 ? side : 0;
            }
            var h = Hands(11).Ride(2, s => Go(s, true));
            Assert.That(amber, Is.GreaterThan(0));
            Assert.That(h.Falls, Is.Empty);
            Assert.That(Hands(11).Ride(2, s => Go(s, false)).Falls, Is.EqualTo(new[] { FallReason.Catch }), "had he not");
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
            var h = Across(8, 90, Tip.Right, 0.3);
            h.Ride(0.15);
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

        /// <summary>O first with the trigger still down: it is no brake, so flat across he falls, and on his edge he stops on it</summary>
        [Test]
        public void ATriggerStillDownIsSpent([Values] bool tipped)
        {
            var h = Hands(12);
            bool gone = false;
            h.Ride(0.9, s =>
            {
                gone |= s.R.Triggers.Turned > 85 * D;
                s.Now.Skate = gone ? 0 : 1; s.R2 = 1; s.X = tipped ? 0.7 : 0;
            });
            Assert.That(h.Falls.Count, Is.EqualTo(tipped ? 0 : 1));
            Assert.That((h.R.Triggers.Swung, h.R.Triggers.Planted), Is.EqualTo((false, tipped)));
        }

        /// <summary>a jump held or the brake key is no way out of it</summary>
        [Test]
        public void AJumpOrTheBrakeKeyIsLettingGo([Values] bool jump, [Values] bool tipped)
        {
            var h = Mid(80, 12);
            if (tipped) h = Across(12, 90, Tip.Right);
            var i = h.Map.Input;
            h.Each = null; h.R2 = 0; h.Now.Skate = 1;
            if (jump) { h.Now.Jump = 1; h.Ride(0.35); }
            else for (int n = 0; n < 42; n++)
            {
                i.Skate = i.Brake = true; i.BrakeDepth = 1; i.AcrossRight = i.AcrossLeft = 0;
                h.R.Update(DT, i);
            }
            Assert.That(h.Falls.Count, Is.EqualTo(tipped ? 0 : 1));
            if (tipped) Assert.That((h.R.Triggers.Flat, h.R.BrakeAmt > 0.5), Is.EqualTo(jump ? (true, false) : (false, true)));
        }

        /// <summary>pressed mid spin it is a butter once his weight is on the end, from where the board is</summary>
        [Test]
        public void APressMakesItAButter()
        {
            var h = Mid(40);
            h.Press(1);
            h.Ride(0.05, s => { s.Now.Skate = 1; s.R2 = 1; });
            Assert.That(h.R.Triggers.Flat, "his weight is still over both feet");
            h.Ride(0.6, NoSnap(s => { s.Now.Skate = 1; s.R2 = 1; }));
            Assert.That((h.R.Triggers.Flat, h.R.Triggers.Buttering, h.R.BrakeSide), Is.EqualTo((false, true, 0.0)));
            Assert.That(h.Tricks, Is.Empty);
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
        public void ABumpIntoTheAirNamesItOnceAndGivesTheAirOnlyTheRest()
        {
            var h = Mid(200);
            double turned = h.R.Triggers.Turned / D;
            h.R.Vz += 3; h.R.OnGround = false;
            h.Step();
            Assert.That(h.Tricks, Is.EqualTo(new[] { "Surface 180 to switch" }));
            Assert.That((h.R.Triggers.Buttering, h.R.Triggers.Flat, h.R.BrakeSide), Is.EqualTo((false, false, 0.0)));
            Assert.That(h.R.Spin / D, Is.EqualTo(turned - 180).Within(6));
        }

        /// <summary>down with the board across, O and a trigger held: it goes on from there, and nothing fills as the landing settles</summary>
        [Test]
        public void ALandingSettlesFirst()
        {
            var h = Mid(30, 17);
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
            Assert.That(Spin(h, 1, 360, Tip.Wrong, 1).Falls, Is.Empty);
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

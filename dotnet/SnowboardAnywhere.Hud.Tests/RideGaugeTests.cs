using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Sim.Tests;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>
    /// The gauge round the speed: which moment it shows, on which side and for how long, on riders the sim rides with a player's
    /// hands (<see cref="SwingHands"/>), and on readings made up where the sim takes long to get there.
    /// </summary>
    public sealed class RideGaugeTests
    {
        const double Dt = 1.0 / 60, Deg = Math.PI / 180;

        readonly SpeedReadoutState _speed = new SpeedReadoutState();

        static RideReading Up() =>
            new RideReading { Riding = true, Speed = 10, Toe = 1, SinkSpeed = 6, Upright = true, Lined = true, Clean = 20 * Deg };

        void Frames(RideGaugeState g, RideReading now, double seconds)
        {
            for (int i = (int)Math.Round(seconds / Dt); i > 0; i--) g.Update(Dt, now, _speed);
        }

        RideGaugeState After(RideReading now, double seconds = 1)
        {
            var g = new RideGaugeState();
            Frames(g, now, seconds);
            return g;
        }

        // ---------------------------------------------------------------- how often, on real rides

        sealed class Seen
        {
            public double Share;
            public int Shows;
            public readonly HashSet<Moment> Moments = new HashSet<Moment>();
            public SwingHands Hands;
        }

        /// <summary>linked turns of `stick` each `period` s, and what the gauge does over them</summary>
        Seen Turns(On on, double speed, double stick, double period, SnowTriggers how = SnowTriggers.Dig, JumpMode mode = JumpMode.Real)
        {
            var h = new SwingHands(speed, how, on);
            h.R.JumpMode = mode;
            h.R.FallLine = 1;
            var g = new RideGaugeState();
            var seen = new Seen { Hands = h };
            int frames = 0, shown = 0;
            bool was = false;
            h.Each = s => s.X = stick * Math.Sin(Math.PI * s.T / period);
            while (h.T < 20 && h.R.Crashed <= 0)
            {
                h.Step(); h.Step();
                g.Update(Dt, RideReading.Of(h.R, h.R.Z), _speed);
                Assert.That(g.Shown, "up the whole ride");
                if (h.T < 2) continue;
                bool on_ = g.Moment != Moment.None;
                frames++;
                if (on_) { shown++; seen.Moments.Add(g.Moment); }
                if (on_ && !was) seen.Shows++;
                was = on_;
            }
            seen.Share = shown / (double)Math.Max(1, frames);
            TestContext.WriteLine($"{on} v {speed} stick {stick}/{period} s {how} {mode}: shown {seen.Share:P0}, "
                + $"{seen.Shows} times, {string.Join(",", seen.Moments)}; {h.T:F0} s {string.Join(",", h.Falls)}");
            return seen;
        }

        [Test]
        public void ARelaxedRunHasNoWords([Values] bool powder, [Values] JumpMode mode, [Values] SnowTriggers how)
        {
            Assert.That(Turns(powder ? On.Powder : On.Groomer, 8, 0.3, 2, how, mode).Share, Is.Zero);
            Assert.That(Turns(powder ? On.Powder : On.Groomer, 10, 0.5, 2, how, mode).Share, Is.Zero);
        }

        [Test]
        public void AHardRunNamesTheEdgeAndNeverFlickers([Values] bool powder, [Values] JumpMode mode, [Values] SnowTriggers how)
        {
            var hard = Turns(powder ? On.Powder : On.Groomer, 14, 1, 1.4, how, mode);
            Assert.That(hard.Hands.T, Is.GreaterThan(6), "he rides long enough to tell");
            Assert.That(hard.Share, Is.GreaterThan(0.8));
            Assert.That(hard.Shows, Is.EqualTo(1), "one long show through every edge change");
        }

        [Test]
        public void IceShowsWhatAGroomerHides()
        {
            Turns(On.Ice, 8, 0.3, 2);
            Assert.That(Turns(On.Ice, 10, 0.5, 2).Share, Is.GreaterThan(Turns(On.Groomer, 10, 0.5, 2).Share));
        }

        [Test]
        public void TheTriggersPressDecides()
        {
            bool Shows(double trigger)
            {
                var h = new SwingHands(14, SnowTriggers.Dig) { L2 = trigger };
                var g = new RideGaugeState();
                bool shown = false;
                while (h.T < 3) { h.Step(); g.Update(Plane.DT, RideReading.Of(h.R, h.R.Z), _speed); shown |= g.Moment == Moment.Grip; }
                return shown;
            }
            Assert.That(Shows(0.4), Is.False, "a light one only slows him");
            Assert.That(Shows(1), Is.True, "all the way in digs");
        }

        [Test]
        public void ItsEdgeStaysOnOneSideWhenItOutlivesItsMomentWithTheBoardTurnedRound()
        {
            var g = After(Up());
            var now = Up(); now.CatchRisk = 3; now.CatchSide = 1; now.Turn = Math.PI;
            Frames(g, now, 0.5);
            int edge = g.Look.Edge;
            now.CatchRisk = 0;
            for (int i = 0; i < 6; i++)
            {
                g.Update(Dt, now, _speed);
                Assert.That((g.Moment, g.Look.Edge), Is.EqualTo((Moment.Catch, edge)));
            }
        }

        // ---------------------------------------------------------------- at rest

        [Test]
        public void ItFillsFromTheFirstBitOfEdge([Values(-1, 1)] int side)
        {
            var g = After(Up());
            Assert.That((g.Shown, g.Look.Arc.A.To - g.Look.Arc.A.From, g.Look.Edge, g.Look.Board, g.Word), Is.EqualTo((true, 0.0, 0, 0.0, "")), "flat");
            double last = 0;
            foreach (double grip in new[] { 0.08, 0.2, 0.4, 0.55, 0.7, 0.84 })
            {
                var now = Up(); now.Grip = side * grip;
                Frames(g, now, 1);
                double fill = side > 0 ? g.Look.Arc.A.To : -g.Look.Arc.A.From;
                Assert.That(fill, Is.GreaterThan(last)); last = fill;
                Assert.That((g.Look.Edge, g.Look.Arc.A.Tone, g.Word), Is.EqualTo((side, Tone.Good, grip < 0.6 ? "" : side > 0 ? "TOE" : "HEEL")));
            }
        }

        [Test]
        public void EveryMomentHandsTheArcOverWithAnEase()
        {
            var ahead = new JumpAhead();
            ahead.Judge(JumpShape.Build(JumpSize.Medium, 0, 0, 0, 15), 16);
            var jump = new SpeedReadoutState();
            var g = new RideGaugeState();
            var seen = new HashSet<Moment>();
            GaugeLook was = default;
            var said = Moment.None;
            for (int i = 0; i < 60 * 14; i++)
            {
                double t = i * Dt;
                var now = Up();
                now.Grip = t < 2 ? 0.5 : t < 3 || t > 12 ? 0.8 : 0.2;
                now.InAir = t > 4 && t < 5; now.Spin = 2; now.Off = 0.5;
                if (now.InAir) now.Grip = 0;
                now.NoseSink = t > 7 && t < 8 ? 0.5 : 0;
                now.Lost = t > 10 && t < 11 ? 1 : 0;
                jump.Update(Dt, 10, false, t > 5.5 && t < 6.5 ? ahead : null);
                g.Update(Dt, now, jump);
                var look = g.Look;
                bool grips = (said == Moment.None || said == Moment.Grip) && (g.Moment == Moment.None || g.Moment == Moment.Grip);
                if (i > 0 && (g.Moment == said || grips))
                    Assert.That(Math.Abs(look.Arc.A.To - was.Arc.A.To), Is.LessThan(16), $"{t:F2} s {g.Moment}: the fill moves, it never cuts");
                else if (g.Moment == Moment.Lost) Assert.That(look.Mix, Is.EqualTo(1), "a warning does not wait");
                else if (i > 0) Assert.That((look.Mix < 0.2, look.Was), Is.EqualTo((true, was.Arc)), $"{said} to {g.Moment}");
                seen.Add(g.Moment); was = look; said = g.Moment;
            }
            Assert.That(seen, Is.SupersetOf(new[] { Moment.None, Moment.Lost, Moment.Air, Moment.Jump, Moment.Grip, Moment.Powder }));
            Assert.That(was.Mix, Is.EqualTo(1));
        }

        [Test]
        public void AFallThatIsNoEdgesFaultKeepsItUpAndQuiet()
        {
            var h = new SwingHands(12, SnowTriggers.Dig).Ride(1);
            h.R.Crash(2);
            var now = RideReading.Of(h.R, h.R.Z);
            var g = After(now);
            Assert.That((now.Lost, g.Shown, g.Moment), Is.EqualTo((0.0, true, Moment.None)));
        }

        [TestCase(0.0, 0.05)]
        [TestCase(0.4, 1.0)]
        public void HowOftenItIsPaintedAndWhatAFrameCosts(double stick, double most)
        {
            var h = new SwingHands(10, SnowTriggers.Dig) { Each = s => s.X = stick * Math.Sin(Math.PI * s.T / 2) };
            h.R.FallLine = 1;
            var g = new RideGaugeState();
            int frames = 0, paints = 0;
            var clock = new System.Diagnostics.Stopwatch();
            GaugeLook drawn = default;
            while (h.T < 12)
            {
                h.Step(); h.Step();
                if (h.T > 2) clock.Start();
                g.Update(Dt, RideReading.Of(h.R, h.R.Z), _speed);
                bool paint = !g.Look.Equals(drawn);
                clock.Stop();
                drawn = g.Look;
                if (h.T <= 2) continue;
                frames++;
                if (paint) paints++;
            }
            TestContext.WriteLine($"stick {stick}: painted on {paints} of {frames} frames, {clock.Elapsed.TotalMilliseconds * 1000 / frames:F2} us a frame");
            Assert.That(paints / (double)frames, Is.LessThanOrEqualTo(most));
        }

        // ---------------------------------------------------------------- sides

        [Test]
        public void TheArcFillsToTheEdgeHeIsOnAndTheWordIsHisToesOrHeels([Values] bool goofy, [Values(-1, 1)] int turn)
        {
            var h = new SwingHands(14, SnowTriggers.Classic) { X = turn };
            h.R.Goofy = goofy;
            var g = new RideGaugeState();
            for (int i = 0; i < 60; i++) { h.Step(); h.Step(); g.Update(Dt, RideReading.Of(h.R, h.R.Z), _speed); }
            Assert.That(g.Moment, Is.EqualTo(Moment.Grip));
            var z = g.Look.Arc.A;
            Assert.That(turn > 0 ? (z.From == 0 && z.To > 30) : (z.To == 0 && z.From < -30), Is.True, $"{z.From} to {z.To}");
            Assert.That(g.Look.Edge, Is.EqualTo(turn), "the lit edge");
            Assert.That(g.Word, Is.EqualTo((turn > 0) != goofy ? "TOE" : "HEEL"));
            Assert.That(g.Near, Is.EqualTo(g.WordTone == Tone.Caution));

            // his board turned round under him: the same edge, in the same place on the screen
            var before = (g.Look.Edge, g.Look.Board, z.To > 0);
            string word = g.Word;
            h.R.TurnRound();
            g.Update(Dt, RideReading.Of(h.R, h.R.Z), _speed);
            TestContext.WriteLine($"{before} {word} -> {g.Look.Edge} {g.Look.Board} {g.Look.Arc.A.From}..{g.Look.Arc.A.To} {g.Word}");
            Assert.That(g.Look.Board, Is.EqualTo(before.Board).Within(5), "the picture does not spin");
            Assert.That((g.Look.Edge, g.Word), Is.EqualTo((before.Edge, word)), "and the same edge is lit, toes or heels");
        }

        [Test]
        public void OnSkisTheEdgesAreLeftAndRight()
        {
            var now = Up(); now.Toe = 0; now.Grip = -0.8;
            var g = After(now);
            Assert.That((g.Word, g.Look.Skis), Is.EqualTo(("LEFT", true)));
        }

        [Test]
        public void TheEdgeThatCatchesIsTheOneTheSimTrips([Values(-1, 1)] int side)
        {
            var h = new SwingHands(9, SnowTriggers.Classic);
            var r = h.R;
            r.FallLine = 1;
            RideReading last = default;
            string toast = null;
            var g = new RideGaugeState();
            bool warned = false;
            r.Fell += why => toast = LandingText.Fall(r, why, null);
            // sliding sideways with the board flat, the way an edge catches
            r.Heading = r.BoardYaw = side * 80 * Deg;
            for (int i = 0; i < 1200 && r.Crashed <= 0; i++)
            {
                r.Heading = r.BoardYaw = r.TravelYaw + side * 70 * Deg;
                r.Edge = r.EdgeTarget = -side * 0.1; // the edge he slides toward is down
                r.Update(Plane.DT, new Input());
                if (r.Crashed > 0) break;
                last = RideReading.Of(r, r.Z);
                g.Update(Plane.DT, last, _speed);
                warned |= g.Moment == Moment.Catch;
            }
            Assert.That(h.Falls, Is.EqualTo(new[] { FallReason.Catch }));
            Assert.That(warned, Is.True, "he was told");
            Assert.That(Math.Sign(last.CatchSide), Is.EqualTo(Math.Sign(r.CrashSide)), "of the edge that then caught");
            Assert.That(g.Word, Is.EqualTo(r.CrashSide > 0 ? "TOE EDGE!" : "HEEL EDGE!"));
            Assert.That(toast, Is.EqualTo(r.CrashSide > 0 ? "Caught your toe edge" : "Caught your heel edge"));
        }

        [Test]
        public void ACatchIsAmberAndWideOnItsSide()
        {
            var now = Up(); now.CatchRisk = 0.6; now.CatchSide = -1;
            var g = After(now, Dt);
            Assert.That((g.Moment, g.Word, g.WordTone, g.Look.Edge), Is.EqualTo((Moment.Catch, "HEEL EDGE!", Tone.Alarm, -1)));
            Assert.That((g.Look.Arc.A.From, g.Look.Arc.A.Tone), Is.EqualTo((-60.0, Tone.Alarm)));
            now.CatchRisk = 0.3; Frames(g, now, 2);
            Assert.That(g.Moment, Is.EqualTo(Moment.Catch), "it goes at half of where it came");
            now.CatchRisk = 0.2; Frames(g, now, 1);
            Assert.That(g.Moment, Is.EqualTo(Moment.None));
            now.CatchRisk = 0; now.Hang = 0.5; Frames(g, now, 0.1);
            Assert.That(g.Moment, Is.EqualTo(Moment.Catch), "a butter hung on its edge");
        }

        [Test]
        public void SwungAcrossAgainstAHardCarveTheToastNamesIt([Values(-1, 1)] int stick)
        {
            var h = new SwingHands(15, SnowTriggers.Dig);
            string toast = null;
            h.R.Fell += why => toast = LandingText.Fall(h.R, why, null);
            // only the squat's hard carve catches: from an ordinary one stick and trigger add up
            h.Ride(1.6, s => { s.Now.Grab = 1; s.X = stick; (stick > 0 ? ref s.L2 : ref s.R2) = s.T > 0.8 ? 0.8 : 0; });
            Assert.That(h.Falls, Is.EqualTo(new[] { FallReason.Catch }));
            Assert.That(toast, Is.EqualTo(h.R.CatchSide > 0 ? "Caught your toe edge" : "Caught your heel edge"));
            Assert.That(h.R.CatchSide, Is.EqualTo(h.R.CrashSide));
        }

        // ---------------------------------------------------------------- one at a time

        [Test]
        public void TheOneThatMattersMostShows()
        {
            var ahead = new JumpAhead();
            ahead.Judge(JumpShape.Build(JumpSize.Medium, 0, 0, 0, 15), 16);
            var jump = new SpeedReadoutState();
            jump.Update(Dt, 10, false, ahead);
            var now = Up();
            now.Grip = 0.7; now.NoseSink = 0.5; now.CatchRisk = 1; now.CatchSide = 1;
            now.InAir = true; now.Spin = 1;
            var g = new RideGaugeState();
            Moment Next() { for (int i = 0; i < 120; i++) g.Update(Dt, now, jump); return g.Moment; }
            Assert.That(Next(), Is.EqualTo(Moment.Air)); now.InAir = false;
            Assert.That(Next(), Is.EqualTo(Moment.Catch)); now.CatchRisk = 0;
            Assert.That(Next(), Is.EqualTo(Moment.Jump)); jump.Update(Dt, 10, false, null);
            Assert.That(Next(), Is.EqualTo(Moment.Powder)); now.Grip = 0.9;
            Assert.That(Next(), Is.EqualTo(Moment.Grip), "near the limit it goes over the nose"); now.NoseSink = 0; now.Grip = 0.7;
            Assert.That(Next(), Is.EqualTo(Moment.Grip)); now.Grip = 0;
            Assert.That(Next(), Is.EqualTo(Moment.None));
            now.CatchRisk = 1; g.Update(Dt, now, jump);
            Assert.That(g.Moment, Is.EqualTo(Moment.Catch), "and at once when it comes");
            now.Riding = false; g.Update(Dt, now, jump);
            Assert.That((g.Moment, g.Shown), Is.EqualTo((Moment.None, false)), "on foot, on a lift or in a replay it is gone at once");
        }

        [Test]
        public void ABumpsKnockSaysNothingAndNeitherDoesABoardStoodOnItsBrake()
        {
            var now = Up(); now.Grip = 1;
            var knock = After(now, 0.1);
            Assert.That((knock.Moment, knock.Word, knock.Look.Arc.A.Tone), Is.EqualTo((Moment.None, "", Tone.Good)));
            Assert.That(After(now, 0.3).Moment, Is.EqualTo(Moment.Grip));
            now.Speed = 1;
            Assert.That(After(now, 2).Moment, Is.EqualTo(Moment.None));
        }

        [Test]
        public void GripNearItsLimitIsAmberAndLettingGoSaysSo()
        {
            var now = Up(); now.Grip = 0.7;
            var g = After(now);
            Assert.That((g.Look.Arc.A.Tone, g.Word), Is.EqualTo((Tone.Good, "TOE")));
            Assert.That(g.Look.Arc.Middle, "a bar from the middle, not the landing's band and marker");
            now.Grip = 0.86; Frames(g, now, 0.5);
            Assert.That((g.Look.Arc.A.Tone, g.Look.EdgeTone, g.Word), Is.EqualTo((Tone.Caution, Tone.Caution, "TOE")));
            now.Grip = 0.8; Frames(g, now, 0.5);
            Assert.That(g.Near, Is.True, "held on the edge of it");
            now.Grip = 0.7; Frames(g, now, 0.5);
            Assert.That(g.Near, Is.False);

            // a real wash-out: hard on the edge on ice
            var h = new SwingHands(16, SnowTriggers.Classic, On.Ice) { X = 1 };
            h.Each = s => s.Now.Grab = 1;
            h.R.FallLine = 1;
            g = new RideGaugeState();
            var words = new List<string>();
            while (h.T < 6 && h.R.Crashed <= 0)
            {
                h.Step();
                g.Update(Plane.DT, RideReading.Of(h.R, h.R.Z), _speed);
                if (g.Moment == Moment.Grip) words.Add(g.Word);
            }
            TestContext.WriteLine($"{string.Join(",", h.Falls)} at {h.T:F2} s: {string.Join(" ", words.Distinct())}");
            Assert.That(h.Falls, Is.EqualTo(new[] { FallReason.Washout }));
            Assert.That(words.Last(), Is.EqualTo("LETTING GO"));
            var last = g.Look.Edge;
            g.Update(Plane.DT, RideReading.Of(h.R, h.R.Z), _speed);
            Assert.That((g.Moment, g.Word, g.WordTone), Is.EqualTo((Moment.Lost, "TOE EDGE", Tone.Failed)), "gone: red, at once");
            Assert.That((g.Look.Edge, g.Look.Arc.A.Tone, g.Look.Mix), Is.EqualTo((last, Tone.Failed, 1.0)), "the edge he was on");
            var down = RideReading.Of(h.R, h.R.Z);
            Frames(g, down, 2);
            Assert.That((g.Shown, g.Moment, g.Look.Arc.A.To, g.Look.Board), Is.EqualTo((true, Moment.None, 0.0, 0.0)), "then quiet, still there");
        }

        // ---------------------------------------------------------------- the air

        /// <summary>let go from `up` m over the slope, turned `spin` and `flip` (deg)</summary>
        static Rider Flying(double spin, double flip = 0, double up = 3)
        {
            var h = new SwingHands(12, SnowTriggers.Classic);
            var r = h.R;
            r.OnGround = false; r.Z += up; // with his travel along the slope
            r.Spin = spin * Deg; r.Heading += spin * Deg; r.BoardYaw = r.Heading; r.TravelYaw += spin * Deg;
            r.Flip = flip * Deg;
            return r;
        }

        [Test]
        public void TheGreenIsWhereTheSimLandsHimClean(
            [Values(0, 15, 25, 40, 57, 90, 110, 140, 155, 165, 180, 230, 300, 335, 345, 360, -15, -50, -110, -165)] int spin,
            [Values(0, 30, 50, 330)] int flip)
        {
            var r = Flying(spin, flip, 0.05);
            LandingQuality? how = null;
            r.Landed += l => how = l.Quality;
            var now = RideReading.Of(r, r.Pack.groundHeight(r.X, r.Y));
            for (int i = 0; i < 60 && how == null; i++) r.Update(Plane.DT, new Input());
            Assert.That(now.Lined && now.Upright, Is.EqualTo(how == LandingQuality.Clean), $"off {now.Off / Deg:F0}: {how}");
        }

        [Test]
        public void HardlySpunIsCleanWhateverHisLine()
        {
            var r = Flying(0, 0, 0.05);
            r.Heading += 70 * Deg; // off a lip already across his travel
            LandingQuality? how = null;
            r.Landed += l => how = l.Quality;
            Assert.That(RideReading.Of(r, r.Z).Lined, Is.True);
            for (int i = 0; i < 60 && how == null; i++) r.Update(Plane.DT, new Input());
            Assert.That(how, Is.EqualTo(LandingQuality.Clean));
        }

        [TestCase(100, "TURN MORE")]
        [TestCase(-100, "TURN MORE")]
        [TestCase(80, "TURN BACK")]
        [TestCase(170, "")]
        public void TheWordComesNearTheSnowAndSaysWhichWay(int spin, string word)
        {
            RideGaugeState At(double up)
            {
                var r = Flying(spin, 0, up);
                return After(RideReading.Of(r, r.Pack.groundHeight(r.X, r.Y)), 0.2);
            }
            var g = At(0.5);
            Assert.That((g.Moment, g.Word), Is.EqualTo((Moment.Air, word)));
            Assert.That(At(12).Word, Is.Empty, "high up there is time");
            double off = Math.IEEERemainder(spin, 180);
            Assert.That(g.Look.Arc.Marker, Is.EqualTo(off * 60 / 90).Within(0.3));
            Assert.That(Math.Abs(g.Look.Arc.Marker) < g.Look.Arc.A.To, Is.EqualTo(word == ""), "the marker is in the green when it lands");
        }

        [Test]
        public void AFlipOutIsNeverGreen()
        {
            RideGaugeState At(double flip) { var r = Flying(0, flip, 0.5); return After(RideReading.Of(r, r.Pack.groundHeight(r.X, r.Y)), 0.2); }
            Assert.That((At(200).Word, At(200).Look.Arc.A.Tone), Is.EqualTo(("FINISH THE FLIP", Tone.None)));
            Assert.That(At(-90).Word, Is.EqualTo("LEVEL OUT"));
            Assert.That((At(350).Word, At(350).Look.Arc.A.Tone), Is.EqualTo(("", Tone.Good)));
        }

        /// <summary>coming down too hard on straight legs has the gauge with no trick at all; a squat gives it back</summary>
        [Test]
        public void AHardLandingAheadSaysGetLow()
        {
            var r = Flying(0);
            RideReading Read() => RideReading.Of(r, r.Pack.groundHeight(r.X, r.Y));
            var g = After(Read(), 0.1);
            Assert.That((g.Moment, g.Word, g.WordTone), Is.EqualTo((Moment.Air, "GET LOW", Tone.Alarm)));
            r.Update(Plane.DT, new Input { Squat = true });
            Frames(g, Read(), 0.5);
            Assert.That((g.Moment, g.Word), Is.EqualTo((Moment.None, "")));
            r = Flying(0, 180);
            Assert.That(After(Read(), 0.1).Word, Is.Not.EqualTo("GET LOW"), "upside down no squat saves him");
            r = Flying(0);
            r.JumpMode = JumpMode.Arcade;
            Assert.That(After(Read(), 0.1).Moment, Is.EqualTo(Moment.None));
        }

        [Test]
        public void AStraightAirAndOneOntoARailAreQuiet()
        {
            var r = Flying(0, up: 1.5);
            r.GripUsed = 1; r.CatchRisk = 5; r.NoseSink = 1; // what the snow left behind
            var g = After(RideReading.Of(r, 0));
            Assert.That((g.Shown, g.Moment, g.Word, g.Look.Arc.A.To, g.Look.Edge), Is.EqualTo((true, Moment.None, "", 0.0, 0)));
            r = Flying(90);
            r.Rail.Asked = true;
            Assert.That(After(RideReading.Of(r, 0)).Moment, Is.EqualTo(Moment.None));
        }

        // ---------------------------------------------------------------- powder, rail

        [Test]
        public void TheNoseSinksWhereTheSimSinksIt()
        {
            var h = new SwingHands(9, SnowTriggers.Classic, On.Powder);
            var g = new RideGaugeState();
            bool shown = false;
            double slowest = double.PositiveInfinity;
            h.R.Vx = h.R.Vy = 0;
            for (int i = 0; i < 1200 && h.R.Crashed <= 0; i++)
            {
                double hold = 3; // held at 3 m/s: far too slow for deep snow
                h.R.Vy = hold; h.R.Vz = -Math.Tan(SwingHands.Slope * Deg) * hold;
                h.Step();
                g.Update(Plane.DT, RideReading.Of(h.R, h.R.Z), _speed);
                shown |= g.Moment == Moment.Powder;
                slowest = Math.Min(slowest, h.R.Speed);
            }
            Assert.That(shown, Is.True);
            Assert.That((g.Word, g.Look.Nose, g.Look.Arc.A.Tone), Is.EqualTo(("NOSE SINKING", true, Tone.Caution)));
            Assert.That(g.Look.Arc.Marker, Is.LessThan(g.Look.Arc.A.To), "his speed is under the one that sinks");
            Assert.That(h.R.SinkSpeed, Is.InRange(3, 12));
        }

        [Test]
        public void NoNumberBreaksNothing()
        {
            double nan = double.NaN;
            var now = new RideReading { Riding = true, Speed = nan, Turn = nan, Grip = nan, CatchRisk = nan, Hang = nan, NoseSink = nan, SinkSpeed = nan, Toe = 1 };
            Assert.That(After(now).Moment, Is.EqualTo(Moment.None));
            now.InAir = true; now.Spin = 2; now.Off = nan; now.ToSnow = nan;
            var g = After(now);
            foreach (double v in new[] { g.Look.Arc.Marker, g.Look.Board, g.Look.Arc.A.To }) Assert.That(v, Is.Not.NaN);
            now = Up(); now.Grip = 0.9;
            Frames(g, now, 1);
            Assert.That(g.Look.Board, Is.Not.NaN, "and it is over once the number is back");
        }

        // ---------------------------------------------------------------- drawing

        [Test]
        public void TheBoardTurnsSmoothlyTheShortWay()
        {
            var now = Up(); now.InAir = true; now.Spin = 2;
            var g = new RideGaugeState();
            double last = 0;
            for (int i = 0; i < 120; i++)
            {
                double turn = i * 6 * Deg; // a full turn a second
                now.Turn = Math.IEEERemainder(turn, 2 * Math.PI);
                g.Update(Dt, now, _speed);
                if (i > 0) Assert.That(Math.Abs(Math.IEEERemainder(g.Look.Board - last, 360)), Is.LessThan(8), $"frame {i}");
                last = g.Look.Board;
            }
        }

        [Test]
        public void ALookAtRestIsNotDrawnAgainAndAFrameMakesNoGarbage()
        {
            var now = Up(); now.Grip = 0.7; now.Turn = 0.1;
            var g = After(now, 3);
            var look = g.Look;
            g.Update(Dt, now, _speed);
            Assert.That(g.Look.Equals(look), Is.True);

            var h = new SwingHands(14, SnowTriggers.Dig);
            void Frame(int i)
            {
                now.InAir = i % 40 > 30; now.Spin = 2; now.CatchRisk = i % 40 == 20 ? 1 : 0; now.Grip = Math.Sin(i * 0.1);
                g.Update(Dt, now, _speed);
                RideReading.Of(h.R, 0);
            }
            for (int i = 0; i < 200; i++) Frame(i);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) Frame(i);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        }

        [TestCase(true, 1080f, 142f / 1080)]
        [TestCase(true, 720f, 142f / 720)] // 1080p at UI scale 1.5
        [TestCase(true, 300f, 0.3f)]
        [TestCase(true, 0f, 0f)]
        [TestCase(true, float.NaN, 0f)]
        [TestCase(false, 1080f, 0f)]
        public void TheCameraLeavesRoomForTheGaugeInAnyWindow(bool gauge, float height, float share) =>
            Assert.That(RideGaugeState.Room(gauge, height), Is.EqualTo(share).Within(1e-6f));

        // ---------------------------------------------------------------- falls

        [Test]
        public void AFallSaysWhyWhereTheSimKnows()
        {
            var rider = new Rider(new PlaneGround(15), null);
            Assert.That(LandingText.Fall(rider, FallReason.Rail, null), Is.EqualTo("Hung up on the rail"));
            Assert.That(LandingText.Fall(rider, FallReason.TipOff, null), Is.EqualTo("Tipped off the rail"));
            Assert.That(LandingText.Fall(rider, FallReason.Washout, null), Is.Null, "it has its own toast");
            Assert.That(LandingText.Fall(rider, FallReason.Crash, null), Is.Null, "nothing known, nothing said");
            rider.LastHit = "wall";
            Assert.That(LandingText.Fall(rider, FallReason.Crash, null), Is.EqualTo("Hit something solid"));
            rider.LastHit = "rider";
            Assert.That(LandingText.Fall(rider, FallReason.Crash, null), Is.EqualTo("Ran into another rider"));
        }
    }
}

using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.BoardBench;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Each type of board does what it is for, against the others, and the plain one is left as it was.</summary>
    public class BoardTuneTests
    {
        static readonly Feel Park = BoardTune.For(BoardType.Park), Mountain = BoardTune.For(BoardType.AllMountain),
            Surfer = BoardTune.For(BoardType.PowderSurfer), Freestyle = BoardTune.For(BoardType.Freestyle), Ridge = BoardTune.For(BoardType.AllMountainFreestyle);

        [Test]
        public void ThePlainBoardTakesNoNumbersAndNoKnobs()
        {
            Assert.That(BoardTune.For(BoardType.Plain), Is.Null);
            Assert.That(BoardTune.Parse("hold=0.5,float=3", BoardType.Plain), Is.Null);
            Assert.That(new Rider(new PlaneGround(10), null).Feel, Is.SameAs(Tuning.FeelBoard));
        }

        [TestCase(Discipline.Ski, JumpMode.Real), TestCase(Discipline.Board, JumpMode.Arcade)]
        public void SkisAndArcadeRideAsWithNoBoard(Discipline on, JumpMode mode)
        {
            Rider Ride(Feel board)
            {
                var r = carveStart(15, 12, 0, on);
                r.JumpMode = mode; r.Board = board;
                var i = input();
                for (int k = 0; k < 600; k++)
                {
                    i.Steer = Math.Sin(k * DT * 3); i.Squat = k % 200 > 120;
                    i.JumpHeld = k % 240 < 60; i.JumpReleased = k % 240 == 60;
                    r.Update(DT, i);
                }
                return r;
            }
            Assert.That(RiderState.Differences(RiderState.Of(Ride(null)), RiderState.Of(Ride(Surfer))), Is.EqualTo(new[] { "Board" }));
        }

        [Test]
        public void TheAllMountainCarvesHarderThanThePark([Values(15, 22)] double v, [Values(Turning.Squat, Turning.Trigger)] Turning how)
        {
            Carved a = Carve(Mountain, v, how: how), b = Carve(Park, v, how: how);
            Assert.That(a.Fell || b.Fell, Is.False);
            Assert.That(a.Pull, Is.GreaterThan(b.Pull + 0.15), "g: more than its grip alone gives");
            Assert.That(a.Radius, Is.LessThan(b.Radius), "m");
        }

        /// <summary>the wide board's edge stays in where the park board's throws him</summary>
        [Test]
        public void TheAllMountainStillCarvesASquatAtNinetyKilometresAnHour() =>
            Assert.That((Carve(Mountain, 25, how: Turning.Squat).Fell, Carve(Park, 25, how: Turning.Squat).Fell), Is.EqualTo((false,
                true)));

        [Test]
        public void TheAllMountainHoldsIceBest()
        {
            double a = Carve(Mountain, 12, On.Ice).Pull;
            Assert.That(a, Is.GreaterThan(Carve(null, 12, On.Ice).Pull).And.GreaterThan(Carve(Park, 12, On.Ice).Pull));
            Assert.That(a, Is.GreaterThan(Carve(Surfer, 12, On.Ice).Pull));
        }

        /// <summary>earned by a full stick and given back by easing it: never a fall, never by chance</summary>
        [Test]
        public void TheSurferSlidesFirstAndComesBack([Values(15, 20)] double v)
        {
            double at = LetsGoAt(Surfer, v);
            Assert.That(at, Is.LessThanOrEqualTo(1).And.LessThan(LetsGoAt(Park, v)).And.LessThan(LetsGoAt(Mountain, v)), "the stick it lets go at");
            Assert.That(at, Is.GreaterThan(0.6), "an ordinary turn holds");
            var slide = SlidesFor(Surfer, v);
            Assert.That(slide.Fell, Is.False);
            Assert.That(slide.Slip, Is.InRange(8, 35), "degrees: seen, and short of a spin");
            var tight = SlidesFor(BoardTune.Parse("slide=1", BoardType.PowderSurfer), v);
            Assert.That(slide.Slip, Is.GreaterThan(tight.Slip + 1), "its tail goes further out for the same turn");
            Assert.That(slide.Seconds, Is.LessThan(0.8), "back in line once he eases off");
        }

        [Test]
        public void ASquattedCarveOnTheSurferDoesNotWashOutOnAGroomer([Values(15, 22)] double v) =>
            Assert.That(Carve(Surfer, v, how: Turning.Squat).Fell, Is.False);

        /// <summary>slow, the cap on a hard carve is what holds it back, not its grip</summary>
        [Test]
        public void ASquattedCarveOnTheSurferPullsLess() =>
            Assert.That(Carve(Surfer, 8, how: Turning.Squat).Pull, Is.LessThan(Carve(Mountain, 8, how: Turning.Squat).Pull - 0.1), "g");

        [Test]
        public void TheSurferKeepsItsSpeedInDeepSnow()
        {
            double best = Math.Max(Coasts(Park, 12, 10, 3), Coasts(Mountain, 12, 10, 3));
            Assert.That(Coasts(Surfer, 12, 10, 3), Is.GreaterThan(best + 0.3), "m/s");
            Assert.That(RunsOut(Surfer), Is.GreaterThan(1.2 * Math.Max(RunsOut(Park), RunsOut(Mountain))), "m");
        }

        /// <summary>a slide is part of how it turns, not a brake: it costs less than the same board's first numbers did</summary>
        [Test]
        public void TheSurferKeepsItsSpeedInASlide()
        {
            var first = BoardTune.For(BoardType.PowderSurfer, version: 1);
            Assert.That(Carve(Surfer, 15).Speed, Is.GreaterThan(Carve(first, 15).Speed + 0.1), "m/s");
        }

        [Test]
        public void OverloadedOnIceTheSurferSlidesBeforeHeGoesDown()
        {
            Assert.That(StaysUp(null, 15), Is.LessThan(3), "the plain board washes out");
            Assert.That(StaysUp(Surfer, 15), Is.GreaterThan(StaysUp(null, 15)));
        }

        [Test]
        public void TheAllMountainPaysForItsEdge()
        {
            Assert.That(Across(Mountain, 15), Is.GreaterThan(Across(Park, 15)), "s, edge to edge");
            Assert.That(Swings(Mountain, 15), Is.GreaterThan(Swings(null, 15)), "s, the board thrown across");
            Assert.That(Swings(null, 15), Is.GreaterThan(Swings(Surfer, 15)));
            Assert.That(Mountain.Press * Mountain.Catch, Is.GreaterThan(1), "stiffer and sharper: harder to press, readier to catch");
        }

        /// <summary>the real pair: the Custom is the better board for most of the mountain, and the Descendant the easier one to play
        /// on</summary>
        [Test]
        public void TheAllMountainBeatsTheFreestyleAtMostThings([Values(15, 22)] double v)
        {
            Carved a = Carve(Mountain, v, how: Turning.Squat), b = Carve(Freestyle, v, how: Turning.Squat);
            Assert.That(a.Pull, Is.GreaterThan(b.Pull + 0.2), "g, a hard carve");
            Assert.That(Carve(Mountain, 12, On.Ice).Pull, Is.GreaterThan(Carve(Freestyle, 12, On.Ice).Pull + 0.1), "g, on ice");
            Assert.That(RunsOut(Mountain), Is.GreaterThan(RunsOut(Freestyle)), "m, in powder");
            Assert.That(Freestyle.Press, Is.LessThan(Math.Min(Mountain.Press, Park.Press)), "the easiest to press");
            Assert.That(Freestyle.Catch, Is.LessThan(Math.Min(Mountain.Catch, Park.Catch)), "it forgives a flat edge");
            Assert.That(Freestyle.Backward, Is.LessThan(Mountain.Backward), "and rides backward as well");
        }

        /// <summary>both reviews put it near the top on ice and for presses, and short of the best at a carve and at pop</summary>
        [Test]
        public void TheAllMountainFreestyleStandsBetweenThem()
        {
            double Carves(Feel board) => Carve(board, 15, how: Turning.Squat).Pull;
            double Ice(Feel board) => Carve(board, 12, On.Ice).Pull;
            Assert.That(Carves(Ridge), Is.LessThan(Carves(Mountain) - 0.05).And.GreaterThan(Carves(Freestyle) + 0.05), "g, a hard carve");
            Assert.That(Ice(Ridge), Is.LessThan(Ice(Mountain)).And.GreaterThan(Ice(Park)).And.GreaterThan(Ice(null)), "g, on ice");
            Assert.That(Pops(Ridge), Is.LessThan(Pops(Mountain)).And.GreaterThan(Pops(Freestyle)), "m");
            Assert.That(RunsOut(Ridge), Is.GreaterThan(RunsOut(Mountain)).And.LessThan(RunsOut(Surfer)), "m, in powder");
            Assert.That(Ridge.Press, Is.LessThan(Park.Press).And.GreaterThan(Freestyle.Press), "how hard a press is");
        }

        [Test]
        public void ThePopGoesParkMountainFreestyleSurfer()
        {
            double park = Pops(Park), mountain = Pops(Mountain), freestyle = Pops(Freestyle), surfer = Pops(Surfer);
            Assert.That(park, Is.GreaterThan(mountain + 0.03));
            Assert.That(mountain, Is.GreaterThan(freestyle + 0.05), "m: reviews give the Custom excellent pop and the Descendant middling");
            Assert.That(freestyle, Is.GreaterThan(surfer));
            Assert.That(surfer, Is.GreaterThan(0.2), "m, still a jump");
        }

        [Test]
        public void ATwinRidesBackwardAsWellAndTheSurferDoesNot()
        {
            double Loses(Feel board) => Carve(board, 15).Pull - Carve(board, 15, backward: true).Pull;
            Assert.That(Loses(Park), Is.EqualTo(0).Within(0.01));
            Assert.That(Loses(Freestyle), Is.EqualTo(0).Within(0.01));
            Assert.That(Loses(Surfer), Is.GreaterThan(0.08), "g");
        }

        [Test]
        public void ALooseBoardCatchesLessAndASoftOneIsEasierToPress()
        {
            SwingHands Put(Feel board, Action<SwingHands> how)
            {
                var h = new SwingHands(12, SnowTriggers.Dig) { Raw = true };
                h.R.Board = board;
                how(h);
                return h;
            }
            double Catches(Feel board) => Put(board, h => { h.R.Heading = h.R.BoardYaw = 0.8; h.Step(); }).R.CatchRisk;
            Assert.That(Catches(null), Is.GreaterThan(0), "sideways on a flat board");
            Assert.That(Catches(Surfer), Is.EqualTo(Surfer.Catch * Catches(null)).Within(1e-6));
            double Presses(Feel board) => Put(board, h => { h.Press(1); h.Ride(0.8); }).R.Difficulty;
            Assert.That(Presses(Freestyle), Is.LessThan(0.8 * Presses(null)));
        }

        [Test]
        public void TheFirstNumbersAreStillThereToRide()
        {
            var first = BoardTune.For(BoardType.PowderSurfer, version: 1);
            Assert.That(first, Is.Not.SameAs(Surfer));
            Assert.That(BoardTune.Parse("v1", BoardType.PowderSurfer), Is.SameAs(first));
            var f = BoardTune.Parse("v1,slide=2", BoardType.PowderSurfer);
            Assert.That((f.Slide, f.Float), Is.EqualTo((2.0, first.Float)));
            Assert.That(BoardTune.Parse("v1,slide=2", BoardType.Plain), Is.Null);
        }

        [Test]
        public void AKnobMovesOnlyItsOwnNumberAndABadOneIsRefused()
        {
            var f = BoardTune.Parse("slide=2", BoardType.Park);
            Assert.That((f.Slide, f.Hold, f.Pop, f.Sidecut), Is.EqualTo((2.0, Park.Hold, Park.Pop, Park.Sidecut)));
            Assert.That(BoardTune.Parse("", BoardType.Park), Is.SameAs(Park), "applied again it is no change, so the run log starts no part");
            Assert.Throws<FormatException>(() => BoardTune.Parse("grips=2", BoardType.Park));
            Assert.Throws<FormatException>(() => BoardTune.Parse("sidecut=0", BoardType.Park));
        }
    }
}

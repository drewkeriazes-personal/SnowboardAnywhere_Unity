using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.BoardBench;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>Each type of board does what it is for, against the other two, and the plain one is left as it was.</summary>
    public class BoardTuneTests
    {
        static readonly Feel Park = BoardTune.For(BoardType.Park), Mountain = BoardTune.For(BoardType.AllMountain),
            Surfer = BoardTune.For(BoardType.PowderSurfer);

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
            Assert.That(a.Pull, Is.GreaterThan(b.Pull + 0.1), "g");
            Assert.That(a.Radius, Is.LessThan(b.Radius), "m");
        }

        [Test]
        public void TheAllMountainHoldsIceBest()
        {
            double a = Carve(Mountain, 12, On.Ice).Pull;
            Assert.That(a, Is.GreaterThan(Carve(null, 12, On.Ice).Pull).And.GreaterThan(Carve(Park, 12, On.Ice).Pull));
            Assert.That(a, Is.GreaterThan(Carve(Surfer, 12, On.Ice).Pull));
        }

        /// <summary>earned by a full stick and given back by easing it: never a fall, never by chance</summary>
        [Test]
        public void TheSurferSlidesFirstAndComesBack([Values(10, 15, 20)] double v)
        {
            double at = LetsGoAt(Surfer, v);
            Assert.That(at, Is.LessThanOrEqualTo(1).And.LessThan(LetsGoAt(Park, v)).And.LessThan(LetsGoAt(Mountain, v)), "the stick it lets go at");
            Assert.That(at, Is.GreaterThan(0.6), "an ordinary turn holds");
            var slide = SlidesFor(Surfer, v);
            Assert.That(slide.Fell, Is.False);
            Assert.That(slide.Slip, Is.InRange(7, 35), "degrees: seen, and short of a spin");
            Assert.That(slide.Seconds, Is.LessThan(0.8), "back in line once he eases off");
        }

        [Test]
        public void ASquattedCarveOnTheSurferDoesNotWashOutOnAGroomer([Values(15, 22)] double v) =>
            Assert.That(Carve(Surfer, v, how: Turning.Squat).Fell, Is.False);

        [Test]
        public void TheSurferKeepsItsSpeedInDeepSnow()
        {
            double best = Math.Max(Coasts(Park, 12, 10, 3), Coasts(Mountain, 12, 10, 3));
            Assert.That(Coasts(Surfer, 12, 10, 3), Is.GreaterThan(best + 0.3), "m/s");
            Assert.That(RunsOut(Surfer), Is.GreaterThan(1.2 * Math.Max(RunsOut(Park), RunsOut(Mountain))), "m");
        }

        [Test]
        public void ThePopGoesParkMountainSurfer()
        {
            double park = Pops(Park), mountain = Pops(Mountain), surfer = Pops(Surfer);
            Assert.That(park, Is.GreaterThan(mountain));
            Assert.That(mountain, Is.GreaterThan(surfer));
            Assert.That(surfer, Is.GreaterThan(0.2), "m, still a jump");
        }

        [Test]
        public void ATwinRidesBackwardAsWellAndTheSurferDoesNot()
        {
            double Loses(Feel board) => Carve(board, 15).Pull - Carve(board, 15, backward: true).Pull;
            Assert.That(Loses(Park), Is.EqualTo(0).Within(0.01));
            Assert.That(Loses(Surfer), Is.GreaterThan(0.08), "g");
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

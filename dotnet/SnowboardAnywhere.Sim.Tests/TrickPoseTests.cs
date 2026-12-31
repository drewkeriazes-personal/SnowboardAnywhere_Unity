using System;
using System.Linq;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>A recording keeps his tricks: the grab, the press, the brake's swing, the butter and the grind, shown and put back.</summary>
    public class TrickPoseTests
    {
        static readonly JibShape Rail = JibShape.Build(JibType.Rail, JibProfile.Flat, 8, 0, 20, 0, 0, 0);

        static Rider Rider(params JibShape[] jibs)
        {
            var r = new Rider(ParkPlane.Falling(0), null) { Jibs = jibs };
            r.Reset(0, 0, 0);
            return r;
        }

        /// <summary>a rider mid tail press on the rail, 3 m down it, the board across</summary>
        static Rider Sliding()
        {
            var r = Rider(Rail);
            r.X = 0; r.Y = 23; r.Vx = 0; r.Vy = 6; r.Speed = 6; r.TravelYaw = 0; r.BoardYaw = 1.4;
            r.Z = Rail.TopAt(3, out _);
            r.Pressing = true; r.PressDir = -1; r.PressBalance = 0.4; r.Lean = -1;
            r.BrakeSide = 1; r.BrakeAmt = 0.9;
            var g = r.Rail;
            g.Jib = Rail; g.S = 3; g.Dir = 1; g.Speed = 6; g.Time = 0.5; g.Style = GrindStyle.Boardslide; g.Balance = 0.3; g.Asked = true;
            r.BodyWeight = BodyWeight.Of(r);
            return r;
        }

        static Replay Recorded(Rider r, bool grab = false)
        {
            var rp = new Replay();
            for (int i = 0; i < 2; i++) rp.samples.Add(ReplaySample.of(r, false, i * 0.05, grab));
            return rp;
        }

        static Replay ThroughAFile(Replay rp) =>
            AttractTake.parse(AttractTake.Of(rp, 0, 1, "vail", "board", "regular", "Forest").ToJson()).replay;

        [Test]
        public void AGrindComesBackOnItsRail([Values] bool saved)
        {
            var was = Sliding();
            var rp = Recorded(was);
            if (saved) rp = ThroughAFile(rp);
            var r = Rider(Rail);
            rp.overlay(r, rp.at(0.02), r.Pack);
            Assert.That(r.Rail.Jib, Is.SameAs(Rail));
            Assert.That((r.Rail.S, r.Rail.Dir, r.Rail.Style, r.Rail.Asked), Is.EqualTo((3.0, 1.0, GrindStyle.Boardslide, true)));
            Assert.That(r.Rail.Balance, Is.EqualTo(0.3).Within(1e-4));
            Assert.That(Grind.LoadedSide(r), Is.EqualTo(Grind.LoadedSide(was)), "a slide on the loaded end is drawn out along the board");
            Assert.That(Grind.LoadedSide(r), Is.Not.Zero);
            Assert.That(r.BodyWeight.Along, Is.EqualTo(was.BodyWeight.Along).Within(1e-4));
            Assert.That(r.BodyWeight.Work, Is.GreaterThan(0));
            rp.restore(r);
            Assert.That((r.Grinding, r.Pressing, r.BrakeAmt, r.Rail.S, r.Rail.Shown), Is.EqualTo((false, false, 0.0, 0.0, false)));
        }

        [Test]
        public void NoRailThereDrawsHimOffIt([Values] bool elsewhere)
        {
            var rp = Recorded(Sliding());
            var r = elsewhere ? Rider(JibShape.Build(JibType.Box, JibProfile.Flat, 8, 5, 20, 0, 0, 0)) : new Rider(ParkPlane.Falling(0), null);
            rp.overlay(r, rp.at(0), r.Pack);
            Assert.That(r.Grinding, Is.False);
            Assert.That(r.Pressing, Is.True, "the rest of the trick shows");
        }

        [Test]
        public void ALiveGrindIsPutBackWhole()
        {
            var r = Sliding();
            var rp = new Replay();
            rp.samples.Add(new ReplaySample { f = 1, y = 5, vy = 9 });
            rp.overlay(r, rp.at(0), r.Pack);
            Assert.That((r.Grinding, r.Pressing, r.BrakeAmt), Is.EqualTo((false, false, 0.0)), "a sample with no trick is plain riding");
            rp.restore(r);
            var want = Sliding();
            Assert.That((r.Rail.Jib, r.Rail.S, r.Rail.Time, r.Rail.Balance, r.Rail.Style, r.Rail.Asked),
                Is.EqualTo((want.Rail.Jib, want.Rail.S, want.Rail.Time, want.Rail.Balance, want.Rail.Style, want.Rail.Asked)));
            Assert.That((r.Pressing, r.PressDir, r.PressBalance, r.BrakeSide, r.BrakeAmt, r.TravelYaw),
                Is.EqualTo((true, -1.0, 0.4, 1.0, 0.9, 0.0)));
            Assert.That(r.BodyWeight, Is.EqualTo(want.BodyWeight));
        }

        [Test]
        public void AGrabAndAButterSurviveAFile()
        {
            var r = Rider();
            r.Triggers.Flat = r.Triggers.Swung = true; r.Triggers.Turned = 2.2;
            var back = ThroughAFile(Recorded(r, grab: true));
            Assert.That(back.at(0.02).trick.Grab, Is.True);
            var shown = Rider();
            back.overlay(shown, back.at(0.02), shown.Pack);
            Assert.That((shown.Triggers.Flat, shown.Triggers.Swung), Is.EqualTo((true, true)));
            Assert.That(shown.Triggers.Turned, Is.EqualTo(2.2).Within(1e-4));
        }

        [Test]
        public void PlainRidingIsWrittenAsBefore()
        {
            var plain = Recorded(Rider());
            string text = AttractTake.Of(plain, 0, 1, "vail", "board", "regular", "Forest").ToJson();
            foreach (var s in plain.samples) s.trick = null;
            Assert.That(text, Is.EqualTo(AttractTake.Of(plain, 0, 1, "vail", "board", "regular", "Forest").ToJson()));
            Assert.That(AttractTake.parse(text).replay.samples.Select(s => s.trick), Is.All.Null);
        }

        [Test]
        public void APressEasesInAndAGrabSwitches()
        {
            var rp = new Replay();
            var r = Rider();
            rp.samples.Add(ReplaySample.of(r, false, 0));
            r.Pressing = true; r.PressDir = 1; r.PressBalance = 0.8;
            rp.samples.Add(ReplaySample.of(r, false, 0.1, grab: true));
            var shown = Rider();
            rp.overlay(shown, rp.at(0.025), shown.Pack);
            Assert.That((shown.Pressing, shown.PressBalance), Is.EqualTo((false, 0.2)).Using<(bool, double)>((a, b) =>
                a.Item1 == b.Item1 && Math.Abs(a.Item2 - b.Item2) < 1e-9));
            Assert.That(rp.at(0.025).trick.Grab, Is.False);
            Assert.That(rp.at(0.075).trick.Grab, Is.True);
        }

        [Test]
        public void TheRecorderTakesTheGrab()
        {
            var rp = new Replay();
            rp.step(Rider(), false, true);
            Assert.That(rp.samples.Single().trick.Grab, Is.True);
        }
    }
}

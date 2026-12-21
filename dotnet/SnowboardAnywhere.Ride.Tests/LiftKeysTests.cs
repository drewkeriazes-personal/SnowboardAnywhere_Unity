using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>E and the strap key on a riding frame: board, skip, the lift picker, strap in and out.</summary>
    public class LiftKeysTests
    {
        static LiftRide Lifts() => new LiftRide(Flat.Ground, new List<BuildingFeature>(), NoLifts.Instance);

        static Rider StillRider()
        {
            var r = new Rider(Flat.Ground, null);
            r.Reset(0, 0, 0);
            return r;
        }

        [Test]
        public void NoPressNoLiftPickerFrameOrDetachedIsNoInteract()
        {
            var lift = Lifts();
            Assert.AreEqual(LiftPress.None, LiftKeys.Interact(false, lift, false, false, false));
            Assert.AreEqual(LiftPress.None, LiftKeys.Interact(true, null, false, false, false));
            Assert.AreEqual(LiftPress.None, LiftKeys.Interact(true, lift, true, false, false), "the E that picked or closed the picker");
            Assert.AreEqual(LiftPress.None, LiftKeys.Interact(true, lift, false, true, false), "free fly");
            Assert.AreEqual(LiftPress.Interact, LiftKeys.Interact(true, lift, false, false, false));
        }

        [Test]
        public void TwoLiftsInReachOpenThePicker()
        {
            var lift = Lifts();
            lift.canBoard = true;
            lift.choices.Add(new LiftLine());
            Assert.AreEqual(LiftPress.Interact, LiftKeys.Interact(true, lift, false, false, false), "one lift boards");
            lift.choices.Add(new LiftLine());
            Assert.AreEqual(LiftPress.OpenPicker, LiftKeys.Interact(true, lift, false, false, false));
            lift.lift = new LiftLine();
            Assert.AreEqual(LiftPress.Interact, LiftKeys.Interact(true, lift, false, false, false), "riding: E skips, no picker");
        }

        [Test]
        public void OutrunOnALiftBlocksTheSkip()
        {
            var lift = Lifts();
            Assert.AreEqual(LiftPress.Interact, LiftKeys.Interact(true, lift, false, false, true), "off a lift E still boards");
            lift.lift = new LiftLine();
            Assert.AreEqual(LiftPress.None, LiftKeys.Interact(true, lift, false, false, true));
        }

        [Test]
        public void TheStrapKeyUnstrapsAStillRider()
        {
            var keys = new LiftKeys();
            var r = StillRider();
            Assert.True(keys.Strap(true, false, false, false, false, false, r, Lifts()));
            Assert.AreEqual(StrapState.Off, r.StrapState);
            Assert.AreEqual("", keys.BoardMsg);
        }

        [Test]
        public void BoostInOutrunIsNoStrap()
        {
            var r = StillRider();
            Assert.False(new LiftKeys().Strap(true, false, true, true, false, false, r, Lifts()), "L3 boosts the chase");
            Assert.AreEqual(StrapState.None, r.StrapState);
            Assert.True(new LiftKeys().Strap(true, false, true, false, false, false, r, Lifts()), "out of a chase L3 straps");
        }

        [Test]
        public void EStrapsOnlyAwayFromLifts()
        {
            var lift = Lifts();
            lift.nearby = new LiftLine();
            Assert.False(new LiftKeys().Strap(false, true, false, false, false, false, StillRider(), lift));
            Assert.True(new LiftKeys().Strap(true, false, false, false, false, false, StillRider(), lift),
                "the strap key straps by a lift too");
            lift.nearby = null;
            Assert.True(new LiftKeys().Strap(false, true, false, false, false, false, StillRider(), lift));
            Assert.True(new LiftKeys().Strap(false, true, false, false, false, false, StillRider(), null), "no lifts at all");
        }

        [Test]
        public void NeverOnALiftDetachedOrWithoutARider()
        {
            var lift = Lifts();
            lift.lift = new LiftLine();
            var keys = new LiftKeys();
            Assert.False(keys.Strap(true, false, false, false, false, false, StillRider(), lift), "on a lift");
            Assert.False(keys.Strap(true, false, false, false, false, true, StillRider(), Lifts()), "free fly");
            Assert.False(keys.Strap(true, false, false, false, false, false, null, Lifts()), "no session yet");
        }

        [Test]
        public void ThePickersEIsNotAStrap()
        {
            Assert.False(new LiftKeys().Strap(false, true, false, false, true, false, StillRider(), Lifts()));
            Assert.True(new LiftKeys().Strap(true, false, false, false, true, false, StillRider(), Lifts()), "the strap key still works");
        }

        /// <summary>
        /// TS liftboardcheck 2: standing 10 m from a chair's loading point, the strap key unstraps and does not board; once on
        /// foot, E straps in and boards. Each frame runs the riding frame's order (RideModes.Frame: the strap keys, then E,
        /// then the lift in the step).
        /// </summary>
        [Test]
        public void TheStrapKeyInTheZoneUnstrapsAndEStrapsInAndBoards()
        {
            var chair = new LiftLine
            {
                kind = LiftKind.chair, speed = 5, length = 416, bottom = new double[] { 10, 0, 0 }, top = new double[] { 10, 400, 100 },
            };
            var lift = new LiftRide(Flat.Ground, new List<BuildingFeature>(), new OneLift(chair));
            var keys = new LiftKeys();
            var r = StillRider();
            var still = new Input();
            void Frame(bool b, bool e)
            {
                keys.Strap(b, e, false, false, false, false, r, lift);
                bool interact = LiftKeys.Interact(e, lift, false, false, false) == LiftPress.Interact;
                if (!lift.update(r, 1.0 / 60, interact)) r.Update(1.0 / 60, still);
            }

            Frame(false, false);
            Assume.That(lift.canBoard && lift.choices.Count == 1, "in the zone, still");
            Frame(true, false);
            Assert.True(r.Unstrapped && !lift.riding, "the strap key unstraps");
            for (int i = 0; i < 300 && r.StrapState != StrapState.None; i++) Frame(false, false);
            Assert.True(r.IsOnFoot && !lift.riding, "on foot, and the strap key did not board");
            Frame(false, true);
            Assert.True(lift.riding, "E on foot in the zone boards");
            Assert.False(r.IsOnFoot, "strapped in to ride");
            Assert.AreEqual(StrapState.None, r.StrapState);
        }

        /// <summary>one lift, boardable within the range asked</summary>
        sealed class OneLift : ILiftNetwork
        {
            readonly LiftLine _l;
            public OneLift(LiftLine l) => _l = l;
            double From(double x, double y) => Geom2D.Length(_l.bottom[0] - x, _l.bottom[1] - y);
            public LiftLine nearestBoardable(double x, double y, double maxDist) => From(x, y) < maxDist ? _l : null;
            public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) =>
                From(x, y) < maxDist ? new[] { _l } : new LiftLine[0];
            public double rideLength(LiftLine l) => LiftLine.rideLength(l);
            public Vec3 seatAt(LiftLine l, double up, Vec3 o)
            {
                o.x = l.bottom[0]; o.y = l.bottom[1] + up; o.z = 6;
                return o;
            }
        }

        [Test]
        public void ARefusalSaysWhyForAMoment()
        {
            var keys = new LiftKeys();
            var r = StillRider();
            r.OnGround = false;
            Assert.False(keys.Strap(true, false, false, false, false, false, r, Lifts()));
            Assert.AreEqual("land first", keys.BoardMsg);
            keys.Tick(LiftKeys.SayFor - 0.1);
            Assert.AreEqual("land first", keys.BoardMsg);
            keys.Tick(0.2);
            Assert.AreEqual("", keys.BoardMsg);
        }

        [Test]
        public void AStrapClearsTheMessage()
        {
            var keys = new LiftKeys();
            var r = StillRider();
            r.OnGround = false;
            keys.Strap(true, false, false, false, false, false, r, Lifts());
            r.OnGround = true;
            Assert.True(keys.Strap(true, false, false, false, false, false, r, Lifts()));
            Assert.AreEqual("", keys.BoardMsg);
        }
    }
}

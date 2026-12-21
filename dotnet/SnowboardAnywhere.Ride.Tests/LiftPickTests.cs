using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Ride.Tests
{
    /// <summary>
    /// The lift picker's rules on flat snow with two chairs loading 10 m and 20 m from the rider: E opens the picker
    /// nearest first, a pick boards that lift, the frame of a pick or a close is muted and the next one is not, each
    /// mutes the controller buttons held then, and the prompt gets the lift names, keys and pad flag passed in.
    /// </summary>
    public class LiftPickTests
    {
        static readonly LiftLine Near = Line(10), Far = Line(-20);

        FakePicker _view;
        LiftPick _pick;
        LiftRide _lift;
        Rider _rider;
        int _padMutes;

        [SetUp]
        public void InBothZones()
        {
            _view = new FakePicker();
            _padMutes = 0;
            _pick = new LiftPick(_view, l => l == Near ? "Near" : "Far", new FakeKeys(), () => _padMutes++);
            _rider = new Rider(Flat.Ground, null);
            _rider.Reset(0, 0, 0);
            _lift = new LiftRide(Flat.Ground, null, new TwoLifts());
            _lift.update(_rider, 0.1, false);
            Assume.That(_lift.canBoard && _lift.choices.Count == 2, "standing still in both boarding zones");
        }

        /// <summary>a chair loading at (0, <paramref name="y"/>), its cable 400 m north</summary>
        static LiftLine Line(double y) => new LiftLine
        {
            kind = LiftKind.chair, speed = 5, length = 416, bottom = new[] { 0, y, 0 }, top = new[] { 0, y + 400, 100 },
        };

        bool E(int frame) => _pick.Interact(true, frame, _lift, _rider, false, false, true, "E");

        [Test]
        public void AFreshPickMutesNoFrame() => Assert.False(_pick.PickerFrame(0), "frame 0 is not a picker frame");

        [Test]
        public void NearestFirstAndFocused()
        {
            Assert.False(E(5), "E with two lifts in reach does not board");
            Assert.True(_pick.Picking && _view.IsOpen, "it opens the picker");
            Assert.AreEqual(new[] { "Near", "Far" }, _view.Shown.Select(c => c.Name).ToArray(), "nearest first");
            Assert.AreEqual(new[] { "10 m", "20 m" }, _view.Shown.Select(c => c.Dist).ToArray());
            Assert.AreEqual("chairlift", _view.Shown[0].Kind);
            Assert.AreEqual("E", _view.Key, "the hint's key");
            _view.OnPick = i => _pick.Picked(i, 5, _lift, _rider);
            _view.PickFocused();
            Assert.AreSame(Near, _lift.lift, "the focused pick with nothing moved is the nearest");
        }

        [Test]
        public void TheRowsInFeet()
        {
            var rows = _pick.Choices(_lift, _rider, false);
            Assert.AreEqual(new[] { "33 ft", "66 ft" }, rows.Select(c => c.Dist).ToArray());
        }

        [Test]
        public void APickBoardsThatChoice()
        {
            E(5);
            _pick.Picked(1, 5, _lift, _rider);
            Assert.True(_lift.riding, "the pick boards");
            Assert.AreSame(Far, _lift.lift, "the lift picked, not the nearest");
            Assert.True(_lift.update(_rider, 0.1, false), "and the next frame carries the rider");
        }

        [Test]
        public void ThePicksOwnEIsNotASkip()
        {
            E(5);
            _pick.Picked(1, 5, _lift, _rider);
            Assert.True(_pick.PickerFrame(5));
            Assert.False(E(5), "the E that picked is not also a skip to the top");
        }

        [Test]
        public void ENextFrameSkips()
        {
            E(5);
            _pick.Picked(1, 5, _lift, _rider);
            Assert.True(E(6), "the next frame's E is the ride's interact");
            Assert.False(_lift.update(_rider, 0.1, true), "which skips to the top and steps off");
            Assert.False(_lift.riding);
        }

        /// <summary>TS LiftPickState.exit: the button that picked or closed is no riding press until let go</summary>
        [Test]
        public void APickAndACloseEachMuteThePad()
        {
            E(5);
            Assert.AreEqual(0, _padMutes, "opening the picker mutes nothing");
            _pick.Picked(0, 5, _lift, _rider);
            Assert.AreEqual(1, _padMutes, "a pick");
            _pick.Closed(9);
            Assert.AreEqual(2, _padMutes, "a close");
        }

        [Test]
        public void ACloseMutesThatFrameOnly()
        {
            E(5);
            _view.IsOpen = false;
            _pick.Closed(7);
            Assert.True(_pick.PickerFrame(7));
            Assert.False(E(7), "the Esc or E that closed it does nothing more");
            Assert.False(_view.IsOpen, "and does not open it again");
            Assert.False(_pick.PickerFrame(8));
            E(8);
            Assert.True(_view.IsOpen, "E on the next frame opens it again");
        }

        [Test]
        public void APickPastTheListBoardsNothing()
        {
            _pick.Picked(2, 3, _lift, _rider);
            Assert.False(_lift.riding, "the list shrank under the open picker: nothing boards");
            Assert.True(_pick.PickerFrame(3), "but the frame is still the picker's");
            Assert.DoesNotThrow(() => _pick.Picked(0, 4, null, _rider), "no lift ride");
        }

        [Test]
        public void PickerKeyOnThePickFrameDoesNothing()
        {
            _pick.Picked(0, 5, _lift, _rider);
            _pick.PickerKey(true, 5);
            Assert.AreEqual(0, _view.Focused, "the key that picked does not pick again");
            _pick.PickerKey(false, 6);
            Assert.AreEqual(0, _view.Focused, "not pressed");
            _pick.PickerKey(true, 6);
            Assert.AreEqual(1, _view.Focused);
        }

        [Test]
        public void KindNames()
        {
            Assert.AreEqual("chairlift", LiftPick.KindName(LiftKind.chair));
            Assert.AreEqual("gondola", LiftPick.KindName(LiftKind.gondola));
            Assert.AreEqual("surface lift", LiftPick.KindName(LiftKind.surface));
            Assert.AreEqual("carpet", LiftPick.KindName(LiftKind.carpet));
        }

        [Test]
        public void ThePromptReadsThePadFlagPassedIn()
        {
            _lift.canBoard = false;
            _lift.blocker = "fast";
            string Prompt(bool pad) => _pick.Prompt(new ContextPromptState
            {
                Ride = _lift, Rider = _rider, BoardMsg = "", UsingPad = pad, Metric = true, LookKey = "[look]",
            });
            StringAssert.Contains("Near", Prompt(true), "the lift's name");
            StringAssert.Contains("slow down to board [brake] brake", Prompt(true), "a pad: the brake button");
            StringAssert.Contains(ContextPrompt.Key("↓") + " brake", Prompt(false), "the keyboard: the down arrow");
        }

        sealed class FakePicker : ILiftPickerView
        {
            public bool IsOpen { get; set; }
            public IReadOnlyList<LiftChoice> Shown;
            public string Key;
            public int Focused;
            public Action<int> OnPick;

            public void Show(IReadOnlyList<LiftChoice> lifts, string liftKey)
            {
                Shown = lifts;
                Key = liftKey;
                IsOpen = true;
            }

            /// <summary>as LiftPicker does with nothing focused: close and pick the first row</summary>
            public void PickFocused()
            {
                Focused++;
                IsOpen = false;
                OnPick?.Invoke(0);
            }
        }

        sealed class FakeKeys : IKeyLabels
        {
            public string K(string action) => $"[{action}]";
            public string K1(string action) => action;
            public string PadKey(string action) => "";
            public string Keys(string action) => action;
            public string Pg(int button) => $"[{button}]";
            public string Stick(char side) => $"[{side} stick]";
        }

        /// <summary>the two chairs, boardable nearest first as LiftNetwork answers, each seat straight up its line</summary>
        sealed class TwoLifts : ILiftNetwork
        {
            static readonly LiftLine[] All = { Near, Far };

            static double From(LiftLine l, double x, double y) => Geom2D.Length(l.bottom[0] - x, l.bottom[1] - y);

            public LiftLine nearestBoardable(double x, double y, double maxDist) => boardableNear(x, y, maxDist).FirstOrDefault();

            public IReadOnlyList<LiftLine> boardableNear(double x, double y, double maxDist) =>
                All.Where(l => From(l, x, y) < maxDist).OrderBy(l => From(l, x, y)).ToList();

            public double rideLength(LiftLine l) => LiftLine.rideLength(l);

            public Vec3 seatAt(LiftLine l, double up, Vec3 o)
            {
                double u = up / rideLength(l);
                o.x = l.bottom[0] + (l.top[0] - l.bottom[0]) * u;
                o.y = l.bottom[1] + (l.top[1] - l.bottom[1]) * u;
                o.z = l.bottom[2] + (l.top[2] - l.bottom[2]) * u + 6;
                return o;
            }
        }
    }
}

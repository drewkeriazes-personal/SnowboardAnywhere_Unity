using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>
    /// The ride's corner hints over time (TS RideFrame.hudAndMap): redrawn at 4 Hz, the key layout note over them for the
    /// session's first 25 s, and each session starting afresh.
    /// </summary>
    public class RideHintsTests
    {
        static readonly HintState Riding = new HintState { OnGround = true }, Air = new HintState();
        static RideHints Hints() => new RideHints(new KeyHintsTests.Defaults());

        [Test]
        public void RedrawsAtFourHertz()
        {
            var h = Hints();
            Assert.False(h.Start(false), "no note: nothing to clear");
            StringAssert.Contains("steer", h.Tick(1.0 / 60, false, Riding), "the first frame draws");
            Assert.IsNull(h.Tick(0.1, false, Air), "the air at 0.1 s: not redrawn yet");
            Assert.IsNull(h.Tick(0.1, false, Air), "0.2 s");
            StringAssert.Contains("front flip", h.Tick(0.1, false, Air), "0.3 s: the trick keys");
            Assert.IsNull(h.Tick(0.125, false, Riding), "the clock starts again from the redraw");
            StringAssert.Contains("steer", h.Tick(0.125, false, Riding), "0.25 s on");
        }

        [Test]
        public void NoteShowsFor25Seconds()
        {
            var h = Hints();
            Assert.True(h.Start(true), "the note shows: clear the setting");
            string first = h.Tick(0, false, Riding);
            StringAssert.StartsWith($"<b>{KeyHints.KeysNote}</b>\n", first, "the note over the hints");
            StringAssert.Contains("steer", first);
            // steps of exactly the redraw period (0.25 is exact in binary), so every step redraws
            string shown = first;
            for (int i = 0; i < 99; i++) shown = h.Tick(RideHints.Every, false, Riding);
            StringAssert.StartsWith("<b>", shown, "still up at 24.75 s");
            Assert.AreEqual(KeyHints.Text(new KeyHintsTests.Defaults(), false, Riding), h.Tick(RideHints.Every, false, Riding),
                "gone at 25 s");
        }

        [Test]
        public void NewSessionDropsTheNote()
        {
            var h = Hints();
            h.Start(true);
            StringAssert.StartsWith("<b>", h.Tick(1, false, Riding));
            Assert.False(h.Start(false), "the next session's keys are current");
            Assert.AreEqual(KeyHints.Text(new KeyHintsTests.Defaults(), false, Riding), h.Tick(0, false, Riding),
                "the last session's note does not carry over, and the new session draws at once");
        }

        static readonly HintState Chair = new HintState { OnLift = true };

        /// <summary>one lift ride, then off at the top; what the hints showed aboard</summary>
        static string LiftRide(RideHints h, HintState aboard)
        {
            string shown = h.Tick(RideHints.Every, false, aboard);
            StringAssert.DoesNotStartWith("<b>", h.Tick(RideHints.Every, false, Riding), "never while riding");
            return shown;
        }

        [Test]
        public void EveryThirdLiftRideHasATip()
        {
            var h = Hints();
            int asked = 0;
            h.LiftTip = () => $"tip {++asked}";
            h.Start(false);
            for (int ride = 1; ride <= 6; ride++)
            {
                string shown = LiftRide(h, Chair);
                if (ride % 3 == 0) StringAssert.StartsWith($"<b>tip {ride / 3}</b>\n", shown, $"ride {ride}");
                else StringAssert.DoesNotStartWith("<b>", shown, $"ride {ride}");
            }
            Assert.AreEqual(2, asked, "asked as a ride begins, not each frame");
        }

        [Test]
        public void ARideSkippedBetweenRedrawsStillCounts()
        {
            var h = Hints();
            h.LiftTip = () => "tip";
            h.Start(false);
            h.Tick(0, false, Riding);
            for (int i = 0; i < 2; i++) { h.Tick(0.01, false, Chair); h.Tick(0.01, false, Riding); }
            StringAssert.StartsWith("<b>tip</b>", h.Tick(RideHints.Every, false, Chair));
        }

        [Test]
        public void NoTipInOutrunOrWithNoneToGive()
        {
            var h = Hints();
            h.LiftTip = () => "tip";
            h.Start(false);
            for (int i = 0; i < 2; i++) LiftRide(h, Chair);
            var chased = new HintState { OnLift = true, OutrunRunning = true };
            StringAssert.DoesNotStartWith("<b>", LiftRide(h, chased), "a monster is after him");
            h.LiftTip = () => null;
            for (int i = 0; i < 3; i++) StringAssert.DoesNotStartWith("<b>", LiftRide(h, Chair));
        }

        [Test]
        public void TheKeyNoteGoesBeforeATip()
        {
            var h = Hints();
            h.LiftTip = () => "tip";
            h.Start(false);
            for (int i = 0; i < 2; i++) LiftRide(h, Chair);
            h.Start(true);
            StringAssert.StartsWith($"<b>{KeyHints.KeysNote}</b>\n", h.Tick(0, false, Chair));
            StringAssert.StartsWith("<b>tip</b>\n", h.Tick(RideHints.NoteFor, false, Chair), "once it has gone");
        }
    }
}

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
    }
}

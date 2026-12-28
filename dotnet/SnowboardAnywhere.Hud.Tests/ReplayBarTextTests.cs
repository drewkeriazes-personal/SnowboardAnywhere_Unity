using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>The replay viewer's bar (TS ui/ReplayBar.ts) as text.</summary>
    public sealed class ReplayBarTextTests
    {
        sealed class Glyphs : IKeyLabels
        {
            public string PadKey(string a) => "";
            public string Keys(string a) => "";
            public string K(string a) => "";
            public string K1(string a) => "";
            public string Pg(int b) => $"[{b}]";
            public string Stick(char side) => $"[{side}]";
        }

        [Test]
        public void ClockIsMinutesAndSeconds()
        {
            Assert.AreEqual("0:00", ReplayBarText.Clock(0));
            Assert.AreEqual("1:05", ReplayBarText.Clock(65.9));
            Assert.AreEqual("0:12 / 20:00", ReplayBarText.Time(12.2, 1200));
        }

        [Test]
        public void HeadShowsPlayAndSpeed()
        {
            Assert.AreEqual("<b>REPLAY ▶ 0.25x</b>", ReplayBarText.Head(true, 0.25));
            Assert.AreEqual("<b>REPLAY ❚❚ 2x</b>", ReplayBarText.Head(false, 2));
        }

        [Test]
        public void FillStaysInTheLine()
        {
            Assert.AreEqual(0.5, ReplayBarText.Fill(15, 30));
            Assert.AreEqual(1, ReplayBarText.Fill(31, 30));
        }

        [Test]
        public void KeyboardKeys()
        {
            Assert.AreEqual("Space play · ← → scrub · ↑ ↓ speed · C camera (trackside) · - = FOV · , . time of day 12.5h · "
                + "H hide · P photo · K / Esc close", ReplayBarText.Keys(new Glyphs(), false, ReplayCamera.Trackside, 12.5));
        }

        [Test]
        public void PadButtons()
        {
            Assert.AreEqual("[0] play · [14][15] scrub · [4] [5] speed · [3] camera (follow) · [2] hide · [1] close",
                ReplayBarText.Keys(new Glyphs(), true, ReplayCamera.Follow, 12));
            StringAssert.EndsWith("camera (free) · [2] hide · [1] close · [L] move · [R] look · [6] [7] down / up",
                ReplayBarText.Keys(new Glyphs(), true, ReplayCamera.Free, 12));
        }

        [Test]
        public void TheTakeLineShowsTheMarks()
        {
            Assert.AreEqual("Main menu take: I in - · O out - · L save", ReplayBarText.Take(null, null));
            Assert.AreEqual("Main menu take: I in 0:03 · O out 1:10 · L save", ReplayBarText.Take(3.4, 70));
        }
    }
}

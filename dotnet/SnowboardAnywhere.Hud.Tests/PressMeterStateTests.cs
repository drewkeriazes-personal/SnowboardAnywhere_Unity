using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>
    /// What the press balance meter shows (TS ui/PressMeter.ts update): shown with the press, the needle clamped at 1.1,
    /// the ends growing past half, the cross at the loaded end, and all of it held where the press was lost.
    /// </summary>
    public class PressMeterStateTests
    {
        [Test]
        public void ShownWithThePress()
        {
            var m = new PressMeterState();
            Assert.False(m.Visible, "no press yet");
            m.Update(true, 0.4, 1);
            Assert.True(m.Visible);
            Assert.AreEqual(0.4, m.Needle, "the needle at the balance");
            m.Update(false, 0.4, 1);
            Assert.False(m.Visible, "fading out");
        }

        [Test]
        public void Clamp()
        {
            var m = new PressMeterState();
            m.Update(true, -3, 1);
            Assert.AreEqual(-1.1, m.Needle, "a runaway stops just past the bottom end");
            m.Update(true, 3, 1);
            Assert.AreEqual(1.1, m.Needle, "and the top");
            m.Update(true, -0.95, 1);
            Assert.AreEqual(-0.95, m.Needle, "in range: unchanged");
        }

        [Test]
        public void EndsGrowPastHalf()
        {
            var m = new PressMeterState();
            m.Update(true, 0.5, 1);
            Assert.AreEqual(0, m.Near(0), "not yet at 0.5");
            Assert.AreEqual(0, m.Near(1));
            m.Update(true, 0.75, 1);
            Assert.AreEqual(0.5, m.Near(0), 1e-12, "halfway from 0.5 to the end");
            Assert.AreEqual(0, m.Near(1), "the other end stays small");
            m.Update(true, -1, 1);
            Assert.AreEqual(1, m.Near(1), 1e-12, "full at the bottom end");
            Assert.AreEqual(0, m.Near(0));
            m.Update(true, -5, 1);
            Assert.AreEqual(1.2, m.Near(1), 1e-12, "past the end to the clamp: not held at 1, as TS");
        }

        [Test]
        public void CrossFollowsTheLoadedEnd()
        {
            var m = new PressMeterState();
            m.Update(true, 0.2, 1);
            Assert.True(m.CrossAtTop, "the nose loaded: the cross at the top");
            m.Update(true, 0.2, -1);
            Assert.False(m.CrossAtTop, "the tail loaded: at the bottom");
            m.Update(false, 0, 1);
            Assert.False(m.CrossAtTop, "a lost press does not move it");
        }

        [Test]
        public void ARailsBalanceHasNoCross()
        {
            var m = new PressMeterState();
            m.Update(true, 0.2, 0);
            Assert.False(m.Cross(0) || m.Cross(1), "neither side is a slam");
            m.Update(true, 0.2, -1);
            Assert.True(m.Cross(1), "a press has one");
        }

        [Test]
        public void AQuickerBalanceNarrowsTheGreen()
        {
            var m = new PressMeterState();
            m.Update(true, 0, 0);
            Assert.AreEqual(PressMeterState.GreenHalf, m.Green);
            m.Update(true, 0, 1, 1.5);
            Assert.AreEqual(0.2, m.Green, 1e-12, "a press on a rail");
            Assert.True(m.CrossAtTop, "a slide's loaded end");
            m.Update(true, 0, 0);
            Assert.AreEqual(PressMeterState.GreenHalf, m.Green, "let go");
            Assert.False(m.CrossAtTop);
            m.Update(true, 0, 0, 0);
            Assert.AreEqual(PressMeterState.AmberTo, m.Green, "never past the amber");
        }

        [Test]
        public void LostPressHoldsTheNeedle()
        {
            var m = new PressMeterState();
            m.Update(true, 0.9, -1);
            m.Update(false, 0, 0); // the sim's end of a press, or Hud.Hide's Update(false, 0, 0, null)
            Assert.False(m.Visible, "fading out");
            Assert.AreEqual(0.9, m.Needle, "the needle where the press was lost, not back at the middle");
            Assert.AreEqual(0.8, m.Near(0), 1e-12, "and the end it was heading for");
            Assert.False(m.CrossAtTop);
        }
    }
}

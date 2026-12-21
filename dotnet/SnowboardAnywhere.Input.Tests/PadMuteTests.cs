using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;

namespace SnowboardAnywhere.InputTests
{
    /// <summary>
    /// A controller button held through a menu press reads as up until it is let go (TS Controls.padMute and readPad):
    /// muted past 0.05 of travel, live again under it, and a fresh press counts.
    /// </summary>
    public sealed class PadMuteTests
    {
        [Test]
        public void AButtonHeldIsMutedUntilLetGo()
        {
            var m = new PadMute<string>();
            m.Mute("A", 1);
            m.Mute("B", 0);
            Assert.True(m.Muted("A"), "held at the hand-back");
            Assert.False(m.Muted("B"), "up at the hand-back: live");
            m.Release(_ => 1);
            Assert.True(m.Muted("A"), "still held");
            m.Release(_ => 0);
            Assert.False(m.Muted("A"), "let go");
            Assert.False(m.Any, "nothing muted: the ride reads its actions as they are");
        }

        [Test]
        public void TheThresholdIsTouchedNotPressed()
        {
            var m = new PadMute<string>();
            m.Mute("RT", PadMute<string>.Touched);
            Assert.False(m.Any, "at 0.05 a trigger is not held");
            m.Mute("RT", 0.06f);
            Assert.True(m.Muted("RT"), "a trigger resting past 0.05 is");
            m.Release(_ => 0.3f);
            Assert.True(m.Muted("RT"), "eased back to 0.3 it is still held: not a fresh pull");
            m.Release(_ => PadMute<string>.Touched);
            Assert.True(m.Muted("RT"), "at 0.05 it is not let go either");
            m.Release(_ => 0.04f);
            Assert.False(m.Muted("RT"), "under 0.05 it is");
        }

        [Test]
        public void MutingTwiceNeedsOneLetGo()
        {
            var m = new PadMute<string>();
            m.Mute("A", 1);
            m.Mute("A", 1);
            m.Release(_ => 0);
            Assert.False(m.Any);
        }

        [Test]
        public void EveryLetGoButtonIsFreedAndOnlyThose()
        {
            var m = new PadMute<string>();
            m.Mute("A", 1);
            m.Mute("LB", 1);
            m.Mute("Start", 1);
            m.Release(b => b == "LB" ? 1 : 0);
            Assert.False(m.Muted("A"));
            Assert.False(m.Muted("Start"));
            Assert.True(m.Muted("LB"), "still held");
        }
    }
}

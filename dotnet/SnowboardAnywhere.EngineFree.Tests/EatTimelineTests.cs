using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Monster;
using static SnowboardAnywhere.Game.Monster.EatTimeline;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary><see cref="EatTimeline"/> against TS world/Eat.ts: the steps, the slow start, the cues, the pose</summary>
    public sealed class EatTimelineTests
    {
        /// <summary>where TS fires each cue (s): the rip 0.3 in, each bite 0.75, the spit 0.3, the burp 0.15, the fade at once</summary>
        static readonly (float at, Cue cue)[] TsCues =
        {
            (1.5f + 0.15f, Cue.Pop), (2.8f + 0.525f, Cue.Gulp), (3.5f + 0.6f, Cue.Gulp),
            (4.3f + 0.18f, Cue.Spit), (4.9f + 0.165f, Cue.Burp), (6.0f, Cue.Sting),
        };

        [Test]
        public void TheStepsRunTsLengthsAfterASlowStart()
        {
            var e = new EatTimeline();
            e.Begin();
            Assert.AreEqual(new List<Cue> { Cue.Roar }, e.Cues, "the grab's roar");
            for (int i = 0; i < 29; i++) e.Advance(1 / 60f);
            Assert.AreEqual(0.145f, e.Clock, 1e-5, "the first half second at 0.3x");
            Assert.AreEqual(Step.Grab, At(e.Clock).step);
            var steps = new[] { Step.Grab, Step.Lift, Step.Rip, Step.Jaw, Step.Bite1, Step.Bite2, Step.Spit, Step.Burp, Step.Fade };
            float[] ends = { 0.5f, 1.5f, 2.0f, 2.8f, 3.5f, 4.3f, 4.9f, 6.0f, 6.7f };
            for (int i = 0; i < steps.Length; i++)
            {
                Assert.AreEqual(steps[i], At(ends[i] - 0.001f).step, $"{steps[i]} until {ends[i]}");
                Assert.AreNotEqual(steps[i], At(ends[i] + 0.001f).step, $"{steps[i]} over at {ends[i]}");
            }
            Assert.AreEqual(Step.Done, At(6.7f).step, "6.7 s in all");
        }

        [Test]
        public void TheCuesFireOnceAtTsPoints()
        {
            var e = new EatTimeline();
            e.Begin();
            e.Cues.Clear();
            var got = new List<(float, Cue)>();
            for (int i = 0; i < 120 * 10 && !e.Done; i++)
            {
                e.Advance(1 / 120f);
                foreach (var c in e.Cues) got.Add((e.Clock, c));
                e.Cues.Clear();
            }
            Assert.True(e.Done, "done after the fade");
            Assert.AreEqual(TsCues.Length, got.Count, "each cue once");
            for (int i = 0; i < TsCues.Length; i++)
            {
                Assert.AreEqual(TsCues[i].cue, got[i].Item2, $"cue {i}");
                Assert.AreEqual(TsCues[i].at, got[i].Item1, 1 / 120f + 1e-4, $"cue {i} ({TsCues[i].cue}) time");
            }
        }

        [Test]
        public void TheRiderGoesAtTheFirstBite()
        {
            var e = new EatTimeline();
            e.Begin();
            while (e.Clock < 3.3f) { Assert.False(e.RiderGone, $"whole at {e.Clock:F2}"); e.Advance(1 / 60f); }
            while (e.Clock < 3.35f) e.Advance(1 / 60f);
            Assert.True(e.RiderGone, "swallowed three quarters into the first bite");
        }

        [Test]
        public void TheRipTearsTheRiderWithThePopAndTheLegsGoAtTheSecondBite()
        {
            var e = new EatTimeline();
            e.Begin();
            e.Cues.Clear();
            while (!e.Done)
            {
                e.Advance(1 / 60f);
                bool popped = e.Cues.Contains(Cue.Pop);
                Assert.AreEqual(e.Clock > 1.65f, e.Torn, $"torn 0.15 s into the rip (TS), at {e.Clock:F3}");
                if (popped) Assert.True(e.Torn, "the halves come on the pop's frame");
                Assert.AreEqual(e.Clock > 4.1f, e.LegsGone, $"the legs go three quarters into the second bite, at {e.Clock:F3}");
                e.Cues.Clear();
            }
            var hitch = new EatTimeline();
            hitch.Begin();
            hitch.Advance(0.6f);
            Assert.False(hitch.Torn, "not yet");
            hitch.Advance(5);
            Assert.True(hitch.Torn && hitch.RiderGone && hitch.LegsGone, "a hitch past both bites: both halves gone");
        }

        [Test]
        public void AHitchStillFiresEveryCueInOrder()
        {
            var e = new EatTimeline();
            e.Begin();
            e.Advance(0.6f); // the slow half second
            e.Cues.Clear();
            e.Advance(5); // past the rip, both bites, the spit and the burp in one frame
            Assert.AreEqual(new List<Cue> { Cue.Pop, Cue.Gulp, Cue.Gulp, Cue.Spit, Cue.Burp }, e.Cues);
            Assert.True(e.RiderGone);
        }

        [Test]
        public void ANewCatchStartsOver()
        {
            var e = new EatTimeline();
            e.Begin();
            for (int i = 0; i < 600; i++) e.Advance(1 / 60f);
            e.Begin();
            Assert.AreEqual(0, e.Clock);
            Assert.False(e.RiderGone);
            Assert.False(e.Done);
            Assert.AreEqual(new List<Cue> { Cue.Roar }, e.Cues, "only the new roar");
            for (int i = 0; i < 24; i++) e.Advance(1 / 60f);
            Assert.AreEqual(0.12f, e.Clock, 1e-5, "slow motion again");
        }

        [Test]
        public void ThePoseNumbersAreTsEatUpdate()
        {
            var grab = Pose(0.25f);
            Assert.AreEqual(0.5f, grab.Lean, 1e-5, "leaning in, straightening over the grab");
            Assert.AreEqual(0, grab.Spread, "hands together");
            Assert.AreEqual(0.5f, Pose(1.0f).LRaise, 1e-5, "lifting: smoothstep half way");
            var rip = Pose(1.75f);
            Assert.AreEqual((1f, 1f, 1f, 0.1f), (rip.Spread, rip.LRaise, rip.RRaise, rip.Jaw), "the rip: apart, up, jaw shut");
            Assert.AreEqual(0.45f, Pose(2.4f).HeadPitch, 1e-5, "the jaw: head back half way");
            var bite1 = Pose(2.8f + 0.35f * 0.5f);
            Assert.AreEqual((1f, 0.9f, 0f), (bite1.Jaw, bite1.HeadPitch, bite1.LMouth), "bite one: wide open, left hand out");
            Assert.AreEqual(0.5f, Pose(2.8f + 0.7f * 0.25f).RMouth, 1e-5, "bite one: the right hand half way to the mouth");
            var bite2 = Pose(3.5f + 0.8f * 0.05f);
            Assert.AreEqual((0.3f, 0.3f, 1f), (bite2.Jaw, bite2.RRaise, bite2.RMouth), "bite two's start");
            Assert.AreEqual(0.2f, Pose(3.5f + 0.8f * 0.85f).Jaw, 1e-5, "bite two shut");
            Assert.AreEqual(-0.3f, Pose(4.3f + 0.3f).HeadPitch, 1e-5, "the spit: head forward at the middle");
            Assert.True(float.IsNaN(Pose(4.9f + 0.3f).Pat), "the burp: no pat before 0.4");
            Assert.AreEqual(0.08f * System.Math.Abs(System.Math.Sin(0.2 * 12)), Pose(4.9f + 1.1f * 0.6f).Pat, 1e-5, "the belly pat");
            Assert.AreEqual(0.1f, Pose(6.3f).LRaise, 1e-5, "the fade: hands low");
        }
    }
}

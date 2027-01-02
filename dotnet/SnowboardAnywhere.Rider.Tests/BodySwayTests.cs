using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Rider.Tests
{
    /// <summary>His body coming over after the board: how long it takes, on both sides, and how far it may trail</summary>
    public sealed class BodySwayTests
    {
        const float Frame = 1 / 60f, Full = 0.7f;

        static BodySway Leaning(float time, float at)
        {
            var s = new BodySway { Time = time };
            for (int i = 0; i < 300; i++) { s.Lean(at, 1, Frame); s.Shoulders(Math.Sign(at), Frame); }
            return s;
        }

        /// <summary>the turn asks for the other side over about a quarter of a second, as the board's edge goes</summary>
        static float Asked(float from, float to, float t) => from + (to - from) * Math.Min(1, t / 0.25f);

        /// <summary>until his chest is 90% of the way over (s)</summary>
        static float Takes(float time, float from, float to)
        {
            var s = Leaning(time, from);
            for (float t = Frame; t < 3; t += Frame)
            {
                float chest = s.Lean(Asked(from, to, t), 1, Frame) + s.Chest;
                if (Math.Abs(chest - from) >= 0.9f * Math.Abs(to - from)) return t;
            }
            return float.NaN;
        }

        [Test]
        public void AFullSwingTakesTheTimeSetTheSameToHisToesAndHisHeels([Values(0.4f, 0.6f, 0.8f, 1)] float time)
        {
            float toes = Takes(time, -Full, Full), heels = Takes(time, Full, -Full);
            TestContext.WriteLine($"{time} set: {toes:F2} s to his toes, {heels:F2} s to his heels");
            Assert.That(toes, Is.EqualTo(heels).Within(1e-4f));
            Assert.That(toes, Is.EqualTo(time).Within(0.07f));
        }

        [Test]
        public void ASmallMoveIsQuick() => Assert.That(Takes(0.8f, 0.1f, 0.3f), Is.LessThan(0.65f * Takes(0.8f, -Full, Full)));

        [Test]
        public void HisLegsGoWithTheBoardAndHisChestComesLast()
        {
            var s = Leaning(0.8f, -Full);
            float hips = 0, chest = 0;
            for (float t = Frame; t < 2; t += Frame)
            {
                float asked = Asked(-Full, Full, t), lean = s.Lean(asked, 1, Frame);
                Assert.That(asked - lean, Is.InRange(-0.01f, BodySway.LegsBend), "no further behind than his legs bend");
                Assert.That(Math.Abs(s.Chest), Is.LessThan(BodySway.ChestBends));
                if (hips == 0 && lean > 0) hips = t;
                if (chest == 0 && lean + s.Chest > 0) chest = t;
            }
            TestContext.WriteLine($"hips over at {hips:F2} s, chest at {chest:F2} s");
            Assert.That(hips, Is.GreaterThan(0.125f), "after the board, which is flat halfway");
            Assert.That(chest, Is.GreaterThan(hips + 0.05f));
        }

        /// <summary>turns linked faster than he settles: his chest still gets over in each, as soon in the last as in the first</summary>
        [Test]
        public void InQuickLinkedTurnsHeStillGetsOverEachTime([Values(0.7f, 1, 1.5f)] float every, [Values(0.3f, 0.8f, 1)] float time)
        {
            const float deep = 1.05f;
            var s = Leaning(time, -deep);
            var asked = new Follow(); asked.Snap(-deep);
            var over = new System.Collections.Generic.List<float>();
            for (int turn = 0; turn < 8; turn++)
            {
                int side = turn % 2 == 0 ? 1 : -1;
                float at = float.NaN;
                for (float t = Frame; t < every; t += Frame)
                {
                    asked.Ease(side * deep, 0.09f, Frame, 8, BodySway.Push);
                    if ((s.Lean(asked.x, 1, Frame) + s.Chest) * side > 0 && float.IsNaN(at)) at = t;
                }
                over.Add(at);
            }
            TestContext.WriteLine($"a turn every {every} s, {time} s: chest over at {string.Join(", ", over.ConvertAll(o => o.ToString("F2")))} s");
            Assert.That(over, Has.All.LessThan(0.5f));
            Assert.That(over[7], Is.EqualTo(over[0]).Within(0.07f));
        }

        [Test]
        public void NothingIsLateInASteadyTurnOrWithItOff()
        {
            var s = Leaning(0.8f, Full);
            Assert.That(s.Lean(Full, 1, Frame), Is.EqualTo(Full).Within(1e-3f));
            Assert.That((double)s.Chest, Is.EqualTo(0).Within(1e-3));
            var off = Leaning(0, -Full);
            Assert.That((off.Lean(Full, 1, Frame), off.Shoulders(1, Frame), off.Chest), Is.EqualTo((Full, 1f, 0f)));
        }

        /// <summary>quick taps from side to side, a brake through a sway and the switch turned off in one</summary>
        [Test]
        public void HeSwaysAndNeverJerks()
        {
            var s = Leaning(0.8f, -Full);
            var asked = new Follow(); asked.Snap(-Full);
            float a = float.NaN, b = float.NaN, worst = 0;
            for (int i = 0; i < 400; i++)
            {
                asked.Ease((i / 10) % 2 == 0 ? Full : -Full, 0.09f, Frame, 8, BoardFollow.Accel);
                if (i == 300) s.Time = 0;
                float chest = s.Lean(asked.x, i > 200 && i < 240 ? 0 : 1, Frame) + s.Chest;
                if (!float.IsNaN(a)) worst = Math.Max(worst, Math.Abs(chest - 2 * b + a));
                (a, b) = (b, chest);
            }
            TestContext.WriteLine($"worst change of speed {worst:F4} rad a frame");
            Assert.That(worst, Is.LessThan(0.05f));
        }

        /// <summary>quick turns from side to side and then the stick let go: he stands up from where he is, and never out to a side first</summary>
        [Test]
        public void LetGoAfterQuickTurnsHeStandsStraightUp([Values(0.15f, 0.25f, 0.4f, 0.6f)] float every, [Values(0.3f, 0.8f, 1)] float time,
            [Values(1, 2, 4, 5)] int turns)
        {
            const float deep = 1.05f, upright = 0.03f;
            var s = Leaning(time, 0);
            var asked = new Follow();
            for (int turn = 0; turn < turns; turn++)
                for (float t = Frame; t < every; t += Frame)
                {
                    asked.Ease(turn % 2 == 0 ? deep : -deep, 0.09f, Frame, 8, BodySway.Push);
                    s.Lean(asked.x, 1, Frame);
                    s.Shoulders(asked.x / deep, Frame);
                }
            float least = float.NaN, further = 0, edgeLeast = float.NaN, edgeOut = 0, last = 0;
            for (int i = 0; i < 120; i++)
            {
                asked.Ease(0, 0.09f, Frame, 8, BodySway.Push);
                float chest = Math.Abs(last = s.Lean(asked.x, 1, Frame) + s.Chest), edge = Math.Abs(s.Shoulders(asked.x / deep, Frame));
                if (float.IsNaN(least) && Math.Abs(asked.x) > upright) continue; // the turn is still coming up itself
                least = float.IsNaN(least) ? chest : Math.Min(least, chest);
                edgeLeast = float.IsNaN(edgeLeast) ? edge : Math.Min(edgeLeast, edge);
                further = Math.Max(further, chest - least);
                edgeOut = Math.Max(edgeOut, edge - edgeLeast);
            }
            TestContext.WriteLine($"{turns} turns of {every} s, {time} s: his chest {further * 57.3f:F1} deg back out, his shoulders' edge {edgeOut:F2}");
            Assert.That(further, Is.LessThan(0.035f), "his chest (rad)");
            Assert.That(edgeOut, Is.LessThan(0.05f), "his shoulders' edge");
            Assert.That(last, Is.EqualTo(0).Within(0.01f), "upright in the end");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;

namespace SnowboardAnywhere.Sky.Tests
{
    /// <summary>
    /// The sky the rider hides from the snow (RiderShade) against the sky counted ray by ray past the same body: standing and
    /// crouched, on the snow and in the air, on a board and on skis.
    /// </summary>
    public sealed class RiderShadeTests
    {
        static readonly Vector3 Up = Vector3.UnitY;

        internal static RiderJoints Pose(bool crouched, float lift = 0)
        {
            Vector3 V(double x, double z, double y) => new Vector3((float)x, (float)y + lift, (float)z);
            var j = new RiderJoints { Plate = (V(0, 0, 0.02), new Vector3(0.78f, 0, 0), new Vector3(0, 0, 0.14f)) };
            if (crouched)
            {
                (j.Head, j.Chest, j.Hips) = (V(0.1, 0.35, 1.12), V(0.05, 0.22, 0.85), V(0, -0.12, 0.55));
                j.Left = (V(-0.33, 0.22, 0.42), V(-0.27, 0, 0.12), V(-0.3, 0.3, 0.7), V(-0.5, 0.35, 0.6));
                j.Right = (V(0.33, 0.22, 0.42), V(0.27, 0, 0.12), V(0.35, 0.3, 0.7), V(0.5, 0.4, 0.6));
                return j;
            }
            (j.Head, j.Chest, j.Hips) = (V(0, 0.06, 1.68), V(0, 0.02, 1.32), V(0, -0.03, 0.95));
            j.Left = (V(-0.27, 0.1, 0.53), V(-0.27, 0, 0.12), V(-0.3, 0.02, 1.15), V(-0.45, 0.1, 0.95));
            j.Right = (V(0.27, 0.1, 0.53), V(0.27, 0, 0.12), V(0.3, 0.02, 1.15), V(0.45, 0.1, 0.95));
            return j;
        }

        /// <summary>a level board or ski lies on the snow at <paramref name="p"/>, or a hand off</summary>
        static bool Covered(Vector3 p, (Vector3 Middle, Vector3 Along, Vector3 Across) b) => b.Middle.Y < SkyShade.Rests
            && Math.Abs(Vector3.Dot(p - b.Middle, b.Along)) <= b.Along.Length() * (b.Along.Length() + 0.05f)
            && Math.Abs(Vector3.Dot(p - b.Middle, b.Across)) <= b.Across.Length() * (b.Across.Length() + 0.05f);

        static List<Func<Vector3, Vector3, bool>> Body(RiderJoints j)
        {
            var b = new List<Func<Vector3, Vector3, bool>>
            {
                SkyCount.Limb(j.Head, j.Head + new Vector3(0, 0.001f, 0), 0.14f), SkyCount.Limb(j.Hips, j.Chest, 0.17f),
                SkyCount.Plate(j.Plate.Middle, j.Plate.Along, j.Plate.Across),
            };
            if (j.TwoPlates) b.Add(SkyCount.Plate(j.Second.Middle, j.Second.Along, j.Second.Across));
            foreach (var (knee, ankle, elbow, hand) in new[] { j.Left, j.Right })
            {
                b.Add(SkyCount.Limb(ankle, knee, 0.08f));
                b.Add(SkyCount.Limb(knee, j.Hips, 0.1f));
                b.Add(SkyCount.Limb(j.Chest, elbow, 0.06f));
                b.Add(SkyCount.Limb(elbow, hand, 0.06f));
            }
            return b;
        }

        static RiderShade Shade(RiderJoints j, float linger = 0)
        {
            var s = new RiderShade();
            s.Set(j, Vector3.Zero, Up, linger);
            return s;
        }

        /// <summary>the worst miss over a grid on the snow round him, where it is, and the share of the grid within 0.03</summary>
        static (double Worst, Vector3 Where, double Close) Miss(RiderJoints j)
        {
            var body = Body(j);
            var shade = Shade(j);
            double worst = 0;
            Vector3 where = default;
            int all = 0, close = 0;
            for (float x = -3.05f; x < 3.2f; x += 0.3f)
                for (float z = -1.55f; z < 3; z += 0.3f)
                {
                    var p = new Vector3(x, 0, z);
                    if (Covered(p, j.Plate) || j.TwoPlates && Covered(p, j.Second)) continue;
                    double miss = Math.Abs(shade.Share(p, Up) - SkyCount.Hidden(p, body));
                    if (miss > worst) (worst, where) = (miss, p);
                    all++;
                    if (miss < 0.03) close++;
                }
            TestContext.WriteLine($"worst {worst:F4} at {where}, {close} of {all} within 0.03");
            return (worst, where, close / (double)all);
        }

        [Test]
        public void ItMatchesTheSkyCountedPastHisBody([Values] bool crouched, [Values(0, 1, 2, 4)] int lift)
        {
            var (worst, where, close) = Miss(Pose(crouched, lift));
            // crouched on the snow, a knee's width beside the board: shin, thigh and body stand one behind the other
            bool folded = crouched && lift == 0;
            Assert.That(worst, Is.LessThan(folded ? 0.06 : 0.03), $"at {where}");
            Assert.That(close, Is.GreaterThan(folded ? 0.98 : 0.999), "the share of the snow within 0.03");
        }

        [Test]
        public void TwoSkisMatchToo()
        {
            var j = Pose(false);
            j.TwoPlates = true;
            j.Plate = (new Vector3(-0.27f, 0.02f, 0), new Vector3(0, 0, 0.85f), new Vector3(0.05f, 0, 0));
            j.Second = (new Vector3(0.27f, 0.02f, 0), new Vector3(0, 0, 0.85f), new Vector3(0.05f, 0, 0));
            var (worst, where, close) = Miss(j);
            Assert.That(worst, Is.LessThan(0.04), $"beside a ski, under the boot: at {where}");
            Assert.That(close, Is.GreaterThan(0.98), "the share of the snow within 0.03");
        }

        [Test]
        public void ItSoftensAsHeRises()
        {
            var under = Vector3.Zero;
            double last = 1.01;
            foreach (int lift in new[] { 0, 1, 2, 4 })
            {
                double now = Shade(Pose(false, lift)).Share(under, Up);
                Assert.That(now, Is.LessThan(last), $"{lift} m up");
                last = now;
            }
            Assert.That(last, Is.LessThan(0.05), "4 m up the sky alone leaves nearly nothing");
        }

        [Test]
        public void LingerKeepsHisPatchInTheAirAndChangesNothingOnTheSnow()
        {
            var p = new Vector3(0.3f, 0, 0.3f);
            foreach (var at in new[] { p, Vector3.Zero, new Vector3(0, 0, 0.16f) })
                Assert.AreEqual(Shade(Pose(false)).Share(at, Up), Shade(Pose(false), RiderShade.Linger).Share(at, Up), 0.002, $"on the snow, {at}");
            float sky = Shade(Pose(false, 2)).Share(p, Up), kept = Shade(Pose(false, 2), RiderShade.Linger).Share(p, Up);
            Assert.That(kept, Is.GreaterThan(1.4f * sky), "2 m up");
            Assert.AreEqual(Shade(Pose(false, 2 * (1 - RiderShade.Linger))).Share(p, Up), kept, 0.003, "as if he were that much lower");
            float high = Shade(Pose(false, 8), RiderShade.Linger).Share(p, Up);
            Assert.AreEqual(Shade(Pose(false, 8 - RiderShade.LingerTo * RiderShade.Linger)).Share(p, Up), high, 0.0001,
                "no lower than from 4 m");
        }

        [Test]
        public void NothingBreaksWithTheBoardOnEdgeSunkOrUpsideDown()
        {
            var on = Pose(true);
            var edge = on;
            edge.Plate = (new Vector3(0, 0.1f, 0), new Vector3(0.78f, 0, 0), new Vector3(0, 0.14f, 0));
            var over = on;
            over.Plate = (new Vector3(0, 0.02f, 0), new Vector3(0.78f, 0, 0), new Vector3(0, 0, -0.14f));
            var sunk = Pose(false, -3);
            foreach (var j in new[] { on, edge, over, sunk })
                for (float x = -1; x <= 1; x += 0.05f)
                    for (float z = -1; z <= 1; z += 0.05f)
                        Assert.That(Shade(j).Share(new Vector3(x, 0, z), Up), Is.InRange(0, 1));
            Assert.AreEqual(0, Shade(sunk).Share(new Vector3(0.2f, 0, 0.1f), Up), 1e-4, "all of him under the snow");
            var beside = new Vector3(0.4f, 0, 0.6f);
            Assert.AreEqual(Shade(on).Share(beside, Up), Shade(over).Share(beside, Up), 1e-5, "either face");
        }

        [Test]
        public void ABoardHalfInTheSnowHidesWhatIsOverIt()
        {
            // on edge, its lower half cut off by the snow: what is under 4 cm counts as at 4 cm
            Vector3 middle = new Vector3(0, 0, 0), along = new Vector3(0.78f, 0, 0), across = new Vector3(0, 0.14f, 0);
            var over = new[] { SkyCount.Plate(new Vector3(0, 0.09f, 0), along, new Vector3(0, 0.05f, 0)) };
            foreach (var p in new[] { new Vector3(0, 0, 0.1f), new Vector3(0.3f, 0, 0.2f), new Vector3(-0.5f, 0, -0.15f) })
                Assert.AreEqual(SkyCount.Hidden(p, over), SkyShade.Plate(p, Up, middle, along, across), 0.03, $"{p}");
        }

        static readonly Vector3 Along = new Vector3(0.78f, 0, 0), Across = new Vector3(0, 0, 0.14f);

        static float Board(Vector3 p, float over) => SkyShade.Over(p, Up, new Vector3(0, over, 0), Along, Across)
            * SkyShade.Plate(p, Up, new Vector3(0, over, 0), Along, Across);

        /// <summary>the snow drawn over a board that rides on it or in it must not show the board's shape</summary>
        [Test]
        public void ABoardOnOrInTheSnowLeavesNoPatchOnTheSnowOverIt(
            [Values(0.05f, 0.02f, 0.003f, 0, -0.003f, -0.02f, -0.1f, -0.4f)] float over)
        {
            var j = Pose(false);
            j.Plate.Middle = new Vector3(0, over, 0);
            var gone = j;
            gone.Plate.Middle = new Vector3(0, -50, 0);
            RiderShade with = Shade(j), without = Shade(gone);
            for (float x = -1.2f; x <= 1.2f; x += 0.02f)
                for (float z = -0.3f; z <= 0.3f; z += 0.02f)
                {
                    var p = new Vector3(x, 0, z);
                    Assert.AreEqual(without.Share(p, Up), with.Share(p, Up), 1e-5, $"the board shows at {p}");
                }
        }

        [Test]
        public void ItComesInAsTheBoardLeavesTheSnowAndNoStepShowsWhereItEnds()
        {
            float last = 0;
            for (float over = 0.06f; over <= 0.13f; over += 0.01f)
            {
                float now = Board(Vector3.Zero, over);
                Assert.That(now, Is.GreaterThan(last), $"{over} m over the snow");
                last = now;
            }
            float whole = SkyShade.Plate(Vector3.Zero, Up, new Vector3(0, 0.16f, 0), Along, Across);
            Assert.AreEqual(whole, Board(Vector3.Zero, 0.16f), 1e-6, "whole");
            foreach (float over in new[] { 0.08f, 0.1f, 0.15f })
                for (float x = 0.6f; x < 1; x += 0.002f)
                {
                    float here = Board(new Vector3(x, 0, 0), over), next = Board(new Vector3(x + 0.002f, 0, 0), over);
                    Assert.AreEqual(here, next, 0.02f, $"past the tail, {over} m over");
                }
        }

        [Test]
        public void ATiltedBoardCountsByTheHeightOfItsOwnEnds()
        {
            var tilted = new Vector3(0.6f, 0.05f, 0);
            float Past(float x) => SkyShade.Over(new Vector3(x, 0, 0), Up, new Vector3(0, 0.1f, 0), tilted, Across);
            Assert.AreEqual(0, Past(-1.2f), 1e-3, "past the low end");
            Assert.AreEqual(1, Past(1.2f), 1e-3, "past the high end");
            var level = new Vector3(0.6f, 0.02f, 0);
            float Far(float x) => SkyShade.Over(new Vector3(x, 0, 0), Up, new Vector3(0, 0.1f, 0), level, Across);
            Assert.AreEqual(Far(0.7f), Far(3), 1e-3, "no higher the further off the snow is");
            Assert.AreEqual(Far(-0.7f), Far(-3), 1e-3, "nor lower");
        }

        [Test]
        public void HisPatchFirmsUpAllTheWayDownToTheSnow()
        {
            foreach (var p in new[] { new Vector3(0.27f, 0, 0.2f), new Vector3(0, 0, 0.3f) })
            {
                float last = 0;
                // on the snow the board's own share goes
                foreach (float lift in new[] { 3f, 2, 1.5f, 1, 0.7f, 0.5f, 0.3f, 0 })
                {
                    float now = Shade(Pose(true, lift), RiderShade.Linger).Share(p, Up);
                    TestContext.WriteLine($"{p} {lift} m: {now:F3}");
                    Assert.That(now, Is.GreaterThan(lift == 0 ? 0.93f * last : last), $"at {p}, {lift} m up");
                    last = now;
                }
            }
        }

        [Test]
        public void ItEndsAtItsReachWithoutAStep()
        {
            var s = Shade(Pose(false));
            float last = s.Share(new Vector3(3, 0, 0), Up);
            for (float x = 3.05f; x < 6.5f; x += 0.05f)
            {
                float now = s.Share(new Vector3(x, 0, 0), Up);
                Assert.That(Math.Abs(now - last), Is.LessThan(x < 5.5f ? 0.002f : 0.0002f), $"at {x} m");
                last = now;
            }
            Assert.AreEqual(0, last);
        }
    }
}

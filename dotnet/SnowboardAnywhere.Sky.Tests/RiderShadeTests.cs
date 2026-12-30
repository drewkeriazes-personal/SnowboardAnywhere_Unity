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

        /// <summary>a board or ski on the snow counts a little over it, so its shade is soft there; in the air it is where it is</summary>
        static Func<Vector3, Vector3, bool> OnSnow((Vector3 Middle, Vector3 Along, Vector3 Across) p) =>
            SkyCount.Plate(new Vector3(p.Middle.X, Math.Max(p.Middle.Y, SkyShade.Soft), p.Middle.Z), p.Along, p.Across);

        static List<Func<Vector3, Vector3, bool>> Body(RiderJoints j)
        {
            var b = new List<Func<Vector3, Vector3, bool>>
            {
                SkyCount.Limb(j.Head, j.Head + new Vector3(0, 0.001f, 0), 0.14f), SkyCount.Limb(j.Hips, j.Chest, 0.17f),
                OnSnow(j.Plate),
            };
            if (j.TwoPlates) b.Add(OnSnow(j.Second));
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

        /// <summary>the drawn base lies on the snow, give or take the millimetres between its triangles and the sim's plane</summary>
        [Test]
        public void ABoardFlatOnTheSnowLeavesNoLineAtItsEdge([Values(-0.003f, 0, 0.003f)] float over)
        {
            var j = Pose(false);
            j.Plate.Middle = new Vector3(0, over, 0);
            var s = Shade(j);
            foreach (var (from, way) in new[] { (new Vector3(0.7f, 0, 0), Vector3.UnitX), (new Vector3(0, 0, 0.06f), Vector3.UnitZ) })
            {
                float last = s.Share(from, Up), most = 0;
                for (int mm = 2; mm <= 200; mm += 2)
                {
                    float now = s.Share(from + way * (mm / 1000f), Up);
                    most = Math.Max(most, last - now);
                    Assert.That(now, Is.LessThan(last + 0.002f), $"darkest at the board: {mm} mm along {way}");
                    last = now;
                }
                Assert.That(most, Is.LessThan(0.03f), $"the most it changes in 2 mm along {way}");
            }
            Assert.That(s.Share(new Vector3(0, 0, 0.14f), Up), Is.GreaterThan(0.4f), "and it is dark where they meet");
        }

        [Test]
        public void ASunkBoardFadesOutAsItGoesDown()
        {
            float Hides(float deep) => SkyShade.Plate(new Vector3(0, 0, 0.1f), Up, new Vector3(0, -deep, 0), new Vector3(0.78f, 0, 0),
                new Vector3(0, 0, 0.14f));
            Assert.That(Hides(0.02f), Is.InRange(0.3f * Hides(0), 0.7f * Hides(0)), "2 cm down");
            Assert.AreEqual(0, Hides(0.04f), 1e-4, "4 cm down");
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

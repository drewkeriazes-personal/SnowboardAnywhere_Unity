using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody.Tests;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// <see cref="BumpAbsorb"/> on mogulcheck's bump runs (TS game/tools/mogulcheck.mjs, the three "legs soak up the bumps"
    /// lines; the camera lines are the cameras' edit mode tests), and its reset paths.
    /// </summary>
    public class BumpAbsorbTests
    {
        const double Dt = 1 / 60.0;

        /// <summary>mogulcheck's numbers are TS's field</summary>
        [SetUp]
        public void TsField() => Moguls.Shape = MogulShape.Ported;

        sealed class Run
        {
            public readonly List<double> Board = new List<double>(), Body = new List<double>();
        }

        /// <summary>
        /// mogulcheck's rideView without the camera: 12 s at 60 Hz straight (or weaving) from (0, 0) heading downhill;
        /// the board's and the body's heights after 3 s
        /// </summary>
        static Run Ride(double deg, double amp, double steer)
        {
            var p = new BumpPlane(deg, amp);
            var r = new Rider(p, null);
            var ab = new BumpAbsorb();
            r.Reset(0, 0, Math.PI, 1);
            var input = new Input();
            var run = new Run();
            for (double t = 0; t < 12; t += Dt)
            {
                input.Steer = steer * Math.Sign(Math.Sin(t * 1.5));
                r.Update(Dt, input);
                if (r.Crashed > 0) break;
                ab.Update(p, r, Dt);
                if (t < 3) continue;
                run.Board.Add(r.Z);
                run.Body.Add(r.Z + ab.BoardOff + ab.Hips);
            }
            return run;
        }

        /// <summary>mean |d2z/dt2| (m/s2)</summary>
        static double Jolt(List<double> a)
        {
            double s = 0;
            for (int i = 2; i < a.Count; i++) s += Math.Abs(a[i] - 2 * a[i - 1] + a[i - 2]) / (Dt * Dt);
            return s / Math.Max(1, a.Count - 2);
        }

        // TS at 46b55af (mogulcheck's rideView with BumpAbsorb, full precision): body and board jolts, m/s2
        [TestCase(16, 0.61, 0, 0.3, 3.378995516917066, 20.48222607863415, TestName = "16 deg bump run: the legs soak up the bumps")]
        // weaving: the Unity sim's (TS 3.1926853014525953, 15.427254644786679), whose steer spins nothing in the air
        // without a wind-up, so the hops hold their heading
        [TestCase(16, 0.61, 0.25, 0.3, 3.0579115494190496, 19.056189124602035,
            TestName = "16 deg bump run, weaving: the legs soak up the bumps")]
        [TestCase(25, 0.7, 0, 0.6, 12.440735756376553, 25.60977305694271, TestName = "25 deg bump run: the legs soak up the bumps")]
        public void LegsSoakUpTheBumps(double deg, double amp, double steer, double share, double tsBody, double tsBoard)
        {
            var run = Ride(deg, amp, steer);
            double body = Jolt(run.Body), board = Jolt(run.Board);
            Console.WriteLine($"body jolts {body:R} vs {board:R} m/s2 (expected {tsBody:R} vs {tsBoard:R})");
            Assert.Less(body, board * share, $"the body jolts under {share * 100}% of the board's");
            Assert.AreEqual(tsBoard, board, 1e-9 * tsBoard, "the board rides as TS's");
            Assert.AreEqual(tsBody, body, 1e-9 * tsBody, "the legs soak up the bumps as TS's");
        }

        static (BumpPlane p, Rider r, BumpAbsorb ab) OnTheField(double seconds = 6)
        {
            var p = new BumpPlane(16, 0.61);
            var r = new Rider(p, null);
            var ab = new BumpAbsorb();
            r.Reset(0, 0, Math.PI, 1);
            var input = new Input();
            for (double t = 0; t < seconds; t += Dt)
            {
                r.Update(Dt, input);
                ab.Update(p, r, Dt);
            }
            return (p, r, ab);
        }

        static void AssertReset(BumpAbsorb ab, Rider r)
        {
            Assert.False(ab.Current(r.X, r.Y), "not current");
            Assert.AreEqual(0, ab.Hips); Assert.AreEqual(0, ab.BoardOff); Assert.AreEqual(0, ab.Weight); Assert.AreEqual(0, ab.Vz);
            Assert.IsNaN(ab.Z);
        }

        [Test]
        public void APlacementResetsIt()
        {
            var (p, r, ab) = OnTheField();
            Assert.True(ab.Current(r.X, r.Y));
            Assert.Greater(ab.Weight, 0.9, "on the field");
            ab.Update(p, r, 0);
            AssertReset(ab, r);
        }

        [Test]
        public void NoGroundResetsIt()
        {
            var (_, r, ab) = OnTheField();
            ab.Update(null, r, Dt);
            AssertReset(ab, r);
        }

        [Test]
        public void ATeleportRestartsTheLowPass()
        {
            var (p, r, ab) = OnTheField();
            r.Z += 10;
            ab.Update(p, r, Dt);
            // without the restart the body would hang 10 m below the board, clamped to the knees' full bend
            Assert.Greater(ab.Hips, -0.12 - 0.01, "the knees do not reach for the old height");
        }

        [Test]
        public void AnotherGroundRestartsTheLowPass()
        {
            var (_, r, ab) = OnTheField();
            var other = new BumpPlane(16, 0.61);
            r.Z += 3; // under the 5 m snap: only the new ground restarts it
            ab.Update(other, r, Dt);
            Assert.Greater(ab.Hips, -0.12 - 0.01, "the knees do not reach for the old ground's height");
        }

        [Test]
        public void ACrashEasesTheFieldOut()
        {
            var (p, r, ab) = OnTheField();
            r.Crashed = 1;
            for (int i = 0; i < 60; i++) ab.Update(p, r, Dt);
            Assert.Less(ab.Weight, 0.05, "a second after the crash");
            Assert.Less(Math.Abs(ab.Hips), 0.05 * 0.42 + 1e-9);
        }

        [Test]
        public void OffTheFieldsTheBodyAndCameraAreTheRiders()
        {
            var p = new BumpPlane(16, 0);
            var r = new Rider(p, null);
            var ab = new BumpAbsorb();
            r.Reset(0, 0, Math.PI, 1);
            var input = new Input();
            for (int i = 0; i < 300; i++)
            {
                r.Update(Dt, input);
                ab.Update(p, r, Dt);
                Assert.AreEqual(0, ab.Hips); Assert.AreEqual(0, ab.BoardOff); Assert.AreEqual(0, ab.Weight);
                Assert.AreEqual(r.Z, ab.Z); Assert.AreEqual(r.Vz, ab.Vz);
            }
        }

        [Test]
        public void StaleOnceTheRiderMoves()
        {
            var (_, r, ab) = OnTheField();
            Assert.True(ab.Current(r.X, r.Y));
            r.Update(Dt, new Input());
            Assert.False(ab.Current(r.X, r.Y), "the camera ignores last frame's absorb");
        }
    }
}

using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Hud.Tests
{
    /// <summary>the speed readout's number and its gauge for a park jump ahead, on a jump built on a plain slope</summary>
    public sealed class SpeedReadoutTests
    {
        const double Dt = 1.0 / 60, Mph = 2.23694;

        /// <summary>15 degrees down to the north, groomed, with the jump's snow left to its own profile</summary>
        sealed class Slope : IGround
        {
            static readonly double T = Math.Tan(15 * Math.PI / 180), K = 1 / Math.Sqrt(T * T + 1);
            public double groundHeight(double x, double y, double z = double.NaN) => -T * y;
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            { o ??= new double[3]; o[0] = 0; o[1] = T * K; o[2] = K; return o; }
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) { o[0] = o[1] = o[3] = 0; o[2] = 1; return o; }
            public double[] exposureAt(double x, double y, double[] o) { o[0] = o[1] = 0; return o; }
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        static readonly Slope Snow = new Slope();
        static readonly JumpShape Jump = JumpShape.Build(JumpSize.Medium, 0, 0, 0, 15);
        static readonly JumpShape[] Jumps = { Jump, JumpShape.Build(JumpSize.Medium, 12, 0, 0, 15) };

        static Rider At(double x, double y, double speed, double heading = 0)
        {
            var r = new Rider(Snow, null);
            r.Reset(x, y, heading);
            r.Vx = Math.Sin(heading) * speed; r.Vy = Math.Cos(heading) * speed; r.Vz = -Math.Tan(15 * Math.PI / 180) * r.Vy;
            return r;
        }

        static JumpAhead Look(Rider r, JumpAhead ahead = null)
        {
            ahead ??= new JumpAhead();
            ahead.Look(r, Jumps, Snow);
            return ahead;
        }

        [Test]
        public void TheNumberHoldsStillAtASteadySpeedAndFollowsAChange()
        {
            var s = new SpeedReadoutState();
            s.Update(Dt, 20.4 / Mph, false, null);
            Assert.That((s.Speed, s.Unit), Is.EqualTo((20, "mph")));
            s.Update(Dt, 20.58 / Mph, false, null);
            Assert.That(s.Speed, Is.EqualTo(20), "past a half and back is no change");
            s.Update(Dt, 20.7 / Mph, false, null);
            Assert.That(s.Speed, Is.EqualTo(21));
            s.Update(Dt, 0, false, null);
            Assert.That(s.Speed, Is.Zero);
            s.Update(Dt, 10, true, null);
            Assert.That((s.Speed, s.Unit), Is.EqualTo((36, "km/h")), "a change of units is at once");
            s.Update(Dt, double.NaN, true, null);
            Assert.That(s.Speed, Is.EqualTo(36), "no speed keeps the last");
            s.Update(Dt, double.NaN, false, null);
            Assert.That(s.Speed, Is.EqualTo(36), "in either unit");
            s.Update(Dt, 1e6, true, null);
            Assert.That(s.Speed, Is.EqualTo(999), "three digits at most");
        }

        [Test]
        public void TheGaugeStandsWhereTheLipSpeedSitsInTheBand()
        {
            var s = new SpeedReadoutState();
            var r = At(0, -20, 8);
            var ahead = Look(r);
            for (int i = 0; i < 120; i++) s.Update(Dt, r.Speed, false, ahead);
            Assert.That(s.Gauge, Is.True);
            var (from, to) = Jump.Lands(false);
            Assert.That((s.From, s.To), Is.EqualTo(($"{from}", $"{to}")));
            double at = (ahead.AtLip - Jump.LeastSpeed) / (Jump.MostSpeed - Jump.LeastSpeed);
            Assert.That(at, Is.InRange(0.05, 0.95), "a speed inside the band");
            Assert.That(s.Marker, Is.EqualTo(0.3 + 0.4 * at).Within(1e-6));
            Assert.That(s.Word, Is.EqualTo("GOOD"));
            var stops = Look(At(0, Jump.LipS - 1, 0.1));
            Assert.That((stops.AtLip, stops.Verdict), Is.EqualTo((0.0, LipSpeed.Short)), "he stops on the kicker");
            s.Update(Dt, 0, false, Look(At(0, -20, 2)));
            Assert.That((s.Word, s.Marker), Is.EqualTo(("SHORT", s.Marker)));
            for (int i = 0; i < 120; i++) s.Update(Dt, 0, false, Look(At(0, -20, 40)));
            Assert.That(s.Word, Is.EqualTo("LONG"));
            Assert.That(s.Marker, Is.InRange(0.95, 1.0), "at the end of the gauge, not off it");
            s.Update(Dt, 0, false, new JumpAhead());
            Assert.That(s.Gauge, Is.False);
        }

        [Test]
        public void OnlyAJumpHeRidesAtIsAhead()
        {
            Assert.That(Look(At(0, -20, 10)).Jump, Is.SameAs(Jumps[0]));
            Assert.That(Look(At(12, -20, 10)).Jump, Is.SameAs(Jumps[1]), "his own line's of two side by side");
            Assert.That(Look(At(0, -20, 10, 0.8)).Jump, Is.Not.Null, "a setup carve across the line");
            Assert.That(Look(At(0, -20, 10, 1.6)).Jump, Is.Null, "riding across the hill");
            Assert.That(Look(At(0, -20, 0, Math.PI)).Jump, Is.Null, "standing turned up the hill");
            Assert.That(Look(At(0, -20, 0)).Jump, Is.Not.Null, "standing at it");
            Assert.That(Look(At(0, -200, 10)).Jump, Is.Null, "too far up");
            Assert.That(Look(At(-60, -20, 10)).Jump, Is.Null, "beside the park");
            Assert.That(Look(At(0, Jump.LipS + 0.5, 10)).Jump, Is.Null, "past the lip");
            Assert.That(Look(At(0, -20, double.NaN)).AtLip, Is.Not.NaN, "no speed breaks nothing");
        }

        [Test]
        public void TheGaugeGoesWhenHeIsNotRiding()
        {
            var ahead = new JumpAhead();
            Rider Fresh() { var r = At(0, -20, 10); Look(r, ahead); Assert.That(ahead.Jump, Is.Not.Null); return r; }
            var rider = Fresh();
            rider.Crashed = 1;
            Assert.That(Look(rider, ahead).Jump, Is.Null, "in a crash");
            rider = Fresh();
            rider.OnGround = false; rider.AirTime = 0.2;
            Assert.That(Look(rider, ahead).Jump, Is.Not.Null, "a hop over a bump keeps it");
            rider.AirTime = 0.5;
            Assert.That(Look(rider, ahead).Jump, Is.Null, "in the air");
            rider.AirTime = 0.1;
            Assert.That(Look(rider, ahead).Jump, Is.Null, "and none is found up there");
        }

        [Test]
        public void TheWordHoldsOnTheEdgeOfTheBand()
        {
            double least = 0, most = 40;
            for (int i = 0; i < 60; i++) // the speed 20 m up that just lands
            {
                double mid = (least + most) / 2;
                if (Look(At(0, -20, mid)).AtLip < Jump.LeastSpeed) least = mid; else most = mid;
            }
            var ahead = Look(At(0, -20, most - 0.05));
            Assert.That(ahead.Verdict, Is.EqualTo(LipSpeed.Short));
            Assert.That(Look(At(0, -20, most + 0.05), ahead).Verdict, Is.EqualTo(LipSpeed.Short), "just over does not flicker");
            Assert.That(Look(At(0, -20, most + 1), ahead).Verdict, Is.EqualTo(LipSpeed.Good));
            Assert.That(Look(At(0, -20, most + 0.05), ahead).Verdict, Is.EqualTo(LipSpeed.Good), "and stays good down to the edge");
        }

        [Test]
        public void AFrameMakesNoGarbage()
        {
            var s = new SpeedReadoutState();
            var r = At(0, -20, 8);
            var ahead = new JumpAhead();
            void Frame(double speed) { ahead.Look(r, Jumps, Snow); s.Update(Dt, speed, false, ahead); }
            for (int i = 0; i < 100; i++) Frame(i);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) Frame(i);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
        }
    }
}

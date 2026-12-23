using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The afternoon's bumps on a groomed run (<see cref="AfternoonBumps"/>): their size and roundness, what they do to a
    /// careful and a careless rider, and that they do nothing where they are not.
    /// </summary>
    public sealed class AfternoonBumpsTests
    {
        const double Dt = 1 / 120.0;

        /// <summary>a groomed plane falling toward -y, bumped up from 30 m down by `strength`</summary>
        sealed class Run : IGround, ISoftBumpGround
        {
            readonly double _fall, _strength;

            public Run(double deg, double strength) { _fall = Math.Tan(deg * Tuning.D2R); _strength = strength; }

            public double SoftBumps(double x, double y) => _strength * Geom2D.SmoothStep(-y, 30, 40);

            public double groundHeight(double x, double y, double z = double.NaN) =>
                _fall * y + AfternoonBumps.At(x, y, SoftBumps(x, y), 0, -_fall);

            /// <summary>over 2 m, as <see cref="DemGround"/> takes it on a pack's 1 m heights</summary>
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN)
            {
                o ??= new double[3];
                double nx = (groundHeight(x - 1, y) - groundHeight(x + 1, y)) / 2;
                double ny = (groundHeight(x, y - 1) - groundHeight(x, y + 1)) / 2;
                double l = Geom2D.Length(nx, ny, 1);
                o[0] = nx / l; o[1] = ny / l; o[2] = 1 / l;
                return o;
            }

            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) { o[0] = o[1] = o[3] = 0; o[2] = 1; return o; }
            public double[] exposureAt(double x, double y, double[] o) { o[0] = o[1] = 0; return o; }
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        /// <summary>
        /// What 100 m at a held speed was like: the share of the time in the air, the longest hop (s), the hops, the weight on the
        /// board on the snow (g, its 95th percentile), and the share of the speed the landings left.
        /// </summary>
        struct Trip
        {
            public double AirShare, LongestAir, Hops, Push, Kept;
            public bool Fell;
        }

        /// <summary>the mean of eight lines down the fall line, on soft knees or stiff legs</summary>
        static Trip Ride(double deg, double strength, double speed, bool soft)
        {
            Trip a = default;
            const int Lines = 8;
            for (int k = 0; k < Lines; k++)
            {
                var t = Down(new Rider(new Run(deg, strength), null), k * 11.3, -40, Math.PI, speed, soft);
                a.AirShare += t.AirShare / Lines; a.Hops += t.Hops / Lines; a.Push += t.Push / Lines; a.Kept += t.Kept / Lines;
                a.LongestAir = Math.Max(a.LongestAir, t.LongestAir);
                a.Fell |= t.Fell;
            }
            return a;
        }

        static Trip Down(Rider r, double x, double y, double heading, double speed, bool soft)
        {
            r.Reset(x, y, heading, 1);
            double dx = Math.Sin(heading), dy = Math.Cos(heading);
            r.Vx = dx * speed; r.Vy = dy * speed;
            var n = r.Pack.groundNormal(x, y);
            r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            var input = new Input { Squat = soft };
            var push = new List<double>();
            var t = new Trip { Kept = 1 };
            double air = 0, steps = 0, flying = 0, vz = r.Vz;
            while (Geom2D.Length(r.X - x, r.Y - y) < 100 && steps < 6000)
            {
                bool was = r.OnGround;
                r.Update(Dt, input);
                steps++;
                if (r.Crashed > 0) { t.Fell = true; break; }
                if (!r.OnGround) { air++; flying += Dt; if (was) t.Hops++; }
                else
                {
                    if (was) push.Add(1 + (r.Vz - vz) / Dt / Tuning.G);
                    else t.Kept *= Math.Min(1, Geom2D.Length(r.Vx, r.Vy) / speed);
                    flying = 0;
                }
                t.LongestAir = Math.Max(t.LongestAir, flying);
                vz = r.Vz;
                double now = Geom2D.Length(r.Vx, r.Vy); // held, as a rider holds it with his turns
                r.Vx *= speed / now; r.Vy *= speed / now;
            }
            push.Sort();
            t.Push = push.Count > 0 ? push[push.Count * 95 / 100] : 0;
            t.AirShare = air / steps;
            return t;
        }

        static string Say(double v, bool soft, Trip t) =>
            $"{v} m/s {(soft ? "soft " : "stiff")}: in the air {t.AirShare:P0}, longest {t.LongestAir:F2} s, hops {t.Hops:F1}, "
            + $"push {t.Push:F2} g, speed kept {t.Kept:P0}{(t.Fell ? ", FELL" : "")}";

        [Test]
        public void TheyAreLowAndRound()
        {
            var o = new double[3];
            double fall = Math.Tan(24 * Tuning.D2R), top = 0, steep = 0, slip = 0;
            var all = new List<double>();
            for (double x = 0; x < 200; x += 1.3)
                for (double y = 0; y < 200; y += 1.7)
                {
                    AfternoonBumps.Grad(x, y, 1, 0, -fall, o);
                    double h = AfternoonBumps.At(x, y, 1, 0, -fall), e = 1e-4;
                    Assert.That(o[0], Is.EqualTo(h).Within(1e-12));
                    double east = AfternoonBumps.At(x + e, y, 1, 0, -fall) - AfternoonBumps.At(x - e, y, 1, 0, -fall);
                    slip = Math.Max(slip, Math.Abs(o[1] - east / (2 * e)));
                    steep = Math.Max(steep, Geom2D.Length(o[1], o[2]));
                    top = Math.Max(top, h);
                    all.Add(h);
                }
            all.Sort();
            TestContext.Out.WriteLine($"lowest {all[0]:F3} m, 2% under {all[all.Count / 50]:F3}, median {all[all.Count / 2]:F3}, "
                + $"95% under {all[all.Count * 95 / 100]:F3}, top {top:F3}, steepest {steep:F3}, slope error {slip:G2}");
            Assert.That(all[all.Count * 95 / 100], Is.InRange(0.15, 0.3), "a big mound");
            // where two of the field's regions blend, a trough can dip a little under the hill, as the moguls' do
            Assert.That(all[0], Is.GreaterThan(-0.08), "piled on the hill, not dug out of it");
            Assert.That(all[all.Count / 50], Is.GreaterThan(-0.005), "and the dips are rare");
            Assert.That(top, Is.LessThan(0.45));
            Assert.That(steep, Is.LessThan(0.5), "the most the drawn slope's bytes hold");
            Assert.That(slip, Is.LessThan(0.01), "the drawn slope is the ridden bumps'");
        }

        [Test]
        public void TheirSizeDoesNotFollowThePitch()
        {
            double gentle = AfternoonBumps.At(31, 17, 0.8, 0, -0.1);
            foreach (double deg in new[] { 5.0, 20, 38 })
                Assert.That(AfternoonBumps.At(31, 17, 0.8, 0, -Math.Tan(deg * Tuning.D2R)), Is.EqualTo(gentle).Within(1e-9));
            Assert.That(AfternoonBumps.At(31, 17, 0, 0, -0.4), Is.Zero);
            Assert.That(double.IsFinite(AfternoonBumps.At(31, 17, 1, 0, 0)), "on the flat");
        }

        [Test]
        public void SoftKneesFlowAndStiffLegsGetBounced()
        {
            var trips = new Dictionary<(double, bool), Trip>();
            foreach (double v in new[] { 10.0, 15, 20 })
                foreach (bool soft in new[] { true, false })
                {
                    var t = trips[(v, soft)] = Ride(22, 0.9, v, soft);
                    TestContext.Out.WriteLine(Say(v, soft, t));
                }
            Assert.That(trips.Values.Any(t => t.Fell), Is.False, "they never throw a rider who points it");
            Assert.That(trips[(10, true)].AirShare, Is.LessThan(0.01));
            Assert.That(trips[(15, true)].AirShare, Is.LessThan(0.05), "soft knees keep the snow");
            Assert.That(trips[(15, true)].Kept, Is.GreaterThan(0.95), "and the speed");
            Assert.That(trips[(20, false)].AirShare, Is.GreaterThan(0.2), "stiff and fast gets bounced");
            Assert.That(trips[(20, true)].AirShare, Is.LessThan(trips[(20, false)].AirShare / 3), "the same speed on soft knees");
            Assert.That(trips[(20, false)].Kept, Is.LessThan(0.9), "and slowed");
            Assert.That(trips[(20, false)].LongestAir, Is.LessThan(1), "in hops, not jumps");
        }
    }
}

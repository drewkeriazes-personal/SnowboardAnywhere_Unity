using System;
using NUnit.Framework;
using static SnowboardAnywhere.Sim.Tests.Plane;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// The rider's snow patch (a time trial ghost's path, Game.RiderBody.GhostPatch): its feel replaces the snow's, and
    /// its banks ride as ground, turn the board along the run and never launch it. A null patch is the TS ride, which
    /// the golden traces prove.
    /// </summary>
    public sealed class SnowPatchTests
    {
        /// <summary>a strip down the fall line (x = 0) <see cref="Half"/> m either side, with a bank outside each edge</summary>
        sealed class Strip : ISnowPatch
        {
            public const double Half = 1.2, BankWidth = 2.6, BankHeight = 0.5;
            public SnowFeel Feel = new SnowFeel(0.3, 0.02, 0, 1, 0.3, 0.003);
            public bool Banks = true;
            /// <summary>a bank that rises straight to its full height and ends there in a wall, as a hole in one would</summary>
            public bool Cut;

            public void Apply(double x, double y, SnowState snow, SurfaceInfo surface)
            {
                if (Math.Abs(x) < Half) Feel.BlendInto(snow, 1);
            }

            public double Bank(double x, double y)
            {
                double s = (Math.Abs(x) - Half) / BankWidth;
                if (!Banks || s <= 0 || s >= 1) return 0;
                return Cut ? BankHeight * s : BankHeight * Math.Sin(Math.PI * s);
            }
        }

        [Test]
        public void BankRidesAsGround()
        {
            var r = carveStart(15, 10);
            var strip = new Strip();
            double crest = Strip.Half + Strip.BankWidth / 2;
            double plainCrest = Collision.GroundAt(r, crest, 5, 0), plainMid = Collision.GroundAt(r, 0, 5, 0);
            r.SnowPatch = strip;
            Assert.AreEqual(plainCrest + Strip.BankHeight, Collision.GroundAt(r, crest, 5, 0), 1e-9, "the crest stands over the ground");
            Assert.AreEqual(plainMid, Collision.GroundAt(r, 0, 5, 0), 0, "the strip itself is the ground");
            var flat = Collision.GroundNormalAt(r, 0, 5, 0);
            var up = Collision.GroundNormalAt(r, Strip.Half + 0.5, 5, 0);
            Assert.That(up[0], Is.LessThan(-0.2), "the bank's face leans the normal back toward the strip");
            Assert.AreEqual(0, flat[0], 1e-12, "the strip's own normal is the ground's");
            Assert.AreEqual(1, Math.Sqrt(up[0] * up[0] + up[1] * up[1] + up[2] * up[2]), 1e-9, "a unit normal");
        }

        /// <summary>
        /// <paramref name="v"/> m/s at <paramref name="dirDeg"/> degrees across a <paramref name="deg"/> degree slope from
        /// the strip's middle, for 2 s: the furthest out either way, the time off the snow, the most the board's heading
        /// strayed from its travel, and the most it rose over the ground under it (m)
        /// </summary>
        static Rider Ride(double deg, double v, double dirDeg, bool banks, out double minX, out double maxX, out double air,
            out double slip, out double over)
        {
            var r = carveStart(deg, v, dirDeg * D);
            r.SnowPatch = new Strip { Banks = banks };
            minX = maxX = air = slip = over = 0;
            for (int i = 0; i < 240; i++)
            {
                r.Update(DT, input());
                minX = Math.Min(minX, r.X); maxX = Math.Max(maxX, r.X);
                if (!r.OnGround) air += DT;
                slip = Math.Max(slip, Math.Abs(angle(r.Heading - Math.Atan2(r.Vx, r.Vy))));
                over = Math.Max(over, r.Z - Collision.GroundAt(r, r.X, r.Y, r.Z));
            }
            return r;
        }

        /// <summary>16 m/s at 20 degrees into the bank: it keeps the board on the strip, turned along the run with it</summary>
        [Test]
        public void BankTurnsTheBoardAlongTheRun()
        {
            var bare = Ride(15, 16, 20, false, out _, out double bareX, out _, out _, out _);
            Assert.That(bareX, Is.GreaterThan(Strip.Half + Strip.BankWidth + 2), "the setup reaches past where the bank stands");
            var r = Ride(15, 16, 20, true, out double minX, out double maxX, out double air, out double slip, out _);
            double crest = Strip.Half + Strip.BankWidth / 2, travel = Math.Atan2(r.Vx, r.Vy);
            check("held between the banks' crests", maxX < crest && minX > -crest, $"x {f(minX)} to {f(maxX)} m");
            check("never off the snow", air == 0, $"{f(air)} s in the air");
            check("still down the run", Math.Abs(angle(travel)) < 20, $"travel {f(angle(travel))} deg");
            check("the board turns with its travel", slip < 3, $"at most {f(slip)} deg between heading and travel");
            check("speed kept", r.Speed > 0.9 * bare.Speed, $"{f(r.Speed)} vs {f(bare.Speed)} m/s without banks");
        }

        /// <summary>
        /// 22 m/s at 60 degrees: too hard to turn, it rides over the bank and drops off its far side, never thrown higher
        /// over the ground than the bank stands (the rule rock domes keep, Jumps.FollowGround)
        /// </summary>
        [Test]
        public void HardEntryRidesOverWithoutLaunching()
        {
            Ride(20, 22, 60, true, out _, out double maxX, out _, out _, out double over);
            Assert.That(maxX, Is.GreaterThan(Strip.Half + Strip.BankWidth), "over the bank");
            check("never above the bank's height", over <= Strip.BankHeight + 0.05, $"{f(over)} m over the ground");
        }

        /// <summary>
        /// 20 m/s into the bank at a slant (15 to 75 degrees across a 20 degree slope): whenever the board is off the snow,
        /// it never climbs faster than the slope under the bank would carry it, the step off a bank that ends in a wall too
        /// </summary>
        [Test]
        public void SlantedEntryNeverLeavesClimbing()
        {
            const double deg = 20;
            foreach (bool cut in new[] { false, true })
            {
                for (double dir = 15; dir <= 75; dir += 15)
                {
                    var r = carveStart(deg, 20, dir * D);
                    r.SnowPatch = new Strip { Cut = cut };
                    double worst = double.NegativeInfinity;
                    for (int i = 0; i < 240; i++)
                    {
                        r.Update(DT, input());
                        // the plane's own vertical speed for this travel (ground = -tan(deg) y)
                        if (!r.OnGround) worst = Math.Max(worst, r.Vz + Math.Tan(deg * D) * r.Vy);
                    }
                    string what = $"{dir} deg{(cut ? ", a bank ending in a wall" : "")}: never climbing off the snow";
                    check(what, worst <= 1e-6, double.IsInfinity(worst) ? "never off it" : $"at most {f(worst, 3)} m/s over the slope's");
                }
            }
        }

        [Test]
        public void FeelRidesOnTheStripOnly()
        {
            var on = carveStart(15, 10);
            var off = carveStart(15, 10);
            off.X = 20;
            var strip = new Strip();
            on.SnowPatch = strip;
            var offPatched = carveStart(15, 10);
            offPatched.X = 20;
            offPatched.SnowPatch = strip;
            on.Update(DT, input()); off.Update(DT, input()); offPatched.Update(DT, input());
            Assert.AreEqual(strip.Feel.Grip, on.Snow.grip, 1e-12, "grip");
            Assert.AreEqual(strip.Feel.Drag0, on.Snow.drag0, 1e-12, "base drag");
            Assert.AreEqual(strip.Feel.Scrub, on.Snow.skidScrub, 1e-12, "skid scrub");
            Assert.AreEqual(off.Snow.grip, offPatched.Snow.grip, 0, "off the strip the snow is its own");
            Assert.AreEqual(off.Speed, offPatched.Speed, 0, "and rides the same");
        }

        [Test]
        public void BlendIsPartial()
        {
            var snow = new SnowState();
            double g0 = snow.grip, d0 = snow.drag0;
            var feel = new SnowFeel(0.2, -1, 0.5, 0.5, 2, 0.1);
            feel.BlendInto(snow, 0);
            Assert.AreEqual(g0, snow.grip, "weight 0: unchanged");
            feel.BlendInto(snow, 0.5);
            Assert.AreEqual((g0 + 0.2) / 2, snow.grip, 1e-12);
            Assert.AreEqual((d0 - 1) / 2, snow.drag0, 1e-12, "a negative drag pushes");
            feel.BlendInto(snow, 7);
            Assert.AreEqual(0.2, snow.grip, 1e-12, "over 1 is all the way");
        }
    }
}

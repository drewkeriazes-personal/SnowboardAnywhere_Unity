using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>What the park's riders do in the air: which tricks, how often, and a turn that is done before the snow comes</summary>
    public class ParkTrickTests
    {
        static List<ParkTrick> Many(double skill, double time, JumpSize size, int n = 20000)
        {
            var rng = new Rng(3);
            var all = new List<ParkTrick>();
            for (int i = 0; i < n; i++)
                all.Add(ParkTrick.Pick(ParkFlair.Draw(rng), skill, time, size, rng.next(), default, all.LastOrDefault(), rng));
            return all;
        }

        static List<ParkTrick> Of(ParkFlair who, double far, int n = 4000)
        {
            var rng = new Rng(5);
            return Enumerable.Range(0, n).Select(_ => ParkTrick.Pick(who, 1, 2, JumpSize.Large, far, default, default, rng)).ToList();
        }

        /// <summary>the same rider is known again: he keeps to his grab, his way round and what he likes</summary>
        [Test]
        public void EachRiderHasHisOwnWay()
        {
            var grabber = Of(new ParkFlair(ParkTaste.Grabber, ParkAir.Mute, true), 0.5);
            var spinner = Of(new ParkFlair(ParkTaste.Spinner, ParkAir.Indy, false), 0.5);
            var grabs = grabber.Where(t => t.Kind == ParkTrickKind.Grab).ToList();
            Assert.That(grabs.Count(t => t.Air == ParkAir.Mute), Is.GreaterThan(grabs.Count * 0.6));
            var spins = spinner.Where(t => t.Spin != 0).ToList();
            Assert.That(spins.Count(t => t.Spin < 0), Is.GreaterThan(spins.Count * 0.75));
            Assert.That(spins.Count, Is.GreaterThan(1.4 * grabber.Count(t => t.Spin != 0)));
            Assert.That(grabs.Count, Is.GreaterThan(2 * spinner.Count(t => t.Kind == ParkTrickKind.Grab)));
        }

        [Test]
        public void TheBigOnesComeAtTheEnd()
        {
            var who = new ParkFlair(ParkTaste.Spinner, ParkAir.Indy, true);
            int Big(double far) => Of(who, far).Count(t => t.Kind >= ParkTrickKind.OneAndHalf);
            Assert.That(Big(1), Is.GreaterThan(1.7 * Big(0)));
        }

        /// <summary>each grab gets hold, for a moment or for most of the flight, and is let go in time</summary>
        [TestCase(ParkBody.GrabS + 0.01, 0.04, 0.12)]
        [TestCase(1.8, 0.3, 1.1)]
        public void GrabsAreHeldShortAndLong(double whole, double shortest, double longest)
        {
            var held = new List<double>();
            foreach (var t in Many(1, whole, JumpSize.Large, 3000).Where(t => t.Kind == ParkTrickKind.Grab))
            {
                double on = 0;
                for (double s = 0; s < whole; s += 0.01)
                {
                    ParkBody.InAir(s, whole, t).Grabs(out double share);
                    if (share == 1) on += 0.01;
                    if (share > 0) Assert.That(whole - s, Is.GreaterThan(ParkBody.FeelS - 0.011), "his hands are free for the landing");
                }
                held.Add(on);
            }
            Assert.That(held.Min(), Is.InRange(0.03, shortest + 0.1));
            Assert.That(held.Max(), Is.GreaterThan(longest));
        }

        [Test]
        public void ThePushComesBackBeforeTheSnow()
        {
            const double whole = 1.8;
            var all = Many(1, whole, JumpSize.Large, 3000);
            Assert.That(all.Any(t => t.Tweak > 20) && all.Any(t => t.Tweak < -20), Is.True);
            foreach (var t in all.Where(t => t.Tweak != 0).Take(200))
            {
                double most = 0, was = 0;
                for (double s = 0; s <= whole; s += 1.0 / 60)
                {
                    double now = t.Pushed(s, whole);
                    Assert.That(Math.Abs(now - was), Is.LessThan(8), "no snap");
                    most = Math.Max(most, Math.Abs(now));
                    was = now;
                }
                Assert.That(most, Is.EqualTo(Math.Abs(t.Tweak)).Within(3));
                Assert.That(t.Pushed(whole - ParkBody.FeelS, whole), Is.Zero);
            }
        }

        [Test]
        public void TheHarderTheRarer()
        {
            var all = Many(1, 2, JumpSize.Large);
            var often = ((ParkTrickKind[])Enum.GetValues(typeof(ParkTrickKind))).Select(k => all.Count(t => t.Kind == k)).ToList();
            TestContext.WriteLine(string.Join(", ", often.Select((n, i) => $"{(ParkTrickKind)i} {100.0 * n / all.Count:F1}%")));
            Assert.That(often.Skip(1), Is.Ordered.Descending,
                "of the tricks; straight airs are what most do where there is time for nothing else");
            Assert.That(often.Last(), Is.Positive, "the best do everything");
        }

        [TestCase(0.3, 2, JumpSize.Large)]
        [TestCase(0.6, 2, JumpSize.Large)]
        [TestCase(1, 0.6, JumpSize.Large)]
        [TestCase(1, 1.2, JumpSize.Large)]
        [TestCase(1, 2, JumpSize.Small)]
        [TestCase(1, 2, JumpSize.Medium)]
        public void NobodyTriesWhatHeHasNoSkillOrTimeFor(double skill, double time, JumpSize size)
        {
            var all = Many(skill, time, size, 4000);
            foreach (var t in all)
            {
                Assert.That(ParkTrick.Can(t.Kind, skill, time, size), Is.True, t.Kind.ToString());
                Assert.That(t.Air < ParkAir.Indy || t.Air > ParkAir.Mute || time >= ParkBody.GrabS, Is.True, "time for a grab");
            }
            int most = all.Max(t => Math.Max(Math.Abs(t.Spin), Math.Abs(t.Flip)));
            int allowed = skill < 0.5 || time < 0.65 ? 0 : size == JumpSize.Small ? 180
                : size == JumpSize.Medium || skill < 0.75 ? 360 : 540;
            Assert.That(most, Is.LessThanOrEqualTo(allowed));
        }

        [Test]
        public void BothWaysRoundAndEveryGrab()
        {
            var all = Many(1, 2, JumpSize.Large);
            foreach (int spin in new[] { 180, 360, 540, 720 })
                Assert.That(all.Count(t => t.Spin == spin), Is.EqualTo(all.Count(t => t.Spin == -spin)).Within(20).Percent, $"{spin}");
            Assert.That(all.Any(t => t.Flip > 0) && all.Any(t => t.Flip < 0), Is.True);
            foreach (ParkAir air in Enum.GetValues(typeof(ParkAir))) Assert.That(all.Any(t => t.Air == air), Is.True, air.ToString());
        }

        [Test]
        public void TwoInARowRarelyDoTheSame()
        {
            var all = Many(1, 2, JumpSize.Large);
            int tricks = 0, same = 0;
            for (int i = 1; i < all.Count; i++)
            {
                if (all[i].Kind == ParkTrickKind.Straight) continue;
                tricks++;
                if (all[i].Kind == all[i - 1].Kind && all[i].Air == all[i - 1].Air && all[i].Flip == all[i - 1].Flip) same++;
            }
            Assert.That((double)same / tricks, Is.LessThan(0.03));
        }

        [TestCase(0.8)]
        [TestCase(2.2)]
        public void TheTurnRunsEvenAndIsDoneBeforeTheSnow(double whole)
        {
            double was = 0, fastest = 0;
            for (double t = 0; t <= whole; t += 0.001)
            {
                double now = ParkTrick.Share(t, whole);
                Assert.That(now, Is.GreaterThanOrEqualTo(was));
                fastest = Math.Max(fastest, (now - was) / 0.001);
                was = now;
            }
            Assert.That(ParkTrick.Share(whole - ParkBody.FeelS, whole), Is.EqualTo(1).Within(1e-9));
            Assert.That(fastest * (whole - ParkBody.FeelS), Is.LessThan(1.4), "no part of it a snap");
        }

        // ---- the facing, on the snow

        [TestCase(0, 180, true)]
        [TestCase(0, -540, true)]
        [TestCase(0, 360, false)]
        [TestCase(180, 180, false)]
        [TestCase(180, 0, true)]
        [TestCase(-180, 720, true)]
        public void HeLandsSquareAndComesRoundLater(double from, int spin, bool rides)
        {
            var g = new CrowdRider { Flipped = 360 };
            g.LandTurned(from, spin);
            Assert.That(g.Flipped, Is.Zero);
            Assert.That(Math.Abs(g.Turned), Is.EqualTo(rides ? 180 : 0), rides ? "switch" : "facing ahead");
            for (double t = 0; t < 5; t += 1.0 / 60) g.ComeRound(1.0 / 60, true);
            Assert.That(Math.Abs(g.Turned), Is.EqualTo(rides ? 180 : 0), "not on a run-in");
            double was = g.Turned;
            for (double t = 0; t < 5; t += 1.0 / 60)
            {
                g.ComeRound(1.0 / 60, false);
                Assert.That(Math.Abs(g.Turned - was), Is.LessThan(8), "no snap");
                was = g.Turned;
            }
            Assert.That(g.Turned, Is.Zero);
        }
    }
}

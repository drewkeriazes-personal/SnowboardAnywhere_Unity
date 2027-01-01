using System;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.ParkCheck;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Every jump of the real park layouts, ridden on the pack's own ground at the speed on its sign and from its speed check
    /// mark, by a rider who holds the jump's line. Skipped for a pack with no parks block.
    /// </summary>
    public sealed class ParkSignSpeedTests
    {
        ParkRide _ride;

        void Open(string slug)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            if (pack.Features.Parks == null) Assert.Ignore($"the {slug} pack has no parks in it");
            _ride = new ParkRide(new LoadedPack(pack), pack.Features);
            Assert.That(_ride.Parks.Jumps, Is.Not.Empty);
            _ride.Build(_ride.Parks.Jumps);
        }

        /// <summary>with no pump, his own, and every one timed: the lip speed is the sign's, so only the ride to it differs</summary>
        [Test]
        public void EveryJumpLandsOnItsStraightAtItsSignsSpeed([Values("vail", "breckenridge")] string slug,
            [Values("off", "own", "timed")] string pump)
        {
            Open(slug);
            _ride.Pump = pump == "off" ? PumpTune.Off : PumpTune.Real;
            _ride.Timed = pump == "timed";
            Assert.Multiple(() =>
            {
                foreach (var j in _ride.Parks.Jumps)
                {
                    var run = _ride.AtTheLip(j, j.ClearSpeed);
                    string what = $"{j.Size} on {j.HillDeg:F1} deg at ({j.X:F0}, {j.Y:F0}), {j.ClearSpeed:F2} m/s: down " +
                        $"{run.Down - j.LandingS:F2} m into a {j.LandingLength:F1} m landing, {run.Quality}";
                    TestContext.Out.WriteLine(what);
                    Assert.That(run.Down, Is.InRange(j.LandingS, j.RunOutS), what);
                    Assert.That(run.Quality, Is.EqualTo(LandingQuality.Clean), what);
                }
            });
        }

        /// <summary>popped as hard as he can at the sign's speed, and at the speed a glide and a timed pump bring</summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        [TestCase("park-city-mountain")]
        public void EveryJumpPoppedAtTheSpeedItIsRiddenAtLandsClean(string slug)
        {
            Open(slug);
            _ride.Pops = true;
            Assert.Multiple(() =>
            {
                foreach (var j in _ride.Parks.Jumps)
                    foreach (double speed in new[] { j.ClearSpeed, j.FlowSpeed, j.TimedSpeed })
                    {
                        var run = _ride.AtTheLip(j, speed);
                        string what = $"{j.Size} on {j.HillDeg:F1} deg at ({j.X:F0}, {j.Y:F0}), {speed:F2} m/s: " +
                            $"down {run.Down - j.LandingS:F2} m into a {j.LandingLength:F1} m landing, {run.Quality}";
                        TestContext.Out.WriteLine(what);
                        Assert.That(run.Down, Is.GreaterThan(j.LandingS - 0.5), what);
                        Assert.That(run.Quality, Is.EqualTo(LandingQuality.Clean), what);
                    }
            });
        }

        /// <summary>both ends of the speeds on a sign land on the straight, or at the fast end on the first of the run-out</summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void EveryJumpLandsAtBothEndsOfItsSignsSpeeds(string slug)
        {
            Open(slug);
            Assert.Multiple(() =>
            {
                foreach (var j in _ride.Parks.Jumps)
                {
                    var (from, to) = j.Lands(true);
                    foreach (int kmh in new[] { from, to })
                    {
                        var run = _ride.AtTheLip(j, kmh / 3.6);
                        string what = $"{j.Size} at ({j.X:F0}, {j.Y:F0}), {kmh} of {from}-{to} km/h, lip {run.Lip * 3.6:F1}: " +
                            $"down {run.Down - j.LandingS:F2} m " +
                            $"into a {j.LandingLength:F1} m landing, {run.Quality}";
                        TestContext.Out.WriteLine(what);
                        Assert.That(run.Down, Is.InRange(j.LandingS - 0.5, j.RunOutS + 2), what);
                        Assert.That(run.Quality, Is.Not.EqualTo(LandingQuality.Crash), what);
                    }
                }
            });
        }

        /// <summary>a mark is for groomed snow: the lanes', which reach up to it</summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void AGlideFromEachMarkReachesTheLipAtTheSignsSpeed(string slug)
        {
            Open(slug);
            Assert.Multiple(() =>
            {
                foreach (var j in _ride.Parks.Jumps)
                {
                    if (double.IsNaN(j.DropMark)) continue;
                    double lip = _ride.Ride(j, -j.DropMark, 0).Lip;
                    string what = $"{j.Size} on {j.HillDeg:F1} deg at ({j.X:F0}, {j.Y:F0}): from {j.DropMark:F0} m, {lip:F2} of {j.ClearSpeed:F2} m/s";
                    TestContext.Out.WriteLine(what);
                    Assert.That(lip, Is.EqualTo(j.ClearSpeed).Within(0.05 * j.ClearSpeed), what);
                }
            });
        }

        /// <summary>
        /// The gauge on the way in: from 30 m above the takeoff (less where he starts nearer), at a speed short of the band, in its
        /// middle and past it, the lip speed it says is near the one a rider who glides on has, and its word is what then happens.
        /// On Vail's steeper lines it reads up to 5% off, and once 7%.
        /// </summary>
        [TestCase("vail", 0.06, 0.3)]
        [TestCase("breckenridge", 0.03, 0)]
        public void TheGaugeSaysOnTheWayInWhatThenHappens(string slug, double share, double off)
        {
            Open(slug);
            var ahead = new JumpAhead();
            Assert.Multiple(() =>
            {
                foreach (var j in _ride.Parks.Jumps)
                    foreach (double at in new[] { -20.0, -5, 2 })
                        foreach (double part in new[] { -0.5, 0.5, 1.5 })
                        {
                            double want = j.LeastSpeed + part * (j.MostSpeed - j.LeastSpeed), from = want;
                            if (want < 3) continue; // stops on the kicker
                            var run = _ride.Ride(j, at, from);
                            for (int i = 0; i < 20 && !(Math.Abs(run.Lip - want) < 0.001 * want); i++)
                                run = _ride.Ride(j, at, from *= double.IsNaN(run.Lip) ? 1.2 : want / run.Lip);
                            if (from < 0.5) continue; // from there even a standing start gets more
                            ahead.Clear();
                            var r = _ride.Start(j, at, from);
                            r.Update(Tuning.Step, new Input()); // the snow under him is read as he rides
                            ahead.Look(r, _ride.Parks.Jumps, _ride.Ground);
                            string what = $"{j.Size} at ({j.X:F0}, {j.Y:F0}) from {at} m at {from:F1} m/s: says {ahead.AtLip:F2}, " +
                                $"has {run.Lip:F2}, {ahead.Verdict}, down {run.Down - j.LandingS:F1} m into {j.LandingLength:F1}";
                            TestContext.Out.WriteLine(what);
                            Assert.That(ahead.Jump, Is.SameAs(j), what);
                            Assert.That(ahead.AtLip, Is.EqualTo(run.Lip).Within(share * run.Lip + off), what);
                            var word = part < 0 ? LipSpeed.Short : part > 1 ? LipSpeed.Long : LipSpeed.Good;
                            Assert.That(ahead.Verdict, Is.EqualTo(word), what);
                        }
            });
        }
    }
}

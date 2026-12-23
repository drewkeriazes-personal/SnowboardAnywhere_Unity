using System.Collections.Concurrent;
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
            _ride = new ParkRide(pack, pack.Features, new ConcurrentQueue<string>().Enqueue);
            Assert.That(_ride.Parks.Jumps, Is.Not.Empty);
            _ride.Build(_ride.Parks.Jumps);
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void EveryJumpLandsOnItsStraightAtItsSignsSpeed(string slug)
        {
            Open(slug);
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

        /// <summary>Breckenridge only: Vail's surface mask has no grooming under its parks, and a mark is for groomed snow</summary>
        [Test]
        public void AGlideFromEachMarkReachesTheLipAtTheSignsSpeed()
        {
            Open("breckenridge");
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
    }
}

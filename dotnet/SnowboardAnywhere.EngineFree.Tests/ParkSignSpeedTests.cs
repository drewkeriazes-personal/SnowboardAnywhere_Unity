using System;
using System.Collections.Concurrent;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Every jump of the real park layouts, ridden on the pack's own ground at the speed on its sign and from its speed check
    /// mark, by a rider who holds the jump's line. Skipped for a pack with no parks block.
    /// </summary>
    public sealed class ParkSignSpeedTests
    {
        PackParks _parks;
        DemGround _ground;

        void Open(string slug)
        {
            var pack = PackReader.Load(Repo.PackDir(slug));
            if (pack.Features.Parks == null) Assert.Ignore($"the {slug} pack has no parks in it");
            var session = new RideSession(new PackStream(pack, new ConcurrentQueue<string>().Enqueue));
            PackParks.LoadGround(pack.Fine, pack.Features.Parks, pack.Moguls);
            _ground = session.Ground;
            _parks = PackParks.Lay(pack.Features, _ground);
            Assert.That(_parks.Jumps, Is.Not.Empty);
            foreach (var j in _parks.Jumps) session.Surround(j.X, j.Y); // what a rider there brings in
            var edits = new TerrainEdits();
            foreach (var j in _parks.Jumps) edits.Add(j);
            _ground.edits = edits;
        }

        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void EveryJumpLandsOnItsStraightAtItsSignsSpeed(string slug)
        {
            Open(slug);
            Assert.Multiple(() =>
            {
                foreach (var j in _parks.Jumps)
                {
                    var run = AtTheLip(j, j.ClearSpeed);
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
                foreach (var j in _parks.Jumps)
                {
                    if (double.IsNaN(j.DropMark)) continue;
                    double lip = Ride(j, -j.DropMark, 0).Lip;
                    string what = $"{j.Size} on {j.HillDeg:F1} deg at ({j.X:F0}, {j.Y:F0}): from {j.DropMark:F0} m, {lip:F2} of {j.ClearSpeed:F2} m/s";
                    TestContext.Out.WriteLine(what);
                    Assert.That(lip, Is.EqualTo(j.ClearSpeed).Within(0.05 * j.ClearSpeed), what);
                }
            });
        }

        /// <summary>the ride from the run-in's start that has `speed` at the lip</summary>
        (double Lip, double Down, LandingQuality? Quality) AtTheLip(JumpShape j, double speed)
        {
            double from = 1.2 * speed;
            var run = Ride(j, 0, from);
            for (int i = 0; i < 20 && Math.Abs(run.Lip - speed) > 0.0005 * speed; i++) run = Ride(j, 0, from *= speed / run.Lip);
            return run;
        }

        /// <summary>
        /// Down the line from `from` at `speed`, no input, groomed, to the first landing past the lip. On the snow he is kept on
        /// the line, as a rider's edge keeps him where the hill falls away to a side.
        /// </summary>
        (double Lip, double Down, LandingQuality? Quality) Ride(JumpShape j, double from, double speed)
        {
            double ux = Math.Sin(j.Heading), uy = Math.Cos(j.Heading);
            var r = new Rider(_ground, null) { PressMode = PressMode.Off };
            r.Surface.Groomed = 1;
            j.PointAt(from, out double x, out double y);
            r.Reset(x, y, j.Heading);
            var n = _ground.groundNormal(x, y);
            r.Vx = ux * speed; r.Vy = uy * speed; r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            LandingQuality? quality = null;
            double lip = double.NaN;
            r.Landed += l => quality = l.Quality;
            var idle = new Input();
            for (double t = 0; t < 90; t += Tuning.Step)
            {
                bool was = r.OnGround;
                r.Update(Tuning.Step, idle);
                j.Local(r.X, r.Y, out double s, out double across);
                if (s > j.LipS && !was && r.OnGround) return (lip, s, quality);
                if (s > j.EndS) break;
                if (!r.OnGround || s >= j.LipS) continue;
                double along = r.Vx * ux + r.Vy * uy;
                r.X -= uy * across; r.Y += ux * across; r.Z = _ground.groundHeight(r.X, r.Y);
                r.Vx = along * ux; r.Vy = along * uy; r.Heading = j.Heading;
                lip = along;
            }
            return (lip, double.NaN, quality);
        }
    }
}

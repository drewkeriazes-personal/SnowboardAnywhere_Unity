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

        /// <summary>both ends of the speeds on a sign land on the straight, or at the fast end on the first of the run-out</summary>
        [TestCase("vail")]
        [TestCase("breckenridge")]
        public void EveryJumpLandsAtBothEndsOfItsSignsSpeeds(string slug)
        {
            Open(slug);
            Assert.Multiple(() =>
            {
                foreach (var j in _parks.Jumps)
                {
                    var (from, to) = j.Lands(true);
                    foreach (int kmh in new[] { from, to })
                    {
                        var run = AtTheLip(j, kmh / 3.6);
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

        /// <summary>
        /// The gauge on the way in: from 30 m above the takeoff (less where he starts nearer), at a speed short of the band, in its
        /// middle and past it, the lip speed it says is near the one a rider who glides on has, and its word is what then happens.
        /// Vail's mask has no grooming under its parks: its snow slows him unevenly.
        /// </summary>
        [TestCase("vail", 0.06, 0.3)]
        [TestCase("breckenridge", 0.03, 0)]
        public void TheGaugeSaysOnTheWayInWhatThenHappens(string slug, double share, double off)
        {
            Open(slug);
            var ahead = new JumpAhead();
            Assert.Multiple(() =>
            {
                foreach (var j in _parks.Jumps)
                    foreach (double at in new[] { -20.0, -5, 2 })
                        foreach (double part in new[] { -0.5, 0.5, 1.5 })
                        {
                            double want = j.LeastSpeed + part * (j.MostSpeed - j.LeastSpeed), from = want;
                            if (want < 3) continue; // stops on the kicker
                            var run = Ride(j, at, from);
                            for (int i = 0; i < 20 && !(Math.Abs(run.Lip - want) < 0.001 * want); i++)
                                run = Ride(j, at, from *= double.IsNaN(run.Lip) ? 1.2 : want / run.Lip);
                            if (from < 0.5) continue; // from there even a standing start gets more
                            ahead.Clear();
                            var r = Start(j, at, from);
                            r.Update(Tuning.Step, new Input()); // the snow under him is read as he rides
                            ahead.Look(r, _parks.Jumps, _ground);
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

        /// <summary>the ride from the run-in's start that has `speed` at the lip</summary>
        (double Lip, double Down, LandingQuality? Quality) AtTheLip(JumpShape j, double speed)
        {
            double from = 1.2 * speed;
            var run = Ride(j, 0, from);
            for (int i = 0; i < 20 && Math.Abs(run.Lip - speed) > 0.0005 * speed; i++) run = Ride(j, 0, from *= speed / run.Lip);
            return run;
        }

        /// <summary>a rider `from` m along the line, at `speed` over the map down it, on groomed snow</summary>
        Rider Start(JumpShape j, double from, double speed)
        {
            var r = new Rider(_ground, null) { PressMode = PressMode.Off };
            r.Surface.Groomed = 1;
            j.PointAt(from, out double x, out double y);
            r.Reset(x, y, j.Heading);
            var n = _ground.groundNormal(x, y);
            r.Vx = Math.Sin(j.Heading) * speed; r.Vy = Math.Cos(j.Heading) * speed;
            r.Vz = -(r.Vx * n[0] + r.Vy * n[1]) / n[2];
            return r;
        }

        /// <summary>
        /// Down the line from `from` at `speed`, no input, groomed, to the first landing past the lip. On the snow he is kept on
        /// the line, as a rider's edge keeps him where the hill falls away to a side.
        /// </summary>
        (double Lip, double Down, LandingQuality? Quality) Ride(JumpShape j, double from, double speed)
        {
            double ux = Math.Sin(j.Heading), uy = Math.Cos(j.Heading);
            var r = Start(j, from, speed);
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
                if (s > j.EndS + 2) break;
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

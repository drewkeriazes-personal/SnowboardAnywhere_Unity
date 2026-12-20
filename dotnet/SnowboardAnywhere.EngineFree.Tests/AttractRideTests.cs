using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The menu's generated riders: the start line, the bot's ride, the group and the takes written into attract/.</summary>
    public sealed class AttractRideTests
    {
        const string Run = "Fall Line";
        static PackReader _reader;

        RideSession _session;
        ShotView _view;
        double _sx, _sy;

        [SetUp]
        public void Open()
        {
            _reader ??= PackReader.Load(Repo.PackDir("synth"));
            var stream = new PackStream(_reader, _ => { });
            _session = new RideSession(stream);
            // a start on Fall Line inside the 1 m set, and an eye 30 m up beside the line 400 m below it, looking back up
            var pts = _reader.Features.Runs.First(r => r.Name == Run).Points;
            var top = pts.OrderBy(p => Math.Abs(p[1] + 600)).First();
            var low = pts.OrderBy(p => Math.Abs(p[1] + 200)).First();
            _sx = top[0]; _sy = top[1];
            double cx = low[0] + 60, cy = low[1];
            var pose = new EyePose { x = cx, y = cy, h = Math.Atan2(_sx - cx, _sy - cy) * 180 / Math.PI, pitch = 2, fov = 60, eye = 30 };
            _view = new ShotView(pose, stream.GroundNow(cx, cy), _session.RiderGround);
        }

        List<LinePoint> Line()
        {
            var start = GhostStartLine.Of(_reader.Features, _sx, _sy, Run);
            AttractRide.Preload(_reader.Fine, start, _view);
            return AttractRide.OnGround(start, _view);
        }

        [Test]
        public void StartLineRunsDownFromTheStartEvery4MetresFor15Km()
        {
            var line = GhostStartLine.Of(_reader.Features, _sx, _sy, Run);
            Assert.AreEqual((_sx, _sy), line[0], "from the start");
            double total = 0;
            for (int i = 1; i < line.Count; i++)
            {
                double d = Math.Sqrt(Math.Pow(line[i].X - line[i - 1].X, 2) + Math.Pow(line[i].Y - line[i - 1].Y, 2));
                Assert.That(d, Is.GreaterThan(0).And.LessThanOrEqualTo(2 * GhostStartLine.Step + 1e-9), $"point {i}");
                total += d;
            }
            // Fall Line runs 3 km on from the start: cut near 1.5 km
            Assert.That(total, Is.InRange(GhostStartLine.MaxLength - 60, GhostStartLine.MaxLength + 60));
            Assert.That(line[line.Count - 1].Y, Is.GreaterThan(_sy), "synth falls north");
        }

        [Test]
        public void StartLineReversesARunDrawnUphill()
        {
            var down = _reader.Features.Runs.First(r => r.Name == Run).Points;
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = Run, Points = down.Reverse().ToArray() });
            Assert.AreEqual(GhostStartLine.Of(_reader.Features, _sx, _sy, Run), GhostStartLine.Of(f, _sx, _sy, Run));
        }

        [Test]
        public void StartLineTakesTheNearestPieceOfTheRunAndSkipsAreasAndStubs()
        {
            var real = _reader.Features.Runs.First(r => r.Name == Run).Points;
            var far = real.Select(p => new[] { p[0] + 2000, p[1], p[2] }).ToArray();
            var f = new Features();
            f.Runs.Add(new RunFeature { Name = Run, Points = far });
            f.Runs.Add(new RunFeature { Name = Run, Points = real });
            var onTheStart = new[] { new[] { _sx, _sy, 9000.0 }, new[] { _sx, _sy + 9, 0.0 } };
            f.Runs.Add(new RunFeature { Name = Run, Area = true, Points = onTheStart });
            f.Runs.Add(new RunFeature { Name = Run, Points = new[] { new[] { _sx, _sy, 9000.0 } } });
            Assert.AreEqual(GhostStartLine.Of(_reader.Features, _sx, _sy, Run), GhostStartLine.Of(f, _sx, _sy, Run));

            Assert.IsNull(GhostStartLine.Of(_reader.Features, _sx, _sy, "No Such Run"));
            Assert.IsNull(GhostStartLine.Of(_reader.Features, _sx, _sy, null), "a start with no run");
            var stubs = new Features();
            stubs.Runs.Add(new RunFeature { Name = Run, Area = true, Points = real });
            stubs.Runs.Add(new RunFeature { Name = Run, Points = new[] { real[0] } });
            Assert.IsNull(GhostStartLine.Of(stubs, _sx, _sy, Run), "an area, a one-point run");
        }

        [Test]
        public void WaypointsStepDownhill()
        {
            var w = GhostLineBot.Waypoints(Line());
            Assert.That(w.Count, Is.GreaterThan(10));
            for (int i = 1; i < w.Count; i++) Assert.That(w[i].Z, Is.LessThan(w[i - 1].Z), $"waypoint {i}");
            // a rise on the line (a roller, a bad height) is no waypoint
            var bump = Enumerable.Range(0, 8).Select(i => new LinePoint(0, 10 * i, i == 4 ? 100 : 100 - 3 * i, 100)).ToList();
            Assert.AreEqual(new[] { 0.0, 10, 20, 30, 50, 60, 70 }, GhostLineBot.Waypoints(bump).Select(p => p.Y));
        }

        [Test]
        public void TheBotRidesTheLineInViewWithoutACrash()
        {
            var line = Line();
            var bot = new GhostLineBot(_session, _view);
            var ride = bot.Ride(GhostLineBot.Waypoints(line), 0, false);
            Assert.AreEqual(0, ride.Crashes, "crashes (last hit " + ride.LastHit + ")");
            // it ends once out of sight within the last 10 m of the path, so the last waypoint or two can go unreached
            Assert.That(ride.Reached, Is.GreaterThanOrEqualTo(ride.Waypoints - 2), "the line followed");
            Assert.That(ride.InView, Is.GreaterThan(5), "seen from the shot");
            Assert.That(ride.Duration, Is.LessThanOrEqualTo(GhostLineTuning.MaxS));
            for (int i = 1; i < ride.Samples.Count; i++)
                Assert.AreEqual(0.05, ride.Samples[i].t - ride.Samples[i - 1].t, 1e-9, "20 Hz");
        }

        [Test]
        public void ATrunkOnTheLineIsACrash()
        {
            var w = GhostLineBot.Waypoints(Line());
            var at = w.First(p => Math.Sqrt(Math.Pow(p.X - w[0].X, 2) + Math.Pow(p.Y - w[0].Y, 2)) > 120);
            double z = _view.Ground(at.X, at.Y);
            _session.Colliders.Cylinder(this, at.X, at.Y, 12, z - 1, z + 30);
            var ride = new GhostLineBot(_session, _view).Ride(w, 0, false);
            Assert.That(ride.Crashes, Is.GreaterThan(0));
            Assert.That(ride.LastHit, Is.Not.Empty);
        }

        [Test]
        public void ALineAcrossTheSlopeStallsAndStillEnds()
        {
            double y = _sy + 300, z = _view.Ground(_sx, y);
            var across = new List<LinePoint> { new LinePoint(_sx, y, z, 300), new LinePoint(_sx - 400, y, z, 300) };
            var ride = new GhostLineBot(_session, _view).Ride(across, 0, false);
            Assert.That(ride.Duration, Is.LessThanOrEqualTo(GhostLineTuning.MaxS));
            Assert.That(ride.Skipped, Is.GreaterThan(0), "the target skips on while it stalls");
        }

        [Test]
        public void AStubOfALineIsSkipped()
        {
            var v = AttractRide.Plan(Line(), 2, 1)[0];
            var res = AttractRide.Ride(new GhostLineBot(_session, _view), Line().Take(4).ToList(), v, _view);
            Assert.That(res.Skipped, Does.StartWith("only 4 points"));
            Assert.IsNull(res.Group);
        }

        [Test]
        public void ThePartnersRideApartAndAreCutTogether()
        {
            var line = Line();
            var v = AttractRide.Plan(line, 3, 3)[1];
            var res = AttractRide.Ride(new GhostLineBot(_session, _view), line, v, _view);
            Assert.IsNull(res.Skipped);
            Assert.AreEqual(3, res.Group.Count);
            int n = res.Group[0].Samples.Count, lag = 10;
            Assert.That(res.Group.Select(g => g.Samples.Count), Is.All.EqualTo(n), "one cut");
            for (int j = 2 * lag; j < n; j++)
                for (int p = 0; p < 3; p++)
                    for (int q = p + 1; q < 3; q++)
                    {
                        var a = res.Group[p].Samples[j];
                        var b = res.Group[q].Samples[j];
                        double gap = Math.Sqrt(Math.Pow(a.x - b.x, 2) + Math.Pow(a.y - b.y, 2));
                        Assert.That(gap, Is.GreaterThanOrEqualTo(GhostLineTuning.MinGapM));
                    }
            for (int i = 0; i < 3; i++)
                Assert.AreEqual(v.Goofy[i], (res.Group[i].Samples[n / 2].f & 16) != 0, $"rider {i + 1}'s stance");
            // the first partner rides GapM across from where the lead was LagS before (give or take the drift)
            var lead = res.Lead.Samples;
            int cut = lead.Count - n;
            for (int j = lag; j < n; j++)
            {
                var a = lead[cut + j - lag];
                var b = res.Group[1].Samples[j];
                Assert.That(Math.Sqrt(Math.Pow(a.x - b.x, 2) + Math.Pow(a.y - b.y, 2)),
                    Is.InRange(GhostLineTuning.GapM - GhostLineTuning.DriftM - 0.5, 2 * GhostLineTuning.GapM), $"sample {j}");
            }
        }

        [Test]
        public void ThePlanVariesSidesStancesAndOutfits()
        {
            var near = Enumerable.Range(0, 9).Select(i => new LinePoint(0, i, 0, 100)).ToList();
            var far = Enumerable.Range(0, 9).Select(i => new LinePoint(0, i, 0, 400)).ToList();
            var p = AttractRide.Plan(near, 2, 4);
            Assert.AreEqual(new[] { 1, -1, 1, -1 }, p.Select(v => v.Side));
            Assert.AreEqual(new[] { 0.0, 1, -1, 0 }, p.Select(v => v.Shift));
            Assert.AreEqual(new[] { 0, 0.25, 0.5, 0.75 }, p.Select(v => v.Phase));
            Assert.AreEqual(new[] { false, true }, p[0].Goofy);
            Assert.AreEqual(new[] { "Classic red", "Neon 90s" }, p[0].Outfits);
            Assert.AreEqual(new[] { "Neon 90s", "Safety orange" }, AttractRide.Plan(far, 2, 4)[2].Outfits, "bright out far");
        }

        // ---------------------------------------------------------------- the files

        static string TempPack(string index)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sba-attract-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "attract"));
            var meta = JObject.Parse(File.ReadAllText(Path.Combine(Repo.PackDir("synth"), "meta.json")));
            meta["attract"] = new JObject { ["generated"] = true };
            File.WriteAllText(Path.Combine(dir, "meta.json"), meta.ToString());
            File.WriteAllText(Path.Combine(dir, "attract", "index.json"), index);
            File.WriteAllText(Path.Combine(dir, "attract", "shots.json"), "[{\"id\": \"s\", \"x\": 0, \"y\": 0}]");
            return dir;
        }

        static VariantRide Fake(int index, int riders, double length)
        {
            var v = new GhostVariant
            {
                Index = index, Outfits = Enumerable.Repeat("Forest", riders).ToArray(), Goofy = new bool[riders], Side = 1,
            };
            var group = Enumerable.Range(0, riders).Select(i => new GroupRider
            {
                Samples = Enumerable.Range(0, (int)(length / 0.05) + 1)
                    .Select(k => new ReplaySample { t = 3 + k * 0.05, x = k + 0.123456789, y = i, z = 1, f = 1 }).ToList(),
            }).ToList();
            return new VariantRide { Variant = v, Group = group };
        }

        [Test]
        public void TakesReplaceTheShotsOldOnesAndTheMenuLoadsThem()
        {
            string dir = TempPack("{\"shots\": true, \"generated\": true, \"stills\": [\"s\"], \"looks\": {\"s\": {\"code\": \"c\"}}, " +
                "\"ghosts\": [\"take-1.json\", \"s-start-run-v9-1.json\", \"o-start-run-1.json\"], " +
                "\"shotGhosts\": {\"s\": [\"s-start-run-v9-1.json\", \"../escape.json\"], \"o\": [\"o-start-run-1.json\"]}}");
            string att = Path.Combine(dir, "attract");
            foreach (var f in new[] { "take-1.json", "s-start-run-v9-1.json", "o-start-run-1.json" })
                File.WriteAllText(Path.Combine(att, f), "{}");
            File.WriteAllText(Path.Combine(dir, "escape.json"), "{}");
            try
            {
                Assert.IsNull(AttractRide.Refusal(dir));
                var skipped = new VariantRide { Variant = new GhostVariant { Index = 2 }, Skipped = "test" };
                var rides = new List<VariantRide> { Fake(0, 2, 10), Fake(1, 2, 20), skipped };
                var written = AttractRide.Write(att, "synth", "b1", "s", rides);

                var names = new[] { "s-start-run-v1-1.json", "s-start-run-v1-2.json", "s-start-run-v2-1.json", "s-start-run-v2-2.json" };
                Assert.AreEqual(names, written, "the skipped variant writes nothing");
                Assert.False(File.Exists(Path.Combine(att, "s-start-run-v9-1.json")), "the shot's old take goes");
                Assert.True(File.Exists(Path.Combine(dir, "escape.json")), "nothing outside attract/ is deleted");
                Assert.True(File.Exists(Path.Combine(att, "take-1.json")), "a recorded take stays");
                Assert.True(File.Exists(Path.Combine(att, "o-start-run-1.json")), "another shot's take stays");
                var index = JObject.Parse(File.ReadAllText(Path.Combine(att, "index.json")));
                Assert.AreEqual(new[] { "take-1.json", "o-start-run-1.json" }.Concat(written), index["ghosts"].Select(t => (string)t));
                Assert.AreEqual(written, index["shotGhosts"]["s"].Select(t => (string)t));
                Assert.AreEqual("o-start-run-1.json", (string)index["shotGhosts"]["o"][0]);
                Assert.AreEqual("c", (string)index["looks"]["s"]["code"], "the still's look is kept");

                var take = AttractTake.parse(File.ReadAllText(Path.Combine(att, written[2])));
                Assert.AreEqual(("synth", "board", "regular", "Forest", true, "s", "b1"),
                    (take.pack, take.discipline, take.stance, take.outfit, take.backdrop, take.shot, take.build));
                Assert.AreEqual(22.0, take.every, "the longest ride and the rest");
                Assert.AreEqual(7.33, take.delay, "a third of the cycle on");
                Assert.AreEqual(0, take.replay.samples[0].t, "from 0");
                Assert.AreEqual(0.1235, take.replay.samples[0].x, "4 places");

                var entry = AttractEntry.find(null, "synth", dir);
                Assert.AreEqual(written.Count, entry.load().Count(g => written.Contains(g.file)), "the menu plays every take");
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void OneVariantHasNoCycleAndNoVariantInItsNames()
        {
            string dir = TempPack("{\"shots\": true, \"generated\": true}");
            try
            {
                var written = AttractRide.Write(Path.Combine(dir, "attract"), "synth", "b1", "s", new List<VariantRide> { Fake(0, 1, 5) });
                Assert.AreEqual(new[] { "s-start-run-1.json" }, written);
                var take = AttractTake.parse(File.ReadAllText(Path.Combine(dir, "attract", written[0])));
                Assert.IsNull(take.delay);
                Assert.IsNull(take.every);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void AHandMadeMenuIsLeftAlone()
        {
            string dir = TempPack("{\"shots\": true, \"ghosts\": [\"mine.json\"]}");
            try
            {
                Assert.That(AttractRide.Refusal(dir), Does.Contain("hand-made"));
                File.WriteAllText(Path.Combine(dir, "attract", "index.json"), "{\"shots\": true, \"generated\": true}");
                File.WriteAllText(Path.Combine(dir, "attract", "shots.json"), "[]");
                Assert.That(AttractRide.Refusal(dir), Does.Contain("no shots"));
                File.Delete(Path.Combine(dir, "attract", "shots.json"));
                Assert.That(AttractRide.Refusal(dir), Does.Contain("no generated menu"));
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}

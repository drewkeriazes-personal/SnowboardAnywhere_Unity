using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Trees.Tests
{
    /// <summary>
    /// The rocks' cells, their colliders and what goes to the sink that draws them, on packs/vail (SBA_PACKS, else packs/
    /// beside the checkout; skipped without it, as in CI, where synth has no rocks), and packs with no rocks on synth.
    /// </summary>
    public class RocksTests
    {
        /// <summary>a point in the middle of Vail, and one over 5 km east of it (pack m)</summary>
        const double X = 700, Y = 650, FarX = 5900;

        readonly List<string> _errors = new List<string>();
        PackStream _stream;
        ColliderFeed _feed;
        Rocks _rocks;

        [TearDown]
        public void NoReadErrors() { lock (_errors) Assert.That(_errors, Is.Empty); }

        void LogError(string e) { lock (_errors) _errors.Add(e); }

        Rocks Make(string dir, IInstanceSink sink, ColliderFeed feed)
        {
            _stream = new PackStream(PackReader.Load(dir), LogError);
            return new Rocks(_stream, new DemGround(_stream.Reader, false), sink, feed, LogError);
        }

        void OpenVail(IInstanceSink sink = null)
        {
            _feed = new ColliderFeed();
            _rocks = Make(Repo.PackDir("vail"), sink, _feed);
        }

        /// <summary>update round the two points, handing over the tiles as they land, until nothing is pending</summary>
        void Settle(double x, double y, double ax, double ay)
        {
            var clock = Stopwatch.StartNew();
            do
            {
                _stream.Apply();
                _rocks.Update(x, y, ax, ay);
                if (_rocks.Pending > 0) Thread.Sleep(1);
                Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(300), "the rock cells never streamed in");
            } while (_rocks.Pending > 0);
        }

        /// <summary>update round (X, Y) for a while, handing over the tiles, with nothing settling it</summary>
        void UpdateFor(double seconds, bool apply)
        {
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < seconds)
            {
                if (apply) _stream.Apply();
                _rocks.Update(X, Y, X, Y);
                Thread.Sleep(1);
            }
        }

        /// <summary>the grid cell under (X, Y)</summary>
        (int cx, int cy) Middle()
        {
            var grid = _stream.Reader.Meta.Instances;
            return ((int)Math.Floor((X - grid.MinX) / grid.CellSize), (int)Math.Floor((Y - grid.MinY) / grid.CellSize));
        }

        /// <summary>the middle cell's rocks placed again on the same loaded ground: what the cell fed the collider and sink</summary>
        PlacedRock[] MiddleRocks()
        {
            var (cx, cy) = Middle();
            return RockPlacer.Place(_stream.Reader.ReadRecords("rocks", $"{cx}_{cy}"), new DemGround(_stream.Reader, false), true);
        }

        [Test]
        public void LeavingTakesOutExactlyTheCellsCollidersAndComingBackAddsThemOnce()
        {
            OpenVail();
            _feed.Cylinder(this, X, Y, 1, 0, 1); // someone else's
            Settle(X, Y, X, Y);
            int cells = _rocks.PlacedCells, there = _feed.Collider.cylinderCount;
            Assert.That(cells, Is.GreaterThan(0));
            Assert.That(there, Is.GreaterThan(1000), "Vail's rocks round the point have colliders");

            Settle(FarX + 20000, Y, FarX + 20000, Y);
            Assert.That(_rocks.PlacedCells, Is.EqualTo(0));
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(1), "only the other owner's is left");

            Settle(X, Y, X, Y);
            Assert.That(_rocks.PlacedCells, Is.EqualTo(cells));
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(there));
            Settle(X + 1, Y, X + 1, Y); // the same cells again
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(there));
        }

        [Test]
        public void EachSolidRockIsACylinderOfItsFit()
        {
            OpenVail();
            Settle(X, Y, X, Y);
            int rideable = 0, walls = 0;
            foreach (var r in MiddleRocks())
            {
                if (!r.Solid) continue;
                float[] hit = null;
                foreach (var e in _feed.Collider.near(r.Fit.X, r.Fit.Y, 0.01))
                    if (e[0] == (float)r.Fit.X && e[1] == (float)r.Fit.Y && e[2] == (float)r.Fit.Radius) hit = e;
                Assert.That(hit, Is.Not.Null, $"a cylinder for the rock at {r.X}, {r.Y}");
                Assert.That(hit[3], Is.EqualTo((float)r.Fit.Base));
                Assert.That(hit[4], Is.EqualTo((float)r.Fit.Top));
                Assert.That(hit[5], Is.EqualTo(r.Fit.Wall ? 0 : 1), "a wall is solid, the rest is rideable");
                Assert.That(hit[6], Is.EqualTo((float)r.Fit.Ground), "with its snow height");
                if (r.Fit.Wall) walls++; else rideable++;
            }
            Assert.That(rideable, Is.GreaterThan(0));
            Assert.That(walls, Is.GreaterThan(0));
        }

        [Test]
        public void TheSnowCapClampsAndAStillWindKeepsTheLee()
        {
            _rocks = Make(Repo.PackDir("synth"), null, null);
            AssertSnow(0, 1, 0, "as made: no caps, the lee east");
            _rocks.SetSnow(2, 3, 4);
            // the lee in the shader's frame: east, south
            AssertSnow(1, 0.6, -0.8);
            _rocks.SetSnow(-1, 0, 0);
            AssertSnow(0, 0.6, -0.8);
            _rocks.SetSnow(0.5, 1e-7, 0);
            AssertSnow(0.5, 0.6, -0.8, "a wind of 1e-6 or less is still");
            _rocks.SetSnow(0.5, double.NaN, 1);
            AssertSnow(0.5, 0.6, -0.8, "a NaN wind keeps the lee");
            _rocks.SetSnow(0.25, 0, -2);
            AssertSnow(0.25, 0, 1);
            _rocks.SetSnow(double.NaN, 0, 0);
            Assert.That(_rocks.SnowCap, Is.NaN, "NaN passes, as Unity's Clamp01 lets it");
        }

        void AssertSnow(double amount, double leeX, double leeZ, string why = null)
        {
            Assert.That(_rocks.SnowCap, Is.EqualTo(amount).Within(1e-12), why);
            Assert.That(_rocks.LeeX, Is.EqualTo(leeX).Within(1e-12), why);
            Assert.That(_rocks.LeeZ, Is.EqualTo(leeZ).Within(1e-12), why);
        }

        [Test]
        public void TheCellsRoundBothPointsAreKept()
        {
            OpenVail();
            Settle(X, Y, X, Y);
            int one = _rocks.PlacedCells;
            Settle(X, Y, FarX, Y);
            Assert.That(_rocks.PlacedCells, Is.GreaterThan(one), "the box grows to the second point");
            Settle(FarX, Y, X, Y);
            int both = _rocks.PlacedCells;
            Settle(X, Y, FarX, Y);
            Assert.That(_rocks.PlacedCells, Is.EqualTo(both), "either way round");
        }

        [Test]
        public void ACellWaitsForTheGroundUnderIt()
        {
            OpenVail();
            // the records come in on the workers, but no height tile is handed over: nothing may be placed on no ground
            UpdateFor(2, apply: false);
            Assert.That(_rocks.PlacedCells, Is.EqualTo(0));
            Assert.That(_rocks.Pending, Is.GreaterThan(0));
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(0));
            Settle(X, Y, X, Y);
            Assert.That(_rocks.PlacedCells, Is.GreaterThan(0));
        }

        [Test]
        public void OneCellIsPlacedAnUpdate()
        {
            OpenVail();
            Settle(X, Y, X, Y);
            Settle(FarX + 20000, Y, FarX + 20000, Y);
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(0));
            // back: the records are read again and the tiles are in, so each update may place a cell, and only one
            int before = 0;
            var clock = Stopwatch.StartNew();
            do
            {
                _rocks.Update(X, Y, X, Y);
                Assert.That(_rocks.PlacedCells - before, Is.LessThanOrEqualTo(1));
                before = _rocks.PlacedCells;
                Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(300));
            } while (_rocks.Pending > 0);
            Assert.That(before, Is.GreaterThan(1));
        }

        [Test]
        public void AListedCellIsReadOnce()
        {
            // an unlisted one is never read: RecordCellsTests.AnUnlistedCellIsEmptyWithNoRead
            OpenVail();
            var grid = _stream.Reader.Meta.Instances;
            var parts = grid.RockCells[0].Split('_');
            int cx = int.Parse(parts[0]), cy = int.Parse(parts[1]);
            var all = new RecordCells(_stream.Reader, "rocks", grid.RockCells, LogError);
            var cell = all.Want(cx, cy);
            var clock = Stopwatch.StartNew();
            while (cell.Records == null && clock.Elapsed.TotalSeconds < 60) Thread.Sleep(1);
            Assert.That(cell.Records, Is.Not.Empty, "a listed cell has rocks");
            Assert.That(all.Want(cx, cy), Is.SameAs(cell), "asked for once");
        }

        // ---------------------------------------------------------------- the sink

        [Test]
        public void APlacedCellIsOnePutOfItsRocks()
        {
            var sink = new FakeSink();
            OpenVail(sink);
            Settle(X, Y, X, Y);
            Assert.That(sink.Calls, Is.EqualTo(Enumerable.Repeat("Put", _rocks.PlacedCells)), "one put a cell, no remove");
            Assert.That(sink.Puts.Select(p => p.Key).Distinct().Count(), Is.EqualTo(sink.Puts.Count), "each under its own key");
            var (cx, cy) = Middle();
            var put = sink.Puts.Single(p => p.Key == (InstanceLayer.Rock, cx, cy));
            var rocks = MiddleRocks();
            Assert.That(put.Instances, Has.Length.EqualTo(rocks.Length).And.Length.GreaterThan(0), "one instance a rock");
            var grid = _stream.Reader.Meta.Instances;
            double minX = grid.MinX + cx * grid.CellSize, minY = grid.MinY + cy * grid.CellSize;
            Assert.That(put.Ground, Is.EqualTo(new[] { minX, minY, minX + grid.CellSize, minY + grid.CellSize }),
                "it waits for the terrain drawn under the cell");
            var b = put.Bounds;
            for (int i = 0; i < rocks.Length; i++)
            {
                var p = put.Instances[i].Pos;
                // the reach the cull must hold round each centre: 1.25 sizes
                float r = (float)(rocks[i].Size * 1.25);
                Assert.That(p.X - r >= b.Min.X && p.Y - r >= b.Min.Y && p.Z - r >= b.Min.Z, Is.True, $"rock {i} inside the box's min");
                Assert.That(p.X + r <= b.Max.X && p.Y + r <= b.Max.Y && p.Z + r <= b.Max.Z, Is.True, $"rock {i} inside the box's max");
            }
        }

        [Test]
        public void ADroppedCellIsRemovedOnce()
        {
            var sink = new FakeSink();
            OpenVail(sink);
            Settle(X, Y, X, Y);
            var drawn = sink.Puts.Select(p => p.Key).ToList();
            Settle(FarX + 20000, Y, FarX + 20000, Y);
            Assert.That(_rocks.PlacedCells, Is.EqualTo(0));
            Assert.That(sink.Removes, Is.EquivalentTo(drawn), "each drawn cell taken out once, and nothing else");
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(0));
        }

        [Test]
        public void ASinkNotReadyHoldsTheCellAndItsColliders()
        {
            var sink = new FakeSink { Ready = false };
            OpenVail(sink);
            UpdateFor(2, apply: true);
            Assert.That(_rocks.PlacedCells, Is.EqualTo(0));
            Assert.That(_rocks.Pending, Is.GreaterThan(0));
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(0), "the colliders go in with the drawing");
            // left before it was placed: nothing to take out
            _rocks.Update(FarX + 20000, Y, FarX + 20000, Y);
            Assert.That(sink.Calls, Is.Empty, "nothing put, and a cell never placed is never removed");

            sink.Ready = true;
            Settle(X, Y, X, Y);
            Assert.That(sink.Calls, Is.EqualTo(Enumerable.Repeat("Put", _rocks.PlacedCells)).And.Not.Empty);
            Assert.That(_feed.Collider.cylinderCount, Is.GreaterThan(0));
        }

        [Test]
        public void NoFeedStillDraws()
        {
            var sink = new FakeSink();
            _rocks = Make(Repo.PackDir("vail"), sink, null);
            Settle(X, Y, X, Y);
            Assert.That(sink.Puts, Has.Count.EqualTo(_rocks.PlacedCells).And.Count.GreaterThan(0));
        }

        [Test]
        public void AWintersSnowBuriesMostRocksAndTheirColliders()
        {
            var sink = new FakeSink();
            OpenVail(sink);
            Settle(X, Y, X, Y);
            int cells = _rocks.PlacedCells, bare = _feed.Collider.cylinderCount, drawn = sink.Puts.Sum(p => p.Instances.Length);
            sink.Puts.Clear();
            _rocks.SetSnowpack(Snowpack.snowpackState(2, SnowDay.mid, 0));
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(bare), "each cell keeps its rocks until its turn");
            Settle(X, Y, X, Y);
            Assert.That(_rocks.PlacedCells, Is.EqualTo(cells));
            Assert.That(sink.Puts, Has.Count.EqualTo(cells), "each cell put again once, an empty put for one all buried");
            int left = sink.Puts.Sum(p => p.Instances.Length);
            TestContext.WriteLine($"rocks {drawn} on bare ground, {left} in February; colliders {bare} and {_feed.Collider.cylinderCount}");
            Assert.That(left, Is.GreaterThan(0).And.LessThan(drawn / 2));
            Assert.That(_feed.Collider.cylinderCount, Is.GreaterThan(0).And.LessThanOrEqualTo(left), "none under the snow");

            // a storm's new snow is the caps', and places nothing again
            sink.Puts.Clear();
            _rocks.SetSnowpack(Snowpack.snowpackState(2, SnowDay.mid, 1));
            Settle(X, Y, X, Y);
            Assert.That(sink.Puts, Is.Empty);

            _rocks.SetSnowpack(Snowpack.snowpackState(2, SnowDay.mid, 0, 0));
            Settle(X, Y, X, Y);
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(bare), "no snow: every rock back, none twice");
            Assert.That(sink.Puts.Sum(p => p.Instances.Length), Is.EqualTo(drawn));
        }

        [Test]
        public void ACellLeftBeforeItsTurnIsForgotten()
        {
            OpenVail();
            Settle(X, Y, X, Y);
            _rocks.SetSnowpack(Snowpack.snowpackState(2, SnowDay.mid, 0));
            Settle(FarX + 20000, Y, FarX + 20000, Y);
            Assert.That(_rocks.PlacedCells, Is.EqualTo(0));
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(0));
        }

        // ---------------------------------------------------------------- packs with no rocks (synth, so in CI)

        [Test]
        public void APackListingNoRockCellsPlacesNothing()
        {
            var sink = new FakeSink();
            _rocks = Make(Repo.PackDir("synth"), sink, new ColliderFeed());
            Assert.That(_stream.Reader.Meta.Instances.RockCells, Is.Empty, "synth lists no rock cells");
            _rocks.Update(0, 0, 0, 0);
            Assert.That(_rocks.Pending, Is.EqualTo(0), "an unlisted cell is empty at once, so nothing waits");
            Assert.That(_rocks.PlacedCells, Is.EqualTo(0));
            Assert.That(sink.Calls, Is.Empty);
        }

        [Test]
        public void APackWithNoInstanceGridPlacesNothing()
        {
            var meta = JsonNode.Parse(File.ReadAllText(Path.Combine(Repo.PackDir("synth"), "meta.json"))).AsObject();
            meta.Remove("instances");
            string dir = Repo.TempPack();
            try
            {
                File.WriteAllText(Path.Combine(dir, "meta.json"), meta.ToJsonString());
                var sink = new FakeSink();
                _rocks = Make(dir, sink, new ColliderFeed());
                Assert.That(_stream.Reader.Meta.Instances, Is.Null);
                _rocks.Update(0, 0, 0, 0);
                Assert.That(_rocks.Pending, Is.EqualTo(0));
                Assert.That(sink.Calls, Is.Empty);
            }
            finally { Directory.Delete(dir, true); }
        }

        [Test]
        public void NeedsALogSink()
        {
            _stream = new PackStream(PackReader.Load(Repo.PackDir("synth")), LogError);
            Assert.Throws<ArgumentNullException>(() => new Rocks(_stream, new DemGround(_stream.Reader, false), null, null, null));
        }
    }
}

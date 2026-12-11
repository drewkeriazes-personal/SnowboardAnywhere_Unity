using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The rocks' cells and their colliders on packs/vail (SBA_PACKS, else packs/ beside the checkout; skipped without
    /// it), with no renderer: what streams in, what a cell adds to the rider's collider and what leaving it takes out.
    /// </summary>
    public class RocksTests
    {
        /// <summary>a point in the middle of Vail, and one over 5 km east of it (pack m)</summary>
        const double X = 700, Y = 650, FarX = 5900;

        PackStream _stream;
        ColliderFeed _feed;
        Rocks _rocks;

        [SetUp]
        public void Open()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack in {dir} (set SBA_PACKS)");
            _stream = new PackStream(PackReader.Load(dir));
            _feed = new ColliderFeed();
            _rocks = new Rocks(_stream, new DemGround(_stream.Reader, false), null, _feed);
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

        [Test]
        public void LeavingTakesOutExactlyTheCellsCollidersAndComingBackAddsThemOnce()
        {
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
            Settle(X, Y, X, Y);
            var grid = _stream.Reader.Meta.Instances;
            string key = $"{(int)Math.Floor((X - grid.MinX) / grid.CellSize)}_{(int)Math.Floor((Y - grid.MinY) / grid.CellSize)}";
            // the same records on the same loaded ground: what the cell fed the collider
            var rocks = RockPlacer.Place(_stream.Reader.ReadRecords("rocks", key), new DemGround(_stream.Reader, false), true);
            int rideable = 0, walls = 0;
            foreach (var r in rocks)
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
            _rocks.SetSnow(2, 3, 4);
            // the lee in the shader's frame: east, south
            AssertSnow(1, 0.6f, -0.8f);
            _rocks.SetSnow(-1, 0, 0);
            AssertSnow(0, 0.6f, -0.8f);
            _rocks.SetSnow(0.25, 0, -2);
            AssertSnow(0.25f, 0, 1);
        }

        static void AssertSnow(float amount, float leeX, float leeZ)
        {
            var v = UnityEngine.Shader.GetGlobalVector("_RockSnow");
            Assert.That(v.x, Is.EqualTo(amount).Within(1e-6));
            Assert.That(v.y, Is.EqualTo(leeX).Within(1e-6));
            Assert.That(v.z, Is.EqualTo(leeZ).Within(1e-6));
        }

        [Test]
        public void TheCellsRoundBothPointsAreKept()
        {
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
            // the records come in on the workers, but no height tile is handed over: nothing may be placed on no ground
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 2) { _rocks.Update(X, Y, X, Y); Thread.Sleep(1); }
            Assert.That(_rocks.PlacedCells, Is.EqualTo(0));
            Assert.That(_rocks.Pending, Is.GreaterThan(0));
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(0));
            Settle(X, Y, X, Y);
            Assert.That(_rocks.PlacedCells, Is.GreaterThan(0));
        }

        [Test]
        public void OneCellIsPlacedAnUpdate()
        {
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
        public void ACellThePackDoesNotListIsNeverRead()
        {
            var grid = _stream.Reader.Meta.Instances;
            string listed = grid.RockCells[0];
            var parts = listed.Split('_');
            int cx = int.Parse(parts[0]), cy = int.Parse(parts[1]);
            var none = new RecordCells(_stream.Reader, "rocks", Array.Empty<string>());
            Assert.That(none.Want(cx, cy).Records, Is.Empty, "empty at once: no read was started");
            var all = new RecordCells(_stream.Reader, "rocks", grid.RockCells);
            var cell = all.Want(cx, cy);
            var clock = Stopwatch.StartNew();
            while (cell.Records == null && clock.Elapsed.TotalSeconds < 60) Thread.Sleep(1);
            Assert.That(cell.Records, Is.Not.Empty, "the same cell, listed, has rocks");
            Assert.That(all.Want(cx, cy), Is.SameAs(cell), "asked for once");
        }
    }
}

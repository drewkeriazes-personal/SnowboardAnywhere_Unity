using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Trees.Tests
{
    /// <summary>
    /// The shrubs' gather and their colliders on packs/synth (SBA_PACKS, else packs/ beside the checkout; skipped without
    /// it): what is in reach, what the snowpack leaves standing, what the rider's collider is given, and what goes to the
    /// sink that draws them.
    /// </summary>
    public class ShrubsTests
    {
        /// <summary>synth plants its young conifers in the grid's south row and the other kinds north of it</summary>
        const string ConiferCell = "1_0", BrushCell = "1_1";

        PackReader _pack;
        ColliderFeed _feed;
        SpeciesRule _species;
        readonly List<string> _errors = new List<string>();
        Shrubs _shrubs;
        float[] _records;
        /// <summary>a young conifer over 2.5 m tall near the middle of the cell: the camera stands on it</summary>
        double _x, _y, _h;
        DemGround _ground;
        /// <summary>
        /// The tests run at the Trees setting's lowest reach, 120 m: cells load within 320 m and drop past 520 m, and a
        /// gather takes the shrubs within 150 m (the reach, half its 10 m fade, the 25 m margin), all inside the one cell.
        /// </summary>
        const double LowNearRadius = 600, Gathered = 150;

        [SetUp]
        public void Open()
        {
            _pack = PackReader.Load(Repo.PackDir("synth"));
            _species = Repo.Contract.Species;
            _records = _pack.ReadRecords("shrubs", ConiferCell);
            var grid = _pack.Meta.Instances;
            double midX = grid.MinX + 1.5 * grid.CellSize, midY = grid.MinY + 0.5 * grid.CellSize, best = double.MaxValue;
            for (int o = 0; o < _records.Length; o += PackReader.RecordFloats)
            {
                double d = Geom2D.Length(_records[o] - midX, _records[o + 1] - midY);
                if (_records[o + 5] != ShrubKit.YoungConifer || _records[o + 3] < 2.5 || d >= best) continue;
                best = d; _x = _records[o]; _y = _records[o + 1]; _h = _records[o + 3];
            }
            Assert.That(best, Is.LessThan(120), "a tall young conifer near the middle of the cell");
            _feed = new ColliderFeed();
            _ground = new DemGround(_pack, false);
            _shrubs = Make(null, _feed);
        }

        [TearDown]
        public void NoReadErrors() => Assert.That(_errors, Is.Empty);

        Shrubs Make(IInstanceSink sink, ColliderFeed feed) =>
            new Shrubs(_pack, _ground, sink, feed, _species, e => { lock (_errors) _errors.Add(e); }) { NearRadius = LowNearRadius };

        void LoadGround() { foreach (var s in _pack.Sets) s.LoadAll(); }

        static SnowpackState Depth(double m) => Snowpack.snowpackState(2, SnowDay.mid, 0, m);

        /// <summary>update with the camera at (x, y) until the cells round it are read</summary>
        void Settle(double x, double y) => Settle(x, y, x, y);

        void Settle(double x, double y, double ax, double ay)
        {
            var clock = Stopwatch.StartNew();
            do
            {
                _shrubs.Update(x, y, ax, ay);
                if (_shrubs.Pending > 0) Thread.Sleep(1);
                Assert.That(clock.Elapsed.TotalSeconds, Is.LessThan(120), "the shrub cells never came in");
            } while (_shrubs.Pending > 0);
        }

        /// <summary>the trunk standing at the camera's conifer, or null</summary>
        float[] Trunk()
        {
            foreach (var e in _feed.Collider.near(_x, _y, 0.5))
                if (Math.Abs(e[0] - _x) < 1e-3 && Math.Abs(e[1] - _y) < 1e-3) return e;
            return null;
        }

        [Test]
        public void ATallYoungConiferIsATrunkAndAShortOneIsBrush()
        {
            LoadGround();
            _shrubs.SetSnowpack(Depth(0));
            Settle(_x, _y);
            var trunk = Trunk();
            Assert.That(trunk, Is.Not.Null);
            double gz = _ground.terrainHeight(_x, _y);
            Assert.That(trunk[2], Is.EqualTo(Math.Max(0.12, _h * 0.02)).Within(1e-6));
            Assert.That(trunk[3], Is.EqualTo(gz - 1).Within(1e-3));
            Assert.That(trunk[4], Is.EqualTo(gz + _h).Within(1e-3), "one depth everywhere: no drift jitter");
            Assert.That(_feed.Collider.brushAt(_x, _y, gz + 0.2, 0.1), Is.EqualTo(0), "a trunk is not brush as well");

            int trunks = 0, brush = 0, shortYoung = 0;
            for (int o = 0; o < _records.Length; o += PackReader.RecordFloats)
            {
                double x = _records[o], y = _records[o + 1], h = _records[o + 3];
                if (Geom2D.Length(x - _x, y - _y) > Gathered - 10) continue;
                bool young = _records[o + 5] == ShrubKit.YoungConifer;
                if (young && h >= 1.5) { trunks++; continue; }
                if (h <= 0.1) continue;
                if (young) shortYoung++;
                brush++;
                double top = _ground.terrainHeight(x, y) + h;
                Assert.That(_feed.Collider.brushAt(x, y, top - 0.05, 0.05), Is.GreaterThan(0), $"brush at {x}, {y}");
                Assert.That(_feed.Collider.brushAt(x, y, top + 10, 0.05), Is.EqualTo(0), "not above its top");
            }
            Assert.That(trunks, Is.GreaterThan(10));
            Assert.That(shortYoung, Is.GreaterThan(0), "a short young conifer is brush");
            Assert.That(brush, Is.EqualTo(shortYoung));
            Assert.That(_feed.Collider.cylinderCount, Is.GreaterThanOrEqualTo(trunks));
        }

        /// <summary>half buried, its trunk is as wide at the snow to a rider in the air as to one on it, and thins out from there</summary>
        [Test]
        public void AHalfBuriedYoungConiferIsAsWideAtTheSnowInTheAir()
        {
            LoadGround();
            double above = Shrubs.TrunkHeight + 0.1;
            _shrubs.SetSnowpack(Depth(_h - above));
            Settle(_x, _y);
            var trunk = Trunk();
            Assert.That(trunk, Is.Not.Null);
            double gz = _ground.terrainHeight(_x, _y), edge = _x + trunk[2] + 0.3 - 0.005;
            Assert.That(trunk[4], Is.EqualTo(gz + above).Within(1e-3));
            Assert.That(_feed.Collider.resolve(edge, _y, gz + 0.02, 0.3), Is.Not.Null, "on the snow");
            Assert.That(_feed.Collider.resolve(edge, _y, gz + 0.02, 0.3, Aloft.Flying), Is.Not.Null, "in the air");
            Assert.That(_feed.Collider.resolve(edge, _y, gz + 0.8, 0.3, Aloft.Flying), Is.Null, "thinner higher up");
            Assert.That(_feed.Collider.resolve(_x + 0.1, _y, gz + above - 0.1, 0.3, Aloft.Flying), Is.Null, "nothing at its top");
        }

        [Test]
        public void TheOtherKindsAreBrushNeverTrunks()
        {
            LoadGround();
            _shrubs.SetSnowpack(Depth(0));
            var grid = _pack.Meta.Instances;
            double x0 = grid.MinX + 1.5 * grid.CellSize, y0 = grid.MinY + 1.5 * grid.CellSize;
            Settle(x0, y0);
            var records = _pack.ReadRecords("shrubs", BrushCell);
            int brush = 0;
            for (int o = 0; o < records.Length; o += PackReader.RecordFloats)
            {
                double x = records[o], y = records[o + 1], h = records[o + 3];
                if (Geom2D.Length(x - x0, y - y0) > Gathered - 10 || h <= 0.1) continue;
                brush++;
                Assert.That(_feed.Collider.brushAt(x, y, _ground.terrainHeight(x, y) + h - 0.05, 0.05), Is.GreaterThan(0), $"brush at {x}, {y}");
            }
            Assert.That(brush, Is.GreaterThan(100));
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(0));
        }

        [Test]
        public void TheSnowpackSwitchesTheCollidersInPlace()
        {
            LoadGround();
            _shrubs.SetSnowpack(Depth(0));
            Settle(_x, _y);
            int made = _feed.Collider.cylinderCount, drawn = _shrubs.Drawn, inReach = drawn + _shrubs.Buried;
            var trunk = Trunk();
            double gz = _ground.terrainHeight(_x, _y);
            Assert.That(drawn, Is.GreaterThan(100));

            // the conifer stands 1 m out of the snow: brush now, the trunk off but kept
            _shrubs.SetSnowpack(Depth(_h - 1));
            Settle(_x, _y);
            Assert.That(Trunk(), Is.SameAs(trunk));
            Assert.That(trunk[4], Is.LessThan(-1e8));
            Assert.That(_feed.Collider.brushAt(_x, _y, gz + 0.95, 0.05), Is.GreaterThan(0));

            // everything under: nothing drawn, nothing felt
            _shrubs.SetSnowpack(Depth(50));
            Settle(_x, _y);
            Assert.That(_shrubs.Drawn, Is.EqualTo(0));
            Assert.That(_shrubs.Buried, Is.EqualTo(inReach));
            Assert.That(_feed.Collider.brushAt(_x, _y, gz + 0.5, 0.5), Is.EqualTo(0));

            _shrubs.SetSnowpack(Depth(0));
            Settle(_x, _y);
            Assert.That(trunk[4], Is.EqualTo(gz + _h).Within(1e-3), "the same entry, on again");
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(made), "made once");
            Assert.That(_shrubs.Drawn, Is.EqualTo(drawn));
        }

        /// <summary>
        /// Canopy interception: on a powder day the snowpack under synth's closed canopy is thinner, so the shrubs there
        /// (saplings and brush) stand further out of it than the same snowpack leaves them on open ground (a grid not
        /// loaded reads 0 everywhere). Synth's low snowpack buries none outright; the burial itself is ShrubKit.Bury's.
        /// </summary>
        [Test]
        public void ShrubsUnderAClosedCanopyStandFurtherOutOfTheSnow()
        {
            LoadGround();
            var grid = PackReader.Load(_pack.Dir).Canopy; // a second reader: this one's grid stays unloaded for the open gather
            grid.Load();
            double cx = 0, cy = 0, best = -1;
            for (int o = 0; o < _records.Length; o += PackReader.RecordFloats)
            {
                double c = grid.Sample(_records[o], _records[o + 1]);
                if (c > best) { best = c; cx = _records[o]; cy = _records[o + 1]; }
            }
            int closed = 0;
            for (int o = 0; o < _records.Length; o += PackReader.RecordFloats)
            {
                double x = _records[o], y = _records[o + 1];
                if (Geom2D.Length(x - cx, y - cy) < Gathered && grid.Sample(x, y) > 0.5) closed++;
            }
            Assert.That(closed, Is.GreaterThan(10), "shrubs under a closed canopy in reach");

            double Feet()
            {
                var sink = new FakeSink();
                _shrubs = Make(sink, new ColliderFeed());
                _shrubs.SetSnowpack(Snowpack.snowpackState(2, SnowDay.fresh, 1));
                Settle(cx, cy);
                double sum = 0;
                foreach (var t in sink.Instances) sum += t.Pos.Y;
                return sum;
            }
            double open = Feet();
            _pack.Canopy.Load();
            double under = Feet();
            TestContext.WriteLine($"{closed} shrubs under canopy over 0.5; their feet rose {under - open:F1} m in all");
            Assert.That(under - open, Is.GreaterThan(0.05 * closed), "the shrubs' feet sit higher: less snow buries them");
        }

        [Test]
        public void OnlyWhatShowsFourCentimetresInReachIsDrawn()
        {
            LoadGround();
            const double depth = 3.5;
            _shrubs.SetSnowpack(Depth(depth));
            Settle(_x, _y);
            // one depth everywhere, so the kit's burial at that depth says what shows: no drift jitter
            int showing = 0, under = 0;
            var species = _species;
            for (int o = 0; o < _records.Length; o += PackReader.RecordFloats)
            {
                double ex = _records[o] - _x, ey = _records[o + 1] - _y;
                if (ex * ex + ey * ey > Gathered * Gathered) continue;
                var look = ShrubKit.Look(species, _records[o], _records[o + 1], _records[o + 3], _records[o + 4], _records[o + 5]);
                if (ShrubKit.Bury(look.Kind, _records[o + 3], depth).Visible >= 0.04) showing++; else under++;
            }
            Assert.That(under, Is.GreaterThan(0));
            Assert.That(_shrubs.Drawn, Is.EqualTo(showing));
            Assert.That(_shrubs.Buried, Is.EqualTo(under));
        }

        [Test]
        public void TheGatherIsRedoneAfter25MetresOrAChangedSnowpack()
        {
            LoadGround();
            Settle(_x, _y);
            int n = _shrubs.Gathers;
            _shrubs.Update(_x + 24, _y, _x + 24, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(n), "24 m: the same gather");
            _shrubs.Update(_x + 26, _y, _x + 26, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(n + 1), "26 m from the last gather");
            for (int i = 0; i < 100; i++) _shrubs.Update(_x + 26, _y, _x + 26, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(n + 1), "nothing waiting: no retry");

            var day = _shrubs.Snowpack;
            _shrubs.SetSnowpack(new SnowpackState { @base = day.@base + 0.01, fresh = day.fresh + 0.01, sun = day.sun });
            _shrubs.Update(_x + 26, _y, _x + 26, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(n + 1), "a centimetre is not a change");
            _shrubs.SetSnowpack(new SnowpackState { @base = day.@base + 0.02, fresh = day.fresh, sun = day.sun });
            _shrubs.Update(_x + 26, _y, _x + 26, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(n + 2), "2 cm of base is");
        }

        [Test]
        public void AShrubWaitsForItsFineTileWithoutACollider()
        {
            Assert.That(_pack.Fine.Contains(_x, _y), "the spot is inside the fine set");
            _shrubs.SetSnowpack(Depth(0));
            Settle(_x, _y);
            Assert.That(_shrubs.Unresolved, Is.GreaterThan(0));
            Assert.That(_shrubs.Drawn, Is.GreaterThan(0), "drawn on the pack's z meanwhile");
            Assert.That(_feed.Collider.cylinderCount, Is.EqualTo(0));
            int n = _shrubs.Gathers;

            LoadGround();
            for (int i = 0; i < 29; i++) _shrubs.Update(_x, _y, _x, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(n), "not before 30 updates");
            _shrubs.Update(_x, _y, _x, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(n + 1));
            Assert.That(_shrubs.Unresolved, Is.EqualTo(0));
            Assert.That(Trunk(), Is.Not.Null);
        }

        [Test]
        public void TheReachFollowsTheTreesSettingBetween40PercentAndAll()
        {
            LoadGround();
            _shrubs.SetSnowpack(Depth(0));
            _shrubs.NearRadius = 1500;
            Settle(_x, _y);
            int full = _shrubs.Drawn;
            _shrubs.NearRadius = 3000;
            Settle(_x, _y);
            Assert.That(_shrubs.Drawn, Is.EqualTo(full), "never past 300 m");
            _shrubs.NearRadius = 600;
            Settle(_x, _y);
            int low = _shrubs.Drawn;
            Assert.That(low, Is.LessThan(full));
            _shrubs.NearRadius = 150;
            Settle(_x, _y);
            Assert.That(_shrubs.Drawn, Is.EqualTo(low), "never under 40 % of it");
        }

        [Test]
        public void CellsLoadRoundTheCameraAndTheFocusAndDropBehindBoth()
        {
            LoadGround();
            _shrubs.SetSnowpack(Depth(0));
            var grid = _pack.Meta.Instances;
            // the camera near the middle of cell 1_0, the focus in the middle of 3_3
            double midX = grid.MinX + 1.5 * grid.CellSize, fx = midX + 2 * grid.CellSize, fy = grid.MinY + 3.5 * grid.CellSize;
            Settle(_x, _y);
            Assert.That(_shrubs.LoadedCells, Is.EqualTo(1), "the next cell is over 320 m off");
            Settle(_x, _y, fx, fy);
            Assert.That(_shrubs.LoadedCells, Is.EqualTo(2), "and the focus's");
            Assert.That(Trunk(), Is.Not.Null);

            // 400 m past the first cell's edge: beyond the load range, inside the drop range
            Settle(midX + 900, _y, fx, fy);
            Assert.That(_shrubs.LoadedCells, Is.EqualTo(3), "the first cell is kept, the camera's new one loaded");
            Assert.That(Trunk(), Is.Not.Null);
            // 600 m past it: behind both
            Settle(midX + 1100, _y, fx, fy);
            Assert.That(_shrubs.LoadedCells, Is.EqualTo(2));
            Assert.That(Trunk(), Is.Null, "its colliders went with it");
        }

        [Test]
        public void APackWithNoShrubsDoesNothing()
        {
            _pack.Meta.Instances.ShrubCount = null;
            _shrubs.Update(_x, _y, _x, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(0));
            Assert.That(_shrubs.LoadedCells + _shrubs.Pending, Is.EqualTo(0));
        }

        [Test]
        public void TheSinkGetsOnePutPerGatherUnderTheShrubKey()
        {
            LoadGround();
            var sink = new FakeSink();
            _shrubs = Make(sink, null);
            _shrubs.SetSnowpack(Depth(0));
            Settle(_x, _y);
            Assert.That(sink.Calls, Is.EqualTo(Enumerable.Repeat("Put", _shrubs.Gathers)), "one Put a gather, never a Remove");
            Assert.That(sink.Key, Is.EqualTo((InstanceLayer.Shrub, 0, 0)));
            Assert.That(sink.Ground, Is.Null, "the shrubs never wait for the ground drawn under them");
            Assert.That(sink.Instances.Length, Is.EqualTo(_shrubs.Drawn).And.GreaterThan(100));
            var b = sink.Bounds;
            foreach (var t in sink.Instances)
            {
                float h = (float)BitConverter.Int16BitsToHalf((short)(t.Hr & 0xFFFF));
                Assert.That(t.Pos.X, Is.InRange(b.Min.X, b.Max.X));
                Assert.That(t.Pos.Z, Is.InRange(b.Min.Z, b.Max.Z));
                Assert.That(t.Pos.Y, Is.InRange(b.Min.Y, b.Max.Y));
                Assert.That(t.Pos.Y + h, Is.LessThanOrEqualTo(b.Max.Y + 0.05f), "the box reaches the top of each shrub");
            }

            // everything under the snow: an empty Put and the zero box, so the drawn shrubs go
            _shrubs.SetSnowpack(Depth(50));
            Settle(_x, _y);
            Assert.That(sink.Instances, Is.Empty);
            Assert.That((sink.Bounds.Min, sink.Bounds.Max), Is.EqualTo((Float3.Zero, Float3.Zero)));
        }

        [Test]
        public void ASinkNotReadyGetsTheShrubsOnceItIs()
        {
            LoadGround();
            var sink = new FakeSink { Ready = false };
            _shrubs = Make(sink, _feed);
            _shrubs.SetSnowpack(Depth(0));
            Settle(_x, _y);
            int n = _shrubs.Gathers;
            Assert.That(sink.Calls, Is.Empty, "nothing put or removed while it is not ready");
            Assert.That(Trunk(), Is.Not.Null, "the colliders do not wait for it");
            _shrubs.Update(_x, _y, _x, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(n + 1), "staged again the next update, the camera still");
            Assert.That(sink.Calls, Is.Empty);
            sink.Ready = true;
            _shrubs.Update(_x, _y, _x, _y);
            Assert.That(sink.Calls, Is.EqualTo(new[] { "Put" }));
            Assert.That(sink.Instances.Length, Is.EqualTo(_shrubs.Drawn).And.GreaterThan(0));
            _shrubs.Update(_x, _y, _x, _y);
            Assert.That(_shrubs.Gathers, Is.EqualTo(n + 2), "then no more until something changes");
        }

        [Test]
        public void TheBandFollowsTheReach()
        {
            LoadGround();
            Assert.That(_shrubs.Band, Is.EqualTo((292.5f, 307.5f)), "made at the full 300 m reach, its fade 15 m");
            Settle(_x, _y);
            Assert.That(_shrubs.Band, Is.EqualTo((115f, 125f)), "120 m at the lowest Trees setting, the fade never under 10 m");
        }
    }
}

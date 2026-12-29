using System;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// What <see cref="RockPlacer"/> makes of a cell's records, on packs/vail (SBA_PACKS; a missing pack is ignored): the
    /// rules of TS Rocks.load round <see cref="RockShape"/>, whose mesh, placement and fit have their own TS vectors.
    /// </summary>
    public class RockPlacerTests
    {
        PackReader _pack;
        DemGround _ground;
        float[] _records;

        [SetUp]
        public void Open()
        {
            string dir = TreeVectorTests.PackDir("vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir} (set SBA_PACKS)");
            _pack = PackReader.Load(dir);
            _ground = new DemGround(_pack, false);
            _records = _pack.ReadRecords("rocks", _pack.Meta.Instances.RockCells[0]);
            Assert.That(_records.Length, Is.GreaterThan(4 * PackReader.RecordFloats));
            // Vail has no rock under the drawn minimum and few under the collider's size: the first two stand in
            _records[3] = 0.3f;
            _records[PackReader.RecordFloats + 3] = 0.8f;
        }

        /// <summary>the height tiles under the cell's rocks, in every set</summary>
        void LoadGround()
        {
            foreach (var s in _pack.Sets)
                for (int o = 0; o < _records.Length; o += PackReader.RecordFloats)
                {
                    double x = _records[o], y = _records[o + 1];
                    if (!s.Contains(x, y)) continue;
                    for (int j = -1; j <= 1; j++)
                        for (int i = -1; i <= 1; i++)
                        {
                            int tx = (int)Math.Floor((x - s.Meta.MinX) / s.Size) + i, ty = (int)Math.Floor((y - s.Meta.MinY) / s.Size) + j;
                            if (tx >= 0 && ty >= 0 && tx < s.Meta.TilesX && ty < s.Meta.TilesY && !s.IsLoaded(tx, ty)) s.LoadTile(tx, ty);
                        }
                }
        }

        [Test]
        public void EachRecordIsPlacedByTheRules()
        {
            LoadGround();
            var rocks = RockPlacer.Place(_records, _ground, true);
            Assert.That(rocks.Length, Is.EqualTo(_records.Length / PackReader.RecordFloats));
            var m = new double[16];
            var normal = new double[3];
            int solid = 0, scenery = 0, floored = 0;
            for (int i = 0; i < rocks.Length; i++)
            {
                int o = i * PackReader.RecordFloats;
                var r = rocks[i];
                double x = _records[o], y = _records[o + 1];
                Assert.That(r.Size, Is.EqualTo(Math.Max(0.6, _records[o + 3])));
                if (_records[o + 3] < 0.6) floored++;
                Assert.That(r.Z, Is.EqualTo(_pack.DemHeight(x, y)), "on the finest loaded ground");
                double steps = r.Yaw / (2 * Math.PI) * RockPlacer.YawSteps;
                Assert.That(steps, Is.EqualTo(Math.Round(steps)).Within(1e-9), "a yaw the instance buffer holds");
                Assert.That(r.Yaw, Is.EqualTo(_records[o + 4]).Within(Math.PI / RockPlacer.YawSteps + 1e-9));
                Assert.That(r.Variant, Is.EqualTo((int)(Hash.rockIndex(x, y) % RockShape.Variants)));
                Assert.That(r.TintG, Is.EqualTo(0.85 + 0.3 * Hash.species01(x, y, 41)));
                Assert.That(r.TintR / r.TintG, Is.InRange(0.98, 1.03));
                Assert.That(r.TintB / r.TintG, Is.InRange(1.0, 1.05));
                _ground.groundNormal(x, y, normal);
                RockShape.HalfTilt(normal, out double tx, out double ty, out double tz);
                Assert.That(new[] { r.TiltX, r.TiltY, r.TiltZ }, Is.EqualTo(new[] { tx, ty, tz }));
                if (r.Size <= 0.9) { Assert.That(r.Solid, Is.False, "scenery: no collider"); scenery++; continue; }
                // the collider is fit to the rock as drawn: at the yaw the buffer holds
                RockShape.Place(m, x, y, r.Z, r.Size, r.Yaw, r.Type, normal);
                bool fits = RockShape.Fit(RockShape.Variant(r.Variant).Points, m, x, y, r.Z, normal, out var fit);
                Assert.That(r.Solid, Is.EqualTo(fits));
                if (!fits) continue;
                solid++;
                Assert.That(new[] { r.Fit.X, r.Fit.Y, r.Fit.Radius, r.Fit.Top, r.Fit.Base, r.Fit.Ground },
                    Is.EqualTo(new[] { fit.X, fit.Y, fit.Radius, fit.Top, fit.Base, fit.Ground }));
                Assert.That(r.Fit.Wall, Is.EqualTo(fit.Wall));
            }
            Assert.That(solid, Is.GreaterThan(0));
            Assert.That(scenery, Is.GreaterThan(0));
            Assert.That(floored, Is.GreaterThan(0));
        }

        [Test]
        public void TheSnowSinksARockAndItsCollider()
        {
            LoadGround();
            var bare = RockPlacer.Place(_records, _ground, true);
            var snow = RockPlacer.Place(_records, _ground, true, Snowpack.snowpackState(2, SnowDay.mid, 0, 0.3));
            int lower = 0, buried = 0;
            for (int i = 0; i < bare.Length; i++)
            {
                Assert.That(bare[i].Sink == 0 && !bare[i].Buried, Is.True, "bare ground buries none");
                double cliff = Exposure.CliffAt(_ground, bare[i].X, bare[i].Y);
                Assert.That(snow[i].Sink, Is.EqualTo(0.3 * (1 - cliff)).Within(1e-12), "the snow's depth, none on a cliff");
                Assert.That(snow[i].Solid && (snow[i].Buried || !bare[i].Solid), Is.False);
                if (snow[i].Buried) buried++;
                if (!snow[i].Solid) continue;
                Assert.That(snow[i].Fit.Top, Is.EqualTo(bare[i].Fit.Top - snow[i].Sink).Within(1e-9));
                if (snow[i].Sink > 0) lower++;
            }
            Assert.That(lower, Is.GreaterThan(0));
            Assert.That(buried, Is.GreaterThan(0));
        }

        [Test]
        public void BeforeItsTilesAreInARockSitsOnTheRecordsHeight()
        {
            var rocks = RockPlacer.Place(_records, _ground, true);
            for (int i = 0; i < rocks.Length; i++) Assert.That(rocks[i].Z, Is.EqualTo(_records[i * PackReader.RecordFloats + 2]));
        }

        [Test]
        public void NoCollidersWhenNoneAreAsked()
        {
            LoadGround();
            foreach (var r in RockPlacer.Place(_records, _ground, false)) Assert.That(r.Solid, Is.False);
        }
    }
}

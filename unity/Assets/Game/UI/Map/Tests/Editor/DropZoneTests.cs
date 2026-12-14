using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.UI.Map.Tests
{
    /// <summary>
    /// FEAT-453 (U-70): Vail's drop zones and where each lands the rider, against the TS numbers (fixtures/map/vail-dropzones.json,
    /// TS world/DropZones.ts and MountainView.spot run in Node with the same ground and trees). Edit mode, with packs/vail.
    /// </summary>
    public sealed class DropZoneTests
    {
        static PackStream stream;
        static System.Collections.Generic.List<DropZone> zones;
        static ZoneFixture ts;

        /// <summary>the TS fixture faces each drop down TS's mogul field</summary>
        [OneTimeTearDown]
        public void DefaultField() => Moguls.Shape = MogulShape.Default;

        [OneTimeSetUp]
        public void Load()
        {
            Moguls.Shape = MogulShape.Ported;
            stream = PackStream.Open("vail");
            var lifts = DropZones.Lifts(stream.Reader.Features, ShippedContract.Value.LiftTowers);
            zones = DropZones.Build(stream.Reader, lifts, Courses.buildCourses(stream.Reader.Features, ShippedContract.Value.Course));
            ts = ZoneFixture.Load("vail");
        }

        [Test]
        public void ZonesMatchTs()
        {
            Assert.AreEqual(ts.zones.Count, zones.Count, "zone count");
            for (int i = 0; i < zones.Count; i++)
            {
                var a = zones[i]; var b = ts.zones[i];
                string at = $"zone {i} {b.name}";
                Assert.AreEqual(b.name, a.name, at);
                Assert.AreEqual(b.kind, a.kind.ToString(), at);
                Assert.AreEqual(b.x, a.x, 1e-6, at); Assert.AreEqual(b.y, a.y, 1e-6, at); Assert.AreEqual(b.z, a.z, 1e-6, at);
                CollectionAssert.AreEqual(b.also, a.also, $"{at}: also");
                Assert.AreEqual(b.course, a.course?.id, at);
            }
            // the README's example: the Skyline Express Lift dot holds Earl's Express top and Battle Mountain too
            var sky = zones.First(z => z.name == "Skyline Express Lift");
            Assert.That(sky.also, Has.Some.Contains("Earl's Express"));
            Assert.That(sky.also, Has.Some.Contains("Battle Mountain"));
        }

        /// <summary>every zone lands the rider where TS does: the course start, the lift unload spot or the clear snow found round it</summary>
        [Test, Timeout(1200000)]
        public void EachZoneDropsWhereTsDoes()
        {
            var ride = new RideSession(stream);
            var lr = new LiftRide(ride.Ground, stream.Reader.Features.Buildings, null, ride.Colliders.Collider.blocked);
            int far = 0;
            string worst = "";
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i]; var b = ts.zones[i];
                ride.Surround(z.x, z.y);
                var s = DropZones.Spot(z, lr);
                double d = Math.Sqrt((s[0] - b.dropX) * (s[0] - b.dropX) + (s[1] - b.dropY) * (s[1] - b.dropY));
                double dh = Math.Abs(Math.Atan2(Math.Sin(s[2] - b.dropH), Math.Cos(s[2] - b.dropH)));
                if (d > 0.01 || dh > 1e-3) { far++; worst += $"\n  {b.kind} {b.name}: {d:F3} m, {dh * 180 / Math.PI:F2} deg off (Unity {s[0]:F2}, {s[1]:F2}; TS {b.dropX:F2}, {b.dropY:F2})"; }
            }
            Assert.AreEqual(0, far, $"{far} of {zones.Count} zones land elsewhere than TS:{worst}");
        }

        [Test]
        public void SpawnSavesAsTs()
        {
            var store = new MemorySaveStore();
            Spawn.Save(store, "vail", 1551.25, -4069.5, -1.75);
            Assert.AreEqual("{\"x\":1551.25,\"y\":-4069.5,\"h\":-1.75}", store.getItem("spawn:vail"));
            CollectionAssert.AreEqual(new[] { 1551.25, -4069.5, -1.75 }, Spawn.Load(store, "vail"));
            store.setItem("spawn:vail", "not json");
            Assert.IsNull(Spawn.Load(store, "vail"), "a bad save reads as none");
            Spawn.Reset(store, "vail");
            Assert.IsNull(store.getItem("spawn:vail"));
        }

        /// <summary>the base map: 1024 px on the long side, row 0 north; a lift's top station drawn red, its run colours</summary>
        [Test]
        public void BaseMapDrawsTheFeatures()
        {
            var r = new MapRaster(stream.Reader);
            Assert.AreEqual(1024, Math.Max(r.width, r.height));
            var l = stream.Reader.Features.Lifts.First(k => k.Name == "Skyline Express Lift").Stations;
            var (px, py) = r.ToPixel(l[0][0], l[0][1]);
            var c = r.texture.GetPixel((int)px, r.height - 1 - (int)py);
            Assert.Greater(c.r, 0.6f, $"the lift's end dot is red: {c}"); Assert.Less(c.g, 0.4f, $"{c}");
            Assert.True(r.TryShade(s => { s.LoadAll(); return true; }), "the hillshade draws once the mid set is in");
            Assert.True(r.shaded);
        }
    }
}

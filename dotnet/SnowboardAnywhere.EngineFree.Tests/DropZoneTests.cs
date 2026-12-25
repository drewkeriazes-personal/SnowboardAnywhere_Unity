using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// Vail's drop zones and where each lands the rider, against the TS numbers (fixtures/map/vail-dropzones.json, TS
    /// world/DropZones.ts and MountainView.spot run in Node with the same ground and trees). Needs packs/vail.
    /// </summary>
    public sealed class DropZoneTests
    {
        sealed class TsZone
        {
            public string Name, Kind, Course;
            public double X, Y, Z, DropX, DropY, DropH;
            public List<string> Also;
        }

        static PackStream stream;
        static List<DropZone> zones;
        static List<TsZone> ts;

        [OneTimeSetUp]
        public void Load()
        {
            stream = new PackStream(PackReader.Load(Repo.PackDir("vail")), e => TestContext.WriteLine(e));
            var lifts = DropZones.Lifts(stream.Reader.Features, Repo.Contract.LiftTowers);
            zones = DropZones.Build(stream.Reader, lifts, Courses.buildCourses(stream.Reader.Features, Repo.Contract.Course));
            ts = ((List<object>)Repo.Fixture("map", "vail-dropzones.json")["zones"]).Cast<Dictionary<string, object>>().Select(z =>
            {
                var d = (Dictionary<string, object>)z["drop"];
                return new TsZone
                {
                    Name = (string)z["name"], Kind = (string)z["kind"], Course = z["course"] as string,
                    X = (double)z["x"], Y = (double)z["y"], Z = (double)z["z"],
                    DropX = (double)d["x"], DropY = (double)d["y"], DropH = (double)d["h"],
                    Also = ((List<object>)z["also"]).Cast<string>().ToList(),
                };
            }).ToList();
        }

        /// <summary>
        /// how far the top of a lift that bends (Riva Bahn) is from TS's, which unloads it 8 m down the straight line between its
        /// stations and not down the lift's own, and how far the clear snow found beside it may be (m)
        /// </summary>
        const double BentTop = 1, BentDrop = 6;

        static bool Bends(DropZone z) => z.lift != null && LiftBends.Corners(z.lift.feature).Length > 2;

        [Test]
        public void ZonesMatchTs()
        {
            Assert.AreEqual(ts.Count, zones.Count, "zone count");
            for (int i = 0; i < zones.Count; i++)
            {
                var a = zones[i]; var b = ts[i];
                string at = $"zone {i} {b.Name}";
                Assert.AreEqual(b.Name, a.name, at);
                Assert.AreEqual(b.Kind, a.kind.ToString(), at);
                double near = Bends(a) ? BentTop : 1e-6;
                Assert.AreEqual(b.X, a.x, near, at); Assert.AreEqual(b.Y, a.y, near, at); Assert.AreEqual(b.Z, a.z, near, at);
                CollectionAssert.AreEqual(b.Also, a.also, $"{at}: also");
                Assert.AreEqual(b.Course, a.course?.id, at);
            }
            // the README's example: the Skyline Express Lift dot holds Earl's Express top and Battle Mountain too
            var sky = zones.First(z => z.name == "Skyline Express Lift");
            Assert.That(sky.also, Has.Some.Contains("Earl's Express"));
            Assert.That(sky.also, Has.Some.Contains("Battle Mountain"));
        }

        /// <summary>every zone lands the rider where TS does: the course start, the lift unload spot or the clear snow round it</summary>
        [Test, Timeout(1200000)]
        public void EachZoneDropsWhereTsDoes()
        {
            var ride = new RideSession(stream, MogulShape.Ported); // the TS fixture faces each drop down TS's mogul field
            var lr = new LiftRide(ride.Ground, stream.Reader.Features.Buildings, null, ride.Colliders.Collider.blocked);
            int far = 0;
            string worst = "";
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i]; var b = ts[i];
                ride.Surround(z.x, z.y);
                var s = DropZones.Spot(z, lr);
                double d = Math.Sqrt((s[0] - b.DropX) * (s[0] - b.DropX) + (s[1] - b.DropY) * (s[1] - b.DropY));
                double dh = Math.Abs(Math.Atan2(Math.Sin(s[2] - b.DropH), Math.Cos(s[2] - b.DropH)));
                if (Bends(z)) Assert.That(d, Is.LessThan(BentDrop), $"{b.Name}: still beside its top station");
                else if (d > 0.01 || dh > 1e-3)
                {
                    far++;
                    worst += $"\n  {b.Kind} {b.Name}: {d:F3} m, {dh * 180 / Math.PI:F2} deg off"
                        + $" (C# {s[0]:F2}, {s[1]:F2}; TS {b.DropX:F2}, {b.DropY:F2})";
                }
            }
            Assert.AreEqual(0, far, $"{far} of {zones.Count} zones land elsewhere than TS:{worst}");
        }
    }
}

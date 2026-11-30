using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim.Tests
{
    /// <summary>
    /// U-23 done-when: the C# Collider answers TS game/src/sim/Collider.ts's queries bit for bit and in the same order.
    /// fixtures/sim/collider-queries.json was printed from the TS Collider in Node: a scene of trunks, rocks (some
    /// rideable), walls (two switched off, one back on), building footprints and brush built by a list of ops (with
    /// removeAll, remove and removeBrush among them), then 1,500 points each asked resolve, rockDome, floorAt, brushAt,
    /// blocked, near and segmentHit.
    /// </summary>
    public class ColliderQueryTests
    {
        static double D(object v) => v is string s ? double.Parse(s, CultureInfo.InvariantCulture) : (double)v;
        static double[] Ds(object v) => ((List<object>)v).Select(D).ToArray();

        static Dictionary<string, object> fixture;
        static Collider collider;

        [OneTimeSetUp]
        public void Build()
        {
            fixture = (Dictionary<string, object>)Json.Parse(File.ReadAllText(TraceStepTests.FixturePath("collider-queries", "sim")));
            collider = new Collider();
            var cyl = new List<float[]>();
            var walls = new List<float[]>();
            var brush = new List<float[]>();
            foreach (List<object> op in (List<object>)fixture["ops"])
            {
                switch ((string)op[0])
                {
                    case "add":
                        cyl.Add(collider.add(D(op[1]), D(op[2]), D(op[3]), D(op[4]), D(op[5]), (int)D(op[6]), D(op[7])));
                        break;
                    case "remove": collider.remove(cyl[(int)D(op[1])]); break;
                    case "removeAll": collider.removeAll(((List<object>)op[1]).Select(i => cyl[(int)D(i)])); break;
                    case "addWall":
                        walls.Add(collider.addWall(D(op[1]), D(op[2]), D(op[3]), D(op[4]), D(op[5]), D(op[6]), (bool)op[7]));
                        break;
                    case "setWallActive": collider.setWallActive(walls[(int)D(op[1])], (bool)op[2]); break;
                    case "addFootprint":
                        collider.addFootprint(((List<object>)op[1]).Select(Ds).ToArray(), D(op[2]), D(op[3]));
                        break;
                    case "addBrush": brush.Add(collider.addBrush(D(op[1]), D(op[2]), D(op[3]), D(op[4]), D(op[5]))); break;
                    case "removeBrush": collider.removeBrush(brush[(int)D(op[1])]); break;
                    default: throw new InvalidDataException((string)op[0]);
                }
            }
        }

        static IEnumerable<Dictionary<string, object>> Queries() => ((List<object>)fixture["queries"]).Cast<Dictionary<string, object>>();

        static void Same(double got, object want, string what, int i) =>
            Assert.That(got, Is.EqualTo(D(want)), $"{what} at query {i} (C# {got:R}, TS {D(want):R})");

        [Test]
        public void CylinderCount() => Assert.That(collider.cylinderCount, Is.EqualTo((int)D(fixture["cylinderCount"])));

        [Test]
        public void Resolve()
        {
            int i = 0, hits = 0;
            foreach (var q in Queries())
            {
                var a = Ds(q["in"]);
                var h = collider.resolve(a[0], a[1], a[2], a[3]);
                if (q["resolve"] is Dictionary<string, object> w)
                {
                    Assert.That(h, Is.Not.Null, $"query {i}: TS hits");
                    Same(h.x, w["x"], "x", i); Same(h.y, w["y"], "y", i); Same(h.nx, w["nx"], "nx", i); Same(h.ny, w["ny"], "ny", i);
                    Same(h.kind, w["kind"], "kind", i); Same(h.top, w["top"], "top", i); Same(h.radius, w["radius"], "radius", i);
                    Same(h.ground, w["ground"], "ground", i);
                    Assert.That(h.inside, Is.EqualTo(w["inside"]), $"inside at query {i}");
                    Assert.That(h.ledge, Is.EqualTo(w["ledge"]), $"ledge at query {i}");
                    hits++;
                }
                else Assert.That(h, Is.Null, $"query {i}: TS misses");
                i++;
            }
            TestContext.WriteLine($"{i} queries, {hits} hits");
        }

        [Test]
        public void RockDome()
        {
            int i = 0;
            var d = new RockDome();
            foreach (var q in Queries())
            {
                var a = Ds(q["in"]);
                var w = Ds(q["rockDome"]);
                collider.rockDome(a[0], a[1], a[4], d);
                var got = w.Length == 7 ? new[] { d.h, d.gx, d.gy, d.H, d.cx, d.cy, d.r } : new[] { d.h, d.gx, d.gy };
                Assert.That(got, Is.EqualTo(w), $"query {i}");
                i++;
            }
        }

        [Test]
        public void FloorBrushBlockedSegment()
        {
            int i = 0;
            foreach (var q in Queries())
            {
                var a = Ds(q["in"]);
                Same(collider.floorAt(a[0], a[1], a[2], a[5]), q["floorAt"], "floorAt", i);
                Same(collider.brushAt(a[0], a[1], a[2], a[3]), q["brushAt"], "brushAt", i);
                Assert.That(collider.blocked(a[0], a[1], a[2], a[6]), Is.EqualTo(q["blocked"]), $"blocked at query {i}");
                Same(collider.segmentHit(a[0], a[1], a[9], a[7], a[8], a[10]), q["segmentHit"], "segmentHit", i);
                i++;
            }
        }

        [Test]
        public void NearInTsOrder()
        {
            int i = 0;
            var got = new List<float[]>();
            foreach (var q in Queries())
            {
                var a = Ds(q["in"]);
                collider.near(a[0], a[1], a[3] * 3, got);
                var want = ((List<object>)q["near"]).Select(Ds).ToArray();
                Assert.That(got.Select(e => e.Select(f => (double)f).ToArray()).ToArray(), Is.EqualTo(want), $"query {i}");
                i++;
            }
        }
    }
}

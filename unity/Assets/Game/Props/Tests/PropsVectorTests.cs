using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>
    /// U-55: the props against TS. fixtures/props/props-vectors.json is printed from the TS world modules in Node (the
    /// generator is in the PR, #45): per pack, the SLOW sign sites, the signs after edging on an analytic mask and seating
    /// on an analytic ground with their collider posts, each landmark's root, posts, trunks and the bounds of every mesh,
    /// the boundary rope's posts and pieces round two points, and the time trial clusters and gates. Needs the packs
    /// (SBA_PACKS); a pack that is missing is skipped. Builds textures, so it runs with graphics (not -nographics).
    /// </summary>
    public sealed class PropsVectorTests
    {
        /// <summary>TS gen.mjs's ground and mask</summary>
        sealed class Analytic : IPropGround
        {
            public double Height(double x, double y) => 3000 + 0.05 * x - 0.12 * y + 4 * Math.Sin(x / 23) * Math.Cos(y / 31);
            public double FinestRes(double x, double y) => 1;
            public bool HasMask => true;
            public bool MaskHas(double x, double y) => true;
            public double[] MaskSample(double x, double y, double[] o)
            {
                o[0] = 0; o[1] = 0; o[2] = 0.5 + 0.5 * Math.Sin(x / 7 + y / 11); o[3] = 0.3 + 0.3 * Math.Cos(x / 13 - y / 5);
                return o;
            }
        }

        static Dictionary<string, object> fixture;
        readonly List<GameObject> made = new List<GameObject>();

        [OneTimeSetUp]
        public void Load()
        {
            string f = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "fixtures", "props", "props-vectors.json"));
            fixture = (Dictionary<string, object>)((Dictionary<string, object>)Json.Parse(File.ReadAllText(f)))["packs"];
        }

        [TearDown]
        public void Clean() { foreach (var g in made) UnityEngine.Object.DestroyImmediate(g); made.Clear(); }

        static IEnumerable<string> Slugs => new[] { "vail", "synth", "bigsky" };

        static (PackReader pack, Dictionary<string, object> want) Open(string slug)
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), slug);
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no {slug} pack in {dir} (set SBA_PACKS)");
            if (!fixture.TryGetValue(slug, out var w)) Assert.Ignore($"no TS vectors for {slug}");
            return (PackReader.Load(dir), (Dictionary<string, object>)w);
        }

        static List<object> L(object o) => (List<object>)o;
        static double D(object o) => (double)o;
        static void Near(double want, double got, double tol, string what) =>
            Assert.That(Math.Abs(want - got), Is.LessThanOrEqualTo(tol), $"{what}: TS {want}, C# {got}");

        [Test]
        public void SignSitesEqualTs([ValueSource(nameof(Slugs))] string slug)
        {
            var (pack, want) = Open(slug);
            var sites = SlowSignSites.Sites(pack.Features, slug);
            var ts = L(want["sites"]);
            Assert.AreEqual(ts.Count, sites.Count, "site count");
            for (int i = 0; i < ts.Count; i++)
            {
                var t = L(ts[i]); var s = sites[i];
                string at = $"{slug} site {i} ({s.name})";
                var got = new[] { s.cx, s.cy, s.cz, s.heading, s.sx, s.sy, s.offset };
                for (int k = 0; k < got.Length; k++) Near(D(t[k]), got[k], 1e-9, $"{at} field {k}");
                Assert.AreEqual((int)D(t[7]), s.run, at);
                Assert.AreEqual(t[8] as string, s.name, at);
                Assert.AreEqual(t[9] as string, s.difficulty, at);
                Assert.AreEqual(t[10] as string, s.reason, at);
                Near(D(t[11]), s.along, 1e-9, at); Near(D(t[12]), s.length, 1e-9, at);
            }
            Debug.Log($"{slug}: {sites.Count} SLOW sign sites equal TS");
        }

        [Test]
        public void SignsEdgeSeatAndPostAsTs([ValueSource(nameof(Slugs))] string slug)
        {
            var (pack, want) = Open(slug);
            var feed = new ColliderFeed();
            var signs = new SlowSigns(pack.Features, slug, new Analytic(), feed);
            made.Add(signs.root);
            foreach (var s in signs.signs) { double x = s.x, y = s.y; signs.Maintain(x, y, x, y); }
            var ts = L(want["signs"]);
            Assert.AreEqual(ts.Count, signs.signs.Count);
            for (int i = 0; i < ts.Count; i++)
            {
                var t = L(ts[i]); var s = signs.signs[i];
                Near(D(t[0]), s.x, 1e-5, $"sign {i} x"); Near(D(t[1]), s.y, 1e-5, $"sign {i} y"); Near(D(t[2]), s.z, 1e-5, $"sign {i} z");
                Assert.AreEqual(D(t[3]) == 1, s.edged, $"sign {i} edged");
                var post = t[4] == null ? null : L(t[4]);
                Assert.AreEqual(post == null, s.post == null, $"sign {i} post");
                if (post != null) for (int k = 0; k < 6; k++) Near(D(post[k]), s.post[k], 1e-6 * Math.Max(1, Math.Abs(D(post[k]))), $"sign {i} post {k}");
            }
        }

        /// <summary>
        /// the landmark the rider passes through, once a session; none for a point that is not a rider (the menu's camera),
        /// which leaves it to toast on the first ride past
        /// </summary>
        [Test]
        public void ALandmarkIsPassedOnceAndNotByTheMenusCamera([ValueSource(nameof(Slugs))] string slug)
        {
            var (pack, _) = Open(slug);
            var lm = new Landmarks(pack.Meta, new Analytic(), new ColliderFeed());
            made.Add(lm.root);
            if (lm.list.Count == 0) Assert.Ignore($"{slug} has no landmarks");
            var l = lm.list[0];
            Assert.IsNull(lm.Maintain(l.x, l.y, passing: false), "the menu's camera in it");
            Assert.AreSame(l, lm.Maintain(l.x, l.y), "the rider through it");
            Assert.IsNull(lm.Maintain(l.x, l.y), "once a session");
        }

        [Test]
        public void LandmarksPlaceAndBuildAsTs([ValueSource(nameof(Slugs))] string slug)
        {
            var (pack, want) = Open(slug);
            var lm = new Landmarks(pack.Meta, new Analytic(), new ColliderFeed());
            made.Add(lm.root);
            lm.Maintain(1e9, 1e9);
            var ts = L(want["landmarks"]);
            Assert.AreEqual(ts.Count, lm.list.Count);
            for (int i = 0; i < ts.Count; i++)
            {
                var t = (Dictionary<string, object>)ts[i];
                var go = lm.seats[i].obj.transform;
                Assert.AreEqual(t["id"], lm.list[i].id);
                // three (x, z, -y) and rotation.y = -heading; Unity (x, z, y) and yaw = heading
                var p = L(t["pos"]); var u = go.localPosition;
                Near(D(p[0]), u.x, 1e-3, "root x"); Near(D(p[1]), u.y, 1e-3, "root z"); Near(-D(p[2]), u.z, 1e-3, "root y");
                Near(-D(t["rotY"]), Mathf.DeltaAngle(0, go.localEulerAngles.y) * Math.PI / 180, 1e-5, "heading");
                for (int k = 0; k < 2; k++)
                {
                    var post = L(L(t["posts"])[k]); var trunk = L(L(t["trunks"])[k]);
                    Near(D(post[0]), lm.seats[i].posts[k][0], 1e-6, "post x"); Near(D(post[1]), lm.seats[i].posts[k][1], 1e-6, "post y");
                    for (int q = 0; q < 6; q++) Near(D(trunk[q]), lm.seats[i].trunks[k][q], 1e-3, $"trunk {k} field {q}");
                }
                var meshes = go.GetComponentsInChildren<MeshFilter>().OrderBy(f => f.name, StringComparer.Ordinal).ThenBy(f => -f.transform.localPosition.z).ToList();
                var tm = L(t["meshes"]).Select(L).OrderBy(m => (string)m[0], StringComparer.Ordinal).ThenBy(m => D(m[5])).ToList();
                Assert.AreEqual(tm.Count, meshes.Count, "mesh count");
                for (int k = 0; k < tm.Count; k++)
                {
                    var m = tm[k]; var f = meshes[k]; var mesh = f.sharedMesh;
                    string at = $"{m[0]}";
                    Assert.AreEqual(m[0], f.name, at);
                    Assert.AreEqual((int)D(m[1]), mesh.vertexCount, $"{at} vertices");
                    Assert.AreEqual((int)D(m[2]), (int)mesh.GetIndexCount(0), $"{at} indices");
                    var lp = f.transform.localPosition;
                    Near(D(m[3]), lp.x, 1e-5, $"{at} x"); Near(D(m[4]), lp.y, 1e-5, $"{at} y"); Near(-D(m[5]), lp.z, 1e-5, $"{at} z");
                    var b = mesh.bounds;
                    Near(D(m[7]), b.min.x, 1e-5, $"{at} min x"); Near(D(m[8]), b.min.y, 1e-5, $"{at} min y"); Near(-D(m[12]), b.min.z, 1e-5, $"{at} min z");
                    Near(D(m[10]), b.max.x, 1e-5, $"{at} max x"); Near(D(m[11]), b.max.y, 1e-5, $"{at} max y"); Near(-D(m[9]), b.max.z, 1e-5, $"{at} max z");
                }
                Debug.Log($"{slug} {lm.list[i].id}: root ({u.x}, {u.y}, {u.z}), posts {string.Join(" ", lm.seats[i].posts.Select(q => $"({q[0]:F4}, {q[1]:F4})"))} equal TS");
            }
        }

        [Test]
        public void RopeMatchesTs([ValueSource(nameof(Slugs))] string slug)
        {
            var (pack, want) = Open(slug);
            var boundary = Boundary.fromFeatures(pack.Features, pack.Meta.Bounds);
            var ts = L(want["rope"]);
            if (boundary == null) { Assert.AreEqual(0, ts.Count); return; }
            var rope = new BoundaryRope(boundary, new Analytic());
            made.Add(rope.root);
            foreach (Dictionary<string, object> t in ts)
            {
                rope.Fill(D(t["fx"]), D(t["fy"]));
                var posts = L(t["posts"]); var pieces = L(t["pieces"]);
                Assert.AreEqual(posts.Count, rope.posts.Count, "posts");
                Assert.AreEqual(pieces.Count, rope.pieces.Count, "pieces");
                for (int i = 0; i < posts.Count; i++)
                {
                    var q = L(posts[i]); var p = rope.posts[i];
                    Near(D(q[0]), p.x, 2e-3, $"post {i} x"); Near(D(q[1]), p.z, 2e-3, $"post {i} z"); Near(-D(q[2]), p.y, 2e-3, $"post {i} y");
                }
                for (int i = 0; i < pieces.Count; i++)
                {
                    var q = L(pieces[i]); var (a, b) = rope.pieces[i];
                    Near(D(q[0]), a.x, 2e-3, $"piece {i} x"); Near(D(q[1]), a.z, 2e-3, $"piece {i} z"); Near(-D(q[2]), a.y, 2e-3, $"piece {i} y");
                    Near(D(q[3]), b.x - a.x, 2e-3, $"piece {i} dx"); Near(D(q[4]), b.z - a.z, 2e-3, $"piece {i} dz"); Near(-D(q[5]), b.y - a.y, 2e-3, $"piece {i} dy");
                }
            }
        }

        /// <summary>
        /// Each sign is built as TS builds one for the same courses (poles and banner, sized to its rows). Where the signs
        /// stand is no longer TS's (BUG-246, BUG-247: starts at their lines, finishes merged within 120 m), so their places
        /// are checked by the sim's TrialStartTests; a sign here is matched to a TS one by its kind and course list.
        /// </summary>
        [Test]
        public void TrialSignsBuildAsTs([ValueSource(nameof(Slugs))] string slug)
        {
            var (pack, want) = Open(slug);
            var tg = new TrialGates(Courses.buildCourses(pack.Features, ShippedContract.Value.Course), new Analytic());
            made.Add(tg.root);
            var ts = L(want["clusters"]);
            var tsParts = new Dictionary<string, List<object>>();
            foreach (Dictionary<string, object> step in L(want["gates"]))
                foreach (List<object> g in L(step["gates"]))
                {
                    var t = L(ts[(int)D(g[0])]);
                    tsParts[$"{t[0]}:{t[5]}"] = L(g[5]);
                }
            tg.Enabled = true;
            int compared = 0;
            foreach (Dictionary<string, object> step in L(want["gates"]))
            {
                tg.UpdateGates(D(step["x"]), D(step["y"]));
                foreach (var (i, place) in tg.gates)
                {
                    var signs = tg.clusters[i].Signs;
                    Assert.AreEqual(signs.Count, place.transform.childCount, "a child per sign");
                    for (int n = 0; n < signs.Count; n++)
                    {
                        string key = $"{(signs[n].Kind == SignKind.Start ? "start" : "finish")}:{string.Join(",", signs[n].Courses.Select(c => c.id))}";
                        if (!tsParts.TryGetValue(key, out var kids)) continue;
                        var tr = place.transform.GetChild(n);
                        Assert.AreEqual(kids.Count, tr.childCount, key);
                        for (int c = 0; c < kids.Count; c++)
                        {
                            var q = L(kids[c]); var ch = tr.GetChild(c); var b = ch.GetComponent<MeshFilter>().sharedMesh.bounds;
                            Near(D(q[0]), ch.localPosition.x, 1e-4, "part x"); Near(D(q[1]), ch.localPosition.y, 1e-4, "part y"); Near(-D(q[2]), ch.localPosition.z, 1e-4, "part z");
                            Near(D(q[3]), b.min.x, 1e-4, "part min x"); Near(D(q[4]), b.min.y, 1e-4, "part min y"); Near(D(q[6]), b.max.x, 1e-4, "part max x"); Near(D(q[7]), b.max.y, 1e-4, "part max y");
                        }
                        compared++;
                    }
                }
            }
            Assert.That(compared, Is.GreaterThan(0), "signs matched to TS's");
            TestContext.WriteLine($"{slug}: {compared} signs built as TS's");
        }
    }
}

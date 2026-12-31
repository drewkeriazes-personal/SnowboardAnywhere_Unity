using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// U-63 done-when, "people placed by the same seeded plan": fixtures/people/vail-people.json is TS's plan on vail
    /// (planPeople with the start, the landmark and the SLOW sign sites kept clear, as session/World.ts builds it), the
    /// outfits each person wears, and every spot settled by TS StaticPeople in plan order with the pack's trees in the
    /// collider (U-63's PR has the Node script that wrote it). TS knew a park by its name and the game goes by the pack's word
    /// first; on Vail both name the one run, Golden Peak Terrain Park, so nobody here moves. Needs packs/vail (SBA_PACKS).
    /// </summary>
    public sealed class PeoplePlanTests
    {
        static PackReader pack;
        static Dictionary<string, object> want;

        [OneTimeSetUp]
        public void Open()
        {
            pack = PackReader.Load(Repo.PackDir("vail"));
            want = Repo.Fixture("people", "vail-people.json");
            Assert.That(want["build"], Is.EqualTo(pack.Meta.Build), "the fixture was made on this vail build");
        }

        static List<object> L(object o) => (List<object>)o;
        static double D(object o) => (double)o;

        static void Points(object wantList, List<double[]> got, string what)
        {
            var w = L(wantList);
            Assert.That(got.Count, Is.EqualTo(w.Count), what);
            for (int i = 0; i < w.Count; i++)
                for (int k = 0; k < 2; k++) Assert.That(got[i][k], Is.EqualTo(D(L(w[i])[k])).Within(1e-9), $"{what} {i}");
        }

        [Test]
        public void ClearancesMatchTs()
        {
            var (avoid, signs) = PeoplePlan.Clearances(pack);
            Points(want["avoid"], avoid, "kept clear (the start, the landmarks)");
            Points(want["signs"], signs, "SLOW sign sites");
        }

        /// <summary>-people (TS plan.ts force): the same spots, every one a centred pair or a sitter; off plans none</summary>
        [Test]
        public void PeopleModesKeepTheSpots()
        {
            var (avoid, signs) = PeoplePlan.Clearances(pack);
            var planned = PeoplePlan.Plan(pack.Features, pack.Meta.Slug, avoid, signs);
            Assert.That(planned.Exists(p => p.kind == PersonKind.sitter) && planned.Exists(p => p.kind == PersonKind.pair), "vail's plan has both");
            foreach (var mode in new[] { PeopleMode.Center, PeopleMode.Sitters })
            {
                var got = PeoplePlan.Plan(pack.Features, pack.Meta.Slug, avoid, signs, mode);
                Assert.That(got.Count, Is.EqualTo(planned.Count), $"{mode}: the same spots");
                for (int i = 0; i < got.Count; i++)
                {
                    Assert.That((got[i].id, got[i].x, got[i].y, got[i].side, got[i].frac, got[i].seed),
                        Is.EqualTo((planned[i].id, planned[i].x, planned[i].y, planned[i].side, planned[i].frac, planned[i].seed)), $"{mode} {i}");
                    Assert.That((got[i].kind, got[i].center), Is.EqualTo(mode == PeopleMode.Center ? (PersonKind.pair, true) : (PersonKind.sitter, false)), $"{mode} {i}");
                }
            }
            Assert.That(PeoplePlan.Plan(pack.Features, pack.Meta.Slug, avoid, signs, PeopleMode.Off), Is.Empty, "off");
            Assert.That(new[] { "center", "sitters", "off", "0", null, "crowd" }.Select(PeoplePlan.ModeOf),
                Is.EqualTo(new[] { PeopleMode.Center, PeopleMode.Sitters, PeopleMode.Off, PeopleMode.Off, PeopleMode.Planned, PeopleMode.Planned }),
                "TS parsePeopleMode");
        }

        static readonly string[] TsOutfits = { "Classic red", "All black", "Neon 90s", "Powder blue", "Forest", "Safety orange" };

        /// <summary>
        /// each spot's plan field for field and its outfits, then settled on the tiles TS had: place, fall line, slope, posts
        /// </summary>
        [Test]
        public void PlanAndSettleMatchTs()
        {
            var ground = new DemGround(pack, true, MogulShape.Ported); // the TS fixture settles people on TS's mogul field
            var feed = new ColliderFeed();
            new TreeColliders(pack, feed) { Reach = 1e6 }.Stream(0, 0);
            Assert.That(feed.Collider.cylinderCount, Is.EqualTo((int)D(want["trees"])), "every trunk in the collider");
            foreach (var s in pack.Sets) if (s != pack.Fine) s.LoadAll();
            var people = new StaticPeople(pack, ground, feed, PeopleMode.Planned);
            var w = L(want["people"]);
            Assert.That(people.spots.Count, Is.EqualTo(w.Count), "planned");
            int placed = 0;
            for (int i = 0; i < w.Count; i++)
            {
                var o = (Dictionary<string, object>)w[i];
                var s = people.spots[i];
                var p = s.plan;
                string at = $"person {o["id"]}";
                Assert.That(p.id, Is.EqualTo(o["id"]), at);
                Assert.That(p.runName, Is.EqualTo(o["runName"]), $"{at}: run");
                Assert.That(p.kind.ToString(), Is.EqualTo(o["kind"]), $"{at}: kind");
                Assert.That(p.center, Is.EqualTo(o["center"]), $"{at}: centre");
                Assert.That(p.side, Is.EqualTo((int)D(o["side"])), $"{at}: side");
                foreach (var (name, v) in new[] { ("frac", p.frac), ("x", p.x), ("y", p.y), ("z", p.z), ("dx", p.dx), ("dy", p.dy),
                    ("seed", p.seed) })
                    Assert.That(v, Is.EqualTo(D(o[name])).Within(1e-9), $"{at}: {name}");
                var outfits = L(o["outfits"]);
                for (int k = 0; k < outfits.Count; k++)
                {
                    // the wardrobe is the port's own; which one each wears is still TS's draw, read here into TS's six
                    double draw = StaticPeople.OutfitDraw(p, k);
                    Assert.That(TsOutfits[(int)(draw * TsOutfits.Length)], Is.EqualTo(outfits[k]), $"{at}: outfit {k}");
                    Assert.That(StaticPeople.OutfitOf(p, k), Is.EqualTo((int)(draw * Wardrobe.All.Count)), $"{at}: outfit {k}");
                }

                // settle it on the same tiles TS had: everything within 160 m of every spot so far
                LoadTiles(pack, p.x, p.y, 160);
                Assert.True(people.Settle(s), $"{at}: its tiles are in");
                Assert.That(s.state.ToString(), Is.EqualTo(o["settled"]), $"{at}: settled");
                if (s.state != StaticPeople.State.placed) continue;
                placed++;
                var a = (Dictionary<string, object>)o["at"];
                foreach (var (name, v) in new[] { ("x", s.x), ("y", s.y), ("z", s.z), ("fx", s.fx), ("fy", s.fy), ("slope", s.slope) })
                    Assert.That(v, Is.EqualTo(D(a[name])).Within(1e-6), $"{at}: placed {name}");
                Assert.That(s.turn, Is.EqualTo((int)D(a["turn"])), $"{at}: turn");
                var parts = L(a["parts"]);
                var tops = L(a["tops"]);
                for (int k = 0; k < 3; k++)
                {
                    var q = (Dictionary<string, object>)parts[k];
                    Assert.That(s.parts[k].x, Is.EqualTo(D(q["x"])).Within(1e-9), $"{at}: post {k} x");
                    Assert.That(s.parts[k].y, Is.EqualTo(D(q["y"])).Within(1e-9), $"{at}: post {k} y");
                    Assert.That(s.parts[k].r, Is.EqualTo(D(q["r"])), $"{at}: post {k} r");
                    Assert.That(s.tops[k], Is.EqualTo(D(L(tops[k])[1])).Within(1e-6), $"{at}: post {k} top");
                }
            }
            TestContext.WriteLine($"vail: {w.Count} planned, {placed} placed, as TS");
            Assert.That(placed, Is.EqualTo((int)D(((Dictionary<string, object>)want["stats"])["placed"])), "placed");
        }

        /// <summary>
        /// the fine heights, mask and mogul tiles under a square of half side `r`, read now (as TS HeightSet / MaskSet.request
        /// picks them)
        /// </summary>
        internal static void LoadTiles(PackReader pack, double x, double y, double r)
        {
            void Grid(GridMeta g, double size, Func<int, int, bool> load)
            {
                int tx0 = Math.Max(0, (int)Math.Floor((x - r - g.MinX) / size)), tx1 = Math.Min(g.TilesX - 1,
                    (int)Math.Floor((x + r - g.MinX) / size));
                int ty0 = Math.Max(0, (int)Math.Floor((y - r - g.MinY) / size)), ty1 = Math.Min(g.TilesY - 1,
                    (int)Math.Floor((y + r - g.MinY) / size));
                for (int ty = ty0; ty <= ty1; ty++) for (int tx = tx0; tx <= tx1; tx++) load(tx, ty);
            }
            var f = pack.Fine;
            Grid(f.Meta, f.Size, (tx, ty) => f.IsLoaded(tx, ty) || f.LoadTile(tx, ty));
            foreach (var m in new[] { pack.Mask, pack.Moguls })
                if (m != null) Grid(m.Meta, m.Size, (tx, ty) => m.Has(m.Meta.MinX + (tx + 0.5) * m.Size,
                    m.Meta.MinY + (ty + 0.5) * m.Size) || m.LoadTile(tx, ty));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.People;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// U-63 done-when, "people placed by the same seeded plan", the plan's half: fixtures/people/vail-people.json is TS's
    /// plan on vail (planPeople with the start, the landmark and the SLOW sign sites kept clear, as session/World.ts builds
    /// it). The settle half, which builds the figures, is Unity's PeoplePlanTests. Needs packs/vail (SBA_PACKS).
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
    }
}

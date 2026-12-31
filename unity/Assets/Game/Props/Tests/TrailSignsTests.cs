using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.TestTools;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>the trail signs as objects: which are drawn, that they stand on the snow, and their posts in the collider</summary>
    public sealed class TrailSignsTests
    {
        const string Junction = "split Born Free, Cub's Way";
        static readonly (double, double, double)[] None = Array.Empty<(double, double, double)>();
        readonly List<GameObject> _made = new List<GameObject>();

        [TearDown]
        public void Clean() { foreach (var go in _made) UnityEngine.Object.DestroyImmediate(go); _made.Clear(); }

        static PackReader Vail()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!Directory.Exists(dir)) Assert.Ignore("no vail pack: set SBA_PACKS");
            var pack = PackReader.Load(dir);
            pack.LoadAllTiles();
            pack.Features.TrailSigns = null; // the rule's own signs, whatever the pack carries
            return pack;
        }

        TrailSigns Make(PackReader pack, ColliderFeed feed, string asked = null, string slug = "vail")
        {
            var signs = new TrailSigns(pack.Features, slug, new PackGround(pack), feed, None, TrailSignSwitch.Parse(asked, Assert.Fail));
            _made.Add(signs.root);
            return signs;
        }

        /// <summary>the finished corner, with every sign round it stood at once</summary>
        static TrailSigns.Sign StandAtJunction(TrailSigns signs)
        {
            var sign = signs.Signs.Single(s => s.Site.Id == Junction);
            signs.StandAll(sign.Site.X, sign.Site.Y);
            return sign;
        }

        [Test]
        public void ASignStandsOnTheSnowAndItsPostsAreSolidNearTheRider()
        {
            var pack = Vail();
            var signs = Make(pack, new ColliderFeed());
            var sign = StandAtJunction(signs);
            var (x, y) = (sign.Site.X, sign.Site.Y);
            Assert.That(sign.Drawn, Is.Not.Null, "it stands");
            signs.Maintain(x, y, x, y);
            Assert.That(sign.Solid);
            double low = pack.TryHeight(sign.Spot.Value.X, sign.Spot.Value.Y, 0, out double h) ? h : double.NaN;
            Assert.That(sign.Drawn.transform.position.y, Is.EqualTo(low).Within(1), "on the snow");
            var prints = sign.Drawn.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "print").ToList();
            Assert.That(prints.Count, Is.EqualTo(2), "lettering on the near levels");
            Assert.That(prints[0].sharedMaterial.GetTexture("_Letters"), Is.Not.Null);
            Assert.That(prints[0].sharedMaterial.GetTexture("_Letters").mipmapCount, Is.GreaterThan(1));
            signs.Maintain(x, y, x + 400, y);
            Assert.That(sign.Solid, Is.False, "the rider is gone");
            signs.Maintain(x, y, x, y);
            signs.Visible = false;
            Assert.That(sign.Solid, Is.False, "hidden, it lets the board through");
        }

        [Test]
        public void TheyStandOneAFrameTheNearestFirstAndFarOnesAreFreed()
        {
            var signs = Make(Vail(), new ColliderFeed());
            var sign = signs.Signs.Single(s => s.Site.Id == Junction);
            var (x, y) = (sign.Site.X, sign.Site.Y);
            var near = signs.Signs.Where(s => Geom2D.Length(s.Site.X - x, s.Site.Y - y) < 800).ToList();
            Assert.That(near.Count, Is.GreaterThan(5));
            int drawn = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (drawn < near.Count && clock.Elapsed.TotalSeconds < 60)
            {
                signs.Maintain(x, y, x, y);
                int now = signs.Signs.Count(s => s.Drawn != null);
                Assert.That(now - drawn, Is.InRange(0, 1), "one a frame");
                if (drawn == 0 && now == 1) Assert.That(sign.Drawn, Is.Not.Null, "the nearest first");
                drawn = now;
            }
            Assert.That(near.All(s => s.Drawn != null), "all of them in the end");
            Assert.That(drawn, Is.EqualTo(near.Count), "and none further off");
            signs.Maintain(x + 9000, y, x + 9000, y);
            Assert.That(signs.Signs.Any(s => s.Drawn != null || s.Solid), Is.False, "far ones are freed");
            Assert.That(signs.root.transform.childCount, Is.Zero);
        }

        [Test]
        public void ASignStandsInTheSamePlaceWhicheverWayTheRiderComes()
        {
            var pack = Vail();
            var plan = Make(pack, null);
            foreach (var s in plan.Signs) plan.StandAll(s.Site.X, s.Site.Y);
            var other = Make(pack, null);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var s in Enumerable.Reverse(other.Signs))
                while (!s.Done && clock.Elapsed.TotalSeconds < 120) other.Maintain(s.Site.X, s.Site.Y, s.Site.X, s.Site.Y);
            for (int i = 0; i < plan.Signs.Count; i++)
                Assert.That(other.Signs[i].Spot, Is.EqualTo(plan.Signs[i].Spot), plan.Signs[i].Site.Id);
        }

        [Test]
        public void ASearchTriesOnlyThePlacesAFrameHasTimeFor()
        {
            var pack = Vail();
            var plan = Make(pack, null);
            foreach (var s in plan.Signs) plan.StandAll(s.Site.X, s.Site.Y);
            int read = 0; // a millisecond a reading: one to begin, one after each place
            var signs = new TrailSigns(pack.Features, "vail", new PackGround(pack), null, None, TrailSignSwitch.Parse(null, Assert.Fail),
                clock: () => read++);
            _made.Add(signs.root);
            int halfway = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 40; i++)
            {
                var sign = signs.Signs[i];
                while (!sign.Done && clock.Elapsed.TotalSeconds < 120)
                {
                    read = 0;
                    int done = signs.Signs.Count(s => s.Done);
                    signs.Maintain(sign.Site.X, sign.Site.Y, sign.Site.X, sign.Site.Y);
                    Assert.That(read, Is.LessThanOrEqualTo(2), "one place a frame");
                    if (read == 2 && signs.Signs.Count(s => s.Done) == done) halfway++;
                }
                Assert.That(sign.Spot, Is.EqualTo(plan.Signs[i].Spot), sign.Site.Id);
            }
            Assert.That(halfway, Is.GreaterThan(10), "a search goes on over many frames");
        }

        [Test]
        public void StandingPeopleKeepOffASignAndTheSnowItIsReadOver()
        {
            var signs = Make(Vail(), null);
            var site = signs.Signs.Single(s => s.Site.Id == Junction).Site;
            Assert.That(signs.RoomAt(site.X, site.Y), Is.Null, "not placed yet");
            var at = StandAtJunction(signs).Spot.Value;
            Assert.That(signs.RoomAt(at.X, at.Y), Is.False);
            Assert.That(signs.RoomAt(at.X - 30 * Math.Sin(at.Heading), at.Y - 30 * Math.Cos(at.Heading)), Is.False, "in front of it");
            Assert.That(signs.RoomAt(at.X + 20 * Math.Sin(at.Heading), at.Y + 20 * Math.Cos(at.Heading)), Is.True, "behind it");
            Assert.That(Make(Vail(), null, "off").RoomAt(at.X, at.Y), Is.True, "no signs, no limit");
        }

        [Test]
        public void TheyStayUpWhenTimeTrialsAreOn()
        {
            var props = new WorldProps(Vail(), null);
            _made.Add(props.root);
            var sign = StandAtJunction(props.trailSigns);
            foreach (bool on in new[] { true, false })
            {
                props.gates.Enabled = on;
                props.Maintain(0.02, sign.Site.X, sign.Site.Y, sign.Site.X, sign.Site.Y);
                Assert.That(sign.Drawn != null && sign.Drawn.activeInHierarchy, $"trials {(on ? "on" : "off")}");
            }
        }

        [Test]
        public void PeopleMayStandWhereASignHasNoGroundToComeTo()
        {
            var pack = Vail();
            var run = pack.Features.Runs.First(r => r.Name == "Born Free");
            double off = pack.Meta.Bounds.MaxX + 2000; // past the padding of the last mask tile
            pack.Features.Runs.Clear();
            pack.Features.Lifts.Clear();
            run.Points = new[] { new[] { off, 0, 3000.0 }, new[] { off, -600, 2800 } };
            pack.Features.Runs.Add(run);
            var signs = Make(pack, null);
            var at = signs.Signs.Single().Site;
            signs.StandAll(at.X, at.Y);
            Assert.That(signs.RoomAt(at.X, at.Y), Is.True);
        }

        /// <summary>Unity refuses every level when one is out of order, and then draws the farthest from right up close</summary>
        [Test]
        public void ItsFarVersionsTakeOverOneAfterTheOther([Values("size=1", "size=0.67", "size=0.3")] string size)
        {
            var signs = Make(Vail(), null, size);
            var sign = StandAtJunction(signs);
            var group = sign.Drawn.GetComponent<LODGroup>();
            var until = group.GetLODs().Select(l => l.screenRelativeTransitionHeight).ToList();
            for (int i = 0; i + 1 < until.Count; i++)
                Assert.That(until[i], Is.EqualTo(BuiltDetail.Share(i + 1, group.size) * QualitySettings.lodBias).Within(1e-4), $"level {i}");
            Assert.That(until[until.Count - 1], Is.Zero);
        }

        [Test]
        public void WithNoBlockEveryResortHasTheRulesSigns()
        {
            var pack = Vail();
            int all = TrailSignSites.Of(pack.Features).Count;
            Assert.That(Make(pack, null).Signs.Count, Is.EqualTo(all));
            Assert.That(Make(pack, null, null, "bigsky").Signs.Count, Is.EqualTo(all));
            Assert.That(Make(pack, null, "off").Signs, Is.Empty);
            Assert.That(Make(pack, null, "size=0.67").Signs[0].Kit.Wide, Is.LessThan(Make(pack, null).Signs[0].Kit.Wide));
        }

        /// <summary>Vail with one sign in its pack, where the rule has none: on Born Free, 40 m below the corner</summary>
        static PackReader WithItsOwn(out PackTrailSign sign)
        {
            var pack = Vail();
            var corner = TrailSignSites.Of(pack.Features).Single(s => s.Id == Junction);
            double heading = corner.Stations[0].Heading;
            sign = new PackTrailSign
            {
                Id = "split Left, Right", Reason = TrailSignReason.Split, X = corner.X + 40 * Math.Sin(heading),
                Y = corner.Y + 40 * Math.Cos(heading), Heading = 90,
            };
            sign.Panels.Add(new PackTrailPanel { Name = "Left", Kind = TrailPanelKind.Run, Difficulty = "easy", Leaves = 0 });
            sign.Panels.Add(new PackTrailPanel { Name = "Right", Kind = TrailPanelKind.Run, Difficulty = "expert", Leaves = 180 });
            pack.Features.TrailSigns = new TrailSignsBlock();
            pack.Features.TrailSigns.Signs.Add(sign);
            return pack;
        }

        [Test]
        public void APacksSignsAreDrawnAsTheyAre()
        {
            var pack = WithItsOwn(out var own);
            var signs = Make(pack, new ColliderFeed());
            var sign = signs.Signs.Single();
            Assert.That((sign.Site.Id, sign.Done, sign.Spot.Value.X, sign.Spot.Value.Y), Is.EqualTo((own.Id, true, own.X, own.Y)));
            Assert.That(sign.Site.Panels.Select(p => (p.Symbol, TrailSignSites.Arrow(p.Leaves, sign.Spot.Value.Heading))),
                Is.EqualTo(new[] { (TrailSymbol.Circle, 6), (TrailSymbol.Diamonds, 2) }));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (sign.Drawn == null && clock.Elapsed.TotalSeconds < 60) signs.Maintain(own.X, own.Y, own.X, own.Y);
            Assert.That(sign.Drawn, Is.Not.Null, "it stands");
            Assert.That(sign.Drawn.transform.localRotation.eulerAngles.y, Is.EqualTo(90).Within(0.01));
            signs.Maintain(own.X, own.Y, own.X, own.Y);
            Assert.That(sign.Solid);
            signs.Maintain(own.X + 9000, own.Y, own.X + 9000, own.Y);
            Assert.That(sign.Drawn == null && !sign.Solid, "far off it is freed");
            signs.StandAll(own.X, own.Y);
            Assert.That(sign.Drawn, Is.Not.Null, "and stands again");
        }

        [Test]
        public void APackAbroadIsDrawnInItsCountrysStyle()
        {
            var pack = WithItsOwn(out var own);
            var signs = new TrailSigns(pack.Features, "vail", new PackGround(pack), null, None, TrailSignSwitch.Parse(null, Assert.Fail),
                TrailGrading.Europe);
            _made.Add(signs.root);
            var home = Make(pack, null);
            foreach (var s in new[] { signs, home }) s.StandAll(own.X, own.Y);
            Color[] Print(TrailSigns s) => s.Signs.Single().Drawn.GetComponentsInChildren<MeshFilter>().First(m => m.name == "print")
                .sharedMesh.colors;
            Assert.That(Print(signs).Length, Is.LessThan(Print(home).Length), "no symbols nor their words");
        }

        [Test]
        public void APacksSignMarksItsParkAndDrawsNoMoreOften()
        {
            var plain = Make(WithItsOwn(out var own), null);
            var pack = WithItsOwn(out _);
            pack.Features.Runs.Add(new RunFeature { Name = "Left", PisteType = "snow_park" });
            var park = Make(pack, null);
            foreach (var s in new[] { plain, park }) s.StandAll(own.X, own.Y);
            MeshFilter[] Drawn(TrailSigns s) => s.Signs.Single().Drawn.GetComponentsInChildren<MeshFilter>();
            int Printed(TrailSigns s) => Drawn(s).First(m => m.name == "print").sharedMesh.vertexCount;
            Assert.That(Printed(park) - Printed(plain), Is.EqualTo(4 * (2 + "FreestyleTerrain".Length)), "a tile, the oval and its words");
            Assert.That(Drawn(park).Length, Is.EqualTo(Drawn(plain).Length));
            Assert.That(park.Signs.Single().Kit.Wide, Is.EqualTo(plain.Signs.Single().Kit.Wide));
        }

        [Test]
        public void TheRulesSignsKeepOutOfTheDrawnTrees()
        {
            var pack = Vail();
            var trees = SignTrees.Near(pack, ShippedContract.Value, TrailSignSites.Of(pack.Features));
            var signs = new TrailSigns(pack.Features, "vail", new PackGround(pack), null, None, TrailSignSwitch.Parse(null, Assert.Fail),
                TrailGrading.NorthAmerica, _ => trees);
            _made.Add(signs.root);
            var sign = StandAtJunction(signs);
            Assert.That(sign.Drawn, Is.Not.Null);
            foreach (var s in signs.Signs.Where(s => s.Spot != null))
                Assert.That(trees.InTheWay(s.Spot.Value.Across(-s.Kit.PostAside), s.Spot.Value.Across(s.Kit.PostAside),
                    s.Kit.Top, 0), Is.False, s.Site.Id);
        }

        [Test]
        public void ALampPoleSendsItsSignOn()
        {
            var pack = Vail();
            var was = StandAtJunction(Make(pack, null)).Spot.Value;
            pack.Features.Lights = new LightsBlock
            {
                Poles = { new LampPole { X = was.X, Y = was.Y, Height = 10, Aim = new[] { was.X + 10, was.Y - 12 } } },
            };
            var now = StandAtJunction(Make(pack, null));
            Assert.That(now.Drawn, Is.Not.Null, "it still stands");
            foreach (int side in new[] { -1, 1 })
            {
                var (x, y) = now.Spot.Value.Across(side * now.Kit.PostAside);
                Assert.That(Geom2D.Length(x - was.X, y - was.Y), Is.GreaterThan(2));
            }
        }

        [Test]
        public void ALiftsSignIsDrawnWithTheBowlItHasARowFor()
        {
            const string Bowl = "Test Bowl";
            var pack = Vail();
            // its own bowl, 60 m wide down a run that starts at a lift: whether a pack draws one as an outline changes with its build
            var panel = TrailSignSites.Of(pack.Features).First(s => s.Reason == TrailSignReason.LiftTop && s.Panels.Count <= 3)
                .Panels.First(p => p.Kind == TrailPanelKind.Run);
            var down = pack.Features.Runs.Where(r => r.Name == panel.Name && RunLines.Why(r) == null)
                .OrderByDescending(r => Math.Abs(r.Points[0][2] - r.Points[r.Points.Length - 1][2])).First().Points;
            double[] Beside(double[] at, double east) => new[] { at[0] + east, at[1], at[2] };
            pack.Features.Runs.Add(new RunFeature
            {
                Name = Bowl, Area = true, Difficulty = "expert",
                Points = down.Select(at => Beside(at, -30)).Concat(down.Reverse().Select(at => Beside(at, 30))).ToArray(),
            });
            var trees = SignTrees.Near(pack, ShippedContract.Value, TrailSignSites.Of(pack.Features));
            var signs = new TrailSigns(pack.Features, "vail", new PackGround(pack), null, None, TrailSignSwitch.Parse(null, Assert.Fail),
                TrailGrading.NorthAmerica, _ => trees, bowls: () => BowlWays.Of(pack));
            _made.Add(signs.root);
            var asked = signs.Signs.Where(s => s.Site.Bowls.Any(p => p.Name == Bowl)).ToList();
            foreach (var s in asked) signs.StandAll(s.Site.X, s.Site.Y);
            var named = asked.Where(s => s.Site.Panels.Any(p => p.Name == Bowl)).ToList();
            Assert.That(named, Is.Not.Empty);
            foreach (var s in named)
                Assert.That(s.Kit.Top, Is.EqualTo(TrailSignKit.TopOf(s.Site.Panels.Count)).Within(1e-9), s.Site.Id);
        }

        [Test]
        public void AnEmptyBlockMeansNone()
        {
            var pack = Vail();
            pack.Features.TrailSigns = new TrailSignsBlock();
            Assert.That(Make(pack, null).Signs, Is.Empty);
        }

        [Test]
        public void ABlockThatCannotBeUsedFallsBackToTheRuleWithOneWarning()
        {
            var pack = WithItsOwn(out _);
            pack.Features.TrailSigns.Problem = "are version 2, not 1";
            LogAssert.Expect(LogType.Warning, new Regex("vail pack's trail signs are version 2"));
            Assert.That(Make(pack, null).Signs.Count, Is.EqualTo(TrailSignSites.Of(pack.Features).Count));
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void PeopleKeepOffAPacksSigns()
        {
            var signs = Make(WithItsOwn(out var own), null);
            _ = signs.Signs; // planned
            Assert.That(signs.RoomAt(own.X, own.Y), Is.False);
            Assert.That(signs.RoomAt(own.X - 30, own.Y), Is.False, "in front of it");
            Assert.That(signs.RoomAt(own.X + 20, own.Y), Is.True, "behind it");
        }

        [Test]
        public void TheSwitchWorksOnAPacksSigns()
        {
            var pack = WithItsOwn(out _);
            Assert.That(Make(pack, null, "off").Signs, Is.Empty);
            Assert.That(Make(pack, null, "rule").Signs.Count, Is.EqualTo(TrailSignSites.Of(pack.Features).Count), "the pack's are passed over");
            Assert.That(Make(pack, null, "size=0.67").Signs.Single().Kit.Wide, Is.LessThan(Make(pack, null).Signs.Single().Kit.Wide));
        }
    }
}

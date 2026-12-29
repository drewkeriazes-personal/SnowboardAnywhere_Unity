using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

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
        public void ResortsLookedAtHaveThemAllAndAnotherNoneUntilAsked()
        {
            var pack = Vail();
            int all = TrailSignSites.Of(pack.Features).Count;
            Assert.That(Make(pack, null).Signs.Count, Is.EqualTo(all));
            Assert.That(Make(pack, null, "off").Signs, Is.Empty);
            Assert.That(Make(pack, null, null, "breckenridge").Signs.Count, Is.EqualTo(all));
            Assert.That(Make(pack, null, null, "bigsky").Signs, Is.Empty);
            Assert.That(Make(pack, null, "all", "bigsky").Signs.Count, Is.EqualTo(all));
            Assert.That(Make(pack, null, "size=0.67").Signs[0].Kit.Wide, Is.LessThan(Make(pack, null).Signs[0].Kit.Wide));
        }
    }
}

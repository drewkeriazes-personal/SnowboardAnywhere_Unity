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

        [Test]
        public void OnlyTheFinishedJunctionIsDrawnAndItsPostsAreSolidNearTheRider()
        {
            var pack = Vail();
            var feed = new ColliderFeed();
            var signs = Make(pack, feed);
            var sign = signs.Signs.Single();
            Assert.That(sign.Site.Id, Is.EqualTo(Junction));
            signs.Maintain(sign.Site.X, sign.Site.Y, sign.Site.X, sign.Site.Y);
            Assert.That(sign.Drawn, Is.Not.Null, "it stands");
            Assert.That(sign.Solid);
            double low = pack.TryHeight(sign.Spot.Value.X, sign.Spot.Value.Y, 0, out double h) ? h : double.NaN;
            Assert.That(sign.Drawn.transform.position.y, Is.EqualTo(low).Within(1), "on the snow");
            var prints = sign.Drawn.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "print").ToList();
            Assert.That(prints.Count, Is.EqualTo(3), "lettering on the near levels");
            Assert.That(prints[0].sharedMaterial.GetTexture("_Letters"), Is.Not.Null);
            Assert.That(prints[0].sharedMaterial.GetTexture("_Letters").mipmapCount, Is.GreaterThan(1));
            signs.Maintain(sign.Site.X, sign.Site.Y, sign.Site.X + 400, sign.Site.Y);
            Assert.That(sign.Solid, Is.False, "the rider is gone");
            signs.Maintain(sign.Site.X, sign.Site.Y, sign.Site.X, sign.Site.Y);
            signs.Visible = false;
            Assert.That(sign.Solid, Is.False, "hidden, it lets the board through");
        }

        /// <summary>Unity refuses every level when one is out of order, and then draws the farthest from right up close</summary>
        [Test]
        public void ItsFarVersionsTakeOverOneAfterTheOther([Values("size=1", "size=0.67", "size=0.3")] string size)
        {
            var signs = Make(Vail(), null, size);
            var sign = signs.Signs.Single();
            signs.Maintain(sign.Site.X, sign.Site.Y, sign.Site.X, sign.Site.Y);
            var group = sign.Drawn.GetComponent<LODGroup>();
            var until = group.GetLODs().Select(l => l.screenRelativeTransitionHeight).ToList();
            for (int i = 0; i + 1 < until.Count; i++)
                Assert.That(until[i], Is.EqualTo(BuiltDetail.Share(i + 1, group.size) * QualitySettings.lodBias).Within(1e-4), $"level {i}");
            Assert.That(until[until.Count - 1], Is.Zero);
        }

        [Test]
        public void TheSwitchDrawsAllOrNoneAndAResortWithNonePutsNothingUp()
        {
            var pack = Vail();
            Assert.That(Make(pack, null, "off").Signs, Is.Empty);
            Assert.That(Make(pack, null, "all").Signs.Count, Is.EqualTo(TrailSignSites.Of(pack.Features).Count));
            Assert.That(Make(pack, null, null, "breckenridge").Signs, Is.Empty);
            var small = Make(pack, null, "size=0.67").Signs.Single();
            Assert.That(small.Kit.Wide, Is.LessThan(Make(pack, null).Signs.Single().Kit.Wide));
        }
    }
}

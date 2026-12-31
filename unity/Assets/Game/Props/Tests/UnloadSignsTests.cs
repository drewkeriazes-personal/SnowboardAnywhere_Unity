using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>the unload signs as objects: when they stand, that they follow their lift and the snow, and what is solid</summary>
    public sealed class UnloadSignsTests
    {
        /// <summary>a snowfield as steep as the lift, which can be missing, move or get finer</summary>
        sealed class Snow : IPropGround
        {
            public double Up, Res = 4;
            public bool Loaded = true;
            public double Height(double x, double y) => Loaded ? 2000 + 0.3 * y + Up : double.NaN;
            public bool OnMap(double x, double y) => true;
            public double FinestRes(double x, double y) => Res;
            public bool HasMask => false;
            public bool MaskHas(double x, double y) => false;
            public double[] MaskSample(double x, double y, double[] o) => o;
        }

        readonly List<GameObject> _made = new List<GameObject>();
        Snow _snow;
        ColliderFeed _feed;

        [SetUp]
        public void Fresh() => (_snow, _feed) = (new Snow(), new ColliderFeed());

        [TearDown]
        public void Clean() { foreach (var go in _made) UnityEngine.Object.DestroyImmediate(go); _made.Clear(); }

        /// <summary>a chairlift 900 m north, its last tower this far before its end: near enough to carry a sign, or not</summary>
        static LiftFeature Chair(double tower)
        {
            double[] At(double y, params double[] more) => new[] { 0, y, 2000 + 0.3 * y }.Concat(more).ToArray();
            return new LiftFeature
            {
                Name = "a chair", Type = "chair_lift", Capacity = 2400, Stations = new[] { At(0), At(900) },
                Towers = new[] { At(200, 11), At(900 - tower, 11) },
            };
        }

        static LiftRuntime Built(LiftFeature f, LiftRuntime into = null) =>
            LiftRuntime.Build(f, (x, y) => double.NaN, ShippedContract.Value.LiftTowers, into);

        UnloadSigns Make(LiftRuntime lift, Func<int, bool> shown = null)
        {
            var signs = new UnloadSigns(new[] { lift }, shown, _snow, _feed, TrailGrading.NorthAmerica);
            _made.Add(signs.Root);
            return signs;
        }

        static List<GameObject> Drawn(UnloadSigns signs) => signs.Tops[0].Signs.Where(s => s.Drawn != null).Select(s => s.Drawn).ToList();

        [Test]
        public void TheyWaitForTheirLiftAndForTheSnow()
        {
            bool shown = false;
            var signs = Make(Built(Chair(120)), _ => shown);
            signs.Maintain(0, 900, 0, 900);
            Assert.That(signs.Root.transform.childCount, Is.Zero, "the lift is not drawn yet");
            (shown, _snow.Loaded) = (true, false);
            signs.Maintain(0, 900, 0, 900);
            Assert.That(signs.Root.transform.childCount, Is.Zero, "no snow to stand on");
            _snow.Loaded = true;
            signs.Maintain(0, 900, 0, 900);
            Assert.That(Drawn(signs).Count, Is.EqualTo(2));
            signs.Maintain(0, 9000, 0, 9000);
            Assert.That(signs.Root.transform.childCount, Is.Zero, "far ones are freed");
            Assert.That(_feed.Posts, Is.Empty);
        }

        [Test]
        public void TheyFaceTheRidersComingUpAndCanBeRead()
        {
            var signs = Make(Built(Chair(40)));
            signs.StandAll(0, 900);
            foreach (var go in Drawn(signs))
            {
                Assert.That(Vector3.Dot(go.transform.forward, Vector3.forward), Is.EqualTo(1).Within(1e-4), "they look back down the line");
                var prints = go.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "print").ToList();
                Assert.That(prints.Count, Is.EqualTo(2), "lettering on the near levels");
                Assert.That(prints[0].sharedMaterial.GetTexture("_Letters"), Is.Not.Null);
            }
        }

        [Test]
        public void ARebuiltLiftGetsItsSignsPlacedAgain()
        {
            var lift = Built(Chair(40));
            var signs = Make(lift);
            signs.Maintain(0, 900, 0, 900);
            var tower = signs.Tops[0].Signs[0];
            Assert.That(tower.Spot.Mount, Is.EqualTo(UnloadSignMount.Tower));
            Built(Chair(50), lift);
            signs.Maintain(0, 900, 0, 900);
            Assert.That(tower.Drawn == null, "the old one is gone");
            Assert.That(signs.Tops[0].Signs[0].Spot.Y, Is.EqualTo(850).Within(0.01));
            Assert.That(signs.Root.transform.childCount, Is.EqualTo(2), "in the same frame");
        }

        [Test]
        public void FinerSnowMovesAFootAndAMastKeepsItsSignsAtTheCable()
        {
            var signs = Make(Built(Chair(120)));
            signs.Maintain(0, 900, 0, 900);
            var (mast, post) = (signs.Tops[0].Signs[0], signs.Tops[0].Signs[1]);
            float up = mast.Drawn.transform.position.y, foot = post.Drawn.transform.position.y;
            (_snow.Up, _snow.Res) = (-0.6, 1);
            signs.Maintain(0, 900, 0, 900);
            Assert.That(post.Drawn.transform.position.y, Is.EqualTo(foot - 0.6f).Within(1e-3));
            Assert.That(mast.Drawn.transform.position.y, Is.EqualTo(up).Within(1e-3));
            _snow.Up = 5;
            signs.Maintain(0, 900, 0, 900);
            Assert.That(post.Drawn.transform.position.y, Is.EqualTo(foot - 0.6f).Within(1e-3), "the finest there is stays");
        }

        [Test]
        public void OnlyWhatStandsInTheSnowIsSolidAndOnlyNearTheRider()
        {
            var signs = Make(Built(Chair(40)));
            for (int i = 0; i < 2; i++) signs.Maintain(0, 900, 0, 900);
            Assert.That(signs.Tops[0].Signs.Select(s => s.Solid), Is.EqualTo(new[] { false, true }), "the tower is solid already");
            Assert.That(_feed.Posts.Count(), Is.EqualTo(1));
            signs.Maintain(0, 900, 0, 500);
            Assert.That(_feed.Posts, Is.Empty);
        }

        /// <summary>Unity refuses every level when one is out of order, and then draws the farthest from right up close</summary>
        [Test]
        public void TheirFarVersionsTakeOverOneAfterTheOther([Values(40, 120)] double tower)
        {
            var signs = Make(Built(Chair(tower)));
            signs.StandAll(0, 900);
            foreach (var go in Drawn(signs))
            {
                var group = go.GetComponent<LODGroup>();
                var until = group.GetLODs().Select(l => l.screenRelativeTransitionHeight).ToList();
                // the sign's own size: the group's counts the empty margin round its letters, which stands out past the board
                var box = group.GetLODs()[0].renderers[0].GetComponent<MeshFilter>().sharedMesh.bounds.size;
                float size = Mathf.Max(box.x, box.y, box.z);
                for (int i = 0; i + 1 < until.Count; i++)
                    Assert.That(until[i], Is.EqualTo(BuiltDetail.Share(i + 1, size) * QualitySettings.lodBias).Within(1e-4), $"level {i}");
            }
        }
    }
}

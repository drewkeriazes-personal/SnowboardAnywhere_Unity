using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>the patrol signs as objects: when they stand, follow the snow and go, and who keeps clear of them</summary>
    public sealed class PatrolSignsTests
    {
        /// <summary>level snow which can be missing, move or get finer</summary>
        sealed class Snow : IPropGround
        {
            public double Up = 2000, Res = 4;
            public double Height(double x, double y) => Up;
            public bool OnMap(double x, double y) => true;
            public double FinestRes(double x, double y) => Res;
            public bool HasMask => false;
            public bool MaskHas(double x, double y) => false;
            public double[] MaskSample(double x, double y, double[] o) => o;
        }

        readonly List<GameObject> _made = new List<GameObject>();
        Snow _snow;
        SignFont _font;
        bool? _room;

        [SetUp]
        public void Fresh() =>
            (_snow, _room, _font) = (new Snow(), true, SignFont.Parse(Resources.Load<TextAsset>("SignFont").text));

        [TearDown]
        public void Clean() { foreach (var go in _made) UnityEngine.Object.DestroyImmediate(go); _made.Clear(); }

        /// <summary>one sign at (0, 100) read from the south, its plan made</summary>
        PatrolSigns Make(Func<IReadOnlyList<PatrolSign>> plan = null)
        {
            var words = new PatrolWords { Key = "high fives", Text = "HIGH FIVES ARE FREE" };
            var disc = new PatrolDisc(1, false);
            var one = new PatrolSign
            {
                Id = "one", Spot = new TrailSignSpot(0, 100, 0), Words = words, Seed = 1, Disc = disc,
                Strokes = PatrolFace.Write(words, disc, 1),
            };
            var signs = new PatrolSigns(plan ?? (() => new[] { one }), _snow, _font, (x, y) => _room);
            _made.Add(signs.Root);
            return signs;
        }

        [Test]
        public void TheyWaitForTheSnowAndTheTrailSignsAndGoWhenFar()
        {
            var signs = Make();
            Assert.That(signs.Signs.Count, Is.EqualTo(1));
            _snow.Up = double.NaN;
            signs.Maintain(0, 0);
            Assert.That(signs.Root.transform.childCount, Is.Zero, "no snow");
            (_snow.Up, _room) = (2000, null);
            signs.Maintain(0, 0);
            Assert.That(signs.Root.transform.childCount, Is.Zero, "the trail signs have no places yet");
            _room = true;
            Stand(signs);
            var mesh = signs.Signs[0].Drawn.GetComponentInChildren<MeshFilter>().sharedMesh;
            signs.Maintain(0, 5000);
            Assert.That(signs.Root.transform.childCount, Is.Zero, "far ones are freed");
            Assert.That(mesh == null, "and their meshes");
            Stand(signs); // made again
        }

        /// <summary>frames near it until its meshes are made on the worker</summary>
        static void Stand(PatrolSigns signs)
        {
            for (int i = 0; i < 1000 && signs.Root.transform.childCount == 0; i++) { signs.Maintain(0, 0); Thread.Sleep(5); }
            Assert.That(signs.Root.transform.childCount, Is.EqualTo(1));
        }

        [Test]
        public void NothingIsPlannedUntilTheResortHasLoaded()
        {
            int plans = 0;
            using var planned = new ManualResetEventSlim();
            var signs = Make(() => { Interlocked.Increment(ref plans); planned.Set(); return Array.Empty<PatrolSign>(); });
            signs.Maintain(0, 0);
            Assert.That(signs.RoomAt(0, 100), Is.Null, "not known yet");
            Assert.That(planned.Wait(300), Is.False);
            signs.StartPlan();
            signs.StartPlan();
            Assert.That(signs.Signs, Is.Empty);
            Assert.That(plans, Is.EqualTo(1));
            Assert.That(signs.RoomAt(0, 100), Is.True);
        }

        [Test]
        public void ATrailSignThatGotThePlaceFirstKeepsIt()
        {
            var signs = Make();
            _room = false;
            signs.StandAll(0, 0);
            _room = true;
            signs.StandAll(0, 0);
            Assert.That(signs.Root.transform.childCount, Is.Zero);
            Assert.That(signs.RoomAt(0, 100), Is.True, "nobody keeps clear of a sign that is not there");
        }

        [Test]
        public void ItsFootFollowsFinerGroundUntilTheFinest()
        {
            var signs = Make();
            signs.StandAll(0, 0);
            var stands = signs.Signs[0].Drawn.transform;
            Assert.That(stands.localPosition.y, Is.EqualTo(2000).Within(1e-3));
            (_snow.Up, _snow.Res) = (2001, 1);
            signs.StandAll(0, 0);
            Assert.That(stands.localPosition.y, Is.EqualTo(2001).Within(1e-3));
        }

        [Test]
        public void ItCanBeReadFromTheLift()
        {
            var signs = Make();
            signs.StandAll(0, 0);
            var prints = signs.Signs[0].Drawn.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "print").ToList();
            Assert.That(prints.Count, Is.EqualTo(2), "lettering on the near levels");
            Assert.That(prints[0].sharedMaterial.GetTexture("_Letters"), Is.Not.Null);
            Assert.That(Vector3.Dot(signs.Signs[0].Drawn.transform.forward, Vector3.forward), Is.EqualTo(1).Within(1e-4));
        }

        [Test]
        public void StandingPeopleKeepOffItAndTheSnowItIsReadOver()
        {
            var signs = Make();
            Assert.That(signs.Signs.Count, Is.EqualTo(1));
            Assert.That(signs.RoomAt(0, 100), Is.False);
            Assert.That(signs.RoomAt(1, 90), Is.False, "in front of it");
            Assert.That(signs.RoomAt(0, 106), Is.True, "behind it");
        }

        [Test]
        public void APlanThatFailsIsReportedOnceAndTheRideGoesOn()
        {
            var signs = Make(() => throw new InvalidOperationException("broken pack"));
            Assert.That(() => signs.Signs, Throws.InvalidOperationException);
            Assert.That(() => signs.Maintain(0, 0), Throws.Nothing);
            Assert.That(signs.RoomAt(0, 100), Is.True);
        }
    }
}

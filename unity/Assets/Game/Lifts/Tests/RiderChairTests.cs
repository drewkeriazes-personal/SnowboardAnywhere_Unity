using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lifts.Tests
{
    /// <summary>
    /// The rider's own chair (TS world/RiderChair.ts) on synth's Synth Express: the seat top under the rider origin and
    /// the chair facing up the line on the cable; in the loading dip the hanger reaching from the grip to the cable; a
    /// gondola's cabin with its bench under the rider, its glass and the board in the rack; nothing for no lift; the swing
    /// taking the drawn rider with it about the grip. Then the line's carriers each facing their rope's travel, and `hide`
    /// taking out only the carrier at the rider. Needs packs/synth (SBA_PACKS).
    /// </summary>
    public sealed class RiderChairTests
    {
        LiftNetwork _lifts;
        LiftRuntime _express;
        RiderChair _chair;
        GameObject _root;

        [SetUp]
        public void Open()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no pack at {dir}");
            _lifts = new LiftNetwork(new PackStream(PackReader.Load(dir)));
            _express = _lifts.All.Single(l => l.feature.Name == "Synth Express");
            _root = new GameObject("chair check");
            _chair = new RiderChair(_root.transform, _lifts.Material, _lifts.Material);
        }

        [TearDown]
        public void Close()
        {
            _chair?.Dispose();
            if (_root != null) Object.DestroyImmediate(_root);
            _lifts?.Dispose();
        }

        double Heading => Math.Atan2(_express.top[0] - _express.bottom[0], _express.top[1] - _express.bottom[1]);

        /// <summary>the rider seated `up` m up the line (pack x, y, z) and the cable over them, as LiftRide.place puts them</summary>
        (double x, double y, double z, double cable) Seat(double up)
        {
            var s = _express.SeatAt(up, new double[3]);
            return (s[0], s[1], s[2], s[2] + _express.riderDrop);
        }

        [Test]
        public void OnTheCableTheSeatIsUnderTheRiderFacingUpTheLine()
        {
            var (x, y, z, cable) = Seat(100);
            _chair.Update(_express, x, y, z, Heading, cable, 0);
            Assert.True(_chair.Shown);
            Assert.False(_chair.HangerShown, "on the cable the chair's own hanger reaches it");
            var rider = WorldFrame.ToUnity(x, y, z);
            var seatTop = _chair.Root.TransformPoint(0, -(float)LiftRuntime.SEAT_DROP + 0.04f, 0);
            Assert.That(seatTop.y - rider.y, Is.EqualTo((float)LiftRuntime.SEAT_TOP).Within(0.02f), "the seat top under the backside");
            Assert.That(new Vector2(seatTop.x - rider.x, seatTop.z - rider.z).magnitude, Is.LessThan(0.1f), "under the rider");
            var up = new Vector3((float)Math.Sin(Heading), 0, (float)Math.Cos(Heading));
            Assert.That(Vector3.Dot(_chair.Root.rotation * Vector3.back, up), Is.GreaterThan(0.99f), "the seat faces up the line");
        }

        [Test]
        public void InTheDipTheHangerReachesTheCable()
        {
            var (x, y, _, cable) = Seat(0);
            double ground = cable - 9; // lowered toward the snow, the cable high over them
            _chair.Update(_express, x, y, ground, Heading, cable, 0);
            Assert.True(_chair.HangerShown, "a hanger up to the cable");
            Assert.That(_chair.HangerTop.y, Is.EqualTo(WorldFrame.ToUnity(x, y, cable).y).Within(0.02f), "its top on the cable");
        }

        [Test]
        public void AGondolaPutsTheBenchUnderTheRiderAndTheBoardInTheRack()
        {
            _express.kind = LiftKind.gondola;
            var (x, y, z, _) = Seat(100);
            _chair.Update(_express, x, y, z, Heading, z + LiftRuntime.GONDOLA_RIDER_DROP, 0);
            var cabin = _chair.Root.Find("rider cabin");
            Assert.NotNull(cabin, "the cabin built to be seen from inside");
            Assert.NotNull(cabin.Find("cabin glass"));
            Assert.NotNull(cabin.Find("racked board"));
            Assert.Null(_chair.Root.Find("chair"), "no chair left from before");
            Assert.False(_chair.HangerShown, "the cabin's grip on the cable");
            var bench = _chair.Root.TransformPoint(0, (float)(LiftRuntime.CABIN_FLOOR_Y + LiftRuntime.CABIN_BENCH_H), 0);
            float sit = bench.y - WorldFrame.ToUnity(x, y, z).y;
            Assert.That(sit, Is.EqualTo((float)LiftRuntime.SEAT_TOP).Within(0.02f), "the bench top under the backside");
            var behind = cabin.localPosition.z; // Unity -z is ahead
            Assert.That(behind, Is.LessThan(-0.5f), "the cabin's middle ahead of the rider: they sit on the back bench");
        }

        [Test]
        public void NoLiftOrASurfaceLiftShowsNothing()
        {
            var (x, y, z, cable) = Seat(100);
            _chair.Update(_express, x, y, z, Heading, cable, 0);
            _chair.Update(null, x, y, z, Heading, cable, 0);
            Assert.False(_chair.Shown, "off the lift");
            _express.kind = LiftKind.surface;
            _chair.Update(_express, x, y, z, Heading, cable, 0);
            Assert.False(_chair.Shown, "a surface lift keeps the rider on the snow");
        }

        [Test]
        public void TheSwingTakesTheRiderAboutTheGrip()
        {
            var (x, y, z, cable) = Seat(100);
            _chair.Update(_express, x, y, z, Heading, cable, 1.7);
            var rider = new GameObject("rider").transform;
            rider.SetParent(_root.transform, false);
            var at = WorldFrame.ToUnity(x, y, z);
            rider.position = at;
            _chair.SwayRider(rider);
            float moved = Vector3.Distance(at, rider.position);
            Assert.That(moved, Is.GreaterThan(0.005f).And.LessThan(0.08f), "a few cm at the seat");
            float grip = Vector3.Distance(_chair.Root.position, at), swung = Vector3.Distance(_chair.Root.position, rider.position);
            Assert.That(swung, Is.EqualTo(grip).Within(1e-4f), "about the grip");
        }

        Transform[] Carriers() => _lifts.Root.transform.Find("lift Synth Express").Find("carriers").Cast<Transform>().ToArray();

        [Test]
        public void TheLinesCarriersFaceTheirTravel()
        {
            _lifts.Update(37);
            var tr = Carriers();
            var tmp = new double[3];
            double a = Math.Atan2(_express.feature.Stations.Last()[0] - _express.feature.Stations[0][0],
                _express.feature.Stations.Last()[1] - _express.feature.Stations[0][1]);
            var ab = new Vector3((float)Math.Sin(a), 0, (float)Math.Cos(a));
            int each = 0;
            for (int k = 0; k < tr.Length; k++)
            {
                int side = _express.CarrierAt(k, 37, tmp);
                Assert.That(Vector3.Dot(tr[k].rotation * Vector3.back, side * ab), Is.GreaterThan(0.99f), $"carrier {k} on rope {side}");
                each |= side > 0 ? 1 : 2;
            }
            Assert.AreEqual(3, each, "carriers on both ropes");
        }

        [Test]
        public void HideTakesOutTheCarrierAtTheRider()
        {
            var (x, y, z, _) = Seat(100);
            _express.KeepStep(0, 100);
            _lifts.Update(0, WorldFrame.ToUnity(x, y, z), _express, 100);
            var hidden = Carriers().Where(t => !t.gameObject.activeSelf).ToArray();
            Assert.AreEqual(1, hidden.Length, "one carrier hidden");
            var at = WorldFrame.ToUnity(x, y, z);
            float off = new Vector2(hidden[0].position.x - at.x, hidden[0].position.z - at.z).magnitude;
            Assert.That(off, Is.LessThan(1), "the one at the rider");
        }
    }
}

using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props.Tests
{
    /// <summary>the lamp poles: they stand on the snow, are solid by the rider, and light it only at night</summary>
    public sealed class ParkLampsTests
    {
        sealed class Slope : IPropGround
        {
            public double Lift;
            public double Res = 8;
            public double Height(double x, double y) => 100 + 0.2 * y + Lift;
            public bool OnMap(double x, double y) => true;
            public double FinestRes(double x, double y) => Res;
            public bool HasMask => false;
            public bool MaskHas(double x, double y) => false;
            public double[] MaskSample(double x, double y, double[] o) => o;
        }

        ParkLamps _lamps;

        static LightsBlock Lit(int poles)
        {
            var l = new LightsBlock();
            for (int i = 0; i < poles; i++)
                l.Poles.Add(new LampPole { X = i % 2 * 40, Y = -35 * i, Height = 10, Aim = new double[] { 20, -35 * i - 12 } });
            return l;
        }

        static float OnGlobal => Shader.GetGlobalFloat("_SA_LampOn");

        [TearDown]
        public void Clean()
        {
            if (_lamps != null) Object.DestroyImmediate(_lamps.root);
            _lamps = new ParkLamps(null, new Slope(), null); // the next test's shaders read no lamps
            Object.DestroyImmediate(_lamps.root);
            _lamps = null;
        }

        [Test]
        public void AResortWithNoLitRunDrawsNothingAndStaysDark()
        {
            _lamps = new ParkLamps(null, new Slope(), null);
            _lamps.SetSun(-30);
            _lamps.Maintain(0, 0, 0, 0);
            Assert.AreEqual(0, _lamps.Count);
            Assert.AreEqual(0, _lamps.root.GetComponentsInChildren<Renderer>().Length);
            Assert.AreEqual(0, OnGlobal);
        }

        [Test]
        public void TheyComeOnAsItGetsDarkAndGoOffInTheMorning()
        {
            _lamps = new ParkLamps(Lit(3), new Slope(), null);
            _lamps.SetSun(20);
            Assert.AreEqual(0f, OnGlobal);
            _lamps.SetSun(-18);
            Assert.AreEqual(1f, OnGlobal);
            Assert.IsNotNull(Shader.GetGlobalTexture("_SA_LampMap"));
            _lamps.SetSun(20);
            Assert.AreEqual(0, OnGlobal);
        }

        [Test]
        public void PolesStandOnTheSnowAndFollowFinerGround()
        {
            var ground = new Slope();
            _lamps = new ParkLamps(Lit(1), ground, null);
            Bounds Steel() => _lamps.root.transform.GetChild(0).GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.AreEqual(98.5f, Steel().min.y, 0.05f, "sunk into the snow");
            Assert.AreEqual(110f, Steel().max.y, 0.5f);
            ground.Lift = 3; ground.Res = 1;
            _lamps.Maintain(0, 0, 0, 0);
            Assert.AreEqual(101.5f, Steel().min.y, 0.05f, "up with the ground");
        }

        [Test]
        public void SolidNearTheRiderOnly()
        {
            var feed = new ColliderFeed();
            _lamps = new ParkLamps(Lit(20), new Slope(), feed);
            _lamps.Maintain(0, 0, 0, 0);
            Assert.AreEqual(6, feed.Collider.cylinderCount, "35 m apart, within 200 m");
        }
    }
}

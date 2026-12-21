using System;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary><see cref="ChaseStill"/>: the chase camera's frame of a rider arriving at a spot, as a still's eye pose</summary>
    public sealed class ChaseStillTests
    {
        /// <summary>a 15 degree plane falling north, with no ground south of <see cref="Edge"/> when it is set</summary>
        sealed class Slope : IGround
        {
            readonly PlaneGround plane = new PlaneGround(15);
            public double Edge = double.NegativeInfinity;

            public double groundHeight(double x, double y, double z = double.NaN) => y < Edge ? double.NaN : plane.groundHeight(x, y);
            public double[] groundNormal(double x, double y, double[] o = null, double z = double.NaN) => plane.groundNormal(x, y, o);
            public double mogulAmp(double x, double y, bool render, double[] line) => 0;
            public double wornAt(double x, double y) => 0;
            public double[] maskSample(double x, double y, double[] o) => null;
            public double[] exposureAt(double x, double y, double[] o) => o;
            public int coarseFallbacks => 0;
            public bool physicsSampling { get; set; }
        }

        static EyePose View(double h) => new EyePose { id = "v", x = 0, y = 100, h = h, fov = 68, chase = 8, weather = "clear" };

        [Test]
        public void TheCameraSitsBehindAndOverTheRiderLookingDownTheLine()
        {
            var ground = new Slope();
            var eye = ChaseStill.Eye(ground, View(0));
            TestContext.WriteLine($"chase still on a 15 degree slope: {eye}");
            double behind = 100 - eye.y;
            Assert.That(behind, Is.InRange(3.0, 8.0), "the chase framing's few metres behind, along the heading");
            Assert.That(eye.x, Is.EqualTo(0).Within(1e-3), "straight behind");
            Assert.That(Math.Min(eye.h, 360 - eye.h), Is.LessThan(0.01), "looking north, the rider's heading");
            Assert.That(eye.pitch, Is.InRange(-40.0, -5.0), "looking down at the snow ahead of the rider");
            Assert.That(eye.eye, Is.GreaterThanOrEqualTo(3.6 - 1e-3), "kept the Chase framing's clearance over the snow");
            Assert.That(eye.fov, Is.EqualTo(68).Within(0.01));
            Assert.That((eye.id, eye.weather, eye.chase), Is.EqualTo(("v", "clear", (double?)null)),
                "an eye pose that keeps the view's names");
        }

        [Test]
        public void TheHeadingTurnsTheFrame()
        {
            var eye = ChaseStill.Eye(new Slope(), View(90));
            Assert.That(eye.x, Is.LessThan(-3), "west of a rider riding east");
            Assert.That(eye.h, Is.EqualTo(90).Within(0.01));
        }

        [Test]
        public void NoGroundOnTheWayInThrows()
        {
            var ground = new Slope { Edge = 95 }; // the run-in starts 24 m south of the spot
            var e = Assert.Throws<InvalidOperationException>(() => ChaseStill.Eye(ground, View(0)));
            StringAssert.Contains("no ground", e.Message);
        }

        [Test]
        public void AnEyeViewIsNotAChaseView() =>
            Assert.Throws<ArgumentException>(() => ChaseStill.Eye(new Slope(), new EyePose { id = "eye", fov = 68 }));

        [Test]
        public void ASpotsChaseViewNamesTheRiderAndItsSpeed()
        {
            string file = Path.Combine(Path.GetTempPath(), $"chase-spot-{Guid.NewGuid():N}.json");
            File.WriteAllText(file, "{\"weather\":\"clear\",\"views\":["
                + "{\"id\":\"a\",\"fov\":68,\"chase\":{\"x\":-682.3,\"y\":488.3,\"h\":133}},"
                + "{\"id\":\"b\",\"chase\":{\"x\":1,\"y\":2,\"h\":3,\"speed\":12}},"
                + "{\"id\":\"c\",\"x\":5,\"y\":6,\"h\":7}]}");
            try
            {
                var v = EyePose.FromSpot(file);
                Assert.That((v[0].x, v[0].y, v[0].h, v[0].fov, v[0].chase), Is.EqualTo((-682.3, 488.3, 133.0, 68.0, (double?)8)));
                Assert.That(v[1].chase, Is.EqualTo(12));
                Assert.That(v[2].chase, Is.Null, "an eye view");
            }
            finally { File.Delete(file); }
        }
    }
}

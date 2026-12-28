using NUnit.Framework;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.Vfx;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// The spray's sun: the share the snow under the rider is drawn with where the mountains' shade is, and a look toward the
    /// sun over the loaded ground where it is not (Low, before the first map, a pack without far ground).
    /// </summary>
    public class ParticleLightTests
    {
        const double Sun = 10;

        static SkyLight Sky()
        {
            var light = new SkyLight(2500, 3000);
            light.Set(180, Sun, Sun);
            return light;
        }

        static double Flat(double x, double y) => 0;
        /// <summary>a 300 m wall 500 m to the south, toward the sun</summary>
        static double Wall(double x, double y) => y < -500 ? 300 : 0;

        [Test]
        public void WithoutAMapItLooksForARidgeItself()
        {
            var spray = new ParticleLight();
            spray.Update(0, Sky(), Wall, 0, 0, 0);
            Assert.That(spray.Sunlit, Is.Zero, "behind the wall");
            spray.Update(0, Sky(), Flat, 0, 0, 0);
            Assert.That(spray.Sunlit, Is.EqualTo(1), "on the flat");
        }

        [Test]
        public void TheMapsAnswerIsTheSnowsOwn([Values(0, 0.4, 1)] double sun)
        {
            var spray = new ParticleLight();
            spray.Update(0, Sky(), Wall, 0, 0, 0, sun);
            Assert.That(spray.Sunlit, Is.EqualTo(sun), "whatever the ground near him says");
        }

        [Test]
        public void ACloudTakesItsShareWithOrWithoutTheMap()
        {
            var spray = new ParticleLight();
            spray.Update(0, Sky(), Flat, 0, 0, 0, cloudSun: 0.4);
            Assert.That(spray.Sunlit, Is.EqualTo(0.4), "no map, in the open");
            spray.Update(0, Sky(), Flat, 0, 0, 0, 0.5, 0.4);
            Assert.That(spray.Sunlit, Is.EqualTo(0.2), "at a ridge's edge");
            spray.Update(0, Sky(), Wall, 0, 0, 0, cloudSun: 0.4);
            Assert.That(spray.Sunlit, Is.Zero, "behind the wall");
        }

        [Test]
        public void AMapThatArrivesMidRideEasesIn()
        {
            var spray = new ParticleLight();
            spray.Update(0, Sky(), Flat, 0, 0, 0);
            double last = 1;
            for (int frame = 0; frame < 20; frame++)
            {
                spray.Update(1 / 60.0, Sky(), Flat, 0, 0, 0, 0);
                Assert.That(spray.Sunlit, Is.LessThan(last).And.GreaterThan(last - 0.06), $"frame {frame}");
                last = spray.Sunlit;
            }
            Assert.That(last, Is.LessThan(0.45), "most of the way in a third of a second");
        }
    }
}

using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>How strong the mountains' shade is in each weather: whole where there is a sun to stand in, none under cloud.</summary>
    public class MountainShadeStrengthTests
    {
        static double At(Cover cover, double sun)
        {
            var light = new SkyLight(2500, 3000);
            Weather.Set(light, cover, false);
            light.Set(200, sun, sun);
            return Weather.MountainShade(light, cover);
        }

        [TestCase(Cover.Overcast)]
        [TestCase(Cover.Flurries)]
        [TestCase(Cover.Storm)]
        public void NoneUnderCloud(Cover cover) => Assert.That(At(cover, 15), Is.Zero);

        [TestCase(Cover.Off)]
        [TestCase(Cover.Cirrus)]
        [TestCase(Cover.Few)]
        [TestCase(Cover.Scattered)]
        [TestCase(Cover.Broken)]
        public void WholeInTheSunAndUnderTheMoon(Cover cover)
        {
            Assert.That(At(cover, 15), Is.EqualTo(1));
            Assert.That(At(cover, -30), Is.EqualTo(1), "the moon's");
        }
    }
}

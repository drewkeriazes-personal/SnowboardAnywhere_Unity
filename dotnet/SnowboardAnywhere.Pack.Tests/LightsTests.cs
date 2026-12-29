using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>features.json `lights` (MapPacker's docs/pack-format.md)</summary>
    public sealed class LightsTests
    {
        [Test]
        public void AbsentReadsNull() => Assert.IsNull(Features.Parse("{\"runs\": []}").Lights);

        [Test]
        public void ReadsTheLitRunsAndTheirPoles()
        {
            var l = Features.Parse("{\"runs\": [], \"lights\": {\"sources\": [\"a page\"], \"until\": \"19:00\", \"runs\": [889064121],"
                + " \"poles\": [{\"x\": 12.5, \"y\": -40, \"height\": 10, \"aim\": [20, -52], \"found\": \"estimated\"}]}}").Lights;
            Assert.AreEqual(new[] { 889064121L }, l.Runs);
            Assert.AreEqual(1, l.Poles.Count);
            var p = l.Poles[0];
            Assert.AreEqual((12.5, -40.0, 10.0), (p.X, p.Y, p.Height));
            Assert.AreEqual(new[] { 20.0, -52 }, p.Aim);
        }
    }
}

using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Lens.Tests
{
    /// <summary>
    /// U-58: the C# lens model against TS world/Lens.ts (fixtures/lens/lens.json, printed in Node by tools/lens/lens_vectors.mjs):
    /// the uniforms for every lens and strength, the blur levels, and the lens Auto and the setting pick. The shader's maths on
    /// the same fixture's pixels is checked on the GPU by the Editor tool LensCheck.Pixels.
    /// </summary>
    public class LensVectorTests
    {
        static JsonElement Fixture()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "lens", "lens.json");
                if (File.Exists(p)) return JsonDocument.Parse(File.ReadAllText(p)).RootElement;
            }
            throw new DirectoryNotFoundException("no fixtures/lens above the test directory");
        }

        static double[] Arr(JsonElement e) => e.EnumerateArray().Select(x => x.GetDouble()).ToArray();

        [Test]
        public void UniformsMatchTs()
        {
            var rows = Fixture().GetProperty("uniforms").EnumerateArray().ToList();
            Assert.That(rows.Count, Is.EqualTo(Lenses.Specs.Count * 3));
            foreach (var r in rows)
            {
                string id = r.GetProperty("lens").GetString();
                double k = r.GetProperty("strength").GetDouble();
                var u = Lenses.Uniforms(id, k);
                string at = $"{id} at {k}";
                Assert.That(Lenses.Active(id, k), Is.EqualTo(r.GetProperty("active").GetBoolean()), at);
                Assert.That(u.Tint, Is.EqualTo(Arr(r.GetProperty("tint"))).Within(1e-12), at);
                Assert.That(u.W, Is.EqualTo(Arr(r.GetProperty("w"))).Within(1e-12), at);
                Assert.That(u.Gain, Is.EqualTo(r.GetProperty("gain").GetDouble()).Within(1e-12), at);
                Assert.That(u.Local, Is.EqualTo(r.GetProperty("local").GetDouble()).Within(1e-12), at);
                Assert.That(u.Mid, Is.EqualTo(r.GetProperty("mid").GetDouble()).Within(1e-12), at);
            }
        }

        /// <summary>TS LENSES[id].swatch (game/src/world/Lens.ts), the rider's goggles and the lightbar</summary>
        [TestCase("rose", 0xf0567e), TestCase("orange", 0xff8a00), TestCase("yellow", 0xffd23f), TestCase("green", 0x27b46a),
         TestCase("blue", 0x2f7bff), TestCase("purple", 0x9b5cff), TestCase("clear", 0xdfe7ea), TestCase("off", 0xff8a00)]
        public void SwatchesMatchTs(string lens, int swatch) => Assert.That(Lenses.Swatch(lens), Is.EqualTo(swatch));

        /// <summary>TS RiderView.setLens's metalness and 1 - roughness</summary>
        [TestCase("rose", 0.3f, 0.82f), TestCase("orange", 0.3f, 0.82f), TestCase("yellow", 0.3f, 0.82f), TestCase("green", 0.6f, 0.88f),
         TestCase("blue", 0.6f, 0.88f), TestCase("purple", 0.6f, 0.88f), TestCase("clear", 0.1f, 0.82f), TestCase("off", 0.4f, 0.8f),
         TestCase(null, 0.4f, 0.8f)]
        public void MirrorsShineAsInTs(string lens, float metallic, float smoothness) =>
            Assert.That(Lenses.Finish(lens), Is.EqualTo((metallic, smoothness)));

        [Test]
        public void NoLensYetIsTheOrangeGoggles()
        {
            Assert.That(Lenses.Swatch(null), Is.EqualTo(0xff8a00), "before the first frame through the lens");
            Assert.That(Lenses.Swatch("auto"), Is.EqualTo(0xff8a00), "not a lens worn");
        }

        [Test]
        public void BlurLevelsMatchTs()
        {
            foreach (var r in Fixture().GetProperty("lods").EnumerateArray())
            {
                var (lod1, lod2) = Lenses.Lods(r.GetProperty("w").GetInt32(), r.GetProperty("h").GetInt32());
                Assert.That(lod1, Is.EqualTo(r.GetProperty("lod1").GetDouble()).Within(1e-12));
                Assert.That(lod2, Is.EqualTo(r.GetProperty("lod2").GetDouble()).Within(1e-12));
            }
        }

        [Test]
        public void SettingAndAutoMatchTs()
        {
            int n = 0;
            foreach (var r in Fixture().GetProperty("auto").EnumerateArray())
            {
                var s = r.GetProperty("setting");
                string setting = s.ValueKind == JsonValueKind.Null ? null : s.GetString();
                string weather = r.GetProperty("weather").GetString();
                double sunY = r.GetProperty("sunY").GetDouble();
                Assert.That(Lenses.Resolve(setting, weather, sunY), Is.EqualTo(r.GetProperty("lens").GetString()), $"{setting} {weather} {sunY}");
                n++;
            }
            Assert.That(n, Is.GreaterThan(800));
            Assert.That(Lenses.Settings.Skip(1), Is.EquivalentTo(Lenses.Specs.Keys));
        }

        /// <summary>snow out of a blue sky is as bright as the sky it falls from: no storm yellow</summary>
        [Test]
        public void SunnySnowWearsTheLensOfFewClouds()
        {
            foreach (double sunY in new[] { -0.5, 0.1, 0.5, 0.9 })
                Assert.That(Lenses.Auto("sunnysnow", sunY), Is.EqualTo(Lenses.Auto("few", sunY)), $"{sunY}");
        }
    }
}

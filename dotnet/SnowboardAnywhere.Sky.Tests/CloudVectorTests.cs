using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>
    /// U-57: the cumulus noise and the weather table against TS world/Clouds.ts (fixtures/sky/clouds.json, printed in
    /// Node by tools/sky/cloud_vectors.mjs). The noise textures must match byte for byte.
    /// </summary>
    public class CloudVectorTests
    {
        static JsonElement Fixture()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "sky", "clouds.json");
                if (File.Exists(p)) return JsonDocument.Parse(File.ReadAllText(p)).RootElement;
            }
            throw new DirectoryNotFoundException("no fixtures/sky/clouds.json above the test directory");
        }

        static void SameBytes(string what, byte[] got, JsonElement want)
        {
            int stride = want.GetProperty("stride").GetInt32();
            var samples = want.GetProperty("samples").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            Assert.That(got.Length, Is.EqualTo(want.GetProperty("length").GetInt32()), what + " length");
            for (int i = 0; i < samples.Length; i++)
                Assert.That(got[i * stride], Is.EqualTo(samples[i]), $"{what} byte {i * stride}");
            string sha = BitConverter.ToString(SHA256.Create().ComputeHash(got)).Replace("-", "").ToLowerInvariant();
            Assert.That(sha, Is.EqualTo(want.GetProperty("sha256").GetString()), what + " sha256");
        }

        [Test]
        public void NoiseMatchesTs()
        {
            var fx = Fixture();
            var (b, d) = CloudNoise.Make();
            SameBytes("base", b, fx.GetProperty("base"));
            SameBytes("detail", d, fx.GetProperty("detail"));
        }

        [Test]
        public void WeatherTableMatchesTs()
        {
            var fx = Fixture();
            Assert.That(Weather.Names.Where(n => n != "sunnysnow"), 
                Is.EqualTo(fx.GetProperty("covers").EnumerateArray().Select(x => x.GetString()).ToArray()));
            foreach (var kv in fx.GetProperty("cover").EnumerateObject())
                Assert.That(Weather.Coverage(Weather.Parse(kv.Name).Value), Is.EqualTo(kv.Value.GetDouble()), kv.Name);
            foreach (var row in fx.GetProperty("parse").EnumerateArray())
            {
                var input = row.GetProperty("in");
                var c = Weather.Parse(input.ValueKind == JsonValueKind.Null ? null : input.GetString());
                var want = row.GetProperty("cover");
                Assert.That(c.HasValue ? Weather.Names[(int)c.Value] : null, Is.EqualTo(want.ValueKind == JsonValueKind.Null ? null : want.GetString()), input.ToString());
                if (c.HasValue) Assert.That(Weather.IsOvercast(c.Value), Is.EqualTo(row.GetProperty("overcast").GetBoolean()));
            }
        }
    }
}

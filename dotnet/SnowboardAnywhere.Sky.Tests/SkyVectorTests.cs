using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>
    /// U-56 done-when: the C# sun and sky against the TS game's (fixtures/sky/*.json, printed in Node from TS world/Sun.ts,
    /// SunClock.ts, Sky.ts and Atmosphere.ts by tools/sky/sky_vectors.mjs). Sun positions to 1e-9 degrees; the light and
    /// atmosphere numbers to a few float32 steps; the sky-view table to its half-float step.
    /// </summary>
    public class SkyVectorTests
    {
        static JsonElement Fixture(string name)
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "sky", name + ".json");
                if (File.Exists(p)) return JsonDocument.Parse(File.ReadAllText(p)).RootElement;
            }
            throw new DirectoryNotFoundException("no fixtures/sky above the test directory");
        }

        static double[] Arr(JsonElement e) => e.EnumerateArray().Select(x => x.GetDouble()).ToArray();

        static (double lon, double lat, double az, double el) Resort(JsonElement fx, string slug)
        {
            var r = fx.GetProperty("resorts").EnumerateArray().First(x => x.GetProperty("slug").GetString() == slug);
            var ll = Arr(r.GetProperty("lonlat"));
            var sun = r.GetProperty("sun");
            return (ll[0], ll[1], sun.GetProperty("azimuth").GetDouble(), sun.GetProperty("elevation").GetDouble());
        }

        [Test]
        public void SunPositionMatchesTs()
        {
            var fx = Fixture("sun");
            int n = 0;
            double worst = 0;
            foreach (var row in fx.GetProperty("position").EnumerateArray())
            {
                var (lon, lat, _, _) = Resort(fx, row.GetProperty("slug").GetString());
                var d = Arr(row.GetProperty("date"));
                var p = Sun.Position(lon, lat, (int)d[0], (int)d[1], (int)d[2], row.GetProperty("hour").GetDouble(), row.GetProperty("utcOffset").GetDouble());
                worst = Math.Max(worst, Math.Max(Math.Abs(p.azimuth - row.GetProperty("azimuth").GetDouble()), Math.Abs(p.elevation - row.GetProperty("elevation").GetDouble())));
                n++;
            }
            TestContext.WriteLine($"{n} positions, worst {worst:G3} deg");
            Assert.That(n, Is.GreaterThan(800));
            Assert.That(worst, Is.LessThan(1e-9));
        }

        [Test]
        public void SunClockMatchesTs()
        {
            var fx = Fixture("sun");
            var now = new DateTime(fx.GetProperty("year").GetInt32(), 6, 1, 12, 0, 0, DateTimeKind.Utc);
            int n = 0;
            foreach (var row in fx.GetProperty("clock").EnumerateArray())
            {
                string slug = row.GetProperty("slug").GetString();
                var (lon, lat, az, el) = Resort(fx, slug);
                var clock = new SkyClock(lon, lat, az, el) { Month = row.GetProperty("month").GetInt32() };
                var time = row.GetProperty("time");
                if (time.ValueKind == JsonValueKind.Number) clock.SetTime(false, time.GetDouble());
                var tod = row.GetProperty("timeOfDay");
                if (tod.ValueKind == JsonValueKind.Number) { clock.Setting = SkyClock.Mode.Hour; clock.SettingHour = tod.GetDouble(); }
                string at = $"{slug} time {time} timeOfDay {tod} month {clock.Month}";
                Assert.That(clock.UtcOffset, Is.EqualTo(row.GetProperty("utcOffset").GetDouble()), at);
                Assert.That(clock.Hour(now), Is.EqualTo(row.GetProperty("hour").GetDouble()), at);
                var s = clock.SunAt(now);
                Assert.That(s.azimuth, Is.EqualTo(row.GetProperty("azimuth").GetDouble()).Within(1e-9), at);
                Assert.That(s.elevation, Is.EqualTo(row.GetProperty("elevation").GetDouble()).Within(1e-9), at);
                n++;
            }
            Assert.That(n, Is.GreaterThan(200));
        }

        static void Near(double[] got, double[] want, double rel, double abs, string what)
        {
            Assert.That(got.Length, Is.GreaterThanOrEqualTo(want.Length), what);
            for (int i = 0; i < want.Length; i++)
                Assert.That(got[i], Is.EqualTo(want[i]).Within(abs + rel * Math.Abs(want[i])), $"{what}[{i}]");
        }

        static void Near(double got, double want, string what) => Assert.That(got, Is.EqualTo(want).Within(1e-9 + 1e-7 * Math.Abs(want)), what);

        [Test]
        public void LightAndAtmosphereMatchTs()
        {
            var fx = Fixture("light");
            var sky = new SkyLight(fx.GetProperty("valleyY").GetDouble(), fx.GetProperty("viewerAlt").GetDouble())
                { DeckSide = 0 }; // TS's deck is even
            int n = 0, goldenRows = 0;
            foreach (var row in fx.GetProperty("light").EnumerateArray())
            {
                var w = row.GetProperty("weather");
                bool Flag(string k) => w.TryGetProperty(k, out var v) && v.GetBoolean();
                sky.Bluebird = Flag("bluebird"); sky.Overcast = Flag("overcast"); sky.Storm = Flag("storm"); sky.Cirrus = Flag("cirrus"); sky.ValleyFog = Flag("valleyFog");
                sky.SetCanopy(0);
                double az = row.GetProperty("azimuth").GetDouble(), el = row.GetProperty("elevation").GetDouble();
                sky.Set(az, el);
                string at = $"{w} sun {az}/{el}";
                Near(sky.SunDirThree, Arr(row.GetProperty("sunDir")), 1e-12, 1e-12, at + " sunDir");
                // a clear golden hour departs from TS on purpose (SkyLight.Golden.cs): there its sun is only warmer and brighter
                bool golden = !sky.Overcast && !sky.Storm && SkyLight.GoldenOf(el) > 0;
                double tsSun = row.GetProperty("sunIntensity").GetDouble();
                var tsColor = Arr(row.GetProperty("sunColor"));
                if (golden)
                {
                    Assert.That(sky.SunIntensity, Is.GreaterThan(tsSun), at + " golden sunIntensity");
                    Assert.That(sky.SunColor[2], Is.LessThan(tsColor[2]), at + " golden sunColor");
                    Assert.That(sky.Exposure, Is.GreaterThanOrEqualTo(row.GetProperty("exposure").GetDouble()), at + " golden exposure");
                }
                else
                {
                    Near(sky.SunIntensity, tsSun, at + " sunIntensity");
                    Near(sky.SunColor, tsColor, 1e-7, 1e-9, at + " sunColor");
                    Near(sky.Exposure, row.GetProperty("exposure").GetDouble(), at + " exposure");
                }
                // TS keeps the sun's shadow in a storm; here no grey sky casts one (docs/port-decisions.md)
                double tsShadow = row.GetProperty("shadow").GetDouble();
                Near(sky.Shadow, sky.Storm ? 0 : tsShadow, at + " shadow");
                if (!golden)
                {
                    Near(sky.HemiIntensity, row.GetProperty("hemiIntensity").GetDouble(), at + " hemiIntensity");
                    Near(sky.HemiColor, Arr(row.GetProperty("hemiColor")), 1e-12, 1e-12, at + " hemiColor");
                }
                Near(SkyLight.HemiGround, Arr(row.GetProperty("hemiGround")), 1e-9, 1e-12, at + " hemiGround");
                Near(sky.Atmo.Select(x => (double)x).ToArray(), Arr(row.GetProperty("atmo")), 1e-6, 1e-9, at + " atmo");
                Near(sky.AtmoSunColor, Arr(row.GetProperty("atmoSunColor")), 1e-7, 1e-9, at + " atmoSunColor");
                Near(sky.HazeLinear, Arr(row.GetProperty("hazeLinear")), 1e-7, 1e-9, at + " hazeLinear");
                Near(sky.HazeDisplay, Arr(row.GetProperty("hazeDisplay")), 1e-7, 1e-9, at + " hazeDisplay");
                Near(sky.SunDisc, Arr(row.GetProperty("sunDisc")), 1e-7, 1e-9, at + " sunDisc");
                Near(sky.Deck, Arr(row.GetProperty("deck")), 1e-7, 1e-9, at + " deck");
                Near(sky.CirrusOn, row.GetProperty("cirrus").GetDouble(), at + " cirrus");
                foreach (var s in row.GetProperty("lut").EnumerateArray())
                {
                    var v = Arr(s);
                    int i = (int)v[0];
                    // TS stores the table as half floats: within a half step (2^-11 relative)
                    Near(new double[] { sky.SkyView[i * 4], sky.SkyView[i * 4 + 1], sky.SkyView[i * 4 + 2] }, v.Skip(1).ToArray(), 1e-3, 1e-6, $"{at} skyView {i}");
                }
                var cp = row.GetProperty("canopy");
                sky.SetCanopy(cp.GetProperty("c").GetDouble());
                if (!golden)
                {
                    Near(sky.SunIntensity, cp.GetProperty("sunIntensity").GetDouble(), at + " canopy sun");
                    Near(sky.HemiIntensity, cp.GetProperty("hemiIntensity").GetDouble(), at + " canopy hemi");
                    Near(sky.HemiColor, Arr(cp.GetProperty("hemiColor")), 1e-12, 1e-12, at + " canopy hemiColor");
                }
                n++;
                if (golden) goldenRows++;
            }
            Assert.That(n, Is.EqualTo(56));
            Assert.That(goldenRows, Is.GreaterThan(0), "the vectors reach golden hour");
        }
    }
}

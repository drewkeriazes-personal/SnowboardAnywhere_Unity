using System;
using System.Threading;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Sky.Tests
{
    /// <summary>FEAT-535: the running day on the sky clock, its presets, and the moonlit night past TS's -5 deg floor.</summary>
    public class DayClockTests
    {
        static readonly DateTime Feb = new DateTime(2026, 2, 10, 19, 0, 0, DateTimeKind.Utc);
        const double VailLon = -106.37, VailLat = 39.6;

        static SkyClock Vail(double hour, double speed = 12) =>
            new SkyClock(VailLon, VailLat, 200, 35) { Setting = SkyClock.Mode.Hour, SettingHour = hour, Speed = speed };

        [Test]
        public void TheDayRunsAtItsSpeedFromTheStartHour()
        {
            var c = Vail(9);
            Assert.That(c.Advance(300), Is.EqualTo(1).Within(1e-12), "1 h per 5 min: 300 s is an hour");
            Assert.That(c.Hour(Feb), Is.EqualTo(10).Within(1e-12));
            Assert.That(c.HoursPerSecond, Is.EqualTo(12 / 3600.0));
            c.Speed = 0;
            Assert.That((c.Advance(300), c.Hour(Feb), c.HoursPerSecond), Is.EqualTo((0.0, 10.0, 0.0)), "stopped: the moved sun holds");
        }

        [Test]
        public void TheSameStartKeepsTheDayAndANewOneRestartsIt()
        {
            var c = Vail(9);
            c.Advance(300);
            c.Setting = SkyClock.Mode.Hour; c.SettingHour = 9; // every settings change re-applies the same values
            Assert.That(c.Hour(Feb), Is.EqualTo(10).Within(1e-12), "an unrelated setting pick keeps the day");
            c.Month = 3;
            Assert.That(c.Hour(Feb), Is.EqualTo(10).Within(1e-12), "the month is the season, not the hour");
            c.SettingHour = 15;
            Assert.That(c.Hour(Feb), Is.EqualTo(15), "a new start hour");
            c.Advance(300);
            c.SetTime(false, 7);
            Assert.That(c.Hour(Feb), Is.EqualTo(7), "-time restarts it too");
            c.Advance(300);
            c.Setting = SkyClock.Mode.Pack;
            Assert.That(c.Hour(Feb), Is.EqualTo(8).Within(1e-12), "-time still wins over the setting, and its day ran on");
        }

        [Test]
        public void RestartDayGoesBackToTheSameStartHour()
        {
            var c = Vail(20, 60);
            c.Advance(720); // twelve game hours: morning
            c.RestartDay();
            Assert.That(c.Hour(Feb), Is.EqualTo(20));
        }

        [Test]
        public void TheHourWrapsPastMidnight()
        {
            var c = Vail(23, 60);
            c.Advance(120); // two game hours
            Assert.That(c.Hour(Feb), Is.EqualTo(1).Within(1e-9));
        }

        [TestCase(0.0)]
        [TestCase(-1.0)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void ABadStepMovesNothing(double dt)
        {
            var c = Vail(9);
            Assert.That((c.Advance(dt), c.Hour(Feb)), Is.EqualTo((0.0, 9.0)));
        }

        [Test]
        public void ResortDefaultRunsFromOnePmOnTheComputedSun()
        {
            var c = new SkyClock(VailLon, VailLat, 200, 35);
            Assert.That((c.SunAt(Feb), c.OnPackSun), Is.EqualTo(((200.0, 35.0), true)), "stopped: the pack's own sun");
            c.Speed = 12;
            Assert.That(c.OnPackSun, Is.False, "running: the sun has an hour");
            Assert.That(c.SunAt(Feb).azimuth, Is.Not.EqualTo(200), "the 1 pm sun from the date");
            c.Advance(300);
            c.Speed = 0;
            Assert.That((c.Hour(Feb), c.OnPackSun), Is.EqualTo((14.0, false)), "stopped after running: the moved sun stays");
        }

        [Test]
        public void NowIgnoresTheSpeedButCountsRealHours()
        {
            var c = new SkyClock(VailLon, VailLat, 200, 35) { Setting = SkyClock.Mode.Now, Speed = 60 };
            Assert.That((c.Live, c.Running), Is.EqualTo((true, false)));
            Assert.That(c.Advance(36), Is.EqualTo(0.01).Within(1e-12), "36 real s are 0.01 h");
            Assert.That(c.Hour(Feb), Is.EqualTo((19 + c.UtcOffset + 24) % 24), "the real clock, not moved on");
        }

        [Test]
        public void TheReplaysHourIsHeldOverTheDayWithoutStoppingIt()
        {
            var c = Vail(9);
            c.Advance(300);
            c.HeldHour = 16;
            Assert.That((c.Hour(Feb), c.Running, c.Advance(300)), Is.EqualTo((16.0, false, 0.0)), "held: it stands");
            c.HeldHour = null;
            Assert.That(c.Hour(Feb), Is.EqualTo(10).Within(1e-12), "closed: the day where it was");
            Assert.That(c.FixedHour(Feb), Is.EqualTo(10).Within(1e-12), "the hour a replay opens on");
        }

        [Test]
        public void TheTrueSunGoesBelowTsFloor()
        {
            var c = Vail(22, 0);
            Assert.That(c.SunAt(Feb).elevation, Is.EqualTo(-5), "TS's floor stays on the drawn sun");
            Assert.That(c.TrueSunAt(Feb).elevation, Is.LessThan(-30), "10 pm in February at Vail");
        }

        [Test]
        public void GoldenHourAndNightFollowTheSunsetThroughTheSeason()
        {
            var c = Vail(9, 0);
            c.Month = 12;
            double decGolden = c.PresetHour(SkyClock.Preset.GoldenHour, 2026);
            c.Month = 3;
            double marGolden = c.PresetHour(SkyClock.Preset.GoldenHour, 2026);
            Assert.That(marGolden - decGolden, Is.GreaterThan(1), "sunset moves over an hour from December to March");
            foreach (int m in new[] { 12, 2, 3 })
            {
                c.Month = m;
                double g = c.PresetHour(SkyClock.Preset.GoldenHour, 2026), n = c.PresetHour(SkyClock.Preset.Night, 2026);
                Assert.That(Sun.Position(VailLon, VailLat, 2026, m, 15, g, c.UtcOffset).elevation, Is.EqualTo(5).Within(0.01), $"month {m}");
                Assert.That(Sun.Position(VailLon, VailLat, 2026, m, 15, n, c.UtcOffset).elevation, Is.EqualTo(-18).Within(0.01));
                Assert.That(g, Is.InRange(15.5, 18.5)); Assert.That(n, Is.InRange(18, 20.5));
            }
        }

        [Test]
        public void WhereTheSunNeverGetsThereThePresetsTakeTheLowestOrNoon()
        {
            var north = new SkyClock(15, 69, 180, 10) { Month = 7 }; // Tromso in July: midnight sun
            double n = north.PresetHour(SkyClock.Preset.Night, 2026);
            Assert.That(Sun.Position(15, 69, 2026, 7, 15, n, north.UtcOffset).elevation, Is.GreaterThan(0), "the lowest sun");
            Assert.That(n, Is.InRange(23, 24).Or.InRange(0, 1.5), "about solar midnight");
            var polar = new SkyClock(15, 78, 180, 10) { Month = 12 }; // Svalbard in December: the sun never up
            Assert.That(polar.PresetHour(SkyClock.Preset.GoldenHour, 2026), Is.EqualTo(12));
        }

        [Test]
        public void ByDayAndAtTsFloorTheLightIsTs()
        {
            var a = new SkyLight(2475, 3000); var b = new SkyLight(2475, 3000);
            a.Set(250, -5); b.Set(250, -5, -5);
            Assert.That((b.Night, b.SunIntensity, b.Exposure, b.LightDirThree), Is.EqualTo((0.0, a.SunIntensity, a.Exposure, a.SunDirThree)));
            Assert.That(b.SkyView, Is.EqualTo(a.SkyView));
        }

        [Test]
        public void AtNightTheMoonLightsFromOppositeTheSun()
        {
            var L = new SkyLight(2475, 3000) { Bluebird = true };
            L.Set(300, -5, -40);
            Assert.That(L.Night, Is.EqualTo(1));
            Assert.That((L.MoonAzimuth, L.MoonElevation), Is.EqualTo((120.0, 40.0)), "a full moon: opposite, as high as the sun is low");
            Assert.That(L.LightDirThree, Is.EqualTo(L.MoonDirThree), "the main light is the moon");
            Assert.That(L.LightDirThree[1], Is.GreaterThan(0.6));
            Assert.That(L.SunIntensity, Is.EqualTo(SkyLight.MoonIntensity).Within(1e-12));
            Assert.That(L.SunColor[2], Is.GreaterThan(L.SunColor[0]), "cool");
            Assert.That(L.Stars, Is.EqualTo(1));
            var day = new SkyLight(2475, 3000) { Bluebird = true };
            day.Set(200, 30, 30);
            Assert.That(L.Atmo[16], Is.LessThan(0.15f), "the fog's horizon is dark");
            Assert.That(L.Atmo[18], Is.GreaterThan(L.Atmo[16]), "and blue");
        }

        [Test]
        public void TheNightComesOnBetweenCivilAndNauticalTwilight()
        {
            Assert.That(SkyLight.NightOf(-6), Is.EqualTo(0));
            Assert.That(SkyLight.NightOf(-11), Is.EqualTo(0.5).Within(1e-12));
            Assert.That(SkyLight.NightOf(-16), Is.EqualTo(1));
            var L = new SkyLight(2475, 3000);
            L.Set(250, -3, -3);
            Assert.That((L.SunIntensity, L.Night), Is.EqualTo((0.0, 0.0)), "the dead band: neither sun nor moon lights");
        }

        [Test]
        public void CloudsCutTheMoonAndHideTheStars()
        {
            var storm = new SkyLight(2475, 3000);
            Weather.Set(storm, Cover.Storm, false);
            storm.Set(300, -5, -40);
            var over = new SkyLight(2475, 3000);
            Weather.Set(over, Cover.Overcast, false);
            over.Set(300, -5, -40);
            Assert.That(storm.SunIntensity, Is.EqualTo(SkyLight.MoonIntensity * 0.18).Within(1e-12));
            Assert.That(over.SunIntensity, Is.EqualTo(SkyLight.MoonIntensity * 0.2).Within(1e-12));
            Assert.That((storm.Stars, over.Stars), Is.EqualTo((0.0, 0.0)));
        }

        [Test]
        public void TheCloudsAreLitFromTheMoonAtNight()
        {
            var L = new SkyLight(2475, 3000);
            L.Set(300, -5, -40);
            var (sun, _, ground) = Weather.CloudLight(L);
            Assert.That(sun[2], Is.EqualTo(SkyLight.MoonIntensity).Within(1e-9), "the moon's colour and light");
            double snow = 0.8 * (L.MoonDirThree[1] * L.BaseSun + L.BaseHemi) / Math.PI;
            Assert.That(ground[2], Is.EqualTo(L.BaseHemiColor[2] * snow).Within(1e-12),
                "the moonlit snow bounced up onto the bases");
        }

        static void Await(SkyLight L)
        {
            var until = DateTime.UtcNow.AddSeconds(30);
            while (!L.PumpSkyView())
            {
                if (DateTime.UtcNow > until) Assert.Fail("the worker built no table in 30 s");
                Thread.Sleep(5);
            }
        }

        [Test]
        public void TheWorkersTableIsTheOneBuiltAtOnce()
        {
            var sync = new SkyLight(2475, 3000);
            sync.Set(200, 20.5);
            var L = new SkyLight(2475, 3000);
            L.Set(200, 20);
            int v = L.SkyViewVersion;
            L.DeferSkyView = true;
            L.Set(200, 20.5);
            Assert.That(L.SkyViewVersion, Is.EqualTo(v), "the old table stays until the new one is done");
            Await(L);
            Assert.That(L.SkyView, Is.EqualTo(sync.SkyView));
        }

        [Test]
        public void AFastSunSkipsToTheNewestTable()
        {
            var L = new SkyLight(2475, 3000) { DeferSkyView = true };
            for (int i = 0; i < 5; i++) L.Set(200, 10 + i);
            var want = new SkyLight(2475, 3000);
            want.Set(200, 14);
            for (int i = 0; i < 3 && !L.SkyView.AsSpan().SequenceEqual(want.SkyView); i++) Await(L);
            Assert.That(L.SkyView, Is.EqualTo(want.SkyView), "at most the running build, then the newest");
        }

        [Test]
        public void ATableBuiltAtOnceIsNotOverwrittenByAnOlderBuild()
        {
            var L = new SkyLight(2475, 3000) { DeferSkyView = true };
            L.Set(200, 10);
            L.DeferSkyView = false;
            L.Set(200, 30); // a weather pick or a still: at once
            var at30 = new SkyLight(2475, 3000);
            at30.Set(200, 30);
            var want = at30.SkyView;
            Thread.Sleep(200);
            for (int i = 0; i < 50; i++) { L.PumpSkyView(); Thread.Sleep(5); }
            Assert.That(L.SkyView, Is.EqualTo(want));
        }

        [Test]
        public void ALightDroppedMidBuildLeavesTheNextOneAlone()
        {
            var old = new SkyLight(2475, 3000) { DeferSkyView = true };
            old.Set(200, 12);
            var fresh = new SkyLight(2475, 3000);
            fresh.Set(200, 40);
            var want = (float[])fresh.SkyView.Clone();
            Thread.Sleep(300); // the dropped light's worker finishes into its own buffer
            Assert.That(fresh.SkyView, Is.EqualTo(want));
        }

        /// <summary>sunlit snow (albedo 0.9, a slope tilted 30 deg toward the sun) as the display shows it, 0..255</summary>
        static double[] SunlitSnow(SkyLight l, double el)
        {
            double ci = Math.Cos((60 - el) * Math.PI / 180);
            var r = new double[3];
            for (int i = 0; i < 3; i++) r[i] = 0.9 * (l.HemiColor[i] * l.HemiIntensity * 0.85 + l.SunColor[i] * l.SunIntensity * ci) / Math.PI;
            var d = Scattering.ToDisplay(r, l.Exposure, new double[3]);
            for (int i = 0; i < 3; i++) d[i] *= 255;
            return d;
        }

        [Test]
        public void GoldenHourSnowIsWarmAndBright()
        {
            var l = new SkyLight(2475, 3000) { Bluebird = true };
            l.Set(250, 3);
            var snow = SunlitSnow(l, 3);
            // the photos' salmon light: red well over blue, and near the midday white rather than TS's grey (123, 119, 123)
            Assert.That(snow[0] - snow[2], Is.GreaterThan(40), "warm");
            Assert.That(snow[0], Is.GreaterThan(180), "bright");
            Assert.That(SkyLight.GoldenOf(26), Is.EqualTo(0), "a winter noon is not golden");
            l.Overcast = true; l.Set(250, 3);
            Assert.That(l.SunColor[0] - l.SunColor[2], Is.LessThanOrEqualTo(0.32 + 1e-9), "no golden light through a deck");
        }

        /// <summary>flat snow under a clear low sun: more of its light comes from the sun than from the sky, so its shape shows</summary>
        [TestCase(10), TestCase(12), TestCase(16), TestCase(20)]
        public void ALowSunOutshinesTheSkyOnFlatSnow(double el)
        {
            double SunOverSky(bool lowSun)
            {
                var l = new SkyLight(2475, 3000) { Bluebird = true, LowSun = lowSun };
                l.Set(230, el);
                return l.SunColor[1] * l.SunIntensity * Math.Sin(el * Math.PI / 180) / (l.HemiColor[1] * l.HemiIntensity);
            }
            Assert.That(SunOverSky(true), Is.InRange(1.15, 2.5));
            Assert.That(SunOverSky(false), Is.LessThan(0.7 * SunOverSky(true)), "the light this moves");
        }

        /// <summary>the clock runs through the hand-over from golden hour to midday with no dip in the light on flat snow</summary>
        [Test]
        public void TheSnowOnlyBrightensAsTheSunClimbs()
        {
            var l = new SkyLight(2475, 3000) { Bluebird = true };
            double last = 0;
            for (double el = 2; el <= 40; el += 0.5)
            {
                l.Set(180, el);
                double flat = l.SunIntensity * Math.Sin(el * Math.PI / 180) + l.HemiIntensity;
                Assert.That(flat, Is.GreaterThan(last * 0.97), $"at {el} deg");
                last = Math.Max(last, flat);
            }
        }

        [TestCase(26), TestCase(27), TestCase(40)]
        public void NoonIsNotTouchedByTheLowSun(double el)
        {
            SkyLight On(bool low) { var l = new SkyLight(2475, 3000) { LowSun = low }; l.Set(180, el); return l; }
            SkyLight a = On(true), b = On(false);
            Assert.That(a.SunIntensity, Is.EqualTo(b.SunIntensity));
            Assert.That(a.SunColor, Is.EqualTo(b.SunColor));
            Assert.That(a.HemiColor, Is.EqualTo(b.HemiColor));
            Assert.That(a.HemiIntensity, Is.EqualTo(b.HemiIntensity));
        }
    }
}

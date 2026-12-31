using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>
    /// The day a new player starts on, from the settings through the shipped snow and rider, beside the day TS starts on: how
    /// each run rides, how far easy ground carries him, and how big the moguls are at the start and after 20 minutes of the
    /// snow falling. The numbers are printed, for the PR.
    /// </summary>
    public class NewDayTests
    {
        const double Dt = 1 / 120.0, Hour = 13, Bottom = 2500, Top = 3500, Rideable = 2900;

        static SceneLook New => Look(Game.UI.Settings.Defaults());
        static SceneLook Old => Look(Game.UI.Settings.TsDefaults());
        static SceneLook Look(Game.UI.Settings s) => SceneLook.Of(s, new GameOptions(), null);

        [Test]
        public void ANewPlayerStartsOnSunnySnow()
        {
            var l = New;
            Assert.AreEqual((Cover.SunnySnow, 0.6, SnowDay.fresh, 2), (l.Cover, l.NewSnow, l.Day, l.Month));
            var changed = Game.UI.Settings.TsDefaults();
            foreach (var (k, v) in new (string, object)[] { ("clouds", "sunnysnow"), ("newSnow", "6in"), ("snowDay", "fresh"),
                ("timeOfDay", 9.5), ("hud", "quiet"), ("lineAssist", true), ("riderModelDefault", 2.0),
                ("padDead", 0.12), ("stickDeadDefault", 2.0) }) changed[k] = v;
            Assert.AreEqual(changed.json, Game.UI.Settings.Defaults().json, "and on TS's defaults in all else");
        }

        /// <summary>the sun a new player's sky draws is at 9:30, on the list by its name; a save keeps the hour it had</summary>
        [TestCase(null, 9.5, "9:30 am")]
        [TestCase("{\"v\":1,\"timeOfDay\":15}", 15.0, "3 pm")]
        [TestCase("{\"v\":1,\"timeOfDay\":\"pack\"}", null, "Resort default")]
        [TestCase("{\"v\":1}", null, "Resort default")]
        public void TheDayStartsAtHalfPastNine(string saved, double? hour, string shown)
        {
            var store = new MemorySaveStore();
            if (saved != null) store.setItem("settings", saved);
            var s = Game.UI.Settings.Load(store);
            var l = Look(s);
            Assert.AreEqual((hour == null ? SkyClock.Mode.Pack : SkyClock.Mode.Hour, hour), (l.Clock, l.Hour));
            Assert.AreEqual(shown, PauseText.Shown(s, "timeOfDay"));
        }

        [Test]
        public void ResetAllBringsTheNewDay()
        {
            var e = new SettingsEditor(Game.UI.Settings.TsDefaults());
            e.Reset("all");
            Assert.AreEqual(("sunnysnow", "6in", "fresh", 2.0),
                (e.Live.str("clouds"), e.Live.str("newSnow"), e.Live.str("snowDay"), e.Live.num("month")));
        }

        /// <summary>a save says what the player had: one with every field stays as it is, and an old one's gaps meant the old day</summary>
        [TestCase("{\"v\":1,\"clouds\":\"broken\",\"newSnow\":\"none\",\"snowDay\":\"spring\",\"month\":4}", "broken", "none", "spring", 4)]
        [TestCase("{\"v\":1,\"clouds\":\"storm\"}", "storm", "none", "mid", 2)]
        [TestCase("{\"v\":1}", "scattered", "none", "mid", 2)]
        [TestCase("{\"v\":0}", "scattered", "none", "mid", 2)]
        [TestCase("{\"v\":1,", "sunnysnow", "6in", "fresh", 2)]
        [TestCase(null, "sunnysnow", "6in", "fresh", 2)]
        public void ASaveKeepsItsDay(string saved, string clouds, string newSnow, string snowDay, double month)
        {
            var store = new MemorySaveStore();
            if (saved != null) store.setItem("settings", saved);
            var s = Game.UI.Settings.Load(store);
            Assert.AreEqual((clouds, newSnow, snowDay, month), (s.str("clouds"), s.str("newSnow"), s.str("snowDay"), s.num("month")));
        }

        /// <summary>one kind of run on one day, laid under a rider wherever he goes</summary>
        sealed class Run : ISnowPatch
        {
            readonly SurfaceInfo _run;
            readonly double[] _normal;
            readonly SnowWorld _world = new SnowWorld();

            public Run(SceneLook day, double deg, double groomed, double worn)
            {
                DaySnow.SetWorld(_world, Hour, day.Cover, day.NewSnow, day.Day, Bottom, Top);
                _run = new SurfaceInfo { Groomed = groomed, Worn = worn };
                _normal = new[] { Math.Sin(deg * Tuning.D2R), 0, Math.Cos(deg * Tuning.D2R) }; // facing east, half in the shade
            }

            public SnowState Snow => SnowConditions.snowAt(_run, _normal, Rideable, _world, new SnowState());
            public void Apply(double x, double y, SnowState snow, SurfaceInfo surface) => SnowConditions.snowAt(_run, _normal, Rideable, _world, snow);
            public double Bank(double x, double y) => 0;
        }

        /// <summary>his speed after gliding straight down a <paramref name="deg"/> plane of this snow from <paramref name="v"/></summary>
        static double Glide(Run run, double deg, double v, double seconds)
        {
            var r = new Rider(new PlaneGround(deg), null) { SnowPatch = run };
            r.Reset(0, 0, 0);
            r.Vy = v;
            r.Vz = -Math.Tan(deg * Tuning.D2R) * v;
            r.Speed = v;
            var still = new Input();
            for (int n = (int)Math.Round(seconds / Dt); n > 0; n--) r.Update(Dt, still);
            return r.Speed;
        }

        /// <summary>what the snow and the air take from him on the flat at this speed (m/s^2)</summary>
        static double Slows(Run run, double v) => (v - Glide(run, 0, v, 0.25)) / 0.25;

        [TestCase("groomed, 8 deg", 8, 1, 0)]
        [TestCase("off the groomers, 20 deg", 20, 0, 0)]
        [TestCase("moguls, 28 deg", 28, 0, 1)]
        public void TheNewDayRidesAsWellAsTheOld(string name, double deg, double groomed, double worn)
        {
            Run was = new Run(Old, deg, groomed, worn), now = new Run(New, deg, groomed, worn);
            foreach (var (day, run) in new[] { ("old", was), ("new", now) })
            {
                var s = run.Snow;
                TestContext.WriteLine($"{name}, {day} day: corduroy {s.groomed:F2} powder {s.powder:F2} chop {s.chop:F2} ice {s.ice:F2}, "
                    + $"{s.depth:F2} m deep, grip {s.grip:F2}, turn {s.turn:F2}, slowed on the flat at 5 / 15 / 25 m/s by "
                    + $"{Slows(run, 5):F2} / {Slows(run, 15):F2} / {Slows(run, 25):F2} m/s^2");
            }
            Assert.That(now.Snow.grip, Is.GreaterThan(was.Snow.grip - 0.05), "the edge holds as well");
            Assert.That(now.Snow.ice, Is.LessThanOrEqualTo(was.Snow.ice), "no icier");
            foreach (double v in new[] { 15.0, 25 }) Assert.That(Slows(now, v), Is.LessThan(Slows(was, v) + 0.15), $"and is as fast at {v} m/s");
        }

        [Test]
        public void AGroomerIsStillCorduroy()
        {
            var s = new Run(New, 8, 1, 0).Snow;
            Assert.AreEqual(SnowKind.groomed, s.kind);
            Assert.That(s.groomed, Is.GreaterThan(0.7));
            Assert.That(s.turn, Is.GreaterThan(0.9), "and turns like it");
        }

        [Test]
        public void EasyGroundStillCarriesHim()
        {
            foreach (double deg in new[] { 2.0, 3, 5 })
            {
                double was = Glide(new Run(Old, deg, 1, 0), deg, 5, 60), now = Glide(new Run(New, deg, 1, 0), deg, 5, 60);
                TestContext.WriteLine($"a groomer of {deg} deg, a minute straight down it from 5 m/s: {was:F1} m/s on the old day, {now:F1} on the new");
                Assert.That(now, Is.GreaterThan(0.8 * was), $"{deg} deg");
            }
            foreach (double deg in new[] { 2.0, 5 })
                TestContext.WriteLine($"ungroomed, {deg} deg: {Glide(new Run(Old, deg, 0, 0), deg, 5, 60):F1} m/s on the old day, "
                    + $"{Glide(new Run(New, deg, 0, 0), deg, 5, 60):F1} on the new");
        }

        /// <summary>trough to crest of the ridden mogul shape on a 30 degree run (m), under this much new snow</summary>
        static double MogulSize(double snowCover)
        {
            const double Amp = 0.61;
            double fall = Math.Tan(30 * Tuning.D2R), low = double.MaxValue, high = double.MinValue;
            for (double x = 0; x < 40; x += 0.1)
                for (double y = 0; y < 40; y += 0.1)
                {
                    double h = Moguls.mogulHeight(MogulShape.Default, x, y, Amp * DaySnow.BumpsLeft(snowCover), 0, -fall, 0);
                    low = Math.Min(low, h);
                    high = Math.Max(high, h);
                }
            return high - low;
        }

        static double After20Minutes(double snowCover, Cover weather)
        {
            for (int frame = 0; frame < 20 * 60 * 60; frame++) snowCover = DaySnow.Grow(snowCover, weather, 1 / 60.0);
            return snowCover;
        }

        [Test]
        public void TheMogulsAreAsBigAfter20MinutesOfSunnySnow()
        {
            double start = New.NewSnow, later = After20Minutes(start, New.Cover), lightSnow = After20Minutes(start, Cover.Flurries);
            double atStart = MogulSize(start), after = MogulSize(later);
            TestContext.WriteLine($"moguls on 30 deg, trough to crest: {MogulSize(0):F2} m on the old day, {atStart:F2} m on the new, "
                + $"{after:F2} m after 20 min of it, {MogulSize(lightSnow):F2} m after 20 min of Light snow");
            Assert.AreEqual(atStart, after, 1e-9);
            Assert.That(atStart, Is.GreaterThan(0.6 * MogulSize(0)), "still big bumps");
        }

        /// <summary>Gameplay > Feel > Line assist: on for a new player and a save that never touched it; TS's defaults have none</summary>
        [TestCase(null, true), TestCase("{\"v\":1}", true), TestCase("{\"v\":1,\"hud\":\"full\",\"riderModelDefault\":2}", true)]
        [TestCase("{\"v\":1,\"lineAssist\":true}", true), TestCase("{\"v\":1,\"lineAssist\":false}", false)]
        public void LineAssistIsOnUntilSwitchedOff(string saved, bool on)
        {
            var row = SettingsRows.ById("lineAssist");
            var store = new MemorySaveStore();
            if (saved != null) store.setItem("settings", saved);
            var s = Game.UI.Settings.Load(store);
            Assert.AreEqual(on, row.get(s));
            row.set(s, false);
            s.Save(store);
            Assert.AreEqual(false, row.get(Game.UI.Settings.Load(store)), "switched off, loaded again");
            Assert.False(Game.UI.Settings.TsDefaults().on("lineAssist"), "tests, stills and measured runs ride as they did");
        }

        [Test]
        public void SunnySnowStopsAtTheDefaultNewSnow() =>
            Assert.AreEqual(DaySnow.SunnySnowDepth, SceneLook.NewSnowCover(Game.UI.Settings.Defaults().str("newSnow")));

        [Test]
        public void TheWeatherListOffersItBesideLightSnow()
        {
            var opts = SettingsRows.ById("clouds").opts(Game.UI.Settings.Defaults()).Select(o => ((string)o.v, o.label)).ToList();
            int at = opts.IndexOf(("sunnysnow", "Sunny snow"));
            Assert.AreEqual(("flurries", "Light snow"), opts[at + 1]);
        }
    }
}

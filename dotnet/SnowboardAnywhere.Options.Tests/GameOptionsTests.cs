using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SnowboardAnywhere.Game.Options;

namespace SnowboardAnywhere.Options.Tests
{
    /// <summary>FEAT-463 (U-80): every TS URL parameter (game/src/core/params.ts, spawn.ts) as its command-line option.</summary>
    public class GameOptionsTests
    {
        /// <summary>every key TS params.ts reads (p.get, p.has, num), and spawn.ts's x, y, h</summary>
        static readonly string[] TsKeys =
        {
            "account", "boardRange", "bridgeguess", "cam", "clumpfar", "csm", "debug", "evenstems", "eye", "fov", "headless", "lens",
            "lod0", "lowgfx", "menuframe", "noclumps", "nocsm", "nodeform", "noimpostors", "nomoguls", "notreelines", "notrim", "pack",
            "people", "pitch", "rider", "shadowahead", "shadowsize", "shadowtype", "snowdepth", "spot", "stance", "time", "touch",
            "treelines", "valleyfog", "weather", "yetiodds", "x", "y", "h",
        };

        /// <summary>a TS query string as command-line words: `pack=vail&amp;debug` is `-pack vail -debug`</summary>
        static GameOptions Url(string query, bool hosted = false) => GameOptions.Parse(
            query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).SelectMany(kv =>
            {
                int eq = kv.IndexOf('=');
                return eq < 0 ? new[] { "-" + kv } : new[] { "-" + kv.Substring(0, eq), Uri.UnescapeDataString(kv.Substring(eq + 1)) };
            }), hosted);

        static GameOptions Args(params string[] a) => GameOptions.Parse(a);

        [Test]
        public void EveryTsKeyIsAnOptionOrNotPorted()
        {
            var names = GameOptions.Specs.Select(s => s.Name).ToList();
            Assert.That(names, Is.Unique);
            foreach (var k in TsKeys)
                Assert.That(names.Contains(k) != GameOptions.NotPorted.ContainsKey(k), Is.True, $"{k}: an option, or not ported, never both");
            foreach (var why in GameOptions.NotPorted.Values) Assert.That(why, Is.Not.Empty);
        }

        [TestCase("account", "guest")] [TestCase("headless", null)] [TestCase("menuframe", null)] [TestCase("touch", null)]
        [TestCase("treelines", "runs")] [TestCase("shadowahead", "0")]
        public void ANotPortedOptionWarnsWithItsReason(string name, string value)
        {
            var o = value == null ? Args("-" + name, "-nomoguls") : Args("-" + name, value, "-nomoguls");
            Assert.That(o.Warnings.Single(), Does.Contain("the port leaves out: " + GameOptions.NotPorted[name]));
            Assert.That((o.Has(name), o.NoMoguls, o.ToString()), Is.EqualTo((false, true, "-nomoguls")), "its value is taken with it, the next option still read");
        }

        /// <summary>the list above against the TS checkout when it is on this PC (not on CI)</summary>
        [Test]
        public void TsKeysMatchParamsTs()
        {
            string ts = Environment.GetEnvironmentVariable("SBA_TS_REPO") ?? @"C:\Users\Drew\git\SnowboardAnywhere";
            string src = Path.Combine(ts, "game", "src", "core", "params.ts");
            if (!File.Exists(src)) Assert.Ignore($"no TS checkout at {ts}");
            var keys = Regex.Matches(File.ReadAllText(src), @"(?:p\.(?:get|has)|num)\('([A-Za-z0-9]+)'\)").Select(m => m.Groups[1].Value).Distinct();
            Assert.That(keys, Is.EquivalentTo(TsKeys.Except(new[] { "x", "y", "h" })));
        }

        [Test]
        public void DefaultsAreTsDefaults()
        {
            var o = Args();
            Assert.That(o.Pack, Is.EqualTo(""));
            Assert.That(o.Spot, Is.EqualTo(""));
            Assert.That(o.Debug, Is.Null);
            Assert.That(o.DebugHud, Is.False);
            Assert.That(new object[] { o.Rider, o.Lens, o.Stance, o.Cam, o.Weather, o.ShadowType, o.People }, Has.All.Null);
            Assert.That(new[] { o.Pitch, o.Fov, o.Eye, o.Hour, o.SnowDepth, o.ClumpFar, o.Lod0, o.ShadowSize, o.YetiOdds, o.BoardRange, o.X, o.Y, o.H }, Has.All.Null);
            Assert.That(new[] { o.LowGfx, o.TimeNow, o.BridgeGuess, o.NoImpostors, o.NoDeform, o.ValleyFog, o.Csm, o.NoCsm,
                o.NoMoguls, o.NoTreeLines, o.NoTrim, o.NoBurial, o.EvenStems, o.NoClumps, o.NoSnowPads }, Has.All.False);
            Assert.That(o.Warnings, Is.Empty);
            Assert.That(o.ToString(), Is.EqualTo(""));
        }

        [Test]
        public void TheCardsExample()
        {
            var o = Args("-pack", "vail", "-spot", "china-bowl-north-rim/southwest", "-weather", "cirrus", "-time", "16", "-debug", "moguls");
            Assert.That(o.Warnings, Is.Empty);
            Assert.That((o.Pack, o.Spot, o.Weather, o.Hour, o.Debug, o.DebugHud), Is.EqualTo(("vail", "china-bowl-north-rim/southwest", "cirrus", (double?)16, "moguls", true)));
        }

        [Test]
        public void SpotJsonGameLink()
        {
            // the TS link of docs/compare/vail/china-bowl-north-rim/spot.json
            var o = Url("?pack=vail&x=1421.5&y=289.6&h=218.9&pitch=-8.4&fov=63.5&cam=eye&spot=china-bowl-north-rim/southwest&weather=cirrus");
            Assert.That(o.Warnings, Is.Empty);
            Assert.That((o.X, o.Y, o.H, o.Pitch, o.Fov, o.Eye), Is.EqualTo(((double?)1421.5, (double?)289.6, (double?)218.9, (double?)-8.4, (double?)63.5, (double?)null)));
            Assert.That((o.Cam, o.Spot, o.Cover), Is.EqualTo(((CamOption?)CamOption.Eye, "china-bowl-north-rim/southwest", "cirrus")));
        }

        [TestCase("lowgfx")] [TestCase("bridgeguess")]
        [TestCase("noimpostors")] [TestCase("nodeform")] [TestCase("valleyfog")] [TestCase("csm")] [TestCase("nocsm")]
        [TestCase("nomoguls")] [TestCase("notreelines")] [TestCase("notrim")] [TestCase("evenstems")] [TestCase("noclumps")]
        [TestCase("nosnowpads")] [TestCase("noforestsound")] [TestCase("nomountainshade")] [TestCase("nocloudshade")]
        [TestCase("nogoggleglare")]
        [TestCase("noskyside")]
        public void TsFlags(string name)
        {
            var o = Url(name);
            Assert.That(o.Warnings, Is.Empty);
            Assert.That(o.Has(name), Is.True);
            var prop = typeof(GameOptions).GetProperties().Single(p => p.PropertyType == typeof(bool) && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            Assert.That(prop.GetValue(o), Is.True, prop.Name);
            Assert.That(Args("-" + name + "=1").Warnings.Single(), Does.Contain("takes no value"));
        }

        [Test]
        public void TheSkysShadeIsSwitchedLiveWholeOrByPart()
        {
            Assert.That(Args().NoSkyShade, Is.Null);
            Assert.That(Args("-noskyshade").NoSkyShade, Is.Empty);
            Assert.That(Args("-noskyshade", "-debug").NoSkyShade, Is.Empty, "the next option is not its list");
            Assert.That(Args("-noskyshade", "rider,trees").NoSkyShade, Is.EqualTo("rider,trees"));
            Assert.That(GameOptions.Specs.Single(s => s.Name == "noskyshade").Live, Is.True);
        }

        [Test]
        public void HowMuchOfADecksLightComesFromTheSunsSideIsALiveNumber()
        {
            Assert.That(Args().BrightSide, Is.Null, "the game's own");
            Assert.That(Args("-brightSide", "0.5").BrightSide, Is.EqualTo(0.5));
            Assert.That(Args("-brightSide", "3").BrightSide, Is.EqualTo(1), "clamped");
            Assert.That(GameOptions.Specs.Single(s => s.Name == "brightSide").Live, Is.True);
        }

        [Test]
        public void HowStrongTheSkysShadeIsIsALiveNumber()
        {
            Assert.That(Args().SkyShade, Is.Null, "the game's own");
            Assert.That(Args("-skyShade", "2.5").SkyShade, Is.EqualTo(2.5));
            Assert.That(Args("-skyShade", "-1").SkyShade, Is.Zero, "clamped");
            Assert.That(Args("-skyShade", "3", "-noskyshade", "trees").NoSkyShade, Is.EqualTo("trees"), "beside the switch");
            Assert.That(GameOptions.Specs.Single(s => s.Name == "skyShade").Live, Is.True);
        }

        [Test]
        public void FirstPersonsLensIsTunedLive()
        {
            var o = GameOptions.Parse(new[] { "-fpLens", "fov=100,curve=0.2", "-fpStills", "out" });
            Assert.That((o.FpLens, o.FpStills), Is.EqualTo(("fov=100,curve=0.2", "out")));
            Assert.That(GameOptions.Specs.Single(s => s.Name == "fpLens").Live, Is.True);
            Assert.That(GameOptions.Specs.Single(s => s.Name == "fpStills").Live, Is.False, "a run of its own");
        }

        [Test]
        public void NoForestSoundIsALiveFlag()
        {
            Assert.That(Args().NoForestSound, Is.False, "the forest is on by default");
            var o = Args("-noforestsound");
            Assert.That(o.Warnings, Is.Empty);
            Assert.That(o.NoForestSound, Is.True);
            Assert.That(GameOptions.Specs.Single(s => s.Name == "noforestsound").Live, Is.True,
                "the A/B is flipped from the console mid-ride");
        }

        [Test]
        public void TheSnowSoundsAreComparedLive()
        {
            Assert.That((Args().OldSnow, Args().Groomed), Is.EqualTo((false, (string)null)));
            Assert.That(Args("-oldsnow").OldSnow, Is.True);
            Assert.That(Args("-groomed", "carpet").Groomed, Is.EqualTo("carpet"));
            Assert.That(Args("-groomed", "velvet").Warnings, Is.Not.Empty);
            Assert.That(GameOptions.Specs.Where(s => s.Name == "oldsnow" || s.Name == "groomed").Select(s => s.Live), Is.EqualTo(new[] { true, true }));
        }

        [Test]
        public void FarRockIsALivePick()
        {
            Assert.That(Args().FarRock, Is.Null);
            Assert.That(Args("-farRock", "winter").FarRock, Is.EqualTo("winter"));
            Assert.That(Args("-farRock", "summer").Warnings, Is.Not.Empty);
            Assert.That(GameOptions.Specs.Single(s => s.Name == "farRock").Live, Is.True, "compared from the console mid-ride");
        }

        [TestCase("snowdepth", "1.5", 1.5)] [TestCase("clumpfar", "12000", 12000.0)] [TestCase("lod0", "400", 400.0)] [TestCase("shadowsize", "2048", 2048.0)]
        [TestCase("yetiodds", "1", 1.0)] [TestCase("yetiodds", "5", 1.0)] [TestCase("yetiodds", "-2", 0.0)] [TestCase("boardRange", "40", 40.0)]
        [TestCase("pitch", "-9.6", -9.6)] [TestCase("fov", "63.5", 63.5)] [TestCase("eye", "200", 200.0)]
        [TestCase("x", "-620", -620.0)] [TestCase("y", "93.9", 93.9)] [TestCase("h", "450", 450.0)] [TestCase("windSpeed", "8", 8.0)]
        [TestCase("unload", "10", 10.0)] [TestCase("unload", "0", 0.0)]
        public void TsNumbers(string name, string value, double want)
        {
            var o = Args("-" + name, value);
            Assert.That(o.Warnings, Is.Empty);
            var prop = typeof(GameOptions).GetProperties().Single(p => p.PropertyType == typeof(double?) && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            Assert.That(prop.GetValue(o), Is.EqualTo(want).Within(1e-12), prop.Name);
        }

        [TestCase("pitch", "abc", "not a number")] [TestCase("fov", "NaN", "not a number")] [TestCase("eye", "Infinity", "not a number")]
        [TestCase("boardRange", "0", "out of range")] [TestCase("boardRange", "-3", "out of range")] [TestCase("pitch", "95", "out of range")]
        [TestCase("fov", "0", "out of range")] [TestCase("snowdepth", "-1", "out of range")] [TestCase("time", "25", "not now or an hour")]
        [TestCase("time", "noon", "not now or an hour")] [TestCase("weather", "sunny", "not one of")] [TestCase("rider", "sled", "not one of")]
        [TestCase("stance", "left", "not one of")] [TestCase("cam", "chase", "not one of")] [TestCase("lens", "pink", "not one of")]
        [TestCase("shadowtype", "hard", "not one of")] [TestCase("people", "crowd", "not one of")]
        [TestCase("debug", "fps", "not one of")] [TestCase("spot", "a/b/c/d", "is not <spot>")]
        [TestCase("spot", "../etc", "is not <spot>")] [TestCase("windSpeed", "-1", "out of range")]
        [TestCase("unload", "-1", "out of range")] [TestCase("windSpeed", "Infinity", "not a number")]
        public void BadValuesAreLeftOutWithAWarning(string name, string value, string why)
        {
            var o = Args("-" + name, value);
            Assert.That(o.Has(name), Is.False);
            Assert.That(o.Warnings.Single(), Does.Contain(why));
        }

        [Test]
        public void QuitAfterTakesSeconds()
        {
            Assert.That(Args("-quitAfter", "20").QuitAfter, Is.EqualTo(20));
            Assert.That(Args().QuitAfter, Is.Null);
            Assert.That(GameOptions.Specs.Single(s => s.Name == "quitAfter").Help, Does.Contain("after the menu goes live"));
            var bad = Args("-quitAfter", "-5");
            Assert.That(bad.QuitAfter, Is.Null);
            Assert.That(bad.Warnings.Single(), Does.Contain("out of range"));
        }

        [Test]
        public void GetTakesASlug()
        {
            Assert.That(Args("-get", "mount-bohemia").Get, Is.EqualTo("mount-bohemia"));
            Assert.That(Args().Get, Is.Null);
        }

        [Test]
        public void TsTextValues()
        {
            var o = Url("rider=ski&lens=auto&stance=goofy&cam=fp&time=now&weather=clear&shadowtype=off&people=sitters");
            Assert.That(o.Warnings, Is.Empty);
            Assert.That((o.Rider, o.Lens, o.Stance, o.Cam, o.TimeNow, o.Hour),
                Is.EqualTo(("ski", "auto", "goofy", (CamOption?)CamOption.FirstPerson, true, (double?)null)));
            Assert.That((o.Weather, o.Cover, o.ShadowType, o.People), Is.EqualTo(("clear", "off", (ShadowFilter?)ShadowFilter.Off, "sitters")));
            Assert.That(Url("time=16.5").Hour, Is.EqualTo(16.5));
            foreach (var w in new[] { "off", "cirrus", "few", "scattered", "broken", "overcast", "flurries", "storm", "sunnysnow" })
                Assert.That(Url("weather=" + w).Cover, Is.EqualTo(w));
        }

        [Test]
        public void DebugBareValueAndHosted()
        {
            Assert.That((Url("debug").Debug, Url("debug").DebugHud), Is.EqualTo(("", true)));
            Assert.That(Url("debug=pad").Debug, Is.EqualTo("pad"));
            // bare -debug before another option does not swallow it
            var o = Args("-debug", "-nomoguls");
            Assert.That((o.Debug, o.NoMoguls), Is.EqualTo(("", true)));
            // a release build (TS hosted): no debug HUD; -debug pad still reads
            var h = Url("debug=pad", hosted: true);
            Assert.That((h.Debug, h.DebugHud, Url("debug", hosted: true).DebugHud), Is.EqualTo(("pad", false, false)));
        }

        [Test]
        public void SpellingsAndCase()
        {
            foreach (var a in new[] { new[] { "--weather", "storm" }, new[] { "-weather=storm" }, new[] { "--WEATHER=Storm" }, new[] { "-Weather", "STORM" } })
                Assert.That(Args(a).Weather, Is.EqualTo("storm"), string.Join(" ", a));
            Assert.That(Args("-boardrange", "30").BoardRange, Is.EqualTo(30));
            Assert.That(Args("-pack", "vail", "-pack", "synth").Pack, Is.EqualTo("synth"), "the last one wins");
        }

        [Test]
        public void UnknownOptionsWarnAndUnityFlagsPassThrough()
        {
            var o = Args("-batchmode", "-projectPath", "unity", "-executeMethod", "X.Run", "-logFile", "-", "-screen-width", "1280", "-force-d3d12",
                "-out", "scratch", "-size", "1280x720", "-cloudtime", "0", "-lens", "rose", "-helmet", "-t", "8", "-bench", "300", "-vsync", "-notrees", "-nowells", "-hidetrees", "-density", "0.6", "-quality", "low,high", "-newsnow", "none,powder", "-tsground", "-pack", "vail", "-moguls", "stray", "-nomoguls");
            Assert.That(o.Pack, Is.EqualTo("vail"));
            Assert.That(o.NoMoguls, Is.True);
            Assert.That(o.Warnings, Is.EqualTo(new[] { "unknown option -moguls (ignored)", "'stray' is not an option (options start with -)" }));
            Assert.That(Args("-weather").Warnings.Single(), Does.Contain("needs a value"));
            Assert.That(Args("-useHub", "-hubIPC", "-cloudEnvironment", "production", "-licensingIpc", "LicenseClient-x", "-hubSessionId", "abc").Warnings, Is.Empty, "Hub launch flags");
        }

        [Test]
        public void FlagsNothingReadsWarn([Values("measure", "status", "warmup", "tslike", "shots", "card", "cpu", "gpu")] string name)
        {
            var o = Args("-" + name, "-pack", "vail");
            Assert.That(o.Warnings, Is.EqualTo(new[] { $"unknown option -{name} (ignored)" }));
            Assert.That(o.Pack, Is.EqualTo("vail"), "the option after it still applies");
            Assert.That(Args("-" + name, "3").Warnings,
                Is.EqualTo(new[] { $"unknown option -{name} (ignored)", "'3' is not an option (options start with -)" }), "its value is not taken");
        }

        [Test]
        public void TheTreeMeasurersFlagsPassThrough() =>
            Assert.That(Args("-views", "views.json", "-spots", "spot.json", "-before", "-noocclusion", "-hold", "10").Warnings, Is.Empty);

        [Test]
        public void OtherPrsSpellings()
        {
            var o = Args("-debugMoguls", "-roadsOnSnow", "-menuStill", "m.png", "-menuStillAt", "8", "-hudStill", "h.png", "-hudStillAt", "3",
                "-hudStillMode", "trial", "-inputView", "-accounts", "-view", "east", "-packs", @"C:\packs", "-uiStill", "ui", "-outrunSeed", "7", "-menuPicker");
            Assert.That(o.Warnings, Is.Empty);
            Assert.That(Args("-debugMoguls").Reset("debugMoguls"), Is.True, "reset clears the alias's -debug");
            Assert.That((o.Debug, o.RoadsOnSnow, o.MenuStill, o.MenuStillAt, o.HudStill, o.HudStillAt), Is.EqualTo(("moguls", true, "m.png", (double?)8, "h.png", (double?)3)));
            Assert.That((o.HudStillMode, o.InputView, o.Accounts, o.View, o.Packs), Is.EqualTo(("trial", true, true, "east", @"C:\packs")));
            Assert.That((o.UiStill, o.OutrunSeed, o.MenuPicker), Is.EqualTo(("ui", (uint?)7, true)));
            var perf = Args("-perf", "perf.json", "-perfSpots", @"C:\a\spot.json;C:\b\spot.json", "-perfPreset", "low", "-perfHold", "2", "-perfRide", "3", "-vsync",
                "-perfAblate", "-perfTerms", "-perfMarks");
            Assert.That(perf.Warnings, Is.Empty, "the perf run's options");
            Assert.That(Args("-perf", "perf.json", "-perfPreset", "ultra").Warnings, Has.Count.EqualTo(1), "a preset the run does not have");
            Assert.That((perf.Perf, perf.PerfSpots, perf.PerfPreset, perf.PerfHold, perf.PerfRide),
                Is.EqualTo(("perf.json", @"C:\a\spot.json;C:\b\spot.json", "low", (double?)2, (double?)3)));
            var terms = Args("-perf", "perf.json", "-perfTerms");
            Assert.That((perf.PerfAblate, perf.PerfTerms, perf.PerfMarks, terms.PerfAblate, terms.PerfTerms, terms.PerfMarks),
                Is.EqualTo((true, true, true, false, true, false)), "the ablation, the terrain's terms and the marks are asked for apart");
            var app = Args("-mapStill", "maps", "-dualsenseTest", "-loadFrames", "frames", "-gaugeStills", "g", "-gearStill", "gear", "-gearScene", "computer", "-gearCamera");
            Assert.That((app.Warnings.Count, app.MapStill, app.DualSenseTest, app.LoadFrames, app.GaugeStills, (app.GearStill, app.GearScene, app.GearCamera)),
                Is.EqualTo((0, "maps", true, "frames", "g", ("gear", "computer", true))),
                "the App's and the pad's own flags");
            Assert.That(Args("-noocclusion", "-midcards", "2000").Warnings, Is.Empty, "the tree tools' flags pass through");
            Assert.That((Args("-mute").Warnings.Count, Args("-mute").Mute, Args().Mute), Is.EqualTo((0, true, false)), "the tools' silent run");
        }

        [TestCase("-hudStillMode", "bogus")]
        [TestCase("-outrunSeed", "x")]
        [TestCase("-pitch", "100")]
        public void ToolValuesOutOfTheirSetAreLeftOut(string name, string value)
        {
            var o = Args(name, value);
            Assert.That(o.Warnings, Has.Count.EqualTo(1));
            Assert.That(o.ToString(), Is.Empty, "the default stands");
        }

        [Test]
        public void MogulTintNeedsTheDebugHud()
        {
            Assert.That((Url("debug=moguls").DebugMoguls, Args("-debugMoguls").DebugMoguls), Is.EqualTo((true, true)));
            Assert.That((Url("debug").DebugMoguls, Url("debug=pad").DebugMoguls), Is.EqualTo((false, false)));
            Assert.That(Url("debug=moguls", hosted: true).DebugMoguls, Is.False, "TS World.ts: params.debugHud && debug === 'moguls'");
        }

        [Test]
        public void CamIsAnEnum()
        {
            Assert.That((Url("cam=eye").Cam, Url("cam=fp").Cam, Url("").Cam),
                Is.EqualTo(((CamOption?)CamOption.Eye, (CamOption?)CamOption.FirstPerson, (CamOption?)null)));
        }

        /// <summary>
        /// FEAT-488: no code outside Game/Options looks up a game option by its name on the command line (CommandArgs'
        /// Get, Has and Number, or an index into Environment.GetCommandLineArgs()); it reads RunOptions.Current.
        /// </summary>
        [Test]
        public void NoOptionIsParsedOutsideOptions()
        {
            string repo = Path.Combine(TestContext.CurrentContext.TestDirectory, "..", "..", "..", "..", "..");
            string assets = Path.GetFullPath(Path.Combine(repo, "unity", "Assets"));
            Assume.That(Directory.Exists(assets), assets);
            var names = new HashSet<string>(GameOptions.Specs.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
            var lookup = new Regex(@"(?:\.(?:Get|Has|Number)\(|GetCommandLineArgs\(\)\s*,\s*|IndexOf\(\s*args\s*,\s*)""-([A-Za-z]+)""");
            var found = new List<string>();
            foreach (var file in Directory.EnumerateFiles(assets, "*.cs", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(assets, file).Replace('\\', '/');
                if (rel.StartsWith("Game/Options/")) continue;
                foreach (Match m in lookup.Matches(File.ReadAllText(file)))
                    if (names.Contains(m.Groups[1].Value)) found.Add($"{rel}: -{m.Groups[1].Value}");
            }
            Assert.That(found, Is.Empty, "read these through RunOptions.Current");
        }

        [Test]
        public void SpotForms()
        {
            string root = Path.Combine(Path.GetTempPath(), "u80-compare-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "vail", "china-bowl-north-rim"));
            Directory.CreateDirectory(Path.Combine(root, "vail", "back-bowls-campbells"));
            try
            {
                string At(params string[] a) => Args(a).SpotAt(root)?.ToString();
                Assert.That(At("-pack", "vail", "-spot", "china-bowl-north-rim/southwest"), Is.EqualTo("vail/china-bowl-north-rim/southwest"), "TS form");
                Assert.That(At("-spot", "vail/back-bowls-campbells"), Is.EqualTo("vail/back-bowls-campbells"), "StillCapture form, every view");
                Assert.That(At("-spot", "vail/back-bowls-campbells", "-view", "east"), Is.EqualTo("vail/back-bowls-campbells/east"));
                Assert.That(At("-pack", "vail", "-spot", "vail/back-bowls-campbells"), Is.EqualTo("vail/back-bowls-campbells"), "-pack has no spot named vail");
                Assert.That(At("-spot", "vail/china-bowl-north-rim/southwest"), Is.EqualTo("vail/china-bowl-north-rim/southwest"));
                Assert.That(At("-pack", "vail", "-spot", "china-bowl-north-rim"), Is.EqualTo("vail/china-bowl-north-rim"));
                Assert.That(At("-pack", "vail", "-spot", "new-spot/north"), Is.EqualTo("vail/new-spot/north"), "a spot P will make");
                Assert.That(At("-spot", "china-bowl-north-rim/southwest"), Is.Null, "no pack known");
                Assert.That(At("-pack", "vail"), Is.Null);
                Assert.That(Args("-pack", "vail", "-spot", "china-bowl-north-rim").SpotAt(root).Folder, Is.EqualTo("vail/china-bowl-north-rim"));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void SpotCommaListAndStaticResolve()
        {
            var o = Args("-pack", "vail", "-spot", "vail/a,vail/b", "-view", "east", "-compare", "captures");
            Assert.That((o.Spot, o.Warnings.Count), Is.EqualTo(("vail/a,vail/b", 0)), "StillCapture's comma list and -compare (U-91)");
            Assert.That(Args("-spot", "vail/a,,vail/b").Warnings.Single(), Does.Contain("comma list"), "an empty piece");
            Assert.That(Args("-spot", "vail/a,../b").Spot, Is.EqualTo(""), "each piece is checked");
            // -compare: the spot folder is <compare>/<spot>, whatever the pack
            Func<string, string, bool> isSpot = (pack, spot) => spot == "a" || spot == "b";
            Assert.That(GameOptions.SpotAt("vail/a", "vail", "east", isSpot)?.ToString(), Is.EqualTo("vail/a/east"), "StillCapture form, -view");
            Assert.That(GameOptions.SpotAt("a/north", "vail", null, isSpot)?.ToString(), Is.EqualTo("vail/a/north"), "TS form");
            Assert.That(GameOptions.SpotAt("", "vail", null, isSpot), Is.Null);
            Assert.That(GameOptions.SpotAt("a", "", null, isSpot), Is.Null, "no pack known");
        }

        [Test]
        public void ToStringRoundTrips()
        {
            var o = Args("-pack", "vail", "-x", "-620", "-debug", "-weather", "Cirrus", "-time", "16", "-nomoguls");
            Assert.That(o.ToString(), Is.EqualTo("-pack vail -debug -time 16 -weather cirrus -nomoguls -x -620"));
            var again = GameOptions.Parse(o.ToString().Split(' '));
            Assert.That((again.Warnings.Count, again.ToString()), Is.EqualTo((0, o.ToString())));
        }

        [Test]
        public void EveryOptionHasHelpAndLiveOnesAreSettable()
        {
            foreach (var s in GameOptions.Specs) Assert.That(s.Help, Is.Not.Empty, s.Name);
            var live = GameOptions.Specs.Where(s => s.Live).Select(s => s.Name).ToList();
            Assert.That(live, Is.SupersetOf(new[] { "debug", "weather", "time", "spot", "cam", "x", "y", "h", "pitch", "fov", "eye" }));
            Assert.That(live, Has.None.AnyOf("pack", "lowgfx", "nomoguls", "notreelines", "rider", "stance", "lod0"));
        }
    }

    public class OptionConsoleTests
    {
        [Test]
        public void SetsLiveOptionsAndRaisesChanged()
        {
            var o = GameOptions.Parse(new[] { "-pack", "vail" });
            var changed = new List<string>();
            o.Changed += changed.Add;
            Assert.That(OptionConsole.Run(o, "weather storm"), Is.EqualTo("-pack vail -weather storm"));
            Assert.That(OptionConsole.Run(o, "-time 16.5 -debug moguls"), Does.Contain("-time 16.5"));
            Assert.That((o.Weather, o.Hour, o.Debug), Is.EqualTo(("storm", (double?)16.5, "moguls")));
            Assert.That(changed, Is.EqualTo(new[] { "weather", "time", "debug" }));
            Assert.That(OptionConsole.Run(o, "reset weather"), Is.EqualTo("-weather reset"));
            Assert.That((o.Weather, changed.Last()), Is.EqualTo(((string)null, "weather")));
            Assert.That(OptionConsole.Run(o, "reset weather"), Is.EqualTo("-weather was not set"));
        }

        [Test]
        public void RefusesBootOptionsAndBadValues()
        {
            var o = GameOptions.Parse(new[] { "-pack", "vail" });
            Assert.That(OptionConsole.Run(o, "pack synth"), Is.EqualTo("-pack is read at boot: start the game with it"));
            Assert.That(OptionConsole.Run(o, "nomoguls"), Does.Contain("read at boot"));
            Assert.That(OptionConsole.Run(o, "weather sunny"), Does.Contain("not one of"));
            Assert.That(OptionConsole.Run(o, "flurb"), Is.EqualTo("unknown option -flurb (ignored)"));
            Assert.That(o.ToString(), Is.EqualTo("-pack vail"));
        }

        [Test]
        public void HelpShowAndQuotes()
        {
            var o = new GameOptions();
            Assert.That(OptionConsole.Run(o, "show"), Is.EqualTo("(no options set)"));
            string help = OptionConsole.Run(o, "help");
            Assert.That(help, Does.Contain("weather clear|off|cirrus").And.Contain("debug [moguls|pad]").And.Contain("pitch <number>").And.Not.Contain("  pack "));
            OptionConsole.Run(o, "spot \"china-bowl-north-rim/southwest\"");
            Assert.That(o.Spot, Is.EqualTo("china-bowl-north-rim/southwest"));
            Assert.That(OptionConsole.Run(o, "   "), Is.EqualTo(""));
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>
    /// U-72's done-when: every setting in the README exists and persists. fixtures/settings/settings-ts.json was printed
    /// by the TS settings (ui/Settings.ts, ui/SettingsRows.ts) in Node (the generator is in FEAT-455's PR): every row of
    /// every category at the defaults and at a changed object, the defaults' JSON, loadSettings then saveSettings for a
    /// set of saved values (current, old keymaps, legacy keys, renames, junk), the presets and the key names.
    /// </summary>
    public class SettingsTests
    {
        static JsonElement fx;
        static string fixtureDir;

        /// <summary>
        /// the rows Unity changes on purpose: the WebHID rows are gone (U-79 does the DualSense natively), Import is new, and
        /// so is Music download (the web game served its music; this one downloads it once)
        /// </summary>
        static readonly string[] Dropped = { "hid-none", "hid" };
        static readonly string[] Added = { "saves-import", "music-download", "ghostStyle", "ghostAbilities", "otherRiders", "riderDensity", "mates", "outfit.head", "outfit.hands", "outfit.top", "outfit.bottom", "outfit.onePiece", "outfit.model",
            "outfit.own", "outfit.face", "outfit.faceColor", "outfit.boardArt", "outfit.boots", "dayClock", "snowTriggers", "spinBite", "grindSlow", "grindCam", "lineAssist", "bodySway", "bodySwayTime", "fpFov", "yeti", "riderVoice", "ambience", "treeSnow", "riderHud", "hud", "displayMode", "screenSize", "liftTips", "showFps", "rideInfo" };
        /// <summary>TS rows Unity grows on purpose: Time of day adds the day's presets to TS's hours, Weather adds sunny snow</summary>
        static readonly string[] Grown = { "timeOfDay", "clouds" };
        /// <summary>sections Unity adds; TS's rows in them are checked against TS where TS has them</summary>
        static readonly string[] OwnSections = { "gameplay/Time trial", "gameplay/Tips", "graphics/Display" };
        /// <summary>descriptions that name the browser where Unity has none, or the music the web game shipped and this one downloads, or
        /// a setting of Unity's own (first person's view beside the chase view's), or a season that also buries the rock</summary>
        static readonly string[] OwnDesc =
            { "saves-export", "rumble-test", "musicSource", "inputView", "reduceMotion", "quality", "pixelRatio", "month", "fov" };
        /// <summary>Unity has a real screen resolution, so TS's Resolution says what it is: the render scale against it</summary>
        static readonly Dictionary<string, string> OwnLabel = new Dictionary<string, string> { ["pixelRatio"] = "Render scale" };

        [OneTimeSetUp]
        public void Load()
        {
            for (var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory); d != null; d = d.Parent)
            {
                string p = Path.Combine(d.FullName, "fixtures", "settings", "settings-ts.json");
                if (File.Exists(p)) { fx = JsonDocument.Parse(File.ReadAllText(p)).RootElement; fixtureDir = Path.GetDirectoryName(p); return; }
            }
            throw new FileNotFoundException("no fixtures/settings/settings-ts.json above the test directory");
        }

        static Game.UI.Settings FromJson(string json) => Game.UI.Settings.Load(new MemorySaveStore { items = { ["settings"] = json } });
        static string Js(JsonElement e) => e.ValueKind == JsonValueKind.Null ? null : e.ValueKind == JsonValueKind.String ? e.GetString() : e.GetRawText();
        /// <summary>a JS value from the fixture as SettingsRows.Str shows it</summary>
        static string JsStr(JsonElement e) => e.ValueKind == JsonValueKind.True ? "true" : e.ValueKind == JsonValueKind.False ? "false" : e.ValueKind == JsonValueKind.Number ? GameJson.Number(e.GetDouble()) : e.GetString();

        [Test]
        public void DefaultsAreTs() => Assert.AreEqual(fx.GetProperty("defaults").GetString(), Game.UI.Settings.TsDefaults().json);

        /// <summary>the audio rows' typed view: TS's defaults, the saved fields under it, and a restart keeps them</summary>
        [Test]
        public void VolumesAndMuteSurviveARestart()
        {
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual((0.8, 0.5, false), (s.SfxVolume, s.MusicVolume, s.Muted), "TS defaults");
            s.SfxVolume = 0.35;
            s.MusicVolume = 0.1;
            s.Muted = true;
            Assert.AreEqual((0.35, 0.1, true), (s.num("sfx"), s.num("music"), s.on("mute")), "the saved fields");
            var store = new MemorySaveStore();
            s.Save(store);
            var back = Game.UI.Settings.Load(store);
            Assert.AreEqual((0.35, 0.1, true), (back.SfxVolume, back.MusicVolume, back.Muted), "loaded again");
        }

        /// <summary>Gameplay > Ghost style: Ice until picked, saved with the rest, and TS's defaults untouched</summary>
        [Test]
        public void GhostStyleSavesAndStartsAtIce()
        {
            var row = SettingsRows.SECTIONS.SelectMany(x => x.rows).Single(r => r.id == "ghostStyle");
            Assert.AreEqual("gameplay", SettingsRows.SECTIONS.Single(x => x.rows.Contains(row)).cat);
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual("ice", row.get(s), "Ice before any pick");
            Assert.AreEqual(new[] { "ice", "heavenly", "fire", "shadow" }, row.opts(s).Select(o => (string)o.v).ToArray(),
                "Smoke is folded into Shadow");
            row.set(s, "fire");
            var store = new MemorySaveStore();
            s.Save(store);
            Assert.AreEqual("fire", row.get(Game.UI.Settings.Load(store)), "saved and loaded");
            Assert.False(Game.UI.Settings.Defaults().json.Contains("ghostStyle"), "not in TS's defaults");
        }

        /// <summary>Audio > Volume > Rider voice: on until switched off, kept, and not in TS's saved fields until then</summary>
        [Test]
        public void RiderVoiceIsOnUntilSwitchedOff()
        {
            var row = SettingsRows.SECTIONS.Single(x => x.cat == "audio" && x.title == "Volume").rows.Single(r => r.id == "riderVoice");
            var s = Game.UI.Settings.Defaults();
            Assert.False(s.json.Contains("riderVoice"));
            Assert.AreEqual((true, true), (s.RiderVoice, (bool)row.get(s)));
            row.set(s, false);
            var store = new MemorySaveStore();
            s.Save(store);
            var back = Game.UI.Settings.Load(store);
            Assert.AreEqual((false, false), (back.RiderVoice, (bool)row.get(back)), "loaded again");
        }

        /// <summary>Audio > Volume > Ambience: full until moved, kept, and not in TS's saved fields until then</summary>
        [Test]
        public void AmbienceIsFullUntilMoved()
        {
            var row = SettingsRows.SECTIONS.Single(x => x.cat == "audio" && x.title == "Volume").rows.Single(r => r.id == "ambience");
            var s = Game.UI.Settings.Defaults();
            Assert.False(s.json.Contains("ambience"));
            Assert.AreEqual((1.0, 1.0), (s.AmbienceVolume, (double)row.get(s)), "an old save has none");
            row.set(s, 0.25);
            var store = new MemorySaveStore();
            s.Save(store);
            var back = Game.UI.Settings.Load(store);
            Assert.AreEqual((0.25, 0.25), (back.AmbienceVolume, (double)row.get(back)), "loaded again");
        }

        /// <summary>Gameplay > Time trial > Time trial mode: Speed until picked, and Challenge for a save with its old switch on, beside the trial's other rows</summary>
        [Test]
        public void TimeTrialModeStartsAtSpeed()
        {
            var section = SettingsRows.SECTIONS.Single(x => x.title == "Time trial");
            Assert.AreEqual("gameplay", section.cat);
            Assert.AreEqual(new[] { "timeTrials", "ghostStyle", "ghostAbilities" }, section.rows.Select(r => r.id).ToArray());
            var row = section.rows.Single(r => r.id == "ghostAbilities");
            Assert.AreEqual(RowKind.seg, row.kind);
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual("Speed", SettingsRows.ValueText(row, s, row.get(s)), "before any pick: the trails are looks only");
            var old = FromJson("{\"v\":1,\"ghostAbilities\":true}");
            Assert.AreEqual("Challenge", SettingsRows.ValueText(row, old, row.get(old)), "a save with the old switch on");
            row.set(s, row.opts(s).Single(o => o.label == "Challenge").v);
            var store = new MemorySaveStore();
            s.Save(store);
            Assert.AreEqual(true, row.get(Game.UI.Settings.Load(store)), "saved and loaded");
            Assert.False(Game.UI.Settings.Defaults().json.Contains("ghostAbilities"), "not in TS's defaults");
        }

        /// <summary>Map and world > On the mountain > Other riders: off until switched on, after the lift-line mazes</summary>
        [Test]
        public void OtherRidersStartOff()
        {
            var section = SettingsRows.SECTIONS.Single(x => x.title == "On the mountain");
            Assert.AreEqual("world", section.cat);
            Assert.AreEqual(new[] { "roadsOnSnow", "liftLines", "otherRiders", "riderDensity", "mates", "yeti" },
                section.rows.Select(r => r.id).ToArray());
            var row = section.rows.Single(r => r.id == "otherRiders");
            Assert.AreEqual(RowKind.toggle, row.kind);
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual(false, row.get(s), "off until a playtest says the crowd feels right");
            row.set(s, true);
            var store = new MemorySaveStore();
            s.Save(store);
            Assert.AreEqual(true, row.get(Game.UI.Settings.Load(store)), "saved and loaded");
            Assert.False(Game.UI.Settings.Defaults().json.Contains("otherRiders"), "not in TS's defaults");
        }

        /// <summary>the three fast locals: out until switched off, whatever Other riders is</summary>
        [Test]
        public void TheFastLocalsStartOn()
        {
            var s = Game.UI.Settings.Defaults();
            var row = SettingsRows.All.Single(r => r.id == "mates");
            Assert.AreEqual(true, row.get(s));
            Assert.False(s.json.Contains("mates"), "not in TS's defaults");
            row.set(s, false);
            var store = new MemorySaveStore();
            s.Save(store);
            Assert.AreEqual(false, row.get(Game.UI.Settings.Load(store)), "saved and loaded");
        }

        /// <summary>Graphics > Frame rate > Show frame rate: off until switched on, saved</summary>
        [Test]
        public void TheFrameRateStartsHidden()
        {
            var row = SettingsRows.All.Single(r => r.id == "showFps");
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual((RowKind.toggle, (object)false), (row.kind, row.get(s)));
            row.set(s, true);
            var store = new MemorySaveStore();
            s.Save(store);
            Assert.AreEqual(true, row.get(Game.UI.Settings.Load(store)));
        }

        /// <summary>Map and world > Snow, slope and altitude: on in an old save too, and off stays off</summary>
        [Test]
        public void TheSnowSlopeAndAltitudeStartShown()
        {
            var row = SettingsRows.All.Single(r => r.id == "rideInfo");
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual(true, row.get(s));
            row.set(s, false);
            var store = new MemorySaveStore();
            s.Save(store);
            Assert.AreEqual(false, row.get(Game.UI.Settings.Load(store)));
        }

        /// <summary>Map and world > On the mountain > Rider density: Normal until picked, Few / Normal / Busy, saved</summary>
        [Test]
        public void RiderDensityStartsNormal()
        {
            var row = SettingsRows.SECTIONS.Single(x => x.title == "On the mountain").rows.Single(r => r.id == "riderDensity");
            Assert.AreEqual(RowKind.seg, row.kind);
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual("normal", row.get(s));
            Assert.AreEqual(new[] { "few", "normal", "busy" }, row.opts(s).Select(o => (string)o.v).ToArray());
            row.set(s, "busy");
            var store = new MemorySaveStore();
            s.Save(store);
            Assert.AreEqual("busy", row.get(Game.UI.Settings.Load(store)), "saved and loaded");
            Assert.False(Game.UI.Settings.Defaults().json.Contains("riderDensity"), "not in TS's defaults");
        }

        /// <summary>Camera > Motion > Grind camera: on until switched off, saved, and it says when Reduce motion has it off</summary>
        [Test]
        public void TheGrindCameraStartsOn()
        {
            var row = SettingsRows.SECTIONS.Single(x => x.cat == "camera" && x.title == "Motion").rows.Single(r => r.id == "grindCam");
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual((RowKind.toggle, true), (row.kind, row.get(s)));
            Assert.False(s.json.Contains("grindCam"), "not in TS's defaults");
            row.set(s, false);
            var store = new MemorySaveStore();
            s.Save(store);
            Assert.AreEqual(false, row.get(Game.UI.Settings.Load(store)), "saved and loaded");
            Assert.IsNull(row.note(s));
            s["reduceMotion"] = true;
            StringAssert.Contains("Reduce motion", row.note(s));
        }

        /// <summary>Camera > First person field of view: the smart glasses' 122 degrees until moved, saved, and held to its range</summary>
        [Test]
        public void FirstPersonHasItsOwnFieldOfView()
        {
            var rows = SettingsRows.SECTIONS.Single(x => x.rows.Any(r => r.id == "fpFov")).rows.ToList();
            var row = rows.Single(r => r.id == "fpFov");
            Assert.AreEqual(rows.FindIndex(r => r.id == "fov") + 1, rows.IndexOf(row), "right under the chase view's");
            var s = Game.UI.Settings.Defaults();
            Assert.False(s.json.Contains("fpFov"), "not in TS's defaults");
            Assert.AreEqual(122.0, row.get(s), "an old save has none");
            row.set(s, 100.0);
            var store = new MemorySaveStore();
            s.Save(store);
            Assert.AreEqual(100.0, row.get(Game.UI.Settings.Load(store)), "saved and loaded");
            foreach (var (edit, held) in new[] { (500.0, 130.0), (10.0, 90.0), (-5.0, 122.0) })
            {
                s["fpFov"] = edit; // by hand
                Assert.AreEqual(held, SettingsRows.FpFov(s));
            }
        }

        [Test]
        public void CategoriesAreTs()
        {
            var ts = fx.GetProperty("categories").EnumerateArray().Select(c => (c.GetProperty("id").GetString(), c.GetProperty("label").GetString(), c.GetProperty("hidden").GetBoolean())).ToArray();
            Assert.AreEqual(ts, SettingsRows.CATEGORIES.Where(c => c.id != SettingsRows.Flags).Select(c => (c.id, c.label, SettingsRows.CatHidden(c.id))).ToArray());
        }

        /// <summary>every TS row, in its section and order, with the same control, words, options, ranges and preset lines</summary>
        [TestCase("sections", "defaults")]
        [TestCase("sectionsChanged", "changed")]
        public void RowsAreTs(string sections, string settings)
        {
            var s = settings == "defaults" ? Game.UI.Settings.TsDefaults() : FromJson(fx.GetProperty(settings).GetString());
            s["padDead"] = 0.18; // TS's own, which a save moves off once (RideSettingsTests)
            var ts = fx.GetProperty(sections).EnumerateArray().ToArray();
            var own = SettingsRows.SECTIONS.Where(x => OwnSections.Contains($"{x.cat}/{x.title}")).SelectMany(x => x.rows).Where(r => !Added.Contains(r.id)).ToArray();
            var sectionsTs = SettingsRows.SECTIONS.Where(x => !OwnSections.Contains($"{x.cat}/{x.title}")).ToArray();
            Assert.AreEqual(ts.Select(x => (x.GetProperty("cat").GetString(), x.GetProperty("title").GetString())).ToArray(), sectionsTs.Select(x => (x.cat, x.title)).ToArray(), "sections");
            int n = 0;
            void Check(JsonElement t, Row r)
            {
                string at = $"{r.id} ({settings})";
                Assert.AreEqual(t.GetProperty("kind").GetString(), r.kind.ToString(), at);
                Assert.AreEqual(OwnLabel.TryGetValue(r.id, out var label) ? label : t.GetProperty("label").GetString(), r.label, at);
                Assert.AreEqual(Js(t.GetProperty("what")), r.what, at);
                Assert.AreEqual(t.GetProperty("held").GetBoolean(), r.held, at);
                Assert.AreEqual(t.GetProperty("external").GetBoolean(), r.external, at);
                if (!OwnDesc.Contains(r.id) && !Grown.Contains(r.id)) Assert.AreEqual(t.GetProperty("desc").GetString(), r.desc(s), at);
                Assert.AreEqual(Js(t.GetProperty("cost")), r.cost, at);
                Assert.AreEqual(Js(t.GetProperty("note")), r.note?.Invoke(s), at);
                Assert.AreEqual(Js(t.GetProperty("presets")), SettingsRows.PresetLine(r, s), at);
                if (t.TryGetProperty("value", out var value))
                {
                    object v = r.get(s);
                    Assert.AreEqual(value.GetString(), v is double || v is bool || v is string || v == null ? SettingsRows.Str(v) : GameJson.Write(v), at);
                }
                if (t.TryGetProperty("opts", out var opts) && Grown.Contains(r.id))
                    Assert.That(opts.EnumerateArray().Select(o => (JsStr(o[0]), o[1].GetString())).ToArray(),
                        Is.SubsetOf(r.opts(s).Select(o => (SettingsRows.Str(o.v), o.label)).ToArray()), at + ": every TS option kept");
                else if (t.TryGetProperty("opts", out opts))
                    Assert.AreEqual(opts.EnumerateArray().Select(o => (JsStr(o[0]), o[1].GetString())).ToArray(), r.opts(s).Select(o => (SettingsRows.Str(o.v), o.label)).ToArray(), at);
                else Assert.IsNull(r.opts, at);
                if (r.kind == RowKind.slider)
                {
                    Assert.AreEqual((t.GetProperty("min").GetDouble(), t.GetProperty("max").GetDouble(), t.GetProperty("step").GetDouble()), (r.min, r.max, r.step), at);
                    foreach (var f in t.GetProperty("fmt").EnumerateArray()) Assert.AreEqual(f[1].GetString(), r.fmt(f[0].GetDouble()), at);
                }
                if (r.kind == RowKind.action) Assert.AreEqual((t.GetProperty("button").GetString(), t.GetProperty("action").GetString()), (r.button, r.action), at);
                if (r.kind == RowKind.custom) Assert.AreEqual(t.GetProperty("mount").GetString(), r.mount, at);
                n++;
            }
            for (int i = 0; i < ts.Length; i++)
            {
                var tsAll = ts[i].GetProperty("rows").EnumerateArray().Where(r => !Dropped.Contains(r.GetProperty("id").GetString())).ToArray();
                var tsRows = tsAll.Where(r => !own.Any(o => o.id == r.GetProperty("id").GetString())).ToArray();
                var rows = sectionsTs[i].rows.Where(r => !Added.Contains(r.id)).ToArray();
                Assert.AreEqual(tsRows.Select(r => r.GetProperty("id").GetString()).ToArray(), rows.Select(r => r.id).ToArray(), sectionsTs[i].title);
                for (int j = 0; j < rows.Length; j++) Check(tsRows[j], rows[j]);
                foreach (var t in tsAll.Except(tsRows)) Check(t, own.Single(o => o.id == t.GetProperty("id").GetString()));
            }
            Assert.AreEqual(83 - Dropped.Length, n, "every TS row but the WebHID ones");
        }

        /// <summary>what a save gets on loading that TS does not know: the new rider, one dead zone, the quiet HUD and the line assist</summary>
        static readonly string[] Moved = { ",\"riderModelDefault\":2", ",\"stickDeadDefault\":2", ",\"hud\":\"quiet\"", ",\"lineAssist\":true" };

        /// <summary>a TS `settings` value loads with every migration and saves back as TS writes it</summary>
        [Test]
        public void TsSettingsLoad()
        {
            foreach (var l in fx.GetProperty("loads").EnumerateArray())
            {
                var store = new MemorySaveStore();
                foreach (var k in new[] { "settings", "audio", "gfx" })
                    if (l.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String) store.setItem(k, v.GetString());
                var s = Game.UI.Settings.Load(store);
                s.Save(store);
                string name = l.GetProperty("name").GetString();
                // with no save to read, a new player's day is Unity's own (NewDayTests)
                string want = name == "nothing saved" || name == "not JSON" ? Game.UI.Settings.Defaults().json : l.GetProperty("saved").GetString();
                want = want.Replace("\"padDead\":0.18,", "\"padDead\":0.12,");
                string saved = store.getItem("settings");
                foreach (string moved in Moved)
                {
                    StringAssert.Contains(moved, saved, name);
                    (want, saved) = (want.Replace(moved, ""), saved.Replace(moved, ""));
                }
                Assert.AreEqual(want, saved, name);
            }
        }

        /// <summary>FEAT-595: a save with no pieces reads the helmet and gloves, and a preset keeps the pieces picked</summary>
        [Test]
        public void OutfitPiecesDefaultAndSurviveAPreset()
        {
            var s = Game.UI.Settings.Defaults();
            Assert.IsFalse(s.Outfit.Has("head"), "the defaults save as TS's");
            Assert.AreEqual("helmet", SettingsRows.ById("outfit.head").get(s));
            Assert.AreEqual("gloves", SettingsRows.ById("outfit.hands").get(s));
            var old = FromJson("{\"outfit\":{\"jacket\":\"#ef4444\"}}");
            Assert.AreEqual("helmet", SettingsRows.ById("outfit.head").get(old), "an old save");
            SettingsRows.ById("outfit.model").set(s, "original"); // v4's hats and mitts come with its file
            SettingsRows.ById("outfit.head").set(s, "beanie");
            SettingsRows.ById("outfit.hands").set(s, "mitts");
            SettingsRows.ById("outfit.preset").set(s, "Neon 90s");
            Assert.AreEqual("beanie", SettingsRows.ById("outfit.head").get(s), "the preset kept the head");
            Assert.AreEqual("mitts", SettingsRows.ById("outfit.hands").get(s));
            Assert.AreEqual("Neon 90s", SettingsRows.ById("outfit.preset").get(s), "and still reads as the preset");
            Assert.AreEqual("baggy", SettingsRows.ById("outfit.bottom").get(Game.UI.Settings.Defaults()), "FEAT-596: baggy by default");
            Assert.AreEqual(false, SettingsRows.ById("outfit.onePiece").get(Game.UI.Settings.Defaults()));
        }

        static string[] Offered(string row, Game.UI.Settings s) => SettingsRows.ById(row).opts(s).Select(o => (string)o.v).ToArray();
        /// <summary>the model saved in the outfit, null when there is none, as in TS's defaults</summary>
        static object Model(Game.UI.Settings s) => s.Outfit["model"];

        /// <summary>Original, v4 and the gear room's people, and each piece row lists only what the body can wear</summary>
        [Test]
        public void RiderModelsAreOriginalV4AndThePeople()
        {
            var s = Game.UI.Settings.Defaults();
            var model = SettingsRows.ById("outfit.model");
            Assert.AreEqual(new[] { "original", "v4", "local", "friend", "mate" }, Offered("outfit.model", s));
            Assert.AreEqual("v4", model.get(s), "a new player's rider");
            Assert.IsNull(Model(s), "not in TS's outfit until picked");
            model.set(s, "original");
            Assert.AreEqual(new[] { "helmet", "beanie", "hood", "bare" }, Offered("outfit.head", s), "Original wears every piece");
            Assert.AreEqual(new[] { "shell", "puffy", "hoodie", "tallTee" }, Offered("outfit.top", s));
            Assert.AreEqual(new[] { "baggy", "shell", "slim" }, Offered("outfit.bottom", s));

            model.set(s, "v4");
            Assert.AreEqual(("v4", "v4"), (Model(s), model.get(s)));
            SettingsRows.ById("outfit.preset").set(s, "Forest");
            Assert.AreEqual("v4", model.get(s), "a preset keeps the model");
            model.set(s, "original");
            Assert.AreEqual("original", Model(s));
        }

        [Test]
        public void APieceTheBodyCannotWearIsNotOffered()
        {
            var was = RiderPieces.ModelVariants;
            try
            {
                RiderPieces.ModelVariants = m => m == RiderModel.V4 ? (true, true) : (false, false);
                var s = Game.UI.Settings.Defaults();
                foreach (var (k, v) in new[] { ("head", "hood"), ("hands", "mitts"), ("top", "tallTee"), ("bottom", "slim") })
                    SettingsRows.ById("outfit." + k).set(s, v);
                SettingsRows.ById("outfit.model").set(s, "v4");
                Assert.AreEqual(new[] { "helmet", "beanie" }, Offered("outfit.head", s), "no hood or bare on the model");
                Assert.AreEqual(new[] { "gloves", "mitts" }, Offered("outfit.hands", s));
                Assert.AreEqual(new[] { "shell" }, Offered("outfit.top", s), "no puffy or tall tee: one fit");
                Assert.AreEqual(new[] { "baggy" }, Offered("outfit.bottom", s));
                Assert.AreEqual(("helmet", "mitts", "shell", "baggy"),
                    (SettingsRows.ById("outfit.head").get(s), SettingsRows.ById("outfit.hands").get(s), SettingsRows.ById("outfit.top").get(s),
                        SettingsRows.ById("outfit.bottom").get(s)), "a piece it cannot wear shows as the rig's fallback");
                SettingsRows.ById("outfit.model").set(s, "original");
                Assert.AreEqual(("hood", "tallTee", "slim"), (SettingsRows.ById("outfit.head").get(s), SettingsRows.ById("outfit.top").get(s),
                    SettingsRows.ById("outfit.bottom").get(s)), "Original again: the saved pieces were kept");
            }
            finally { RiderPieces.ModelVariants = was; }
        }

        [TestCase("v1")]
        [TestCase("v2")]
        [TestCase("v4")]
        public void ASavedEarlierModelRidesAsV4(string saved)
        {
            var s = Game.UI.Settings.Defaults();
            s.Outfit["model"] = saved;
            Assert.AreEqual("v4", SettingsRows.ById("outfit.model").get(s), "the picker shows it");
            Assert.AreEqual(RiderModel.V4, RiderLook.FromOutfit(s.Outfit).Model, "and the rig builds it");
        }

        /// <summary>every valued row, changed to a value other than its default, is still that value after a save to disk and a fresh load</summary>
        [Test]
        public void EverySettingPersists()
        {
            string dir = Path.Combine(Path.GetTempPath(), "sba-settings-" + Guid.NewGuid().ToString("N"));
            try
            {
                var s = Game.UI.Settings.Defaults();
                var want = new Dictionary<string, string>();
                foreach (var r in SettingsRows.All.Where(r => r.valued && !r.external && r.id != "gfx" && r.id != "feel" && r.id != "outfit.preset" && r.id != "quality"))
                {
                    object v = r.get(s), nv;
                    if (r.kind == RowKind.toggle) nv = !(v is bool b && b);
                    else if (r.kind == RowKind.slider) nv = Math.Abs((double)v - r.min) > 1e-9 ? r.min : r.max;
                    else if (r.kind == RowKind.color) nv = "#123456";
                    else if (r.id == "outfit.model") nv = "original"; // not a person: he brings his own outfit, below
                    else { var o = r.opts(s); nv = o[(SettingsRows.IndexOf(o, v) + 1) % o.Length].v; }
                    r.set(s, nv);
                    want[r.id] = SettingsRows.Str(nv);
                }
                Assert.Greater(want.Count, 60);
                s.Save(new FileSaveStore(dir));
                var back = Game.UI.Settings.Load(new FileSaveStore(dir));
                void AllAsWanted(string when)
                {
                    foreach (var kv in want)
                        Assert.AreEqual(kv.Value, SettingsRows.Str(SettingsRows.ById(kv.Key).get(back)), kv.Key + when);
                }
                AllAsWanted("");
                Assert.AreEqual(s.json, back.json);
                // a person's own outfit and lens go over the player's, through a save, and every row is the player's again after him
                var model = SettingsRows.ById("outfit.model");
                model.set(back, "local");
                back.Save(new FileSaveStore(dir));
                back = Game.UI.Settings.Load(new FileSaveStore(dir));
                Assert.AreEqual(("local", RiderPeople.Of(RiderModel.Local).Lens), (model.get(back), back.GoggleLens));
                model.set(back, want["outfit.model"]);
                AllAsWanted(" after riding as a person");
                // the key and controller slots
                var keys = back.KeyMap["left"];
                keys[0] = "KeyJ";
                back.Save(new FileSaveStore(dir));
                Assert.AreEqual(new[] { "KeyJ", "ArrowLeft" }, Game.UI.Settings.Load(new FileSaveStore(dir)).keys("left").ToArray());
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        /// <summary>each setting the TS README names, by the label it has on the settings screen</summary>
        static readonly (string where, string label)[] Readme =
        {
            ("Gameplay", "Feel"), ("Gameplay", "Press balance"), ("Gameplay", "Fall line"), ("Gameplay", "Jump height"), ("Gameplay", "Stance"), ("Gameplay", "Ride"), ("Gameplay", "Time trials"),
            ("Gameplay", "Outrun difficulty"), ("Gameplay", "Outrun escape"), ("Gameplay", "Outrun gentle"), ("Gameplay", "Export saves"),
            ("Controls", "Keys"), ("Controls", "Vibration"), ("Controls", "Vibration strength"), ("Controls", "Test vibration"), ("Controls", "Stick dead zone"), ("Controls", "Trigger dead zone"),
            ("Controls", "Look speed"), ("Controls", "Invert look Y"), ("Controls", "Buttons"), ("Controls", "Input display"),
            ("Controls", "Adaptive triggers"), ("Controls", "Lightbar"), ("Controls", "Gyro look"), ("Controls", "Gyro speed"),
            ("Camera", "Goggle lens"), ("Camera", "Goggle frame"), ("Camera", "See-through trees"), ("Camera", "Camera shake"), ("Camera", "Speed lines"), ("Camera", "Widen view with speed"), ("Camera", "First person shake"), ("Camera", "Default camera"),
            ("Graphics", "Preset"), ("Graphics", "Frame cap"), ("Graphics", "Show frame rate"), ("Graphics", "Detail"), ("Graphics", "Shadows"), ("Graphics", "Cascaded shadows (beta)"), ("Graphics", "Trees"), ("Graphics", "Forest"),
            ("Graphics", "Display mode"), ("Graphics", "Screen resolution"), ("Graphics", "Render scale"), ("Graphics", "Snow dents"), ("Graphics", "Apply"), ("Graphics", "Cache resort files"), ("Graphics", "Keep built resort data"), ("Graphics", "Built resort data"),
            ("Conditions", "Weather"), ("Conditions", "Valley fog"), ("Conditions", "Snow conditions"), ("Conditions", "New snow"), ("Conditions", "Time of day"),
            ("Map and world", "Units"), ("Audio", "Station"), ("Accessibility", "UI scale"), ("Accessibility", "Reduce motion"), ("Launcher", "Browser"),
        };

        [Test]
        public void EveryReadmeSettingExists()
        {
            foreach (var (where, label) in Readme)
            {
                var r = SettingsRows.All.FirstOrDefault(x => x.label == label && SettingsRows.CatLabel(SettingsRows.CatOf(x)) == where);
                Assert.NotNull(r, $"Settings > {where} > {label}");
            }
        }

        /// <summary>Gameplay > Saves: the browser export imports, Export writes the same format, and that imports into a fresh store as the same saves</summary>
        [Test]
        public void ExportImportRoundTrips()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sba-saves-" + Guid.NewGuid().ToString("N"));
            try
            {
                var a = new FileSaveStore(Path.Combine(tmp, "a"));
                string browser = Path.Combine(fixtureDir, "..", "saves", "snowboardanywhere-saves-synth.json");
                StringAssert.StartsWith("8 imported, 0 kept", SavesIO.Import(browser, a));
                string status = SavesIO.Export(a, Path.Combine(tmp, "exports"));
                StringAssert.StartsWith("8 saves exported to ", status);
                string file = status.Substring("8 saves exported to ".Length);
                var b = new FileSaveStore(Path.Combine(tmp, "b"));
                StringAssert.StartsWith("8 imported, 0 kept", SavesIO.Import(file, b));
                foreach (var p in Directory.GetFiles(a.dir))
                    Assert.AreEqual(File.ReadAllText(p), File.ReadAllText(Path.Combine(b.dir, Path.GetFileName(p))), Path.GetFileName(p));
                StringAssert.StartsWith("8 imported, 0 kept", SavesIO.Import(file, new MemorySaveStore()));
                // the bests stay (equal, not better); the day totals, records, favourites and starts are the file's again
                StringAssert.StartsWith("4 imported, 4 kept", SavesIO.Import(file, b));
                StringAssert.StartsWith("Not imported", SavesIO.Import(Path.Combine(fixtureDir, "settings-ts.json"), b));
                StringAssert.StartsWith("No file", SavesIO.Import(Path.Combine(tmp, "none.json"), b));
            }
            finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); }
        }

        /// <summary>
        /// TS saveexportcheck: Export writes one file named by its date, in the browser export's format (version 1, an
        /// ISO date), with every save as stored (values parsed, a ghost's samples intact, a value that is not JSON kept
        /// as its string), a legacy ghost key as it is, and nothing that is not a save
        /// </summary>
        [Test]
        public void ExportWritesEverySaveAsStoredAndNothingElse()
        {
            string tmp = Path.Combine(Path.GetTempPath(), "sba-export-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new FileSaveStore(Path.Combine(tmp, "saves"));
                string samples = "[" + string.Join(",", Enumerable.Range(0, 31).Select(i =>
                    $"{{\"t\":{GameJson.Number(i / 10.0)},\"x\":{i},\"y\":{-2 * i},\"z\":{900 - i}," +
                    "\"h\":0.5,\"lg\":0,\"e\":0,\"f\":1}")) + "]";
                var saves = new Dictionary<string, string>
                {
                    ["ghost:synth:course-a:real"] =
                        $"{{\"time\":3,\"splits\":[1.5],\"samples\":{samples}," +
                        "\"date\":\"2026-11-20T10:00:00.000Z\",\"jumpMode\":\"real\"}",
                    ["ghost:synth:course-b"] = "{\"time\":9.5,\"splits\":[],\"samples\":[],\"date\":\"2026-10-01T10:00:00.000Z\"}",
                    ["outrun:synth:normal:base"] = "{\"score\":1234,\"time\":61.2,\"date\":\"2026-11-21\"}",
                    ["pressBest:synth"] = "4.25",
                    ["spawn:synth"] = "{\"x\":10,\"y\":20,\"h\":1}",
                    ["spawn:other"] = "not json",
                    ["run-pbs"] = "{\"Main Street\":{\"time\":80.5,\"speed\":21.3}}",
                    ["session-day"] = "{\"date\":\"2099-1-1\",\"vertical\":500,\"runs\":2,\"lifts\":1}",
                    ["favoriteResorts"] = "[\"synth\"]",
                };
                foreach (var kv in saves) store.setItem(kv.Key, kv.Value);
                store.setItem("settings", "{\"fov\":70}");
                store.setItem("lastPack", "\"not-a-save\"");
                store.setItem("releaseToasts", "[\"x\"]");

                var at = new DateTime(2026, 12, 21, 23, 59, 58, 125, DateTimeKind.Utc);
                string status = SavesIO.Export(store, Path.Combine(tmp, "exports"), at);
                string path = Path.Combine(tmp, "exports", "snowboardanywhere-saves-2026-12-21.json");
                Assert.AreEqual($"9 saves exported to {path}", status, "one file named by the date; the row says how many");

                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var file = doc.RootElement;
                Assert.AreEqual("snowboardanywhere-saves", file.GetProperty("format").GetString());
                Assert.AreEqual(1, file.GetProperty("version").GetInt32());
                Assert.AreEqual("2026-12-21T23:59:58.125Z", file.GetProperty("exported").GetString());
                var got = file.GetProperty("saves");
                CollectionAssert.AreEquivalent(saves.Keys, got.EnumerateObject().Select(p => p.Name), "every save, and nothing else");
                foreach (var kv in saves)
                {
                    var g = got.GetProperty(kv.Key);
                    if (kv.Value == "not json")
                    {
                        Assert.AreEqual("not json", g.GetString(), "a value that is not JSON stays its string");
                        continue;
                    }
                    using var want = JsonDocument.Parse(kv.Value);
                    Assert.AreEqual(JsonSerializer.Serialize(want.RootElement), JsonSerializer.Serialize(g), $"{kv.Key} as stored");
                }
                var ghost = got.GetProperty("ghost:synth:course-a:real");
                Assert.AreEqual(31, ghost.GetProperty("samples").GetArrayLength(), "the ghost's samples intact");
            }
            finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); }
        }

        [Test]
        public void PresetsAreTs()
        {
            var p = fx.GetProperty("presets");
            foreach (var g in p.GetProperty("gfx").EnumerateObject())
            {
                var s = Game.UI.Settings.Defaults();
                SettingsRows.ApplyGfxPreset(s, g.Name);
                foreach (var f in g.Value.EnumerateObject())
                    Assert.AreEqual(JsStr(f.Value), f.Name == "of" ? SettingsRows.GfxPresetOf(s) : SettingsRows.Str(s[f.Name]), $"{g.Name}.{f.Name}");
            }
            foreach (var g in p.GetProperty("feel").EnumerateObject())
            {
                var s = Game.UI.Settings.Defaults();
                SettingsRows.ApplyFeelPreset(s, g.Name);
                foreach (var f in g.Value.EnumerateObject())
                    Assert.AreEqual(JsStr(f.Value), f.Name == "of" ? SettingsRows.FeelPresetOf(s) : SettingsRows.Str(s[f.Name]), $"{g.Name}.{f.Name}");
            }
            var c = Game.UI.Settings.Defaults(); c["treeDensity"] = 0.65;
            Assert.AreEqual(p.GetProperty("customGfx").GetString(), SettingsRows.GfxPresetOf(c));
            c = Game.UI.Settings.Defaults(); c["pressBalance"] = "hard";
            Assert.AreEqual(p.GetProperty("customFeel").GetString(), SettingsRows.FeelPresetOf(c));
            CollectionAssert.AreEqual(fx.GetProperty("heldFields").EnumerateArray().Select(x => x.GetString()), SettingsRows.HELD_FIELDS);
        }

        [Test]
        public void KeysAreTs()
        {
            foreach (var k in fx.GetProperty("keyNames").EnumerateObject()) Assert.AreEqual(k.Value.GetString(), Game.UI.Settings.KeyName(k.Name), k.Name);
            string groups((string group, (string action, string label)[] list)[] g) =>
                GameJson.Write(g.Select(x => new object[] { x.group, x.list.Select(a => new[] { a.action, a.label }) }));
            Assert.AreEqual(fx.GetProperty("keyGroups").GetRawText().Replace("\n", "").Replace(" ", ""), groups(Game.UI.Settings.KEY_GROUPS).Replace(" ", ""));
            Assert.AreEqual(fx.GetProperty("padGroups").GetRawText().Replace("\n", "").Replace(" ", ""), groups(Game.UI.Settings.PAD_GROUPS).Replace(" ", ""));
        }

        /// <summary>no preset's helmet reads as the rider's skin (RiderRig's skin material), and the crowd wears the same Forest</summary>
        [Test]
        public void NoHelmetLooksLikeSkin()
        {
            const string skin = "#d9b08c";
            static int[] Rgb(string hex) => new[] { 1, 3, 5 }.Select(i => Convert.ToInt32(hex.Substring(i, 2), 16)).ToArray();
            foreach (var p in Game.UI.Settings.OUTFIT_PRESETS)
            {
                double off = Math.Sqrt(Rgb(p.Value["helmet"]).Zip(Rgb(skin), (a, b) => (double)(a - b) * (a - b)).Sum());
                Assert.That(off, Is.GreaterThan(80), p.Key);
            }
        }

        [Test]
        public void ASavedForestGetsItsNewHelmetAndStaysForest()
        {
            const string old = "\"jacket\":\"#2f6b3a\",\"pants\":\"#3b2f2f\",\"helmet\":\"#d9b08c\",\"board\":\"#8b5a2b\"";
            var forest = FromJson($"{{\"v\":1,\"outfit\":{{{old},\"gloves\":\"#3b2f2f\",\"model\":\"v3\"}}}}");
            Assert.AreEqual("Forest", SettingsRows.ById("outfit.preset").get(forest));
            Assert.AreEqual(Game.UI.Settings.OUTFIT_PRESETS["Forest"]["helmet"], forest.Outfit["helmet"]);
            Assert.AreEqual("v3", forest.Outfit["model"], "the rest of the outfit is kept");
            var own = FromJson($"{{\"v\":1,\"outfit\":{{{old},\"gloves\":\"#ffffff\"}}}}");
            Assert.AreEqual("#d9b08c", own.Outfit["helmet"], "an outfit of your own keeps the tan you picked");
        }

        [Test]
        public void TheRailKeysAreUnitysOwnUntilRebound()
        {
            var s = FromJson(Game.UI.Settings.Defaults().json);
            Assert.AreEqual(("Digit1", "Digit3"), (s.keys("acrossLeft").Single(), s.keys("acrossRight").Single()), "a saved map from before them");
            Assert.AreEqual((Game.UI.Settings.PAD.LT, Game.UI.Settings.PAD.RT), (s.padKeys("acrossLeft").Single(), s.padKeys("acrossRight").Single()));
            Assert.IsFalse(s.json.Contains("across"), "not in TS's keys");
            s.KeyMap["acrossLeft"] = new List<string> { "KeyV" };
            s.PadMap["acrossRight"] = new List<int>();
            s = FromJson(s.json);
            Assert.AreEqual("KeyV", s.keys("acrossLeft").Single(), "rebound and saved");
            Assert.IsEmpty(s.padKeys("acrossRight"), "cleared stays cleared");
            Assert.IsEmpty(s.keys("noSuchAction"));
        }

        [Test]
        public void ATakeWearsItsOutfitsPresetName()
        {
            var neon = Game.UI.Settings.OutfitOf(Game.UI.Settings.OUTFIT_PRESETS["Neon 90s"]);
            neon["model"] = "v4";
            Assert.AreEqual("Neon 90s", Game.UI.Settings.PresetName(neon), "matched on the preset's colours, the model aside");
            neon["jacket"] = "#123456";
            Assert.AreEqual("Classic red", Game.UI.Settings.PresetName(neon), "a custom outfit");
            Assert.AreEqual("Classic red", Game.UI.Settings.PresetName(null));
        }
    }
}

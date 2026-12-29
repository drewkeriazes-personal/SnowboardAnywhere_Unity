using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.App;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>
    /// What the settings make of the ride (RideSettings, TS Session applySettings): every row's mapping, and a saved value
    /// this build does not know reading as the row's default.
    /// </summary>
    public class RideSettingsTests
    {
        static Game.UI.Settings S() => Game.UI.Settings.Defaults();
        static RideSettings Ride(Game.UI.Settings s) => RideSettings.From(s);

        static RideSettings With(string key, object value)
        {
            var s = S();
            s[key] = value;
            return Ride(s);
        }

        static OutrunConfig Outrun(string key, object value)
        {
            var s = S();
            s.obj("outrun")[key] = value;
            return Ride(s).Outrun;
        }

        static (OutrunDifficulty, Escape, bool) Fields(OutrunConfig c) => (c.difficulty, c.escape, c.gentle);
        static readonly (OutrunDifficulty, Escape, bool) OutrunDefaults = (OutrunDifficulty.normal, Escape.@base, false);

        [Test]
        public void DefaultsReadAsTs()
        {
            var r = Ride(S());
            Assert.AreEqual(PressMode.On, r.PressMode);
            Assert.False(r.Goofy);
            Assert.AreEqual(1.0, r.FallLine);
            Assert.AreEqual(JumpMode.Real, r.JumpMode);
            Assert.AreEqual(Discipline.Board, r.Discipline);
            Assert.AreEqual((0.8, false, true), (r.RumbleStrength, r.PadTriggers, r.PadLightbar));
            Assert.AreEqual((false, 1.0, false), (r.Gyro, r.GyroSpeed, r.InvertLookY));
            Assert.AreEqual((0.12f, 0.3f, false), (r.StickDeadZone, r.TriggerDeadZone, r.InvertSteer));
            Assert.AreEqual(OutrunDefaults, Fields(r.Outrun));
        }

        [TestCase("{\"v\":1,\"padDead\":0.18}", 0.12)]
        [TestCase("{\"v\":1}", 0.12)]
        [TestCase("{\"v\":1,\"padDead\":0.25}", 0.25)]
        [TestCase("{\"v\":1,\"padDead\":0.18,\"stickDeadDefault\":2}", 0.18)]
        [TestCase(null, 0.12)]
        public void ASaveOnTheOldStickDeadZoneMovesOnceAndAPickStays(string saved, double expected)
        {
            var store = new MemorySaveStore();
            if (saved != null) store.setItem("settings", saved);
            var s = Game.UI.Settings.Load(store);
            Assert.AreEqual((float)expected, Ride(s).StickDeadZone);
            s["padDead"] = 0.18; s.Save(store);
            Assert.AreEqual(0.18f, Ride(Game.UI.Settings.Load(store)).StickDeadZone, "picked again");
        }

        [TestCase("on", PressMode.On)]
        [TestCase("easy", PressMode.Easy)]
        [TestCase("hard", PressMode.Hard)]
        [TestCase("off", PressMode.Off)]
        public void PressBalance(string saved, PressMode expected) => Assert.AreEqual(expected, With("pressBalance", saved).PressMode);

        [TestCase("real", 1.0)]
        [TestCase("assist", 0.5)]
        [TestCase("off", 0.0)]
        public void FallLine(string saved, double expected) => Assert.AreEqual(expected, With("fallLine", saved).FallLine);

        [TestCase("real", JumpMode.Real)]
        [TestCase("arcade", JumpMode.Arcade)]
        public void JumpHeight(string saved, JumpMode expected) => Assert.AreEqual(expected, With("jumpMode", saved).JumpMode);

        [TestCase("board", Discipline.Board)]
        [TestCase("ski", Discipline.Ski)]
        public void RideRow(string saved, Discipline expected) => Assert.AreEqual(expected, With("discipline", saved).Discipline);

        [TestCase("chill", OutrunDifficulty.chill)]
        [TestCase("normal", OutrunDifficulty.normal)]
        [TestCase("skifree", OutrunDifficulty.skifree)]
        public void OutrunDifficultyRow(string saved, OutrunDifficulty expected) =>
            Assert.AreEqual(expected, Outrun("difficulty", saved).difficulty);

        [Test]
        public void EveryOtherRowMaps()
        {
            Assert.True(With("stance", "goofy").Goofy);
            Assert.False(With("stance", "regular").Goofy);
            Assert.True(With("padTriggers", true).PadTriggers);
            Assert.False(With("padLightbar", false).PadLightbar);
            Assert.True(With("padGyro", true).Gyro);
            Assert.AreEqual(2.5, With("gyroSens", 2.5).GyroSpeed);
            Assert.True(With("invertLookY", true).InvertLookY);
            Assert.AreEqual(0.25f, With("padDead", 0.25).StickDeadZone);
            Assert.AreEqual(0.5f, With("padTrigDead", 0.5).TriggerDeadZone);
            Assert.True(With("invertSteer", true).InvertSteer);
            Assert.AreEqual(Escape.endless, Outrun("escape", "endless").escape);
            Assert.AreEqual(Escape.@base, Outrun("escape", "base").escape);
            Assert.True(Outrun("gentle", true).gentle);
        }

        /// <summary>TS padFx.strength = rumble ? vibration : 0</summary>
        [Test]
        public void PadFeedbackSettings()
        {
            var s = S();
            s["vibration"] = 0.35;
            Assert.AreEqual(0.35, Ride(s).RumbleStrength, "the strength slider");
            s["rumble"] = false;
            Assert.AreEqual(0.0, Ride(s).RumbleStrength, "Vibration off");
        }

        [Test]
        public void OutrunDifficultyFallsBack()
        {
            Assert.AreEqual(OutrunDifficulty.chill, Outrun("difficulty", "Chill").difficulty, "a known name in any case");
            Assert.AreEqual(OutrunDifficulty.normal, Outrun("difficulty", "hard").difficulty, "no such difficulty");
            Assert.AreEqual(OutrunDifficulty.normal, Outrun("difficulty", 42.0).difficulty, "a JSON number");
            Assert.AreEqual(OutrunDifficulty.normal, Outrun("difficulty", "42").difficulty, "a number string");
        }

        [TestCase("insane")]
        [TestCase("")]
        [TestCase("1")]
        [TestCase(" 1")]
        [TestCase(7.0)]
        [TestCase(true)]
        [TestCase(null)]
        public void UnknownValuesReadAsDefaults(object saved)
        {
            Assert.AreEqual(PressMode.On, With("pressBalance", saved).PressMode);
            Assert.False(With("stance", saved).Goofy);
            Assert.AreEqual(1.0, With("fallLine", saved).FallLine);
            Assert.AreEqual(JumpMode.Real, With("jumpMode", saved).JumpMode);
            Assert.AreEqual(Discipline.Board, With("discipline", saved).Discipline);
            Assert.AreEqual(OutrunDifficulty.normal, Outrun("difficulty", saved).difficulty);
            Assert.AreEqual(Escape.@base, Outrun("escape", saved).escape);
            Assert.AreEqual(saved is true, Outrun("gentle", saved).gentle, "gentle is a bool row: true is a real value, anything else reads false");
        }

        [Test]
        public void AnyCaseForEveryRow()
        {
            Assert.AreEqual(PressMode.Easy, With("pressBalance", "EASY").PressMode);
            Assert.True(With("stance", "Goofy").Goofy);
            Assert.AreEqual(0.5, With("fallLine", "Assist").FallLine);
            Assert.AreEqual(0.0, With("fallLine", "OFF").FallLine);
            Assert.AreEqual(JumpMode.Arcade, With("jumpMode", "ARCADE").JumpMode);
            Assert.AreEqual(Discipline.Ski, With("discipline", "Ski").Discipline);
            Assert.AreEqual(Escape.endless, Outrun("escape", "Endless").escape);
        }

        [Test]
        public void MissingOutrunReadsDefaults()
        {
            void Defaults(RideSettings r, string why) => Assert.AreEqual(OutrunDefaults, Fields(r.Outrun), why);
            Defaults(With("outrun", null), "no outrun object");
            Defaults(With("outrun", 5.0), "not an object");
            Defaults(With("outrun", new Dictionary<string, object>()), "no keys");
            Assert.AreEqual(OutrunDifficulty.skifree,
                With("outrun", new Dictionary<string, object> { ["difficulty"] = "skifree" }).Outrun.difficulty, "the keys it has");
        }

        [Test]
        public void EachCallIsAFreshOutrunConfig()
        {
            var s = S();
            var first = Ride(s).Outrun;
            first.difficulty = OutrunDifficulty.skifree;
            Assert.AreEqual(OutrunDifficulty.normal, Ride(s).Outrun.difficulty);
        }

        [Test]
        public void FeelPresetsReachTheRide()
        {
            var s = S();
            SettingsRows.ApplyFeelPreset(s, "arcade");
            var r = Ride(s);
            Assert.AreEqual((PressMode.Easy, 0.0, JumpMode.Arcade), (r.PressMode, r.FallLine, r.JumpMode));
            SettingsRows.ApplyFeelPreset(s, "realistic");
            r = Ride(s);
            Assert.AreEqual((PressMode.On, 1.0, JumpMode.Real), (r.PressMode, r.FallLine, r.JumpMode));
        }

        [Test]
        public void CommandLineRiderReachesTheRide()
        {
            var s = ResortChoice.WithCommandLine(S(), GameOptions.Parse(new[] { "-rider", "ski", "-stance", "goofy" }));
            var r = Ride(s);
            Assert.AreEqual(Discipline.Ski, r.Discipline);
            Assert.True(r.Goofy);
        }
    }
}

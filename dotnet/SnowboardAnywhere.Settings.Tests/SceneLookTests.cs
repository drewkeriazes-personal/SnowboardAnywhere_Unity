using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>What the settings and the command line make of the ride scene (SceneLook, TS Session applySettings and applySun).</summary>
    public class SceneLookTests
    {
        static Game.UI.Settings S() => Game.UI.Settings.TsDefaults();
        static GameOptions None => new GameOptions();
        static GameOptions Args(params string[] a) => GameOptions.Parse(a);

        [Test]
        public void DefaultsLook()
        {
            var l = SceneLook.Of(S(), None, null);
            Assert.AreEqual(CameraMode.chase, l.StartCamera);
            Assert.AreEqual(68f, l.Fov);
            Assert.AreEqual(122.0, l.FpFov);
            Assert.AreEqual("rose", l.Lens);
            Assert.AreEqual(0.6f, l.TreeDensity);
            Assert.True(l.Deform);
            Assert.True(l.SnowGlare);
            Assert.True(l.TreeLod0);
            Assert.AreEqual(FlakeDetail.Medium, l.Flakes);
            Assert.AreEqual(SkyClock.Mode.Pack, l.Clock);
            Assert.IsNull(l.Hour);
            Assert.AreEqual(2, l.Month);
            Assert.AreEqual(Cover.Scattered, l.Cover);
            Assert.AreEqual(SnowDay.mid, l.Day);
            Assert.AreEqual(0, l.NewSnow);
            Assert.AreEqual(0.8f, l.BodySway);
        }

        [Test]
        public void EachFieldOfViewMovesItsOwnCamera()
        {
            var s = S();
            s["fov"] = 90.0;
            s["fpFov"] = 110.0;
            var l = SceneLook.Of(s, None, null);
            Assert.AreEqual((90f, 110.0), (l.Fov, l.FpFov));
        }

        [Test]
        public void TheBodySwaysAsItsRowsSay()
        {
            var s = S();
            s["bodySwayTime"] = 0.5;
            Assert.AreEqual(0.5f, SceneLook.Of(s, None, null).BodySway);
            s["bodySwayTime"] = 9.0; // a hand edit
            Assert.AreEqual(1f, SceneLook.Of(s, None, null).BodySway);
            s["bodySway"] = false;
            Assert.AreEqual(0f, SceneLook.Of(s, None, null).BodySway);
        }

        /// <summary>a saved camera or snow day reads by its name in any case; a number or an unknown name is the default</summary>
        [Test]
        public void SavedNamesOnly()
        {
            SceneLook Look(string key, string value)
            {
                var s = S();
                s[key] = value;
                return SceneLook.Of(s, None, null);
            }
            Assert.AreEqual(CameraMode.chase, Look("camera", "5").StartCamera);
            Assert.AreEqual(CameraMode.fp, Look("camera", "FP").StartCamera);
            Assert.AreEqual(CameraMode.helmet, Look("camera", "helmet").StartCamera);
            Assert.AreEqual(SnowDay.mid, Look("snowDay", "9").Day);
            Assert.AreEqual(SnowDay.mid, Look("snowDay", "slush").Day);
            Assert.AreEqual(SnowDay.spring, Look("snowDay", "Spring").Day);
        }

        /// <summary>the What's new page's night: over the saved hour, under the menu shot's and the replay viewer's</summary>
        [Test]
        public void NightHeldForTheRideLeavesTheSettingAlone()
        {
            var s = S();
            s["timeOfDay"] = 9.5;
            var l = SceneLook.Of(s, None, null, night: true);
            Assert.AreEqual((SkyClock.Mode.Hour, SkyClock.Preset.Night), (l.Clock, l.Preset));
            Assert.AreEqual(9.5, s["timeOfDay"]);
            Assert.AreEqual(15.0, SceneLook.Of(s, None, 15, night: true).Hour);
            Assert.AreEqual(SkyClock.Preset.None, SceneLook.Of(s, None, null, ShotConditions.Default, true).Preset);
        }

        [Test]
        public void ReduceMotionStopsBothShakes()
        {
            var s = S();
            s["camShake"] = true;
            s["fpShake"] = 0.5;
            var l = SceneLook.Of(s, None, null);
            Assert.True(l.CamShake);
            Assert.True(l.GrindCam, "on unless saved off");
            Assert.AreEqual(0.5f, l.FpShake);
            s["reduceMotion"] = true;
            l = SceneLook.Of(s, None, null);
            Assert.False(l.CamShake);
            Assert.False(l.GrindCam);
            Assert.AreEqual(0f, l.FpShake);
        }

        [Test]
        public void TreeDensitiesClamp()
        {
            var s = S();
            s["treeDensity"] = 0.1;
            s["forestDensity"] = 1.4;
            var l = SceneLook.Of(s, None, null);
            Assert.AreEqual(0.25f, l.TreeDensity);
            Assert.AreEqual(1f, l.Forest);
            s["treeDensity"] = 3.0;
            s["forestDensity"] = -1.0;
            l = SceneLook.Of(s, None, null);
            Assert.AreEqual(1f, l.TreeDensity);
            Assert.AreEqual(0f, l.Forest);
        }

        [Test]
        public void QualityDrivesFlakesDeformAndNearTrees()
        {
            var s = S();
            s["quality"] = "high";
            Assert.AreEqual(FlakeDetail.High, SceneLook.Of(s, None, null).Flakes);
            s["quality"] = "low";
            var l = SceneLook.Of(s, None, null);
            Assert.AreEqual(FlakeDetail.Low, l.Flakes);
            Assert.False(l.Deform, "no dents on Low");
            Assert.False(l.SnowGlare, "no glow on Low");
            Assert.True(l.TreeLod0, "Low alone keeps the near cards");
            Assert.False(SceneLook.Of(s, Args("-lowgfx"), null).TreeLod0, "-lowgfx on Low drops them");
            s["quality"] = "medium";
            Assert.False(SceneLook.Of(s, Args("-nodeform"), null).Deform);
            s["snowDeform"] = false;
            Assert.False(SceneLook.Of(s, None, null).Deform);
        }

        [Test]
        public void TheMountainsShadeWithTheShadowsSetting()
        {
            var s = S();
            foreach (string quality in new[] { "medium", "high" })
            {
                Game.UI.Settings.ApplyQuality(s, quality);
                Assert.True(SceneLook.Of(s, None, null).MountainShade, quality);
            }
            Assert.False(SceneLook.Of(s, Args("-nomountainshade"), null).MountainShade);
            s["shadows"] = false;
            Assert.False(SceneLook.Of(s, None, null).MountainShade, "Shadows off");
            Game.UI.Settings.ApplyQuality(s, "low");
            Assert.False(SceneLook.Of(s, None, null).MountainShade, "Low");
        }

        [Test]
        public void TheGogglesGlareUnlessSwitchedOff()
        {
            var s = S();
            Game.UI.Settings.ApplyQuality(s, "low");
            Assert.True(SceneLook.Of(s, None, null).GoggleGlare, "on Low too");
            Assert.False(SceneLook.Of(s, Args("-nogoggleglare"), null).GoggleGlare);
        }

        [Test]
        public void TheCloudsShadeAtEveryQuality()
        {
            var s = S();
            foreach (string quality in new[] { "low", "medium", "high" })
            {
                Game.UI.Settings.ApplyQuality(s, quality);
                Assert.True(SceneLook.Of(s, None, null).CloudShade, quality);
            }
            Assert.False(SceneLook.Of(s, Args("-nocloudshade"), null).CloudShade);
        }

        [Test]
        public void CommandLineOverTheSettings()
        {
            var s = S();
            s["camera"] = "far";
            Assert.AreEqual(CameraMode.far, SceneLook.Of(s, None, null).StartCamera);
            Assert.AreEqual(CameraMode.fp, SceneLook.Of(s, Args("-cam", "fp"), null).StartCamera);
            var eye = SceneLook.Of(s, Args("-cam", "eye"), null);
            Assert.AreEqual(CameraMode.far, eye.StartCamera, "eye is the still camera, not a start mode");
            s["camera"] = "drone";
            Assert.AreEqual(CameraMode.chase, SceneLook.Of(s, None, null).StartCamera, "an unknown camera");
            s["goggleLens"] = "blue";
            Assert.AreEqual("blue", SceneLook.Of(s, None, null).Lens);
            Assert.AreEqual("yellow", SceneLook.Of(s, Args("-lens", "yellow"), null).Lens);
            s["goggleLens"] = null;
            Assert.AreEqual("rose", SceneLook.Of(s, None, null).Lens);
            Assert.True(SceneLook.Of(s, Args("-roadsOnSnow"), null).RoadsOnSnow);
            Assert.True(SceneLook.Of(s, Args("-valleyfog"), null).ValleyFog);
        }

        [Test]
        public void ClockFromTimeOfDayOrTheReplay()
        {
            var s = S();
            Assert.AreEqual(SkyClock.Mode.Pack, SceneLook.Of(s, None, null).Clock);
            s["timeOfDay"] = "now";
            Assert.AreEqual(SkyClock.Mode.Now, SceneLook.Of(s, None, null).Clock);
            s["timeOfDay"] = 15.0;
            var l = SceneLook.Of(s, None, null);
            Assert.AreEqual((SkyClock.Mode.Hour, (double?)15.0), (l.Clock, l.Hour));
            s["timeOfDay"] = "now";
            l = SceneLook.Of(s, None, 9.5);
            Assert.AreEqual((SkyClock.Mode.Hour, (double?)9.5), (l.Clock, l.Hour), "the replay's hour over the setting");
            s["timeOfDay"] = "dusk";
            Assert.AreEqual(SkyClock.Mode.Pack, SceneLook.Of(s, None, null).Clock, "an unknown word: the pack's sun");
        }

        [Test]
        public void PresetsAndTheClocksSpeed()
        {
            var s = S();
            Assert.AreEqual((SkyClock.Preset.None, 0.0), (SceneLook.Of(s, None, null).Preset, SceneLook.Of(s, None, null).ClockSpeed), "a save without the clock: stopped");
            s["timeOfDay"] = Game.UI.SettingsRows.GoldenHour;
            var l = SceneLook.Of(s, None, null);
            Assert.AreEqual((SkyClock.Mode.Hour, (double?)null, SkyClock.Preset.GoldenHour), (l.Clock, l.Hour, l.Preset));
            s["timeOfDay"] = Game.UI.SettingsRows.Night;
            Assert.AreEqual(SkyClock.Preset.Night, SceneLook.Of(s, None, null).Preset);
            s["dayClock"] = 12.0;
            Assert.AreEqual(12.0, SceneLook.Of(s, None, null).ClockSpeed);
            s["dayClock"] = double.NaN;
            Assert.AreEqual(0.0, SceneLook.Of(s, None, null).ClockSpeed, "NaN: stopped");
            s["dayClock"] = -5.0;
            Assert.AreEqual(0.0, SceneLook.Of(s, None, null).ClockSpeed, "below 0: stopped");
        }

        [Test]
        public void MonthOutsideTheYearIsFebruary()
        {
            var s = S();
            s["month"] = 12.0;
            Assert.AreEqual(12, SceneLook.Of(s, None, null).Month);
            s["month"] = 13.0;
            Assert.AreEqual(2, SceneLook.Of(s, None, null).Month);
            s["month"] = 0.0;
            Assert.AreEqual(2, SceneLook.Of(s, None, null).Month);
        }

        [Test]
        public void WeatherFromTheCommandLineOrTheSetting()
        {
            var s = S();
            s["clouds"] = "storm";
            Assert.AreEqual(Cover.Storm, SceneLook.Of(s, None, null).Cover);
            Assert.AreEqual(Cover.Off, SceneLook.Of(s, Args("-weather", "clear"), null).Cover);
            s["clouds"] = "hail";
            Assert.AreEqual(Cover.Scattered, SceneLook.Of(s, None, null).Cover, "an unknown name");
        }

        [Test]
        public void SnowConditionsAndNewSnow()
        {
            var s = S();
            s["snowDay"] = "spring";
            Assert.AreEqual(SnowDay.spring, SceneLook.Of(s, None, null).Day);
            s["snowDay"] = "Mid";
            Assert.AreEqual(SnowDay.mid, SceneLook.Of(s, None, null).Day, "a saved name reads in any case");
            s["snowDay"] = "0";
            Assert.AreEqual(SnowDay.mid, SceneLook.Of(s, None, null).Day, "a number is not a saved name, so it reads the default (WireText.ParseOr)");
            foreach (var (name, cover) in new[] { ("none", 0.0), ("dusting", 0.25), ("6in", 0.6), ("powder", 1.0), ("blizzard", 0.0) })
            {
                s["newSnow"] = name;
                Assert.AreEqual(cover, SceneLook.Of(s, None, null).NewSnow, name);
            }
        }
    }
}

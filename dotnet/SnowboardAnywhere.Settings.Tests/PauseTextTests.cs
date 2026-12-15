using NUnit.Framework;
using SnowboardAnywhere.Game.UI;

namespace SnowboardAnywhere.Settings.Tests
{
    /// <summary>The pause menu's words (PauseText), as TS ui/PauseMenu.ts writes them.</summary>
    public class PauseTextTests
    {
        static PauseInfo Info() => new PauseInfo { resort = "Vail", place = "Born Free", mode = Mode.free };

        [Test]
        public void HeadNamesTheResortAndThePlace()
        {
            var i = Info();
            Assert.AreEqual("PAUSED · VAIL", PauseText.Eyebrow(i));
            Assert.AreEqual("BORN FREE", PauseText.Place(i));
            i.place = "";
            Assert.AreEqual("VAIL", PauseText.Place(i), "no place: the resort");
        }

        [Test]
        public void StatsOfARunGoing()
        {
            var i = Info();
            i.run = (65.25, 1609.34, 300, 20);
            Assert.AreEqual("<b>1:05.3</b> TIME    <b>1.00 mi</b> DISTANCE    <b>984 ft</b> VERTICAL    <b>45 mph</b> TOP SPEED    ",
                PauseText.Stats(i));
            i.metric = true;
            Assert.AreEqual("<b>1:05.3</b> TIME    <b>1.61 km</b> DISTANCE    <b>300 m</b> VERTICAL    <b>72 km/h</b> TOP SPEED    ",
                PauseText.Stats(i));
        }

        [Test]
        public void StatsWithNoRunGoing()
        {
            var i = Info();
            Assert.AreEqual("No run going.    ", PauseText.Stats(i));
            i.dayRuns = 1;
            i.dayVertical = 1000;
            Assert.AreEqual("No run going.    <b>1</b> RUN TODAY    <b>3,281 ft</b> VERTICAL TODAY    ", PauseText.Stats(i));
            i.dayRuns = 2;
            StringAssert.Contains("<b>2</b> RUNS TODAY", PauseText.Stats(i));
        }

        [Test]
        public void ModeLabelNamesTheCourse()
        {
            var i = Info();
            Assert.AreEqual("Free ride", PauseText.ModeLabel(i));
            i.mode = Mode.outrun;
            Assert.AreEqual("Outrun", PauseText.ModeLabel(i));
            i.mode = Mode.trial;
            i.course = "born-free";
            Assert.AreEqual("Time trial", PauseText.ModeLabel(i), "a course not on the list");
            i.courses.Add(new PauseCourse { id = "born-free", name = "Born Free", length = 1834.5 });
            Assert.AreEqual("Born Free", PauseText.ModeLabel(i));
        }

        [Test]
        public void ClockAndBest()
        {
            Assert.AreEqual("42.0 s", PauseText.Clock(42));
            Assert.AreEqual("0.3 s", PauseText.Clock(0.25), "half away from zero, as JS toFixed");
            Assert.AreEqual("1:05.3", PauseText.Clock(65.25));
            Assert.AreEqual("12:00.0", PauseText.Clock(720));
            Assert.AreEqual("no time yet", PauseText.Best(new PauseCourse()));
            Assert.AreEqual("1:30.0", PauseText.Best(new PauseCourse { best = 90 }));
        }

        [Test]
        public void ShownValueOfAQuickRow()
        {
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual("Off", PauseText.Shown(s, "valleyFog"));
            Assert.AreEqual("Scattered clouds", PauseText.Shown(s, "clouds"));
            s["timeOfDay"] = 12.0;
            Assert.AreEqual("12", PauseText.Shown(s, "timeOfDay"), "off the list: the value as JS prints it");
            Assert.AreEqual("", PauseText.Shown(s, "fov"), "a slider shows nothing here");
        }

        [Test]
        public void WeatherSummaryNamesTheConditionsUnderIt()
        {
            var s = Game.UI.Settings.Defaults();
            Assert.AreEqual("Mid-season", PauseText.WeatherSummary(s), "no fog says nothing");
            s["newSnow"] = "6in";
            s["valleyFog"] = true;
            s["snowDay"] = "fresh";
            Assert.AreEqual("Fresh · Valley fog", PauseText.WeatherSummary(s), "new snow has its own quick row");
        }
    }
}

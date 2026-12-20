using System.Globalization;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>
    /// The map's words against TS's toFixed strings, every one under de-DE: a German PC must still read "1.3x", not "1,3x".
    /// </summary>
    public sealed class MapTextTests
    {
        CultureInfo was;

        [SetUp]
        public void German()
        {
            was = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        }

        [TearDown]
        public void Restore() => CultureInfo.CurrentCulture = was;

        static double[] P(double x, double y) => new[] { x, y, 0 };

        static RunFeature Run(string name, double? moguls = null, params double[][] points) =>
            new RunFeature { Name = name, MogulScore = moguls, Points = points };

        [Test]
        public void HelpShowsTheZoomAsToFixed()
        {
            // 1.25 is exact in binary: toFixed(1) rounds the tie up, .NET's "F1" gives "1.2"
            Assert.AreEqual("click to drop in · scroll to zoom (1.3x) · drag to pan · Home resets · V 3D mountain view"
                + " · M or Esc to close", MapText.Help(false, 1.25));
            Assert.AreEqual("L stick move · R2 L2 zoom (1.0x) · Cross drop in · Triangle 3D mountain view · Circle close",
                MapText.Help(true, 1));
            StringAssert.Contains("(8.0x)", MapText.Help(false, 8));
        }

        [Test]
        public void MountainHelpForPadAndMouse()
        {
            StringAssert.StartsWith("L stick move · R stick turn", MapText.MountainHelp(true));
            StringAssert.StartsWith("click a drop zone to drop in", MapText.MountainHelp(false));
        }

        [Test]
        public void TitleEscapesTheResortName()
        {
            Assert.AreEqual("<b><noparse>Big <b>Sky</noparse></b> · help", MapText.Title("Big <b>Sky", "help"));
            Assert.AreEqual("<b></b> · help", MapText.Title(null, "help"));
        }

        [Test]
        public void HeightInMetresOrFeet()
        {
            Assert.AreEqual("1235 m", MapText.Height(1234.5, true), "toFixed rounds the tie up");
            Assert.AreEqual("4050 ft", MapText.Height(1234.5, false), "no thousands comma, as TS's mountain view");
        }

        [Test]
        public void HoverLineWithNoRunNear()
        {
            Assert.AreEqual("1235, -0 m · 1500 m", MapText.HoverLine(1234.5, -0.4, 1500, true, null),
                "a small negative keeps toFixed's -0");
            Assert.AreEqual("0, 0 m · NaN ft", MapText.HoverLine(0, 0, double.NaN, false, null), "no ground loaded there");
        }

        [Test]
        public void HoverLineNamesTheRunAndItsMoguls()
        {
            static string At(RunFeature near) => MapText.HoverLine(10, 20, 100, true, near);
            Assert.AreEqual("10, 20 m · 100 m · <noparse>Upper <i>Ridge</noparse>", At(Run("Upper <i>Ridge")));
            Assert.AreEqual("10, 20 m · 100 m · <noparse>Flat</noparse>", At(Run("Flat", 0)), "a zero score is no moguls");
            Assert.AreEqual("10, 20 m · 100 m · <noparse>Bumps</noparse> · moguls 0.13", At(Run("Bumps", 0.125)));
        }

        [Test]
        public void NearestRunTakesTheClosestNamedRunWithin60Metres()
        {
            var near = Run("Near", null, P(30, 0));
            var nearer = Run("Nearer", null, P(20, 0));
            var runs = new[] { Run("", null, P(1, 0)), Run(null, null, P(1, 0)), new RunFeature { Name = "No points" }, near, nearer };
            Assert.AreSame(nearer, MapText.NearestRun(runs, 0, 0), "unnamed runs and runs with no points are skipped");
            Assert.IsNull(MapText.NearestRun(new[] { Run("Edge", null, P(60, 0)) }, 0, 0), "60 m is out");
            Assert.IsNotNull(MapText.NearestRun(new[] { Run("Inside", null, P(59.9, 0)) }, 0, 0));
        }

        [Test]
        public void NearestRunChecksEverySecondPoint()
        {
            var run = Run("Skip", null, P(500, 0), P(1, 0), P(500, 0));
            Assert.IsNull(MapText.NearestRun(new[] { run }, 0, 0), "point 1 is never looked at");
        }

        [Test]
        public void NearestRunKeepsTheFirstOnATie()
        {
            var first = Run("First", null, P(10, 0));
            Assert.AreSame(first, MapText.NearestRun(new[] { first, Run("Second", null, P(-10, 0)) }, 0, 0));
        }

        [Test]
        public void SubjectIsTheFocusedZoneOverTheHoveredOne()
        {
            var a = FakeMountain.Zone("A", 0, 0);
            var b = FakeMountain.Zone("B", 0, 0);
            var zones = new[] { a, b };
            Assert.AreSame(b, MapText.Subject(zones, 1, a));
            Assert.AreSame(a, MapText.Subject(zones, -1, a));
            Assert.IsNull(MapText.Subject(zones, -1, null));
            Assert.AreEqual("", MapText.ZoneLine(null, true), "no zone, no line");
        }

        [Test]
        public void ZoneLineNamesItsKindHeightAndTheOthersThere()
        {
            var zone = FakeMountain.Zone("Summit <3", 0, 0, 2999.5, DropKind.peak);
            Assert.AreEqual("<b><noparse>Summit <3</noparse></b> · peak · 3000 m", MapText.ZoneLine(zone, true));
            zone.also.AddRange(new[] { "a", "b", "c", "d" });
            Assert.AreEqual("<b><noparse>Summit <3</noparse></b> · peak · 9841 ft · also <noparse>a, b, c, d</noparse>",
                MapText.ZoneLine(zone, false));
            zone.also.AddRange(new[] { "e", "f" });
            StringAssert.EndsWith(" · also <noparse>a, b, c, d</noparse> +2", MapText.ZoneLine(zone, true));
        }

        [TestCase(DropKind.lift, "top of the lift")]
        [TestCase(DropKind.peak, "peak")]
        [TestCase(DropKind.run, "top of the run")]
        [TestCase(DropKind.trial, "time trial start")]
        public void ZoneLineNamesEachKind(DropKind kind, string text) =>
            Assert.AreEqual($"<b><noparse>Z</noparse></b> · {text} · 1000 m",
                MapText.ZoneLine(FakeMountain.Zone("Z", 0, 0, 1000, kind), true));

        [Test]
        public void DropInMessagesEscapeTheZoneName()
        {
            Assert.AreEqual("Dropping in at <noparse><b>Bowl</noparse>...", MapText.Dropping(FakeMountain.Zone("<b>Bowl", 0, 0)));
            Assert.AreEqual("No drop-ins during Outrun", MapText.NoDropIns("during Outrun"));
        }

        [TestCase(MarkKind.Zone, false, "Z 1235 m", 0xffffff, 12f, true)]
        [TestCase(MarkKind.Zone, true, "Z 1235 m", 0xffe08a, 15f, true)]
        [TestCase(MarkKind.Peak, false, "Z 1235 m", 0xf5dd8c, 12f, true)]
        [TestCase(MarkKind.Lift, false, "Z", 0xffb3bd, 12f, true)]
        [TestCase(MarkKind.Lodge, false, "Z", 0xf1d2ab, 12f, true)]
        [TestCase(MarkKind.Run, false, "Z", 0xcfe0ff, 11f, false)]
        [TestCase(MarkKind.Run, true, "Z", 0xcfe0ff, 15f, true)]
        public void MarkStyleByKind(MarkKind kind, bool hot, string text, int color, float size, bool bold)
        {
            var style = MapText.Style(new MountainMark { Name = "Z", Kind = kind, Z = 1234.5, Hot = hot }, true);
            Assert.AreEqual(text, style.Text);
            Assert.AreEqual(color, style.Color);
            Assert.AreEqual(size, style.Size);
            Assert.AreEqual(bold, style.Bold);
        }

        [Test]
        public void MarkHeightInFeet() =>
            Assert.AreEqual("Z 4050 ft", MapText.Style(new MountainMark { Name = "Z", Kind = MarkKind.Peak, Z = 1234.5 }, false).Text);

        [Test]
        public void CourseFlagAddsTheBestTime()
        {
            Assert.AreEqual("Bowl 63.4s", MapText.CourseFlag("Bowl", 63.4));
            Assert.AreEqual("Bowl 63.3s", MapText.CourseFlag("Bowl", 63.25), "toFixed rounds the tie up, and a German PC keeps the point");
            Assert.AreEqual("Bowl 60.0s", MapText.CourseFlag("Bowl", 60));
        }

        [Test]
        public void CourseFlagWithNoBestIsTheName() => Assert.AreEqual("Bowl", MapText.CourseFlag("Bowl", null));
    }
}

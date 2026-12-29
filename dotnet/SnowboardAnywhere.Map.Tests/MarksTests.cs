using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Map.Tests
{
    /// <summary>The mountain view's marks: which places are labelled, which draw each frame, and what a point picks.</summary>
    public sealed class MarksTests
    {
        static readonly Box Bounds = new Box { MinX = 0, MinY = 0, MaxX = 1000, MaxY = 1000 };

        static double[] P(double x, double y, double z = 0) => new[] { x, y, z };

        static (MountainMarks marks, DropZone[] zones) Resort()
        {
            var lift = FakeMountain.Lift("Lift Zone", P(100, 100, 1000), P(100, 300, 1300));
            var folded = FakeMountain.Lift("Folded Lift", P(500, 100, 1000), P(500, 300, 1300));
            var zones = new[]
            {
                FakeMountain.Zone("Lift Zone", 100, 300, 1300, DropKind.lift), FakeMountain.Zone("Trial", 600, 600, 1200, DropKind.trial),
            };
            var f = new Features();
            f.Peaks.Add(new PointFeature { Name = "Lift Zone", X = 50, Y = 50, Z = 2000 });
            f.Peaks.Add(new PointFeature { Name = "Inside", X = 400, Y = 400, Z = 2000 });
            f.Peaks.Add(new PointFeature { Name = "Outside", X = 1000, Y = 400, Z = 2000 });
            f.Peaks.Add(new PointFeature { Name = "", X = 400, Y = 400, Z = 2000 });
            f.Runs.Add(new RunFeature { Name = "Run", Points = new[] { P(0, 0, 1), P(10, 10, 2), P(20, 20, 3) } });
            f.Runs.Add(new RunFeature { Name = "Run", Points = new[] { P(900, 900), P(910, 910) } });
            f.Runs.Add(new RunFeature { Name = "Area", Area = true, Points = new[] { P(0, 0), P(10, 10) } });
            var square = new[] { P(0, 0), P(20, 0), P(20, 20), P(0, 20) };
            f.Buildings.Add(new BuildingFeature { Name = "Lodge", ZBase = 1100, Height = 8, Points = square });
            f.Buildings.Add(new BuildingFeature { Name = "Base Lodge", ZBase = 1050, Height = 8, Points = new[] { P(0, 0), P(20, 0) } });
            f.Buildings.Add(new BuildingFeature { Name = "Far Hut", ZBase = 1500, Height = 8, Points = new[] { P(700, 100) } });
            return (new MountainMarks(Bounds, f, zones, new[] { lift, folded }), zones);
        }

        static MountainMark Mark(MountainMarks m, string name) => m.All.First(k => k.Name == name);

        static void Show(MountainMark m, float x, float y) { m.ScreenX = x; m.ScreenY = y; }

        [Test]
        public void LabelsTheZonesPeaksLodgesRunsAndFoldedLifts()
        {
            var (m, _) = Resort();
            var names = m.All.Select(k => (k.Name, k.Kind)).ToList();
            CollectionAssert.AreEqual(new[]
            {
                ("Lift Zone", MarkKind.Zone), ("Trial", MarkKind.Zone), ("Inside", MarkKind.Peak), ("Lodge", MarkKind.Lodge),
                ("Run", MarkKind.Run), ("Folded Lift", MarkKind.Lift),
            }, names, "a peak named as a zone, one on the bounds, base lodges, lodges far from runs and area runs are left out");
            var run = Mark(m, "Run");
            Assert.AreEqual((10.0, 10.0, 2.0), (run.X, run.Y, run.Z), "a run is named at its first line's middle point");
            var lodge = Mark(m, "Lodge");
            Assert.AreEqual((10.0, 10.0, 1108.0), (lodge.X, lodge.Y, lodge.Z), "a lodge at its middle, its roof");
            var lift = Mark(m, "Folded Lift");
            Assert.AreEqual((500.0, 200.0, 1165.0), (lift.X, lift.Y, lift.Z), "halfway up the line, 15 m over it");
        }

        [Test]
        public void ABentLiftIsNamedOnItsLine()
        {
            var bent = FakeMountain.Lift("Bent", P(500, 100, 1000), P(700, 300, 1300), LiftKind.gondola, P(700, 100, 1100));
            var m = new MountainMarks(Bounds, new Features(), Array.Empty<DropZone>(), new[] { bent });
            var lift = Mark(m, "Bent");
            Assert.AreEqual((700.0, 100.0, 1115.0), (lift.X, lift.Y, lift.Z), "halfway along both legs, 15 m over them");
        }

        [Test]
        public void ArrangeRanksAndCrowdsOutMarkers()
        {
            var (m, zones) = Resort();
            foreach (var k in m.All) Show(k, 100, 100);
            Show(Mark(m, "Inside"), 110, 100);
            var drawn = m.Arrange(null, 0, 0, 1000);
            CollectionAssert.AreEqual(new[] { "Lift Zone", "Trial", "Folded Lift", "Run" }, drawn.Select(k => k.Name),
                "by kind, the lift zone before the trial; the peak and the lodge by the lift dot are left out, names never are");
            Assert.False(Mark(m, "Inside").Shown);
            Assert.False(Mark(m, "Lodge").Shown);
            Assert.True(Mark(m, "Trial").Shown, "trial flags only make room for each other");

            drawn = m.Arrange(zones[1], 0, 0, 1000);
            Assert.AreEqual("Trial", drawn[0].Name, "the hot zone first");
            Assert.True(drawn[0].Hot);
        }

        [Test]
        public void TheHotZoneOutranksAStrongerOneOnTopOfIt()
        {
            var lift = FakeMountain.Zone("Lift", 0, 0, 1000, DropKind.lift);
            var peak = FakeMountain.Zone("Peak", 1, 1, 1000, DropKind.peak);
            var m = new MountainMarks(Bounds, new Features(), new[] { lift, peak }, Array.Empty<MapLift>());
            foreach (var k in m.All) Show(k, 100, 100);
            m.Arrange(null, 0, 0, 1000);
            Assert.AreEqual((true, false), (Mark(m, "Lift").Shown, Mark(m, "Peak").Shown), "the lift top outranks the peak");
            m.Arrange(peak, 0, 0, 1000);
            Assert.AreEqual((false, true), (Mark(m, "Lift").Shown, Mark(m, "Peak").Shown), "picked, the peak's dot shows");
        }

        [Test]
        public void KindOutranksNearness()
        {
            var (m, _) = Resort();
            foreach (var k in m.All) Show(k, float.NaN, 0);
            var inside = Mark(m, "Inside"); var lodge = Mark(m, "Lodge");
            Show(inside, 100, 100); Show(lodge, 300, 300);
            var drawn = m.Arrange(null, 0, 0, 1000);
            CollectionAssert.AreEqual(new[] { "Inside", "Lodge" }, drawn.Select(k => k.Name), "a peak outranks a lodge however far");
        }

        [Test]
        public void HiddenMarksAreLeftOut()
        {
            var (m, _) = Resort();
            foreach (var k in m.All) Show(k, 100 + 50 * m.All.ToList().IndexOf(k), 100);
            Mark(m, "Inside").ScreenX = float.NaN;
            Mark(m, "Lodge").Seen = false;
            var drawn = m.Arrange(null, 0, 0, MountainMarks.RunNamesDist);
            CollectionAssert.AreEquivalent(new[] { "Lift Zone", "Trial", "Folded Lift" }, drawn.Select(k => k.Name),
                "off screen, behind a ridge, and run names from 3.5 km");
            Assert.True(MountainMarks.TooFar(Mark(m, "Run"), MountainMarks.RunNamesDist));
            Assert.False(MountainMarks.TooFar(Mark(m, "Run"), MountainMarks.RunNamesDist - 1));
        }

        [Test]
        public void CrowdedIsUnderEighteenPixels()
        {
            var at = new List<(float, float)> { (0, 0) };
            Assert.True(MountainMarks.Crowded(at, 17.9f, 0));
            Assert.False(MountainMarks.Crowded(at, 18, 0));
            Assert.False(MountainMarks.Crowded(new List<(float, float)>(), 0, 0));
        }

        [Test]
        public void NearestPicksAShownZoneAndATrialByItsFlag()
        {
            var (m, zones) = Resort();
            foreach (var k in m.All) Show(k, float.NaN, 0);
            Show(Mark(m, "Lift Zone"), 100, 100);
            Show(Mark(m, "Trial"), 300, 300);
            Assert.IsNull(m.Nearest(100, 100), "nothing is shown before Arrange");
            m.Arrange(null, 0, 0, 1000);
            Assert.AreSame(zones[0], m.Nearest(110, 100));
            Assert.IsNull(m.Nearest(118, 100), "18 px is out");
            Assert.AreSame(zones[1], m.Nearest(305, 288), "the flag's middle, 5 right and 12 up");
            Assert.AreEqual((305f, 288f), m.MarkerAt(zones[1]));
            Assert.AreEqual((100f, 100f), m.MarkerAt(zones[0]));
            Assert.AreSame(zones[0], m.Nearest(140, 100, MountainMarks.PickPx * 3), "the pad picks within 54 px");
            Mark(m, "Trial").ScreenX = float.NaN;
            m.Arrange(null, 0, 0, 1000);
            Assert.IsNull(m.MarkerAt(zones[1]), "not on screen");
            Assert.IsNull(m.Nearest(305, 288));
        }
    }
}

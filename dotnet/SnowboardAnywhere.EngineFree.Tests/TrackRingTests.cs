using NUnit.Framework;
using SnowboardAnywhere.Game.Snow;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>A lane's ring: strokes, the fill-in over TrackRing.Fade, the overwrite; and the cross-section's knife-cut curve.</summary>
    public class TrackRingTests
    {
        static int Lay(TrackRing ring, float fill = 1)
        {
            ring.Lay(fill);
            return ring.Commit();
        }

        [Test]
        public void SectionsJoinUntilAGap()
        {
            var ring = new TrackRing();
            Assert.That(Lay(ring), Is.EqualTo(-1), "the first section starts a stroke");
            Assert.That(Lay(ring), Is.EqualTo(0));
            ring.Gap();
            Assert.That(Lay(ring), Is.EqualTo(-1));
            Assert.That(ring.Count, Is.EqualTo(3));
        }

        [Test]
        public void ATrackFillsInOverFadeTimesTheRate()
        {
            var ring = new TrackRing();
            int s = ring.Lay(1);
            Assert.That(ring.Fill(s), Is.EqualTo(1), "a fresh section as it is shaped");
            ring.Commit();
            Assert.That(ring.Age(TrackRing.Fade / 2), Is.True);
            Assert.That(ring.Fill(s), Is.EqualTo(0.5).Within(1e-6));
            ring.Age(TrackRing.Fade);
            Assert.That(ring.Fill(s), Is.Zero);
        }

        [Test]
        public void ASectionAtARockEdgeStartsPartFilled()
        {
            var ring = new TrackRing();
            Assert.That(ring.Fill(ring.Lay(0.5f)), Is.EqualTo(0.5).Within(1e-6));
        }

        /// <summary>a section a second from second 1</summary>
        static TrackRing Ridden(int sections)
        {
            var ring = new TrackRing();
            for (int i = 1; i <= sections; i++) { ring.Now = i; Lay(ring); }
            return ring;
        }

        [TestCase(0.5, 0)]
        [TestCase(1, 1)]
        [TestCase(6.9, 6)]
        [TestCase(99, 10)]
        public void AMomentHasTheSectionsLaidByThen(double time, long laid)
        {
            Assert.That(Ridden(10).LaidBy(time), Is.EqualTo(laid));
        }

        [Test]
        public void AFullRingStillKnowsItsMoments()
        {
            var ring = Ridden(TrackRing.Max + 50);
            Assert.That(ring.LaidBy(TrackRing.Max + 20), Is.EqualTo(TrackRing.Max + 20));
            Assert.That(ring.LaidBy(3), Is.EqualTo(50), "those were overwritten: none of what is left is that old");
            ring.Clear();
            Assert.That(ring.LaidBy(3), Is.EqualTo(ring.Laid), "nothing laid");
        }

        [Test]
        public void AfterARewindTheNextSectionsAreInOrder()
        {
            var ring = Ridden(10);
            ring.Undo(ring.LaidBy(4), 4);
            ring.Now = 5;
            Assert.That(Lay(ring), Is.EqualTo(-1), "a new stroke");
            Assert.That(ring.LaidBy(4), Is.EqualTo(10));
            Assert.That(ring.LaidBy(5), Is.EqualTo(11));
            Assert.That(ring.LaidBy(3), Is.EqualTo(3));
        }

        [Test]
        public void AnEmptyRingDoesNotAge()
        {
            Assert.That(new TrackRing().Age(1), Is.False);
        }

        [Test]
        public void TheRingOverwritesItsOldestInTheSameStroke()
        {
            var ring = new TrackRing();
            for (int i = 0; i < TrackRing.Max; i++) Lay(ring);
            Assert.That(ring.Count, Is.EqualTo(TrackRing.Max));
            Assert.That(ring.Lay(1), Is.Zero, "slot 0 is reused");
            Assert.That(ring.Commit(), Is.EqualTo(TrackRing.Max - 1), "still joined to the stroke");
            Assert.That(ring.Count, Is.EqualTo(TrackRing.Max));
        }

        [Test]
        public void TheOldestOfAFullRingFadesAndTheOverwriteStartsFresh()
        {
            var ring = new TrackRing();
            for (int i = 0; i < TrackRing.Max; i++) Lay(ring);
            Assert.That(ring.Fill(0), Is.LessThan(0.001), "the oldest, the next to be overwritten, fades like its neighbour");
            Assert.That(ring.Fill(TrackRing.Max - 1), Is.GreaterThan(0.999), "the newest after its commit");
            int s = ring.Lay(1);
            Assert.That(ring.Fill(s), Is.EqualTo(1), "the overwrite is shaped at full depth");
            ring.Commit();
            Assert.That(ring.Fill(s), Is.EqualTo(1), "and stays the newest");
            Assert.That(ring.Fill(1), Is.LessThan(0.001), "slot 1 is now the oldest");
        }

        [Test]
        public void EachFrameReshapesASliceAndLaps()
        {
            var ring = new TrackRing();
            for (int i = 0; i < 60; i++) Lay(ring);
            Assert.That(ring.SliceSize, Is.EqualTo(2));
            var seen = new bool[60];
            bool lapped = false;
            for (int n = 0; n < 60; n++)
            {
                seen[ring.NextToShape(out bool l)] = true;
                lapped |= l;
            }
            Assert.That(seen, Is.All.True);
            Assert.That(lapped, Is.False);
            Assert.That(ring.NextToShape(out bool again), Is.Zero);
            Assert.That(again, Is.True);
        }

        [Test]
        public void ClearEmptiesTheRing()
        {
            var ring = new TrackRing();
            Lay(ring); Lay(ring);
            ring.Clear();
            Assert.That(ring.Count, Is.Zero);
            Assert.That(ring.Fill(ring.Lay(1)), Is.EqualTo(1), "the first section after a clear is fresh");
            Assert.That(ring.Commit(), Is.EqualTo(-1));
            Assert.That(ring.NextToShape(out _), Is.Zero);
        }

        [TestCase(0.1f, 0f)]
        [TestCase(0.15f, 0f)]
        [TestCase(0.475f, 0.5f)]
        [TestCase(0.8f, 1f)]
        [TestCase(1f, 1f)]
        public void TheKnifeCutCollapsesBetweenFifteenAndEightyPercentEdge(float edge, float collapse)
        {
            Assert.That(TrackProfile.EdgeCurve(edge), Is.EqualTo(collapse).Within(1e-6));
        }

        [Test]
        public void ANaNEdgeStaysNaN()
        {
            Assert.That(float.IsNaN(TrackProfile.EdgeCurve(float.NaN)));
        }

        [Test]
        public void TheFloorInsetShrinksWithTheWidth()
        {
            Assert.That(TrackProfile.Offset(3, 0.13f, 1, 0), Is.EqualTo(-(0.13f - 0.025f)).Within(1e-6));
            Assert.That(TrackProfile.Offset(4, TrackProfile.MinHalf, 1, 0), Is.EqualTo(0.55f * TrackProfile.MinHalf).Within(1e-7));
        }

        [TestCase(0f, 0f, TestName = "FlatSnowDoesNotStandOverTheRibbon")]
        [TestCase(0.04f, 0.04f, TestName = "ACrestStandsOverTheRibbonByItsHeight")]
        [TestCase(-0.04f, 0f, TestName = "ADipLeavesTheRibbonOverTheSnow")]
        [TestCase(float.NaN, 0f, TestName = "SnowWithNoHeightStandsOverNothing")]
        public void TheBulgeIsTheSnowOverTheStraightRun(float middle, float bulge)
        {
            // a slope from 10 to 11 m, off it by `middle` half way along
            float Snow(float x, float z) => 10 + z + middle * (1 - System.Math.Abs(z - 0.5f) / 0.5f);
            Assert.That(TrackProfile.Bulge(Snow, (3, 10, 0), (3, 11, 1)), Is.EqualTo(bulge).Within(1e-5));
        }

        [TestCase(TrackProfile.MinHalf, 1f, TestName = "AKnifeCutWorksABoardsWidthOfSnow")]
        [TestCase(0.13f, 0f, TestName = "AFlatBoardWorksItsOwnWidthOfSnow")]
        [TestCase(0.8f, 0f, TestName = "ASkidWorksAsWideAsItIs")]
        public void ATrackWorksTheSnowOutToItsReach(float half, float tilt)
        {
            for (int k = 0; k < TrackProfile.P; k++)
            {
                var v = TrackProfile.Vertices[k];
                float off = TrackProfile.Offset(k, half, 1, tilt), reach = TrackProfile.WorkedReach(k, off);
                Assert.That(reach, Is.GreaterThanOrEqualTo(0));
                if (v.A == 1) Assert.That(reach, Is.Zero, "the cut itself keeps its width");
                else if (v.A > 0) Assert.That(System.Math.Abs(off) + reach, Is.GreaterThanOrEqualTo(TrackProfile.WorkedFull - 1e-6));
                else Assert.That(System.Math.Abs(off) + reach, Is.GreaterThanOrEqualTo(TrackProfile.WorkedNone - 1e-6));
            }
        }
    }
}

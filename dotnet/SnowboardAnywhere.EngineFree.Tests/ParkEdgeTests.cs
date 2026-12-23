using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// A park's fence and entrance on a straight 400 m park, 40 m wide, running north: both sides fenced, open where
    /// something crosses, at the exit and on features' snow, netted beside jumps and in to the entrance.
    /// </summary>
    public sealed class ParkEdgeTests
    {
        const double Length = 400, Half = 20;
        static readonly JumpShape[] NoJumps = new JumpShape[0];
        static readonly JibShape[] NoJibs = new JibShape[0];
        static readonly PipeSnow[] NoPipes = new PipeSnow[0];

        static Features Pack(string rest = "", string park = null)
        {
            park ??= "{\"name\":\"Test Park\",\"osmId\":7,\"size\":\"medium\",\"width\":40,\"line\":[[0,0,900],[0,400,800]]," +
                "\"outline\":[[-20,0],[20,0],[20,400],[-20,400]],\"lines\":[]}";
            return Features.Parse("{\"parks\":{\"season\":\"s\",\"parks\":[" + park + "]}" + rest + "}");
        }

        static ParkEdge Plan(Features f, JumpShape[] jumps = null, JibShape[] jibs = null, PipeSnow[] pipes = null) =>
            ParkEdge.Plan(f.Parks.Parks[0], f, jumps ?? NoJumps, jibs ?? NoJibs, pipes ?? NoPipes);

        /// <summary>the fence down one side (-1 west, 1 east) crosses y</summary>
        static bool Fenced(ParkEdge e, int side, double y) =>
            e.Spans.Any(s => Math.Abs(s.X0 - side * Half) < 0.5 && Math.Abs(s.X1 - side * Half) < 0.5 && Math.Min(s.Y0, s.Y1) <= y && Math.Max(s.Y0, s.Y1) >= y);

        static string Run(string id, double x0, double y0, double x1, double y1) => string.Format(CultureInfo.InvariantCulture,
            "{{\"name\":\"r\",\"osmId\":\"{0}\",\"points\":[[{1},{2},0],[{3},{4},0]]}}", id, x0, y0, x1, y1);

        [Test]
        public void BothSidesAreRopedAndTheTopAndTheExitAreOpen()
        {
            var e = Plan(Pack());
            foreach (int side in new[] { -1, 1 })
            {
                Assert.That(Fenced(e, side, 100), Is.True);
                Assert.That(Fenced(e, side, 300), Is.True);
                Assert.That(Fenced(e, side, Length - ParkEdge.Exit + 6), Is.False, "the way out");
            }
            Assert.That(e.Spans.Any(s => Math.Abs(s.X0) < ParkEdge.GateHalf - 0.1 || Math.Abs(s.X1) < ParkEdge.GateHalf - 0.1), Is.False, "nothing across the way down");
            Assert.That(e.Name, Is.EqualTo("Test Park"));
        }

        static readonly PipeShape Pipe = PipeShape.Build(PipeSpec.Superpipe, 0, 150, 860, 0, 14);
        static readonly PipeSnow PipesSnow = new PipeSnow(Pipe, (x, y) => 900 - 0.25 * y);

        [Test]
        public void TheParksFenceKeepsOffAPipe()
        {
            var e = Plan(Pack(), pipes: new[] { PipesSnow });
            foreach (int side in new[] { -1, 1 })
            {
                Assert.That(Fenced(e, side, 100), Is.True, "above it");
                Assert.That(Fenced(e, side, 220), Is.False, "on its banks");
                Assert.That(Fenced(e, side, 340), Is.True, "below it");
            }
            Assert.That(e.Spans.All(s => !PipesSnow.Covers(s.X0, s.Y0) && !PipesSnow.Covers(s.X1, s.Y1)), Is.True);
        }

        [Test]
        public void TheEntranceStandsAboveAPipeAtTheParksTop()
        {
            var top = PipeShape.Build(PipeSpec.Superpipe, 0, 35, 890, 0, 14);
            var snow = new PipeSnow(top, (x, y) => 900 - 0.25 * y);
            var e = Plan(Pack(), pipes: new[] { snow });
            Assert.That(e.GateY, Is.LessThan(ParkEdge.GateDown));
            Assert.That(snow.Covers(e.GateX, e.GateY), Is.False);
        }

        [Test]
        public void ANetRunsAlongBothDecksOfAPipe()
        {
            var spans = ParkEdge.AlongPipe(Pipe);
            Assert.That(spans.All(s => s.Net), Is.True);
            foreach (int side in new[] { -1, 1 })
            {
                var here = spans.Where(s => Math.Sign(s.X0) == side).ToList();
                Assert.That(here.All(s => Math.Abs(s.X0) > Pipe.HalfWidth + 4 && Math.Abs(s.X0) < Pipe.HalfWidth + PipeSnow.Deck),
                    Is.True, "on the deck, back from the lip");
                Assert.That(here.Min(s => s.Y0), Is.EqualTo(150).Within(1e-6));
                Assert.That(here.Max(s => s.Y1), Is.EqualTo(150 + Pipe.Length * Pipe.CosPitch).Within(1e-6));
            }
        }

        [Test]
        public void TheNetsCloseInToTheEntrance()
        {
            var e = Plan(Pack());
            Assert.That(e.GateX, Is.EqualTo(0).Within(1e-9));
            Assert.That(e.GateY, Is.EqualTo(ParkEdge.GateDown).Within(1e-9));
            Assert.That(e.GateHeading, Is.EqualTo(0).Within(1e-9));
            foreach (int side in new[] { -1, 1 })
                Assert.That(e.Spans.Any(s => s.Net && Math.Abs(s.X1 - side * ParkEdge.GateHalf) < 1e-6 && Math.Abs(s.Y1 - e.GateY) < 1e-6), Is.True, "a wing ends at the opening");
        }

        [Test]
        public void ARunALiftARoadOrABuildingOpensItsGapAndTheParksOwnRunDoesNot()
        {
            string rest = ",\"runs\":[" + Run("7", 15, -50, 15, 450) + "," + Run("8", -60, 200, 60, 200) + "]" +
                ",\"lifts\":[{\"name\":\"l\",\"stations\":[[-60,120,0],[60,120,0]]}]" +
                ",\"roads\":[{\"name\":\"d\",\"width\":6,\"points\":[[-60,280,0],[60,280,0]]}]" +
                ",\"buildings\":[{\"name\":\"b\",\"points\":[[15,320],[30,320],[30,340],[15,340]]}]";
            var e = Plan(Pack(rest));
            foreach (int side in new[] { -1, 1 })
            {
                Assert.That(Fenced(e, side, 200), Is.False, "another run crosses");
                Assert.That(Fenced(e, side, 120), Is.False, "a lift crosses");
                Assert.That(Fenced(e, side, 280), Is.False, "a road crosses");
                Assert.That(Fenced(e, side, 160), Is.True, "between them, though the park's own run passes 5 m from the east edge");
            }
            Assert.That(Fenced(e, 1, 330), Is.False, "a building stands on the edge");
            Assert.That(Fenced(e, -1, 330), Is.True, "only on its side");
        }

        [Test]
        public void NoFenceStandsOnAFeaturesSnowOrRunIn()
        {
            var jump = JumpShape.Build(JumpSize.Large, 17, 150, 0, 15); // a jump along the east edge
            var box = JibShape.Build(JibType.Box, JibProfile.Flat, 6, -19, 300, 0, 15, 0);
            var e = Plan(Pack(), new[] { jump }, new[] { box });
            foreach (var s in e.Spans)
                foreach (var (x, y) in new[] { (s.X0, s.Y0), ((s.X0 + s.X1) / 2, (s.Y0 + s.Y1) / 2), (s.X1, s.Y1) })
                {
                    Assert.That(jump.Offset(x, y, out _, out _), Is.EqualTo(0), $"on the jump at {x:F1}, {y:F1}");
                    Assert.That(box.Offset(x, y, out _, out _), Is.EqualTo(0), $"on the box's deck at {x:F1}, {y:F1}");
                }
            Assert.That(Fenced(e, 1, 150 - jump.Lead / 2), Is.False, "the jump's run-in");
            Assert.That(Fenced(e, -1, 295), Is.False, "the box's run-in");
            Assert.That(Fenced(e, 1, 330), Is.True, "below the jump");
        }

        [Test]
        public void AnOutlineTheLineNeverCrossesIsFencedAllRound()
        {
            var e = Plan(Pack(park: "{\"name\":\"Beside\",\"osmId\":7,\"size\":\"medium\",\"width\":40,\"line\":[[0,0,900],[0,400,800]]," +
                "\"outline\":[[14,120],[34,120],[34,280],[14,280]],\"lines\":[]}"));
            Assert.That(e.Spans.Count(s => Math.Min(s.Y0, s.Y1) > 100), Is.GreaterThan(2 * 160 / ParkEdge.PostEvery), "both long sides, and no throw");
        }

        [Test]
        public void TheEdgeBesideAJumpIsNettedAndTheRestIsRope()
        {
            var jump = JumpShape.Build(JumpSize.Medium, 0, 200, 0, 15);
            var e = Plan(Pack(), new[] { jump });
            bool Net(double y) => e.Spans.First(s => Math.Abs(s.X0 - Half) < 0.5 && Math.Min(s.Y0, s.Y1) <= y && Math.Max(s.Y0, s.Y1) >= y).Net;
            Assert.That(Net(200 + jump.LandingS), Is.True);
            Assert.That(Net(120), Is.False);
        }

        [Test]
        public void TheEntranceMovesUpClearOfAFeatureNearTheTop()
        {
            var jump = JumpShape.Build(JumpSize.Small, 0, 25, 0, 15);
            var e = Plan(Pack(), new[] { jump });
            jump.Local(e.GateX, e.GateY, out double s, out _);
            Assert.That(s, Is.LessThanOrEqualTo(-ParkEdge.GateClear));
            Assert.That(e.GateY, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void ALoneSpanBetweenTwoGapsIsLeftOut()
        {
            var e = Plan(Pack(",\"runs\":[" + Run("8", -60, 200, 60, 200) + "," + Run("9", -60, 225, 60, 225) + "]"));
            Assert.That(e.Spans.Any(s => Math.Abs(s.X0) > Half - 0.5 && s.Y0 > 195 && s.Y0 < 230), Is.False);
        }

        [Test]
        public void AParkWithNoLineOrOutlineHasNoFence()
        {
            foreach (string park in new[]
            {
                "{\"name\":\"a\",\"width\":40,\"line\":[],\"outline\":[[-20,0],[20,0],[20,400]],\"lines\":[]}",
                "{\"name\":\"a\",\"width\":40,\"line\":[[0,0,9],[0,400,0]],\"outline\":[],\"lines\":[]}",
                "{\"name\":\"a\",\"width\":40,\"line\":[[0,0,9],[0,30,0]],\"outline\":[[-20,0],[20,0],[20,30]],\"lines\":[]}",
            })
                Assert.That(Plan(Pack("", park)), Is.Null, park);
        }

        [Test]
        public void AParkWithNoNameStillHasASign()
        {
            var e = Plan(Pack("", "{\"width\":40,\"line\":[[0,0,9],[0,400,0]],\"outline\":[[-20,0],[20,0],[20,400],[-20,400]],\"lines\":[]}"));
            Assert.That(e.Name, Is.EqualTo("Terrain Park"));
        }
    }
}

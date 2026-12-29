using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>The close trees' edge (CloseReach): 18.4 m with few trees in view, in to about the nearest 8 in a dense stand</summary>
    public sealed class CloseReachTests
    {
        const int Spruce = 0, Aspen = 1, Close = 1 << Spruce;
        const float Max = 18.4f, HalfW = 1.2f;
        const double Size = 200;

        /// <summary>a view north (+z) from the eye, 90 degrees wide and high, turned by <paramref name="yaw"/> toward east</summary>
        static float[] View(Float3 at, double yaw = 0)
        {
            var o = new List<float>();
            void Plane(double a, double nx, double ny, double nz)
            {
                double c = Math.Cos(a), s = Math.Sin(a), x = nx * c + nz * s, z = -nx * s + nz * c;
                o.AddRange(new[] { (float)x, (float)ny, (float)z, (float)-(x * at.X + ny * at.Y + z * at.Z) });
            }
            double h = Math.Sqrt(0.5);
            Plane(yaw, h, 0, h); Plane(yaw, -h, 0, h); Plane(yaw, 0, h, h); Plane(yaw, 0, -h, h);
            Plane(yaw, 0, 0, 1);
            o.AddRange(new[] { 0f, 0f, 0f, 1000f }); // the far plane: past everything
            return o.ToArray();
        }

        static readonly Float3 Eye = new Float3(0, 2, 0);

        static Dictionary<(int, int), TreeCell> Cells(IEnumerable<(double x, double y, int species)> trees)
        {
            var o = new Dictionary<(int, int), TreeCell>();
            for (int cy = 0; cy < 2; cy++)
                for (int cx = 0; cx < 2; cx++)
                {
                    double x0 = (cx - 1) * Size, y0 = (cy - 1) * Size;
                    var records = new List<float>();
                    var species = new List<byte>();
                    foreach (var (x, y, s) in trees)
                    {
                        if (x < x0 || x >= x0 + Size || y < y0 || y >= y0 + Size) continue;
                        records.AddRange(new[] { (float)x, (float)y, 0, 12, 1.5f, 0 });
                        species.Add((byte)s);
                    }
                    var crown = new float[species.Count];
                    Array.Fill(crown, 1.5f);
                    o[(cx, cy)] = new TreeCell
                    {
                        Cx = cx, Cy = cy, MinX = x0, MinY = y0, Size = Size, Crown = crown,
                        Records = records.ToArray(), Species = species.ToArray(),
                    };
                }
            return o;
        }

        static CloseReach Reach() => new CloseReach(-Size, -Size, Size);

        /// <summary>a tree every <paramref name="step"/> m, off the axes so none stands on the eye</summary>
        static IEnumerable<(double, double, int)> Stand(double step, int species = Spruce)
        {
            for (double y = -60; y < 60; y += step)
                for (double x = -60; x < 60; x += step) yield return (x + step * 0.37, y + step * 0.41, species);
        }

        static float Edge(Dictionary<(int, int), TreeCell> cells, Float3 at, double yaw = 0, float most = 8) =>
            Reach().Edge(cells, Close, at, View(at, yaw), HalfW, Max, most);

        static int InFront(Dictionary<(int, int), TreeCell> cells, float edge)
        {
            int n = 0;
            foreach (var c in cells.Values)
                for (int i = 0; i < c.Count; i++)
                {
                    double x = c.Records[i * PackReader.RecordFloats], y = c.Records[i * PackReader.RecordFloats + 1];
                    if (Math.Sqrt(x * x + y * y + 2.3 * 2.3) < edge && y > Math.Abs(x)) n++;
                }
            return n;
        }

        [Test]
        public void FewTreesLeaveItAlone()
        {
            Assert.AreEqual(Max, Edge(Cells(new[] { (1.0, 4.0, Spruce) }), Eye), "one spruce that fills the view");
            Assert.AreEqual(Max, Edge(Cells(Stand(12)), Eye), "an open stand");
            Assert.AreEqual(Max, Edge(Cells(Stand(2.5, Aspen)), Eye), "aspens have no close tree to count");
            Assert.AreEqual(Max, Edge(new Dictionary<(int, int), TreeCell>(), Eye), "nothing streamed in yet");
        }

        [Test]
        public void ADenseStandDrawsItInToAboutTheNearestEight()
        {
            var cells = Cells(Stand(2.5));
            float edge = Edge(cells, Eye);
            Assert.That(edge, Is.InRange(3, 12));
            Assert.That(InFront(cells, edge), Is.InRange(2, 9), "drawn close: those whole in view, and some that only reach into it");
            Assert.That(Edge(cells, Eye, most: 16), Is.GreaterThan(edge + 1), "a higher limit reaches farther");
        }

        /// <summary>the trees behind cost nothing, so they do not take the count from those in front</summary>
        [Test]
        public void TreesBehindDoNotCount()
        {
            var behind = new List<(double, double, int)>();
            foreach (var t in Stand(2.5)) if (t.Item2 < -12) behind.Add(t);
            Assert.AreEqual(Max, Edge(Cells(behind), Eye));
            Assert.That(Edge(Cells(behind), Eye, Math.PI), Is.LessThan(Max), "until the camera turns round");
        }

        /// <summary>5 cm of riding, or a degree of turning, moves the edge by a few times that and never by a step</summary>
        [Test]
        public void TheEdgeHasNoSteps()
        {
            var cells = Cells(Stand(2.5));
            float was = Edge(cells, Eye);
            for (int k = 1; k < 200; k++)
            {
                float now = Edge(cells, new Float3(0, 2, k * 0.05f));
                Assert.That(now, Is.EqualTo(was).Within(0.4), $"{k * 0.05} m on");
                was = now;
            }
            // farther apart, so which way the camera looks decides who counts
            cells = Cells(Stand(5));
            was = Edge(cells, Eye);
            for (int k = 1; k < 180; k++)
            {
                float now = Edge(cells, Eye, k * Math.PI / 180);
                Assert.That(now, Is.EqualTo(was).Within(0.4), $"turned {k} degrees");
                was = now;
            }
        }

        [Test]
        public void ItFollowsAtARateAndJumpsOnACut()
        {
            var cells = Cells(Stand(2.5));
            float dense = Edge(cells, Eye);
            var open = new Float3(0, 2, 150);
            var reach = Reach();
            float Follow(Float3 at, float seconds, float most = 8) =>
                reach.Follow(cells, Close, at, View(at), HalfW, Max, most, seconds);
            Assert.AreEqual(dense, Follow(Eye, 0.02f), "there on the first frame");
            // the stand gone from round the camera (a cell dropped): the edge walks out
            var held = cells; cells = Cells(new (double, double, int)[0]);
            Assert.That(Follow(Eye, 0.02f), Is.EqualTo(dense + 0.02f * CloseReach.Rate).Within(1e-4));
            for (int i = 0; i < 100; i++) Follow(Eye, 0.02f);
            Assert.AreEqual(Max, Follow(Eye, 0.02f), "and stops at the full reach");
            cells = held;
            Assert.That(Follow(Eye, 0.02f), Is.EqualTo(Max - 0.02f * CloseReach.Rate).Within(1e-4), "in at the same rate");
            Assert.AreEqual(Max, Follow(open, 0.02f), "a cut to open ground");
            Assert.AreEqual(dense, Follow(Eye, 0.02f), "and back");
            Assert.AreEqual(Max, Follow(Eye, 0.02f, most: 0), "no limit, at once: a measure's switch");
            Assert.AreEqual(dense, Follow(Eye, 0), "a still, no time passing");
        }

        /// <summary>a stand across a cell corner, and a cell built again under its key</summary>
        [Test]
        public void ItReadsEveryCellRoundTheCameraAsItIsNow()
        {
            var cells = Cells(new[] { (-3.0, 5.0, Spruce), (3.0, 5.0, Spruce), (-1.0, 6.0, Spruce), (1.0, 6.0, Spruce) });
            var reach = Reach();
            float Now() => reach.Edge(cells, Close, Eye, View(Eye), HalfW, Max, 3);
            Assert.That(Now(), Is.InRange(5.5f, 7.5f), "the fourth, across the corner, ends it");
            cells[(0, 1)] = Cells(new (double, double, int)[0])[(0, 1)];
            Assert.AreEqual(Max, Now(), "the north-west cell came back empty: two are left");
        }
    }
}

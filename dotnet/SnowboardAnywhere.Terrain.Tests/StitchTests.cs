using System;
using System.Collections.Concurrent;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// No seams: every edge vertex sits on the coarser neighbour's vertices (no T-junction), and the drawn heights agree
    /// across every chunk edge (SeamCheck). Synth needs packs/synth, vail SBA_PACKS (or packs/vail); a missing pack is ignored.
    /// </summary>
    public sealed class StitchTests
    {
        TestHost host;
        ConcurrentQueue<string> log;
        TerrainQuadtree tree;

        TerrainQuadtree Open(string slug)
        {
            host = new TestHost();
            log = new ConcurrentQueue<string>();
            return tree = Terrains.Open(Terrains.PackDir(slug), host, log);
        }

        [TearDown]
        public void Close()
        {
            tree?.Close();
            tree = null;
            if (host == null) return;
            Assert.IsEmpty(host.Failures, "no build threw");
            Assert.IsEmpty(log, "no tile failed");
        }

        [TestCase(1.7)]
        [TestCase(700.0)]
        public void EveryEdgeVertexSitsOnTheCoarserNeighbour(double eye)
        {
            var t = Open("synth");
            Terrains.Settle(t, t.Pack.Meta.StartX, t.Pack.Meta.StartY, eye);
            int stitched = 0;
            const double off = 1e-3;
            foreach (var c in t.Shown)
            {
                var edge = c.Edge;
                for (int k = 0; k < ChunkMesh.Ring; k++)
                {
                    var p = edge[k].Pos;
                    double x = c.MinX + p.X, y = c.MinY + p.Z;
                    TerrainChunk coarsest = null;
                    for (int q = 0; q < 4; q++)
                    {
                        var a = Terrains.ShownAt(t, x + ((q & 1) != 0 ? off : -off), y + ((q >> 1) != 0 ? off : -off));
                        if (a != null && (coarsest == null || a.Level < coarsest.Level)) coarsest = a;
                    }
                    if (coarsest.Level < c.Level) stitched++;
                    double gi = (x - coarsest.MinX) / coarsest.Res, gj = (y - coarsest.MinY) / coarsest.Res;
                    Assert.AreEqual(Math.Round(gi), gi, 1e-4, $"edge vertex {k} of {c.Level}/{c.X}/{c.Y} on the {coarsest.Res} m grid (east)");
                    Assert.AreEqual(Math.Round(gj), gj, 1e-4, $"edge vertex {k} of {c.Level}/{c.X}/{c.Y} on the {coarsest.Res} m grid (north)");
                    Assert.AreEqual(TerrainQuadtree.SurfaceOf(coarsest, x, y), p.Y, 1e-3,
                        $"edge vertex {k} of {c.Level}/{c.X}/{c.Y} at the {coarsest.Res} m chunk's height");
                    Assert.AreEqual(p.X, edge[ChunkMesh.Ring + k].Pos.X, "its skirt vertex under it");
                    Assert.AreEqual(p.Y - ChunkMesh.Skirt(c.Res), edge[ChunkMesh.Ring + k].Pos.Y, 1e-4);
                }
            }
            Assert.Greater(stitched, 0, "some edges meet a coarser chunk");
        }

        static readonly object[] Spots =
        {
            new object[] { "synth", double.NaN, double.NaN, 1.7, 1000 },
            new object[] { "synth", double.NaN, double.NaN, 700.0, 1000 },
            // the vail start (pack meta.start), then the TS canopy-views.json aerial 700 m over it: levels change around the camera
            new object[] { "vail", -722.64, 510.17, 1.7, 100000 },
            new object[] { "vail", -727.0, 524.0, 700.0, 100000 },
        };

        /// <summary>NaN x, y: the pack's start</summary>
        [TestCaseSource(nameof(Spots))]
        public void NoStepAcrossChunkEdges(string slug, double x, double y, double eye, int minPoints)
        {
            var t = Open(slug);
            if (double.IsNaN(x)) { x = t.Pack.Meta.StartX; y = t.Pack.Meta.StartY; }
            Terrains.Settle(t, x, y, eye);
            var (worst, over, points) = t.SeamCheck();
            Assert.Greater(points, minPoints, "edge points checked");
            Assert.AreEqual(0, over, $"edge points stepping over 1 mm (worst {worst * 1000:F3} mm)");
            if (eye < 10)
            {
                Assert.Greater(t.MaxLevelShown, 10, "fine chunks near the focus");
                Assert.AreEqual(t.Pack.DemHeight(x, y), t.SurfaceHeight(x, y), 0.5, "drawn surface at the focus");
            }
        }

        [Test]
        public void SurfaceIsNaNWhereNothingIsDrawn()
        {
            var t = Open("synth");
            double x = t.Pack.Meta.StartX, y = t.Pack.Meta.StartY;
            Assert.IsNaN(t.SurfaceHeight(x, y), "before the first frame");
            Terrains.Settle(t, x, y, 1.7);
            Assert.IsFalse(double.IsNaN(t.SurfaceHeight(x, y)), "at the start once drawn");
            Assert.IsNaN(t.SurfaceHeight(1e7, 1e7), "far outside the pack");
        }
    }
}

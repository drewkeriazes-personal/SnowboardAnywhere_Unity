using System;
using System.Collections.Concurrent;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// A park lane's groomed snow in the terrain: what the chunks draw is what is ridden, at every spacing that reads the 1 m
    /// heights, with the hill's moguls gone from both and no step between chunks. On synth and on one of Vail's jumps that stand
    /// in a mogul field (ignored without the pack).
    /// </summary>
    public sealed class ParkLaneTests
    {
        [TestCase("synth", double.NaN, double.NaN, 0)]
        [TestCase("vail", -1693, 4027, 2.5)]
        public void ALaneIsDrawnAsItIsRidden(string slug, double x, double y, double heading)
        {
            var host = new TestHost();
            var t = Terrains.Open(Terrains.PackDir(slug), host, new ConcurrentQueue<string>());
            try
            {
                if (double.IsNaN(x)) { x = t.Pack.Meta.StartX; y = t.Pack.Meta.StartY; }
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                var ground = t.Moguls.Ground;
                var jump = JumpShape.Build(JumpSize.Small, x, y, heading, 15);
                var edits = new TerrainEdits { Lanes = new SmoothSnow(ground).Groom(new[] { jump }) };
                edits.Add(jump);
                t.SetEdits(edits);
                foreach (double back in new[] { 0, 150, 300 })
                {
                    jump.PointAt(-back, out double fx, out double fy);
                    Terrains.Settle(t, fx, fy, 1.7, finishEachTick: true);
                    var (worst, over, _) = t.SeamCheck();
                    Assert.That(over, Is.Zero, $"{back} m above: edge points stepping over 1 mm (worst {worst * 1000:F3} mm)");
                }
                Terrains.Settle(t, x, y, 1.7, finishEachTick: true);
                int seen = 0, past = 0;
                double most = 0, moguls = 0;
                var amp = new double[1];
                foreach (var c in t.Shown)
                {
                    if (c.Res > DemGround.MOGUL_MAX_RES) continue;
                    for (int j = 0; j < ChunkMesh.GridSide; j++)
                        for (int i = 0; i < ChunkMesh.GridSide; i++)
                        {
                            double px = c.MinX + i * c.Res, py = c.MinY + j * c.Res;
                            if (edits.Lanes.Share(px, py) <= 0) continue;
                            if (edits.Snap(c.Res, ref px, ref py)) continue; // on a crease: the mesh has it beside the grid
                            Assert.That(c.built.Grid[j * ChunkMesh.GridSide + i], Is.EqualTo(ground.groundHeight(px, py)).Within(2e-3),
                                $"{c.Res} m chunk at {px:F0}, {py:F0}");
                            seen++;
                            most = Math.Max(most, Math.Abs(edits.Lift(px, py)));
                            if (edits.At(px, py) == 0 && (px < edits.MinX || px > edits.MaxX || py < edits.MinY || py > edits.MaxY)) past++;
                            if (t.Pack.Moguls != null) moguls = Math.Max(moguls, t.Pack.Moguls.SampleBilinear(px, py, new double[4])[0]);
                        }
                }
                TestContext.Out.WriteLine($"{slug}: {seen} vertices, moved up to {most:F2} m, moguls to {moguls:F2} m");
                Assert.That(seen, Is.GreaterThan(1000));
                Assert.That(past, Is.GreaterThan(100), "the lane past the shapes was rebuilt too");
                jump.PointAt(-8, out double ax, out double ay);
                Assert.That(t.GroundNow(ax, ay), Is.EqualTo(ground.groundHeight(ax, ay)).Within(1e-6), "a camera's ground");
                if (slug == "vail") Assert.That(most > 0.05 && moguls > 0.2, Is.True, "bumps and moguls there to take out");
                Assert.That(ChunkMesh.Lift(edits, ax, ay, 4), Is.Zero, "coarser chunks read other heights");
            }
            finally { t.Close(); }
            Assert.That(host.Failures, Is.Empty);
        }
    }
}

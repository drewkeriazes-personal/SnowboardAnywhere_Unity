using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Roads.EditorTests
{
    /// <summary>
    /// <see cref="Drape"/> on synth's terrain (skipped without packs/synth): a grid of points over the bump chunks round
    /// the moguls set's strongest cell stays on the drawn surface while a new mogul season rebuilds those chunks in place, both for a drape
    /// updated every frame (the roads) and for one updated only afterwards (the piste overlay while hidden).
    /// </summary>
    public sealed class DrapeTests
    {
        const double Lift = 0.25;
        TerrainLod terrain;

        [TearDown]
        public void Close() { if (terrain != null) Object.DestroyImmediate(terrain.gameObject); }

        [Test]
        public void ADrapeFollowsChunksRebuiltInPlace()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no synth pack at {dir}");
            terrain = new GameObject("drape test").AddComponent<TerrainLod>();
            terrain.slug = "synth";
            terrain.maxBuilds = int.MaxValue;
            terrain.maxUploads = int.MaxValue;
            var stream = PackStream.Open("synth");
            Assert.IsNotNull(stream.Reader.Moguls, "synth has a moguls set");
            var (sx, sy) = StrongestMoguls(stream.Reader.Moguls);
            terrain.Init(stream);
            double creep = TerrainMoguls.SeasonCreep(2, 2026);
            terrain.SetMoguls(1, creep);
            var focus = WorldFrame.ToUnity(sx, sy, terrain.Tiles.GroundNow(sx, sy) + 1.7);
            Settle(focus, null);

            var x = new List<double>(); var y = new List<double>();
            foreach (var c in terrain.Shown.Where(c => c.Res <= DemGround.MOGUL_MAX_RES))
                for (int j = 0; j < 8; j++)
                    for (int i = 0; i < 8; i++) { x.Add(c.MinX + (i + 0.37) / 8 * c.Size); y.Add(c.MinY + (j + 0.61) / 8 * c.Size); }
            Assert.IsNotEmpty(x, "bump chunks drawn at the start");
            var z = Enumerable.Repeat(double.NaN, x.Count).ToList();
            var color = Enumerable.Repeat(Color.white, x.Count).ToList();
            var index = Enumerable.Range(0, x.Count).ToList();
            using var every = new Drape(terrain, x, y, z, color, index, MeshTopology.Points, Lift, false, false);
            using var late = new Drape(terrain, x, y, z, color, index, MeshTopology.Points, Lift, false, false);
            Assert.IsTrue(every.Update(null), "the first update drapes everything");
            late.Update(null);
            AssertOnSurface(every, x, y, "settled");
            var before = every.mesh.vertices.Select(v => v.y).ToArray();
            var shown = terrain.Shown.ToHashSet();

            int rebuilt = 0;
            terrain.ChunkRebuilt += _ => rebuilt++;
            terrain.SetMoguls(0, creep);
            int frame = 0;
            Settle(focus, () => { every.Update(null); AssertOnSurface(every, x, y, $"frame {++frame} of the rebuild"); });
            late.Update(null);
            AssertOnSurface(late, x, y, "updated once after the rebuild");

            Assert.Greater(rebuilt, 0, "the season rebuilt chunks in place");
            CollectionAssert.AreEquivalent(shown, terrain.Shown, "the drawn cut did not change: only the rebuild can re-drape");
            var after = every.mesh.vertices;
            Assert.Greater(Enumerable.Range(0, after.Length).Count(i => Math.Abs(after[i].y - before[i]) > 0.01f), 0,
                "the rebuild moved the surface under the drape");
        }

        /// <summary>
        /// The centre-most of the set's strongest cells, every tile loaded: synth's start lies south of the set, where the
        /// bump chunks have no amplitude and a new season leaves their heights as they were.
        /// </summary>
        static (double x, double y) StrongestMoguls(MaskSet m)
        {
            m.LoadAll();
            const double Step = 8;
            var o = new double[4];
            double x1 = m.Meta.MinX + m.Meta.TilesX * m.Size, y1 = m.Meta.MinY + m.Meta.TilesY * m.Size;
            double cx = (m.Meta.MinX + x1) / 2, cy = (m.Meta.MinY + y1) / 2;
            double best = 0, bestD = double.MaxValue, bx = cx, by = cy;
            for (double y = m.Meta.MinY + Step / 2; y < y1; y += Step)
                for (double x = m.Meta.MinX + Step / 2; x < x1; x += Step)
                {
                    double a = m.Sample(x, y, o)[0], d = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                    if (a < best || a == best && d >= bestD) continue;
                    best = a; bestD = d; bx = x; by = y;
                }
            Assert.Greater(best, 0.5, "synth's moguls set has a strong field");
            return (bx, by);
        }

        void Settle(Vector3 focus, Action eachTick)
        {
            var t0 = DateTime.UtcNow;
            do
            {
                terrain.Tick(focus);
                eachTick?.Invoke();
                if (terrain.Busy || terrain.Tiles.Pending > 0) Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "settle");
            } while (!terrain.Settled);
        }

        void AssertOnSurface(Drape d, List<double> x, List<double> y, string when)
        {
            var v = d.mesh.vertices;
            for (int i = 0; i < v.Length; i++)
            {
                double want = terrain.SurfaceHeight(x[i], y[i]) + Lift;
                if (Math.Abs(v[i].y - want) > 1e-3) Assert.Fail($"{when}: the point at {x[i]:F1}, {y[i]:F1} is at {v[i].y:F3}, the surface + lift {want:F3}");
            }
        }
    }
}

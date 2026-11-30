using System;
using System.IO;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Terrain.EditorTests
{
    /// <summary>FEAT-430 (U-41): the drawn terrain has no step across any chunk edge (vail; skipped without the pack)</summary>
    public sealed class TerrainSeamTests
    {
        TerrainLod terrain;

        [SetUp]
        public void Open()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "vail");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no vail pack at {dir}");
            terrain = new GameObject("terrain test").AddComponent<TerrainLod>();
            terrain.maxBuilds = int.MaxValue;
            terrain.maxUploads = int.MaxValue;
            terrain.Init();
        }

        [TearDown]
        public void Close() { if (terrain != null) Object.DestroyImmediate(terrain.gameObject); }

        void Settle(double x, double y, double eye)
        {
            terrain.Finish();
            var focus = WorldFrame.ToUnity(x, y, terrain.Tiles.GroundNow(x, y) + eye);
            var t0 = DateTime.UtcNow;
            do
            {
                terrain.Tick(focus);
                if (terrain.Busy || terrain.Tiles.Pending > 0) Thread.Sleep(1);
                Assert.Less((DateTime.UtcNow - t0).TotalSeconds, 300, "settle");
            } while (!terrain.Settled);
        }

        // the vail start (pack meta.start), then the TS canopy-views.json aerial 700 m over it: levels change around the camera
        [TestCase(-722.64, 510.17, 1.7)]
        [TestCase(-727, 524, 700)]
        public void NoStepAcrossChunkEdges(double x, double y, double eye)
        {
            Settle(x, y, eye);
            var (worst, over, points) = terrain.SeamCheck();
            Assert.Greater(points, 100000, "edge points checked");
            Assert.AreEqual(0, over, $"edge points stepping over 1 mm (worst {worst * 1000:F3} mm)");
            Assert.Greater(terrain.MaxLevelShown, 10, "fine chunks near the focus");
            double ground = terrain.Pack.DemHeight(x, y), drawn = terrain.SurfaceHeight(x, y);
            Assert.AreEqual(ground, drawn, 0.5, "drawn surface at the focus");
        }
    }
}

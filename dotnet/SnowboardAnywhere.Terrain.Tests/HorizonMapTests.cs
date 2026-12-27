using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Terrain.Tests
{
    public class HorizonMapTests
    {
        const int N = 128;
        const double Res = 32, Degree = Math.PI / 180;

        Queue<Action> _queue;
        int _reads;

        [SetUp]
        public void SetUp() { _queue = new Queue<Action>(); _reads = 0; }

        /// <summary>flat ground with a 200 m wall across the middle, west to east</summary>
        static HorizonGrid Wall()
        {
            var z = new float[N * N];
            for (int col = 0; col < N; col++) z[N / 2 * N + col] = 200;
            return new HorizonGrid(-N * Res / 2, -N * Res / 2, Res, N, N, z);
        }

        HorizonMap Map(Func<HorizonGrid> ground = null) => new HorizonMap(() => { _reads++; return (ground ?? Wall)(); }, _queue.Enqueue);

        static bool Look(HorizonMap map, double azimuth) => map.Update(Math.Sin(azimuth * Degree), Math.Cos(azimuth * Degree));

        /// <summary>how lit it is this far north of the wall, under a 10 degree light</summary>
        static double North(HorizonMap map, double metres) => map.Lit(0, metres, 10 * Degree);

        HorizonMap Baked(double azimuth)
        {
            var map = Map();
            Look(map, azimuth);
            _queue.Dequeue()();
            Assert.IsTrue(Look(map, azimuth), "the new map is announced");
            return map;
        }

        [Test]
        public void ShadeFallsOnTheFarSideOfTheLightItIsGiven()
        {
            var south = Baked(180);
            Assert.AreEqual(0, North(south, 400), "behind the wall");
            Assert.AreEqual(1, North(south, -400), "before it");
            Assert.AreEqual(0, North(Baked(0), -400), "the moon in the north shades the other side");
        }

        [Test]
        public void TheEdgeIsAsWideAsTheSun()
        {
            var map = Baked(180);
            double top = map.Horizon.Sample(0, 400);
            Assert.AreEqual(0.5, map.Lit(0, 400, top), 1e-9, "half the sun over the wall");
            Assert.AreEqual(0, map.Lit(0, 400, top - HorizonMap.LightRadius), 1e-9);
            Assert.AreEqual(1, map.Lit(0, 400, top + HorizonMap.LightRadius), 1e-9);
        }

        [Test]
        public void ALightUnderTheHorizonLightsNothing([Values(-1, -30, -90)] double elevation)
        {
            var map = Baked(180);
            for (double y = -2000; y <= 2000; y += 250) Assert.AreEqual(0, map.Lit(0, y, elevation * Degree));
        }

        [Test]
        public void OutsideTheMapIsLitAndTheShadeEasesOutTowardItsBorder()
        {
            var map = Baked(180);
            double half = N * Res / 2;
            foreach (var (x, y) in new[] { (half + 1, 400), (-half - 1, 400), (0, half + 1), (0, -half - 1), (1e7, 1e7), (double.NaN, 0) })
                Assert.AreEqual(1, map.Lit(x, y, 1 * Degree), $"{x}, {y}");
            // from the outermost cell's centre
            double Inside(double metres) => map.Horizon.Sample(half - Res / 2 - metres, 400);
            double whole = map.Horizon.Sample(0, 400);
            Assert.AreEqual(whole, Inside(HorizonMap.EdgeM), 1e-6, "whole until the edge begins");
            Assert.AreEqual(whole / 2, Inside(HorizonMap.EdgeM / 2), 1e-6);
            Assert.AreEqual(0, Inside(0));
        }

        [Test]
        public void ANewBakeWaitsForTheLightToTurnAndTheHeightsAreReadOnce([Values(0, 90, 180, 270)] double around)
        {
            var map = Baked(around - 0.1);
            Look(map, around + 0.1);
            Assert.AreEqual(0, _queue.Count, "0.2 degrees, across where an azimuth starts over too");
            Look(map, around + 0.5);
            Assert.AreEqual(1, _queue.Count, "0.6 degrees");
            _queue.Dequeue()();
            Assert.AreEqual(1, _reads);
        }

        [Test]
        public void ALightOverheadBakesNothing()
        {
            var map = Map();
            Assert.IsFalse(map.Update(0, 0));
            Assert.AreEqual(0, _queue.Count);
            Assert.AreEqual(1, North(map, 400));
        }

        [Test]
        public void TheOldMapStaysUntilTheNewOneIsReady()
        {
            var map = Baked(180);
            var before = (float[])map.Horizon.Cells.Clone();
            for (int turn = 1; turn <= 3; turn++)
            {
                Look(map, 180 - 40 * turn);
                _queue.Dequeue()();
                CollectionAssert.AreEqual(before, map.Horizon.Cells, "the bake writes elsewhere");
                Assert.IsTrue(Look(map, 180 - 40 * turn));
                CollectionAssert.AreNotEqual(before, map.Horizon.Cells);
                before = (float[])map.Horizon.Cells.Clone();
            }
        }

        [Test]
        public void TheTexelsAreTheHorizon()
        {
            var map = Baked(180);
            var taken = map.Horizon.Texels;
            Look(map, 90);
            _queue.Dequeue()();
            Assert.AreSame(taken, map.Horizon.Texels, "a bake that waits to be taken leaves the ones drawn alone");
            for (int i = 0; i < taken.Length; i++)
                Assert.AreEqual(map.Horizon.Cells[i], taken[i] / 65535.0 * Math.PI / 2, 2e-5, $"cell {i}");
        }

        [Test]
        public void ItIsSettledOnlyWithNoBakeRunningOrDue()
        {
            var map = Map();
            bool Settled(double azimuth) => map.Settled(Math.Sin(azimuth * Degree), Math.Cos(azimuth * Degree));
            Assert.IsFalse(Settled(180), "none asked for yet");
            Look(map, 180);
            Assert.IsFalse(Settled(180), "it runs");
            _queue.Dequeue()();
            Assert.IsFalse(Settled(180), "it is not drawn yet");
            Look(map, 180);
            Assert.IsTrue(Settled(180));
            Assert.IsFalse(Settled(170), "the light turned");
            map.Close();
            Assert.IsTrue(Settled(170), "no more to wait for");
        }

        [Test]
        public void ThePacksGroundIsReadWithoutLoadingItsTiles()
        {
            var pack = PackReader.Load(Terrains.PackDir("synth"));
            var ground = HorizonGrid.Read(pack);
            Assert.AreEqual((0, 0), (pack.Mid.LoadedCount, pack.Far.LoadedCount), "the rider's heights come from what was streamed");
            double x = ground.MinX + (ground.Width / 2 + 0.5) * ground.Res, y = ground.MinY + (ground.Height / 2 + 0.5) * ground.Res;
            pack.Mid.LoadAll();
            Assert.AreEqual(pack.Mid.Sample(x, y), ground.Sample(x, y), 1e-3);
        }

        [Test]
        public void OneBakeAtATimeAndTheLastLightWins()
        {
            var map = Map();
            foreach (double azimuth in new[] { 180.0, 90, 270, 0 }) Assert.IsFalse(Look(map, azimuth));
            Assert.AreEqual(1, _queue.Count);
            _queue.Dequeue()();
            Look(map, 0);
            Assert.AreEqual(1, _queue.Count, "straight on to where the light is now");
            _queue.Dequeue()();
            Look(map, 0);
            Assert.AreEqual(0, North(map, -400));
            Assert.AreEqual(1, North(map, 400));
            Assert.AreEqual(0, _queue.Count);
        }

        [Test]
        public void AClosedMapDropsTheBakeThatWasRunning()
        {
            var map = Baked(180);
            Look(map, 90);
            map.Close();
            _queue.Dequeue()();
            Assert.IsTrue(Look(map, 90), "the map went");
            Assert.IsNull(map.Horizon);
            Assert.IsFalse(Look(map, 0));
            Assert.AreEqual(0, _queue.Count);
        }

        [Test]
        public void ClosedWhileItsBakeRunsItStaysClosed()
        {
            HorizonMap map = null;
            map = Map(() => { map.Close(); return Wall(); });
            Look(map, 180);
            _queue.Dequeue()();
            Look(map, 180);
            Assert.IsNull(map.Horizon);
        }

        [Test]
        public void NoHeightsMeansNoShade()
        {
            var map = Map(() => null);
            Look(map, 180);
            _queue.Dequeue()();
            Assert.IsFalse(Look(map, 0));
            Assert.AreEqual(1, North(map, 400));
            Assert.AreEqual(0, _queue.Count);
        }

        [Test]
        public void AFailedReadIsReportedOnceAndMeansNoShade()
        {
            var map = Map(() => throw new IOException("bad tile"));
            Look(map, 180);
            Assert.Throws<IOException>(() => _queue.Dequeue()());
            Assert.IsFalse(Look(map, 0));
            Assert.AreEqual(1, North(map, 400));
            Assert.AreEqual(0, _queue.Count, "not tried again every frame");
        }

        [Test]
        public void HolesInTheMidHeightsAreFilledFromTheFarOnes()
        {
            const int tile = 4;
            HeightSet Set(double res, double min, float z, int tiles)
            {
                var m = new GridMeta { Res = res, TileSize = tile, MinX = min, MinY = min, TilesX = tiles, TilesY = tiles };
                m.MaxX = m.MaxY = min + res * tile * tiles;
                var set = new HeightSet("none", m);
                for (int i = 0; i < tiles * tiles; i++)
                {
                    var data = new float[tile * tile];
                    Array.Fill(data, z);
                    set.SetTile(i % tiles, i / tiles, data);
                }
                return set;
            }

            var mid = Set(16, 0, 100, 2);
            // the north-east tile: one sample gone from its south-west cell, all four from its north-east one
            var holed = new float[tile * tile];
            Array.Fill(holed, 100f);
            holed[3 * tile] = float.NaN;
            holed[2] = holed[3] = holed[tile + 2] = holed[tile + 3] = float.NaN;
            mid.SetTile(1, 1, holed);
            mid.SetTile(0, 0, null);

            var ground = HorizonGrid.Ground(mid, Set(128, -256, 700, 1));
            Assert.AreEqual((4, 4, 32.0), (ground.Width, ground.Height, ground.Res));
            CollectionAssert.AreEqual(new float[]
            {
                700, 700, 100, 100,
                700, 700, 100, 100,
                100, 100, 100, 100,
                100, 100, 100, 700,
            }, ground.Cells);
            Assert.IsNaN(HorizonGrid.Ground(mid, null).Cells[0], "no far set");
            Assert.IsNull(HorizonGrid.Ground(null, mid));
        }
    }
}

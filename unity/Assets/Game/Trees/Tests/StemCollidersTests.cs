using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The generated stems are solid near the rider only (TS Vegetation STAND_COLLIDE, 150 m past a cell's half-diagonal),
    /// follow a cell the stream regenerates or drops, and never touch the pack trunks of the same cell; and the near LOD
    /// bands with LOD0 off (-lowgfx on the Low preset).
    /// </summary>
    public class StemCollidersTests
    {
        const double Cs = 1000;
        readonly Dictionary<(int, int), TreeCell> _cells = new Dictionary<(int, int), TreeCell>();
        ColliderFeed _feed;
        StemColliders _stems;

        /// <summary>a 1 km cell with `crowns` pack crowns then `stems` generated stems, all 20 m tall at its centre</summary>
        static TreeCell Cell(int cx, int cy, int crowns, int stems)
        {
            var d = new float[(crowns + stems) * PackReader.RecordFloats];
            for (int i = 0; i < crowns + stems; i++)
            {
                int o = i * PackReader.RecordFloats;
                d[o] = (float)((cx + 0.5) * Cs + i); d[o + 1] = (float)((cy + 0.5) * Cs); d[o + 2] = 3000; d[o + 3] = 20;
            }
            return new TreeCell
            {
                Cx = cx, Cy = cy, MinX = cx * Cs, MinY = cy * Cs, Size = Cs, Records = d, CrownCount = crowns, Density = stems > 0 ? 1 : 0,
            };
        }

        [SetUp]
        public void Open()
        {
            _cells.Clear();
            _feed = new ColliderFeed();
            _stems = new StemColliders(() => _cells, _feed);
        }

        [Test]
        public void StemsNearTheRiderAreTrunks()
        {
            _cells[(0, 0)] = Cell(0, 0, 2, 3);
            _stems.Update(500, 500);
            Assert.AreEqual(3, _feed.Collider.cylinderCount, "the three stems, not the two pack crowns");
            Assert.True(_feed.Collider.blocked(502, 500, 3005, 0.3), "the first stem stops the rider");
            Assert.False(_feed.Collider.blocked(500, 500, 3005, 0.3), "the pack crowns are TreeColliders', not added again");
            var hit = _feed.Collider.near(502, 500, 0.1);
            Assert.AreEqual(1, hit.Count);
            Assert.AreEqual(new[] { 0.4f, 2999, 3020 }, new[] { hit[0][2], hit[0][3], hit[0][4] }, "radius 0.02 h, from z - 1 to z + h");
        }

        [Test]
        public void StemsGoPastTheReachAndComeBack()
        {
            _cells[(0, 0)] = Cell(0, 0, 0, 3);
            // the cell's centre is at (500, 500); 0.71 of a 1 km cell plus 150 m out
            _stems.Update(500 + 710 + 149, 500);
            Assert.AreEqual(3, _feed.Collider.cylinderCount, "inside the reach");
            _stems.Update(500 + 710 + 151, 500);
            Assert.AreEqual(0, _feed.Collider.cylinderCount, "out past it");
            _stems.Update(500, 500);
            Assert.AreEqual(3, _feed.Collider.cylinderCount, "back in, once");
        }

        [Test]
        public void ARegeneratedCellSwapsItsStemsAndADroppedOneTakesThemOut()
        {
            _feed.Cylinder("0_0", 1, 1, 1, 0, 1); // TreeColliders' pack trunk under the cell's key
            _cells[(0, 0)] = Cell(0, 0, 1, 3);
            _stems.Update(500, 500);
            Assert.AreEqual(4, _feed.Collider.cylinderCount);
            _cells[(0, 0)] = Cell(0, 0, 1, 5); // the Forest setting went up
            _stems.Update(500, 500);
            Assert.AreEqual(6, _feed.Collider.cylinderCount, "the new density's stems replace the old");
            _cells.Remove((0, 0));
            _stems.Update(500, 500);
            Assert.AreEqual(1, _feed.Collider.cylinderCount, "dropped: only the pack trunk is left");
            Assert.AreEqual(0, _stems.SolidCells);
        }

        [Test]
        public void ACellWithoutStemsAddsNothing()
        {
            _cells[(0, 0)] = Cell(0, 0, 4, 0);
            _stems.Update(500, 500);
            Assert.AreEqual(0, _feed.Collider.cylinderCount);
            Assert.AreEqual(0, _stems.SolidCells);
        }

        [Test]
        public void NoStreamYetAddsNothing()
        {
            var stems = new StemColliders(() => null, _feed);
            stems.Update(0, 0);
            Assert.AreEqual(0, _feed.Collider.cylinderCount);
        }

        [Test]
        public void WithoutLod0TheConesRunFromTheCamera()
        {
            var (l0, l1) = TreeRenderer.NearBands(0, 288);
            Assert.Greater(l0.x, 1e7f, "LOD0's band lies past any tree");
            Near(new Vector4(-2, -1, 288 - 7.2f, 288 + 7.2f), l1, "LOD1 from the camera to its edge's crossfade");
            var (n0, n1) = TreeRenderer.NearBands(400, 600);
            Near(new Vector4(-2, -1, 390, 410), n0, "with LOD0: the cards to 400 m, crossfading over 20 m");
            Near(new Vector4(390, 410, 585, 615), n1, "then the cones");
        }

        static void Near(Vector4 want, Vector4 got, string what)
        {
            Assert.Less(Vector4.Distance(want, got), 1e-3f, $"{what}: {got} for {want}");
        }
    }
}

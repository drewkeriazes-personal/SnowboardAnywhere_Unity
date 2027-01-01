using System;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// The tree shade map's rules (TreeShadeLayers, TS world/TreeShade.ts): when each nested square redraws, which cells it
    /// draws, the trees' shadow inputs, and the terrain's handover from the real shadow map.
    /// </summary>
    public sealed class TreeShadeLayersTests
    {
        // the sun 30 degrees up, from the south
        static readonly (double x, double y, double z) Sun = (0, -0.8660254037844386, 0.5);

        static int Tick(TreeShadeLayers s, double x = 0, double y = 0) => s.Update(x, y, Sun.x, Sun.y, Sun.z);

        /// <summary>a map with every layer drawn round (x, y)</summary>
        static TreeShadeLayers Drawn(double x = 0, double y = 0)
        {
            var s = new TreeShadeLayers(2048);
            for (int i = 0; i < 3; i++) Tick(s, x, y);
            Assert.That(s.Layers.All(l => l.Drawn && !l.Dirty), "drawn");
            return s;
        }

        [Test]
        public void OneLayerPerTickFinestFirst()
        {
            var s = new TreeShadeLayers(2048);
            Assert.That(s.Layers.All(l => !l.Drawn), "a new map draws nothing until it ticks: the terrain ignores it");
            Assert.AreEqual(new[] { 0, 1, 2, -1 }, Enumerable.Range(0, 4).Select(_ => Tick(s)).ToArray());
            Assert.AreEqual(new[] { 0.5, 1, 2 }, s.Layers.Select(l => l.Texel).ToArray(), "texels at 2048 px");
        }

        [Test]
        public void IdleOnceATickHasNothingToRedraw()
        {
            var s = new TreeShadeLayers(2048);
            Assert.IsFalse(s.Idle, "a new map has every layer to draw");
            for (int i = 0; i < 3; i++) { Tick(s); Assert.IsFalse(s.Idle, $"tick {i}: a layer drawn, maybe more to come"); }
            Tick(s);
            Assert.IsTrue(s.Idle, "the fourth tick draws nothing");
            s.Add((0, 0), -500, -500, 1000, 5);
            Assert.IsFalse(s.Idle, "a cell came: its shadows wait for a tick");
            for (int i = 0; i < 4; i++) Tick(s);
            Assert.IsTrue(s.Idle);
            s.Remove((0, 0));
            Assert.IsFalse(s.Idle, "a cell went");
            Tick(s);
            s.Invalidate();
            Assert.IsFalse(s.Idle, "a lost target");
            s = new TreeShadeLayers(2048);
            s.Update(0, 0, 1, 0, 0.0);
            s.Update(0, 0, 1, 0, 0.0);
            Assert.IsTrue(s.Idle, "with the sun down the finest layer is all there is to wait for");
        }

        [Test]
        public void ALayerRecentresPastAFifthOfItsWidth()
        {
            var s = Drawn();
            Assert.AreEqual(-1, Tick(s, 102, 0), "under a fifth of 512 m: no redraw");
            Assert.AreEqual(0, Tick(s, 103, 0), "past it: the finest layer");
            Assert.AreEqual(-1, Tick(s, 103, 0), "and only that one");
            Assert.AreEqual(0, Tick(s, 0, -205), "the finest first");
            Assert.AreEqual(1, Tick(s, 0, -205), "then a fifth of 1024 m");
            Assert.AreEqual(-1, Tick(s, 0, -205), "not a fifth of 2048 m");
        }

        [Test]
        public void TheCentreSnapsToTheTexelGrid()
        {
            var s = new TreeShadeLayers(2048);
            Tick(s, 100.3, -40.8);
            Assert.AreEqual((100.5, -41.0), (s.Layers[0].Cx, s.Layers[0].Cy), "0.5 m texels");
            Tick(s, 100.3, -40.8);
            Assert.AreEqual((100.0, -41.0), (s.Layers[1].Cx, s.Layers[1].Cy), "1 m texels");
        }

        [Test]
        public void TheSunTurningRedrawsEveryLayer()
        {
            var s = Drawn();
            double a = 0.2 * Math.PI / 180, b = 0.3 * Math.PI / 180;
            Assert.AreEqual(-1, s.Update(0, 0, Sun.x, Sun.y * Math.Cos(a) - Sun.z * Math.Sin(a), Sun.y * Math.Sin(a) + Sun.z * Math.Cos(a)),
                "0.2 degrees: nothing");
            Assert.AreEqual(0, s.Update(0, 0, Sun.x, Sun.y * Math.Cos(b) - Sun.z * Math.Sin(b), Sun.y * Math.Sin(b) + Sun.z * Math.Cos(b)),
                "0.3 degrees: from the finest");
            Assert.That(s.Layers.Skip(1).All(l => l.Dirty), "every other layer waits its turn");
        }

        [Test]
        public void WithTheSunDownOnlyTheFinestLayerIsKeptUpForTheSkysShade()
        {
            var s = new TreeShadeLayers(2048);
            Assert.AreEqual(0, s.Update(0, 0, 1, 0, 0.019), "under 0.02: the crowns still hide the sky");
            Assert.IsNaN(s.Sun.x, "with no sun to throw a shadow from");
            Assert.AreEqual(-1, s.Update(0, 0, 1, 0, 0.0), "once");
            Assert.AreEqual(0, s.Update(103, 0, 1, 0, 0.0), "it follows the camera");
            Assert.That(s.Layers.Skip(1).All(l => !l.Drawn), "the far layers hold shadows alone: nothing to draw");
            Assert.AreEqual(0, Tick(s, 103, 0), "the sun's first light draws them all");
            Assert.AreEqual(1, Tick(s, 103, 0));
            s = Drawn();
            Assert.AreEqual(0, s.Update(5000, 0, 1, 0, 0.0));
            Assert.AreEqual(-1, s.Update(5000, 0, 1, 0, 0.0), "the far layers wait for the sun, far off or not");
            Assert.That(s.Layers.All(l => l.Drawn), "and keep what they had");
            Assert.AreEqual(Sun, s.Sun, "drawn from the last sun, which it may come back to");
            Assert.AreEqual(1, Tick(s, 5000, 0), "back up in the same place");
        }

        [Test]
        public void ACellArrivingMarksTheLayersItReaches()
        {
            var s = Drawn();
            Assert.IsTrue(s.Add((1, 0), 1200, 0, 1000, 5));
            Assert.AreEqual(new[] { false, true, true }, s.Layers.Select(l => l.Dirty).ToArray(),
                "1200 m east: the 512 m square is out of its 400 m reach, the 1024 m square is in");
            Assert.AreEqual(new[] { (1, 0) }, s.CellsIn(1).ToArray());
            Assert.IsEmpty(s.CellsIn(0));
        }

        [Test]
        public void AFarCellMarksNothing()
        {
            var s = Drawn();
            s.Add((9, 9), 9000, 9000, 1000, 5);
            Assert.That(s.Layers.All(l => !l.Dirty));
        }

        [Test]
        public void ACellLeavingMarksTheLayersItReaches()
        {
            var s = Drawn();
            s.Add((0, 0), -500, -500, 1000, 5);
            for (int i = 0; i < 3; i++) Tick(s);
            Assert.IsTrue(s.Remove((0, 0)));
            Assert.That(s.Layers.All(l => l.Dirty), "under the camera: every layer");
            Assert.IsFalse(s.Remove((0, 0)), "gone already");
        }

        [Test]
        public void ARegeneratedCellReplacesTheOld()
        {
            var s = Drawn();
            s.Add((0, 0), -500, -500, 1000, 5);
            for (int i = 0; i < 3; i++) Tick(s);
            s.Add((0, 0), -500, -500, 1000, 50);
            Assert.AreEqual(1, s.CellCount, "one cell under the key");
            Assert.That(s.Layers.All(l => l.Dirty), "its new trees redraw");
        }

        [Test]
        public void AnEmptyCellIsNotKept()
        {
            var s = Drawn();
            s.Add((0, 0), -500, -500, 1000, 5);
            for (int i = 0; i < 3; i++) Tick(s);
            Assert.IsFalse(s.Add((0, 0), -500, -500, 1000, 0), "regenerated with no trees");
            Assert.AreEqual(0, s.CellCount);
            Assert.That(s.Layers.All(l => l.Dirty), "the old trees' shadows go");
        }

        [Test]
        public void ClearTurnsEveryLayerOff()
        {
            var s = Drawn();
            s.Add((0, 0), -500, -500, 1000, 5);
            s.Clear();
            Assert.That(s.Layers.All(l => !l.Drawn && l.Dirty && double.IsNaN(l.Cx)), "off, as a new map");
            Assert.AreEqual(0, s.CellCount);
            Assert.AreEqual(0, Tick(s), "draws again from the finest");
        }

        [Test]
        public void TheGateTakesOverWhereTheRealShadowsEnd()
        {
            var e = TreeBands.Edges(1, true, null);
            float f1 = TreeBands.FadeWidth(e.B1) / 2;
            // the PC asset: 460 m, one cascade with its 0.1078 border; the renderer culls casters at 480 m
            var (from, full) = TreeShadeLayers.Gate(480, e.B1, f1, 0.1078f);
            Assert.AreEqual(Math.Min(e.B1 + f1, 460), full, 1e-3, "where the first of LOD1's edge and the shadow distance ends");
            Assert.AreEqual(Math.Min(e.B1 - f1, 460 * (1 - 0.1078f)), from, 1e-3);
            (from, full) = TreeShadeLayers.Gate(480, 2000, 50, 0.1078f);
            Assert.AreEqual((460 * (1 - 0.1078f), 460f), (from, full), "LOD1 past the shadow distance: URP's fade band");
            (from, full) = TreeShadeLayers.Gate(480, 2000, 50, 0);
            Assert.Less(from, full, "no border: still a fade, never equal edges");
        }

        [Test]
        public void WithNoRealShadowsTheGateIsTs()
        {
            Assert.AreEqual((200f, 320f), TreeShadeLayers.Gate(-1, 400, 10, 0.1f));
        }

        static TreeCell Cell(params (float x, float y, float h, float crown, byte sp)[] trees) => new TreeCell
        {
            MinX = 1000, MinY = 2000, Size = 1000,
            Records = trees.SelectMany(t => new[] { t.x, t.y, 0f, t.h, 0f, 0f }).ToArray(),
            Crown = trees.Select(t => t.crown).ToArray(), Lone = trees.Select(t => t.sp == 0).ToArray(),
            Species = trees.Select(t => t.sp).ToArray(),
        };

        [Test]
        public void TheSlopeIsTheGroundsGradient()
        {
            var c = Cell((1500, 2500, 20, 3, 4));
            var o = TreeShadeLayers.Instances(c, (x, y) => 0.25 * x - 0.5 * y + 100);
            Assert.AreEqual(TreeShadeLayers.Floats, o.Length);
            Assert.AreEqual(new[] { 1500f, 2500f, 20f, 3f, 4f }, o.Take(5).ToArray(), "x, y, height, crown, species");
            Assert.AreEqual(0.25, o[5], 1e-6, "dz/dx");
            Assert.AreEqual(-0.5, o[6], 1e-6, "dz/dy");
            Assert.AreEqual(0, o[7], "in a stand");
        }

        [Test]
        public void TreesAtTheCellEdgeClampToTheGrid()
        {
            // a ramp the grid only sees past the cell's last row and column: the last square holds the slope
            var c = Cell((-5000, 9000, 10, 2, 0), (1000, 2000, 10, 2, 0));
            var o = TreeShadeLayers.Instances(c, (x, y) => y > 2990 ? 50 : 0);
            Assert.That(o.All(v => !float.IsNaN(v)), "no read outside the grid");
            Assert.AreEqual(0, o[5], 1e-6, "a tree far west reads the grid's west edge, flat");
            Assert.AreEqual(2.5, o[6], 1e-3, "and far north its top square, rising (TS m - 2.001)");
            Assert.AreEqual((0f, 0f), (o[13], o[14]), "the corner tree in flat ground");
            Assert.AreEqual((1f, 1f), (o[7], o[15]), "both alone, so their shadows grow with them");
        }

        [Test]
        public void AnEmptyCellHasNoInstances() => Assert.IsEmpty(TreeShadeLayers.Instances(Cell(), (x, y) => 0));

        [Test]
        public void EachSpeciesTakesItsDarkness()
        {
            var dark = TreeSpecies.All.Select(s => TreeShadeLayers.Darkness(s.Form)).ToArray();
            // TS TreeShade.ts DARK over the ten kit species
            Assert.AreEqual(new[] { 1f, 0.35f, 1f, 1f, 0.85f, 1f, 0.8f, 0.3f, 0.4f, 1f }, dark);
        }
    }
}

using System;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.Trees.Kit;

namespace SnowboardAnywhere.TreeKit.Tests
{
    /// <summary>
    /// The needle cells and conifer barks painted from photos (ShootPaint, BarkPaint): the forest stays as thick as with
    /// TS's painting, no branch is cut off at its cell's edge, and a hued bark still averages to the grey its tint expects.
    /// </summary>
    public class AtlasPaintTests
    {
        static readonly byte[] Image = TreeAtlas.Build().Mips[0];

        static TreeAtlas.Region Region(int cell, bool bark) => TreeAtlas.Layout().First(r => r.Bark == bark && r.Cell == cell);

        static int At(TreeAtlas.Region r, int x, int y) => ((r.Y0 + y) * TreeAtlas.Size + r.X0 + x) * 4;

        /// <summary>the share of each repainted cell TS's painting covered (its textures.ts through the same canvas)</summary>
        [TestCase(TreeSpecies.SpruceA, 0.4476)]
        [TestCase(TreeSpecies.SpruceB, 0.4144)]
        [TestCase(TreeSpecies.FirA, 0.3931)]
        [TestCase(TreeSpecies.FirB, 0.3647)]
        [TestCase(TreeSpecies.DouglasA, 0.4769)]
        [TestCase(TreeSpecies.DouglasB, 0.4389)]
        [TestCase(TreeSpecies.LodgepoleCell, 0.2295)]
        [TestCase(TreeSpecies.LimberCell, 0.3398)]
        public void TheRepaintKeepsEachCellsCover(int cell, double ts)
        {
            var r = Region(cell, false);
            int solid = 0;
            for (int y = 0; y < r.H; y++) for (int x = 0; x < r.W; x++) if (Image[At(r, x, y) + 3] >= 128) solid++;
            Assert.That(solid / (double)(r.W * r.H), Is.EqualTo(ts).Within(0.02));
        }

        [TestCase(TreeSpecies.SpruceA)]
        [TestCase(TreeSpecies.SpruceB)]
        [TestCase(TreeSpecies.FirA)]
        [TestCase(TreeSpecies.FirB)]
        [TestCase(TreeSpecies.DouglasA)]
        [TestCase(TreeSpecies.DouglasB)]
        [TestCase(TreeSpecies.LodgepoleCell)]
        [TestCase(TreeSpecies.LimberCell)]
        public void NoNeedleTouchesTheCellEdge(int cell)
        {
            const int Clear = 4;
            var r = Region(cell, false);
            for (int y = 0; y < r.H; y++)
                for (int x = 0; x < r.W; x++)
                {
                    bool edge = y < Clear || y >= r.H - Clear || x >= r.W - Clear;
                    if (edge) Assert.That(Image[At(r, x, y) + 3], Is.LessThan(128), $"texel {x}, {y}");
                }
        }

        [TestCase(0)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        public void BarkHueKeepsTheSwatchGrey(int swatch)
        {
            var r = Region(swatch, true);
            var mean = new double[3];
            int hued = 0;
            for (int y = 0; y < r.H; y++)
                for (int x = 0; x < r.W; x++)
                {
                    int i = At(r, x, y);
                    for (int c = 0; c < 3; c++) mean[c] += Linear(Image[i + c]) / (r.W * r.H);
                    if (Image[i] > Image[i + 2] + 20) hued++;
                }
            Assert.That(hued, Is.GreaterThan(20), "some of it has its own hue");
            Assert.That(mean[0], Is.EqualTo(mean[1]).Within(0.005), "red");
            Assert.That(mean[2], Is.EqualTo(mean[1]).Within(0.005), "blue");
        }

        static double Linear(byte v) { double c = v / 255.0; return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
    }
}

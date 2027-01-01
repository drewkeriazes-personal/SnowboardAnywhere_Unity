using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.EngineFree.Tests;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>A conifer on its own is drawn wider than its record; a stand, a tree line and the tree count are left alone.</summary>
    public class OpenCrownTests
    {
        [Test]
        public void ALoneConiferIsWiderAndAStandKeepsItsRecord()
        {
            Assert.That(OpenCrowns.Radius(TreeForm.Spruce, 13.5, 1.78, 0.03), Is.EqualTo(1.35 * 1.78).Within(1e-9), "on its own");
            Assert.That(OpenCrowns.Radius(TreeForm.Fir, 12, 1, 0.03), Is.EqualTo(0.17 * 12).Within(1e-9), "a pencil in the record");
            Assert.That(OpenCrowns.Radius(TreeForm.Fir, 12.4, 2.46, 0.03), Is.EqualTo(0.24 * 12.4).Within(1e-9), "no wider than the widest");
            Assert.That(OpenCrowns.Radius(TreeForm.Fir, 10, 3, 0), Is.EqualTo(3), "a record wider than that stays");
            Assert.That(OpenCrowns.Radius(TreeForm.Spruce, 20, 2.6, 0.5), Is.EqualTo(2.6), "in a closed stand");
            Assert.That(OpenCrowns.Radius(TreeForm.Aspen, 12, 1.5, 0), Is.EqualTo(1.5), "a leafless tree");
        }

        [Test]
        public void OnlyTreesOffTheTreeLinesAreWidened()
        {
            string dir = Repo.PackDir("synth");
            var pack = PackReader.Load(dir);
            TreeGenerator wide = new TreeGenerator(pack, Repo.Contract), narrow = new TreeGenerator(pack, Repo.Contract, openCrowns: false);
            int wider = 0;
            foreach (var (cx, cy) in wide.Cells())
            {
                TreeCell a = wide.Build(cx, cy, 1), b = narrow.Build(cx, cy, 1);
                Assert.That(a.Records, Is.EqualTo(b.Records), "no tree comes, goes or moves");
                for (int i = 0; i < a.Count; i++)
                {
                    Assert.That(a.Crown[i], Is.GreaterThanOrEqualTo(b.Crown[i]));
                    if (a.Crown[i] == b.Crown[i]) continue;
                    wider++;
                    Assert.That(wide.Lines?.TrimAt(a.Records[i * 6], a.Records[i * 6 + 1]) ?? 0, Is.EqualTo(0), "a tree on a line");
                }
            }
            Assert.That(wider, Is.GreaterThan(0), "the synth pack has open trees");
        }
    }
}

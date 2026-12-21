using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// How leafless a pack's far forest reads (<see cref="Clumps.BareStand"/>), from each packed resort's meta.vegetation
    /// as published (inline, so CI needs no packs): the hardwood packs read bare, the Colorado and Montana ones not at all,
    /// so their far forest stays exactly as it was.
    /// </summary>
    public class BareStandTests
    {
        static readonly PackContract Contract = PackContract.Load(TestContext.CurrentContext.TestDirectory);

        static PackMeta Meta(Dictionary<string, double> near, Dictionary<string, double> far, string region = "west", double lon = -106) =>
            new PackMeta { LonLat = new[] { lon, 40 }, Vegetation = new VegetationMeta { Region = region, TreeSpecies = near, FarTreeSpecies = far } };

        static double Bare(PackMeta m) => Clumps.BareStand(m, Contract.Species);

        [Test]
        public void BostonMillsReadsAsALeaflessForest() =>
            Assert.That(Bare(Meta(new Dictionary<string, double> { ["snag"] = 0.0025, ["hardwood"] = 0.9183, ["hemlock"] = 0.0793 },
                new Dictionary<string, double> { ["hardwood"] = 0.879, ["hemlock"] = 0.121 }, "east", -81.5)), Is.EqualTo(1));

        [Test]
        public void ConiferResortsStayEvergreen()
        {
            var vail = Meta(new Dictionary<string, double> { ["spruce"] = 0.2939, ["aspen"] = 0.1883, ["fir"] = 0.3242, ["lodgepole"] = 0.134,
                ["douglas-fir"] = 0.02, ["limber"] = 0.0003, ["snag"] = 0.0391 },
                new Dictionary<string, double> { ["spruce"] = 0.3547, ["krummholz"] = 0.006, ["fir"] = 0.3043, ["lodgepole"] = 0.3327, ["limber"] = 0.0022 });
            var breck = Meta(new Dictionary<string, double> { ["spruce"] = 0.2594, ["aspen"] = 0.16, ["krummholz"] = 0.001, ["fir"] = 0.3044,
                ["lodgepole"] = 0.2131, ["douglas-fir"] = 0.011, ["limber"] = 0.0024, ["snag"] = 0.0486 },
                new Dictionary<string, double> { ["spruce"] = 0.4435, ["krummholz"] = 0.0139, ["fir"] = 0.3672, ["lodgepole"] = 0.173, ["limber"] = 0.0024 });
            var bigSky = Meta(new Dictionary<string, double> { ["spruce"] = 0.2921, ["aspen"] = 0.0099, ["fir"] = 0.26, ["lodgepole"] = 0.2461,
                ["douglas-fir"] = 0.137, ["limber"] = 0.0054, ["snag"] = 0.0494 },
                new Dictionary<string, double> { ["spruce"] = 0.1618, ["fir"] = 0.1878, ["lodgepole"] = 0.6501, ["limber"] = 0.0002 });
            // the most aspen of the packs: a quarter of its drawn trees
            var pineCreek = Meta(new Dictionary<string, double> { ["spruce"] = 0.3071, ["aspen"] = 0.2459, ["fir"] = 0.3269, ["lodgepole"] = 0.0281,
                ["douglas-fir"] = 0.0224, ["limber"] = 0.0014, ["snag"] = 0.068 },
                new Dictionary<string, double> { ["spruce"] = 0.2156, ["fir"] = 0.2158, ["lodgepole"] = 0.5686 });
            Assert.That(new[] { Bare(vail), Bare(breck), Bare(bigSky), Bare(pineCreek) }, Is.All.EqualTo(0));
        }

        [Test]
        public void WithoutCountsTheRegionsUsualForestDecides()
        {
            Assert.That(Bare(Meta(null, null, "east", -81.5)), Is.EqualTo(1), "east: the hardwood mix the clumps bake");
            Assert.That(Bare(Meta(null, null, "west")), Is.EqualTo(0), "west: spruce, fir and lodgepole");
            Assert.That(Bare(new PackMeta { LonLat = new[] { -81.5, 41.0 } }), Is.EqualTo(1), "no vegetation block, east of -100");
        }

        [Test]
        public void UnknownNamesAndEmptySharesFallBackToTheRegion() =>
            Assert.That(Bare(Meta(new Dictionary<string, double> { ["birch"] = 0.9, ["hardwood"] = double.NaN, ["aspen"] = 0 }, null, "east", -81.5)),
                Is.EqualTo(1));

        [Test]
        public void AMixedForestGreysPartway()
        {
            double b = Bare(Meta(new Dictionary<string, double> { ["hardwood"] = 0.6, ["hemlock"] = 0.4 }, null, "east", -81.5));
            Assert.That(b, Is.GreaterThan(0).And.LessThan(1));
        }

        [Test]
        public void OnlyLeaflessFormsAreLeafOff()
        {
            foreach (TreeForm f in Enum.GetValues(typeof(TreeForm)))
                Assert.That(TreeSpecies.LeafOff(f), Is.EqualTo(f == TreeForm.Aspen || f == TreeForm.Hardwood || f == TreeForm.Snag), f.ToString());
        }
    }
}

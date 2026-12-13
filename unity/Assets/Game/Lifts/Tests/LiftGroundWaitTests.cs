using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lifts.Tests
{
    /// <summary>
    /// BUG-088 (TS Lifts.reveal): each lift stays hidden until the terrain drawn under its whole cable is real, a rebuild
    /// keeps it as it was, and with no ground query every lift shows at once. Needs packs/synth (SBA_PACKS).
    /// </summary>
    public sealed class LiftGroundWaitTests
    {
        PackStream _stream;

        [SetUp]
        public void Open()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no pack at {dir}");
            _stream = new PackStream(PackReader.Load(dir));
        }

        static IEnumerable<GameObject> Drawn(LiftNetwork lifts) =>
            lifts.Root.transform.Cast<Transform>().Select(t => t.gameObject).Where(g => g != lifts.Markers);

        [Test]
        public void ALiftWaitsForTheGroundUnderItsCable()
        {
            bool ready = false;
            var asked = new List<double[]>();
            var lifts = new LiftNetwork(_stream, null, 28, (x0, y0, x1, y1) => { asked.Add(new[] { x0, y0, x1, y1 }); return ready; });
            try
            {
                Assert.Greater(lifts.All.Count, 0, "synth has lifts");
                lifts.Update(0);
                Assert.IsTrue(Drawn(lifts).All(g => !g.activeSelf), "hidden while the ground is coming");
                var l = lifts.All[0];
                var box = new[] { l.curve.Min(p => p[0]), l.curve.Min(p => p[1]), l.curve.Max(p => p[0]), l.curve.Max(p => p[1]) };
                Assert.That(asked, Has.Some.EqualTo(box), "asked about the cable's box");
                ready = true;
                lifts.Update(1);
                Assert.IsTrue(Enumerable.Range(0, lifts.All.Count).All(lifts.Shown), "shown once the ground is real");
                Assert.IsTrue(Drawn(lifts).All(g => g.activeSelf), "every lift drawn");
                ready = false;
                var express = lifts.All.First(x => x.feature.Name == "Synth Express");
                lifts.Settle(express.bottom[0], express.bottom[1]); // rebuilt on the loaded ground
                Assert.IsTrue(Drawn(lifts).All(g => g.activeSelf), "a rebuild of a shown lift keeps it shown");
            }
            finally { lifts.Dispose(); }
        }

        [Test]
        public void ARebuildOfAHiddenLiftKeepsItHidden()
        {
            var lifts = new LiftNetwork(_stream, null, 28, (x0, y0, x1, y1) => false);
            try
            {
                var express = lifts.All.First(x => x.feature.Name == "Synth Express");
                lifts.Settle(express.bottom[0], express.bottom[1]);
                Assert.IsTrue(Drawn(lifts).All(g => !g.activeSelf));
            }
            finally { lifts.Dispose(); }
        }

        [Test]
        public void WithNoGroundQueryEveryLiftShowsAtOnce()
        {
            var lifts = new LiftNetwork(_stream);
            try { Assert.IsTrue(Drawn(lifts).All(g => g.activeSelf)); }
            finally { lifts.Dispose(); }
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Lifts.Tests
{
    /// <summary>
    /// The lifts' GameObjects follow the network's rules (tested in dotnet, Lifts.Tests LiftNetworkTests): each drawn only
    /// once <see cref="LiftNetwork.Shown"/>, a rebuild keeping it as it was, and the carriers placed at the network's clock.
    /// Needs packs/synth (SBA_PACKS).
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

        static List<GameObject> Drawn(LiftNetwork lifts) =>
            lifts.Root.transform.Cast<Transform>().Select(t => t.gameObject).Where(g => g != lifts.Markers).ToList();

        static LiftRuntime Express(LiftNetwork lifts) => lifts.All.First(x => x.feature.Name == "Synth Express");

        [Test]
        public void TheObjectsFollowShown()
        {
            bool ready = false;
            var lifts = new LiftNetwork(_stream, null, 28, (x0, y0, x1, y1) => ready);
            try
            {
                lifts.Update(0);
                Assert.IsTrue(Drawn(lifts).All(g => !g.activeSelf), "hidden while the ground is coming");
                ready = true;
                lifts.Update(1);
                Assert.IsTrue(Drawn(lifts).All(g => g.activeSelf), "every lift drawn once shown");
                ready = false;
                var express = Express(lifts);
                lifts.Settle(express.bottom[0], express.bottom[1]); // rebuilt on the loaded ground
                Assert.IsTrue(Drawn(lifts).All(g => g.activeSelf), "a rebuild of a shown lift keeps it drawn");
            }
            finally { lifts.Dispose(); }
        }

        [Test]
        public void ARebuildOfAHiddenLiftKeepsItHidden()
        {
            var lifts = new LiftNetwork(_stream, null, 28, (x0, y0, x1, y1) => false);
            try
            {
                var express = Express(lifts);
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

        /// <summary>a still with no CarrierTime puts the carriers at time 0, whatever ran before</summary>
        [Test]
        public void SettlePutsTheCarriersAtTimeZero()
        {
            var lifts = new LiftNetwork(_stream);
            try
            {
                var express = Express(lifts);
                lifts.Update(1234);
                lifts.Settle(express.bottom[0], express.bottom[1]);
                var carrier = Drawn(lifts).Single(g => g.name == "lift Synth Express").transform.Find("carriers").GetChild(0);
                var want = new double[3];
                express.CarrierAt(0, 0, want);
                Vector3 at = WorldFrame.ToUnity(want[0], want[1], want[2]);
                Assert.That(Vector3.Distance(at, carrier.position), Is.LessThan(1e-3f), "carrier 0 at its time 0 place");
            }
            finally { lifts.Dispose(); }
        }
    }
}

using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Lifts.Tests
{
    /// <summary>-heroes: one lift's towers, chairs and the rider's own chair in real materials, every other lift as it was. Needs
    /// packs/synth.</summary>
    public sealed class HeroLiftTests
    {
        static LiftNetwork Make(bool heroes)
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no pack at {dir}");
            var pack = PackReader.Load(dir);
            pack.Features.Lifts.Single(l => l.Name == "Synth Express").Name = LiftNetwork.Hero;
            return new LiftNetwork(new PackStream(pack), heroes: heroes);
        }

        static bool Built(GameObject root) => root.GetComponentsInChildren<MeshRenderer>(true).Any(r =>
            r.sharedMaterial == BuiltLook.Material);

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyTheHeroLiftIsDressedAndOnlyWhenAsked(bool heroes)
        {
            var lifts = Make(heroes);
            var root = new GameObject("chair check");
            var chair = new RiderChair(root.transform, lifts.Material, lifts.Material, lifts.Dressed);
            try
            {
                foreach (var l in lifts.All)
                {
                    bool hero = l.feature.Name == LiftNetwork.Hero;
                    Assert.AreEqual(heroes && hero, lifts.Dressed(l), l.feature.Name);
                    var drawn = lifts.Root.transform.Find($"lift {l.feature.Name}");
                    if (drawn != null) Assert.AreEqual(heroes && hero ? l.towers.Count : 0, lifts.DressedTowers(l), l.feature.Name);
                }
                var express = lifts.All.Single(l => l.feature.Name == LiftNetwork.Hero);
                Assert.IsTrue(lifts.DrawsCarriers(express), "its chairs draw with its towers");
                var s = express.SeatAt(100, new double[3]);
                chair.Update(express, s[0], s[1], s[2], 0, s[2] + express.riderDrop, 0);
                Assert.AreEqual(heroes, Built(root), "the rider's own chair matches the line's");
            }
            finally
            {
                chair.Dispose();
                Object.DestroyImmediate(root);
                lifts.Dispose();
            }
        }
    }
}

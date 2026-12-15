using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lifts.Tests
{
    /// <summary>
    /// The lift mazes on vail against the rider's collider; the tower, cable and seat parity with TS is tested in dotnet
    /// (EngineFree.Tests LiftTowerTests). Needs packs/vail (SBA_PACKS, else packs/ beside the checkout).
    /// </summary>
    public sealed class LiftTowerTests
    {
        static PackReader Pack(string slug)
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), slug);
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no pack at {dir}");
            return PackReader.Load(dir);
        }

        /// <summary>the mazes' rope walls go into U-29's ColliderFeed and switch off with the setting</summary>
        [Test]
        public void MazeRopesAreColliderFeedWalls()
        {
            var stream = new PackStream(Pack("vail"));
            var feed = new ColliderFeed();
            var spans = new List<double[]>();
            var colliders = new LiftLineColliders
            {
                Wall = (x1, y1, x2, y2, z0, z1) => { spans.Add(new[] { x1, y1, x2, y2, z0, z1 }); return feed.Wall(x1, y1, x2, y2, z0, z1); },
                SetWall = feed.SetWall, Blocked = feed.Collider.blocked,
            };
            var lifts = new LiftNetwork(stream);
            var lines = new LiftLines(stream, lifts.All, colliders);
            try
            {
                var pete = lifts.All.First(l => l.feature.Name == "Pete's Express Lift");
                var t0 = DateTime.UtcNow;
                while (lines.Maintain(pete.bottom[0], pete.bottom[1]) && (DateTime.UtcNow - t0).TotalSeconds < 60) { stream.Apply(); System.Threading.Thread.Sleep(2); }
                Assert.That(spans.Count, Is.GreaterThan(20), "rope spans near Pete's Express");
                var s = spans[0];
                double mx = (s[0] + s[2]) / 2, my = (s[1] + s[3]) / 2, z = s[4] + 0.5;
                Assert.IsTrue(feed.Collider.blocked(mx, my, z, 0.2), "a rider at a rope is blocked");
                Assert.IsTrue(lines.InGate(pete, pete.bottom[0], pete.bottom[1]), "the loading point is in the gate");
                lines.SetEnabled(false);
                Assert.IsFalse(feed.Collider.blocked(mx, my, z, 0.2), "the setting off drops the ropes");
                Debug.Log($"LiftTowerTests: {spans.Count} rope walls into ColliderFeed within 900 m of Pete's Express");
            }
            finally { Object.DestroyImmediate(lines.Root); Object.DestroyImmediate(lifts.Root); }
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Lifts.Tests
{
    /// <summary>every lift's towers, stations and carriers, gathered for a camera. Needs packs/synth.</summary>
    public sealed class LiftDrawTests
    {
        [Test]
        public void EveryLiftStandsOnItsTowersAndTwoStations()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no pack at {dir}");
            var lifts = new LiftNetwork(new PackStream(PackReader.Load(dir)));
            try
            {
                foreach (var l in lifts.All)
                    Assert.AreEqual(l.kind == LiftKind.carpet ? 0 : l.towers.Count + 2, lifts.Standing(l), l.feature.Name);
            }
            finally { lifts.Dispose(); }
        }

        /// <summary>a lift out of view still throws a shadow into it from near by, and costs nothing from far off</summary>
        [Test]
        public void ALiftOutOfViewIsGatheredOnlyWithinTheShadows()
        {
            var made = new List<GameObject>();
            GameObject New(string name, params System.Type[] with)
            {
                made.Add(new GameObject(name, with));
                return made[made.Count - 1];
            }
            try
            {
                var cam = New("cam").AddComponent<Camera>();
                cam.farClipPlane = 5000;
                var root = New("lifts");
                using var piece = new BuiltInstances(new[] { LiftKit.Hanger() }, "piece");
                using var carriers = new LiftCarriers(root);
                int Drawn(float z, bool hidden = false)
                {
                    var ropes = New("ropes", typeof(MeshFilter), typeof(MeshRenderer)).GetComponent<MeshRenderer>();
                    ropes.enabled = !hidden;
                    var at = new Vector3(0, 0, z);
                    var stands = new List<Matrix4x4> { Matrix4x4.Translate(at) };
                    carriers.Set(0, ropes, new Bounds(at, Vector3.one * 20),
                        new List<(BuiltInstances, List<Matrix4x4>)> { (piece, stands) }, piece, 3);
                    carriers.Hide(0, 1);
                    return carriers.Gather(cam, 460, out _).Sum(p => p.Value.Count);
                }
                Assert.AreEqual(3, Drawn(2000), "in view: its stand, and its carriers but the rider's own");
                Assert.AreEqual(3, Drawn(-300), "behind, within the shadows");
                Assert.AreEqual(0, Drawn(-2000), "behind, past them");
                Assert.AreEqual(0, Drawn(2000, true), "its ropes are off");
            }
            finally
            {
                foreach (var g in made) Object.DestroyImmediate(g);
            }
        }
    }
}

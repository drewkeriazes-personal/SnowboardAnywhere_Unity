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

        /// <summary>where a line turns, its chairs and the riders seated on them (CrowdView uses these poses) turn with it</summary>
        [Test]
        public void CarriersOnABentLineFaceTheirOwnTravel()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no pack at {dir}");
            var reader = PackReader.Load(dir);
            reader.Features.Lifts.Clear();
            reader.Features.Lifts.Add(new LiftFeature
            {
                Name = "a bent chair", Type = "chair_lift", Towers = new[] { new[] { 0.0, 400, 2550, 14 } },
                Stations = new[] { new[] { 0.0, 0, 2500 }, new[] { 400.0, 400, 2600 } },
            });
            var lifts = new LiftNetwork(new PackStream(reader));
            try
            {
                lifts.Update(37);
                var l = lifts.All.Single();
                var poses = lifts.CarrierPoses(l);
                var at = new double[3];
                var headings = new HashSet<int>();
                for (int k = 0; k < poses.Count; k++)
                {
                    l.CarrierAt(k, 37, at, out double heading);
                    var ahead = Quaternion.Euler(0, WorldFrame.Yaw(heading), 0) * Vector3.forward;
                    Assert.That(Vector3.Dot(poses[k].rotation * Vector3.back, ahead), Is.GreaterThan(0.9999f), $"carrier {k}");
                    Assert.That(poses[k].determinant, Is.EqualTo(1).Within(1e-4f), $"carrier {k}: turned, not mirrored");
                    headings.Add(Mathf.RoundToInt(WorldFrame.Yaw(heading) + 360) % 360);
                }
                Assert.That(headings, Is.SupersetOf(new[] { 0, 90, 180, 270 }), "both legs, both ropes");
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
                using var piece = new BuiltInstances(BuiltDetail.Make(_ => LiftKit.Hanger()), "piece");
                using var carriers = new LiftCarriers(root);
                int Drawn(float z, bool hidden = false)
                {
                    var ropes = New("ropes", typeof(MeshFilter), typeof(MeshRenderer)).GetComponent<MeshRenderer>();
                    ropes.enabled = !hidden;
                    var at = new Vector3(0, 0, z);
                    var stands = new List<Matrix4x4> { Matrix4x4.Translate(at) };
                    carriers.Set(0, null, ropes, new Bounds(at, Vector3.one * 20),
                        new List<(BuiltInstances, List<Matrix4x4>)> { (piece, stands) }, null);
                    return carriers.Gather(cam, 460, out _);
                }
                Assert.AreEqual(1, Drawn(2000), "in view");
                Assert.AreEqual(1, Drawn(-300), "behind, within the shadows");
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

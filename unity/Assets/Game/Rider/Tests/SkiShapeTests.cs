using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The modelled ski: its published widths where a ski is widest and narrowest, turned up at both ends and more at the
    /// tip, the tip in front of the rider and forward when carried, the modelled boot standing on its binding and bending with
    /// the shin, one mesh for every rider, and what the near and the crowd's versions cost.
    /// </summary>
    public sealed class SkiShapeTests
    {
        static Vector3[] Ski() => SkiShape.AllMountain.Ski(40, false).vertices;

        static int Triangles(Mesh m) => m.triangles.Length / 3;

        /// <summary>the ski's width near `z` (m, the tip at +0.85)</summary>
        static float Width(Vector3[] ski, float z)
        {
            var near = ski.Where(p => Mathf.Abs(p.z - z) < 0.04f).ToArray();
            return near.Max(p => p.x) - near.Min(p => p.x);
        }

        [Test]
        public void ItHasTheWidthsItIsNamedFor()
        {
            var s = SkiShape.AllMountain;
            var ski = Ski();
            Assert.That(ski.Max(p => p.z) - ski.Min(p => p.z), Is.EqualTo(1.7f).Within(0.001f), "as long as the poses were made for");
            Assert.That(Width(ski, 0.69f), Is.EqualTo(s.Tip).Within(0.002f), "tip");
            Assert.That(Width(ski, -0.76f), Is.EqualTo(s.Tail).Within(0.002f), "tail");
            Assert.That(Enumerable.Range(0, 101).Min(i => s.HalfWidth(0.2f + 0.006f * i)) * 2, Is.EqualTo(s.Waist).Within(0.001f), "waist");
        }

        [Test]
        public void BothEndsTurnUpAndTheTipMore()
        {
            var ski = Ski();
            float Base(float z) => ski.Where(p => Mathf.Abs(p.z - z) < (z == 0 ? 0.04f : 0.001f)).Min(p => p.y);
            Assert.That(Base(0), Is.EqualTo(0).Within(1e-4f), "flat on the snow under the boot");
            Assert.That(Base(0.85f), Is.InRange(0.04f, 0.08f), "the tip");
            Assert.That(Base(-0.85f), Is.InRange(0.01f, 0.03f), "the tail");
        }

        [Test]
        public void ItsTipIsInFrontOfHimRidingAndCarried()
        {
            var root = new GameObject("ski check");
            var view = new RiderView(root.transform);
            view.SetLook(new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, model: RiderModel.V4));
            var r = new Rider(new PlaneGround(10), null) { Discipline = Discipline.Ski };
            r.Reset(0, 0, 0);
            view.Update(r, 1 / 60f, false, false);
            foreach (var ski in view.Rig.carriers)
            {
                var v = ski.GetComponentInChildren<MeshFilter>().sharedMesh.vertices;
                Assert.That(v.OrderByDescending(p => p.y).First().z, Is.GreaterThan(0.8f), "the end that stands highest is the ski's +z");
                Assert.That(ski.InverseTransformDirection(view.Rig[B.Hips].forward).z, Is.GreaterThan(0.6f), "which is his front");
            }
            Assert.That((GearCarry.Ski.Rotation * Vector3.forward).z, Is.GreaterThan(0.9f), "and on his shoulder");
            view.Destroy();
            Object.DestroyImmediate(root);
        }

        [Test]
        public void TheBootStandsOnItsBinding()
        {
            foreach (bool far in new[] { false, true })
            {
                var v = SkiShape.AllMountain.Binding(far).vertices;
                foreach (float end in new[] { -1f, 1f })
                {
                    float pad = v.Where(p => Mathf.Abs(p.x) < 0.0315f && p.z * end > 0.05f && p.z * end < SkiShape.HalfSole - 0.01f)
                        .Max(p => p.y);
                    Assert.That(pad, Is.EqualTo(SkiShape.Sole).Within(0.001f), $"far {far}, end {end}: the pad");
                    Assert.That(v.Where(p => p.z * end > SkiShape.HalfSole).Max(p => p.y), Is.GreaterThan(SkiShape.Sole + 0.02f),
                        "held at toe and heel");
                }
            }
        }

        static RiderRig Skier(Transform root, Material[] mats, RiderModel model = RiderModel.V4, bool farOnly = false,
            BootPick boots = BootPick.Standard) => new RiderRig(root, mats, false, Discipline.Ski,
                new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, model: model, boots: boots), farOnly: farOnly);

        static SkinnedMeshRenderer[] Boots(RiderRig rig) =>
            rig.body.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.name.StartsWith("boots")).ToArray();

        static Vector3[] Drawn(SkinnedMeshRenderer boot)
        {
            var m = new Mesh();
            boot.BakeMesh(m);
            var v = m.vertices.Select(boot.transform.TransformPoint).ToArray();
            Object.DestroyImmediate(m);
            return v;
        }

        /// <summary>near and far, whichever boots his outfit picks for the board; the body keeps none of its own under them</summary>
        [Test]
        public void ASkierWearsSkiBoots([Values] BootPick picked, [Values] bool farOnly)
        {
            var root = new GameObject("ski check").transform;
            var mats = RiderRig.DefaultMaterials();
            var rig = Skier(root, mats, farOnly: farOnly, boots: picked);
            var boots = Boots(rig);
            Assert.That(boots.Select(b => b.name), Is.EqualTo(farOnly ? new[] { "boots far" } : new[] { "boots", "boots far" }));
            foreach (var body in rig.body.GetComponentsInChildren<SkinnedMeshRenderer>(true).Except(boots))
                for (int i = 0; i < body.sharedMesh.subMeshCount; i++)
                    if (body.sharedMaterials[i].name == mats[(int)RiderRig.M.Boots].name)
                        Assert.That(body.sharedMesh.GetTriangles(i), Is.Empty, body.name);
            Assert.That(Triangles(boots.Last().sharedMesh), Is.LessThan(450), "a far pair");
            var plain = Skier(root, mats, RiderModel.Original);
            Assert.That(Boots(plain), Is.Empty, "Original keeps its boxes");
            rig.Destroy();
            plain.Destroy();
            Object.DestroyImmediate(root.gameObject);
            foreach (var m in mats) Object.DestroyImmediate(m);
        }

        [Test]
        public void TheModelledBootFillsItsBindingAndBendsWithTheShin()
        {
            var root = new GameObject("ski check").transform;
            var mats = RiderRig.DefaultMaterials();
            var rig = Skier(root, mats);
            var boot = Boots(rig)[0];
            var (left, right) = (rig[B.LeftFoot].position, rig[B.RightFoot].position);
            var rest = Drawn(boot);
            foreach (var foot in new[] { left, right })
            {
                var one = rest.Where(p => Mathf.Abs(p.x - foot.x) < 0.09f).ToArray();
                Assert.That(one.Max(p => p.z) - one.Min(p => p.z), Is.EqualTo(2 * SkiShape.HalfSole).Within(0.012f), "toe to heel");
                Assert.That(one.OrderByDescending(p => p.z).First().z - foot.z, Is.GreaterThan(0.15f), "the toe in front");
            }
            float top = rest.Max(p => p.y);
            var his = Enumerable.Range(0, rest.Length).Where(i => Mathf.Abs(rest[i].x - left.x) < 0.09f).ToArray();
            var (shaft, sole) = (his.Where(i => rest[i].y > top - 0.03f), his.Where(i => rest[i].y < left.y - 0.07f));
            rig[B.LeftLeg].Rotate(15, 0, 0, Space.World);
            rig[B.LeftFoot].Rotate(-15, 0, 0, Space.World);
            var shift = rig[B.LeftFoot].position - left;
            var bent = Drawn(boot);
            Assert.That(sole.Max(i => Vector3.Distance(bent[i] - shift, rest[i])), Is.LessThan(0.002f), "the sole stays with the foot");
            Assert.That(shaft.Min(i => Vector3.Distance(bent[i] - shift, rest[i])), Is.GreaterThan(0.02f), "the cuff goes with the shin");
            rig.Destroy();
            Object.DestroyImmediate(root.gameObject);
            foreach (var m in mats) Object.DestroyImmediate(m);
        }

        [Test]
        public void EveryRiderSharesItsMeshesAndTheyOutliveHim()
        {
            var root = new GameObject("ski check").transform;
            var mats = RiderRig.DefaultMaterials();
            var look = new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, model: RiderModel.V4);
            RiderRig Rig() => new RiderRig(root, mats, false, Discipline.Ski, look, farOnly: true);
            Mesh[] Meshes(RiderRig rig) =>
                rig.carriers.SelectMany(c => c.GetComponentsInChildren<MeshFilter>()).Select(f => f.sharedMesh).ToArray();
            RiderRig one = Rig(), two = Rig();
            var worn = Meshes(one);
            Assert.That(worn, Is.EqualTo(Meshes(two)));
            Assert.That(worn[0], Is.Not.EqualTo(worn[2]), "but left and right are a pair");
            one.Destroy();
            Assert.That(worn.All(m => m != null), "the other rider still wears them");
            two.Destroy();
            Object.DestroyImmediate(root.gameObject);
            foreach (var m in mats) Object.DestroyImmediate(m);
        }

        [Test]
        public void ItCostsWhatItSays()
        {
            var s = SkiShape.AllMountain;
            int near = Triangles(s.Ski(40, false)) + Triangles(s.Binding(false));
            int far = Triangles(s.Ski(12, false)) + Triangles(s.Binding(true));
            TestContext.Out.WriteLine($"a ski and its binding: {near} triangles near, {far} in the crowd");
            Assert.That(near, Is.LessThan(1400));
            Assert.That(far, Is.LessThan(450));
        }
    }
}

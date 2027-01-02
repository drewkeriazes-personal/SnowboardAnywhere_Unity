using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using M = SnowboardAnywhere.Game.RiderBody.RiderRig.M;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The sway mask the wind reads (the colour stream's R) on the shipped rig, code-built and modelled (V4, the body Drew
    /// rides): the whole top sways below the collar, the sleeves and the torso agree where they meet at the shoulders, and
    /// the modelled hood sways on its own, more than the back it lies on.
    /// </summary>
    public sealed class RiderWindMaskTests
    {
        readonly List<RiderRig> rigs = new List<RiderRig>();
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var r in rigs) r.Destroy();
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            rigs.Clear(); made.Clear();
            RiderView.Flutter = WindTune.Default;
        }

        RiderRig Rig(RiderModel model)
        {
            var root = new GameObject("mask check");
            made.Add(root);
            var mats = RiderRig.DefaultMaterials();
            made.AddRange(mats);
            var rig = new RiderRig(root.transform, mats, false, look: RiderLook.Default.WithModel(model));
            rigs.Add(rig);
            return rig;
        }

        /// <summary>the jacket's vertices of a renderer: position (the body's frame), colour</summary>
        static List<(Vector3 p, Color c)> Jacket(RiderRig rig, string part)
        {
            var mesh = rig.body.Find(part).GetComponent<SkinnedMeshRenderer>().sharedMesh;
            var v = mesh.vertices;
            var c = mesh.colors;
            return new HashSet<int>(mesh.GetTriangles((int)M.Jacket)).Select(i => (v[i], c[i])).ToList();
        }

        static float NeckY(RiderRig rig) => rig.body.InverseTransformPoint(rig[B.Neck].position).y;

        [TestCase(RiderModel.Original)]
        [TestCase(RiderModel.V4)]
        public void TheWholeTopSways(RiderModel model)
        {
            var rig = Rig(model);
            float neck = NeckY(rig), top = (float)RiderView.Flutter.Top;
            var chest = Jacket(rig, "body core").Where(e => e.p.y < neck - 0.18f && e.p.y > neck - 0.3f).ToList();
            Assert.Greater(chest.Count, 10, $"{model}: the chest band has vertices");
            foreach (var (p, c) in chest) Assert.GreaterOrEqual(c.r, 0.9f * top, $"{model}: the chest at {p} sways with the top");
        }

        [TestCase(RiderModel.Original)]
        [TestCase(RiderModel.V4)]
        public void TheShouldersMoveAsOne(RiderModel model)
        {
            var rig = Rig(model);
            float neck = NeckY(rig);
            var torso = Jacket(rig, "body core").Where(e => e.p.y > neck - 0.25f).ToList();
            var sleeves = Jacket(rig, "body limbs").Where(e => e.p.y > neck - 0.25f).ToList();
            int pairs = 0;
            float worst = 0;
            foreach (var s in sleeves)
                foreach (var t in torso)
                    if ((s.p - t.p).sqrMagnitude < 0.015f * 0.015f)
                    {
                        pairs++;
                        worst = Mathf.Max(worst, Mathf.Abs(s.c.r - t.c.r));
                    }
            Assert.Greater(pairs, 0, $"{model}: the sleeves meet the torso");
            Assert.LessOrEqual(worst, 0.1f, $"{model}: a sleeve and the torso 1.5 cm apart sway alike, or the wind parts them");
        }

        [Test]
        public void TheModelledHoodSwaysOnItsOwn()
        {
            var rig = Rig(RiderModel.V4);
            var core = Jacket(rig, "body core");
            var hood = Jacket(rig, "body head").Where(e => Mathf.RoundToInt(e.c.b * 8) == 7).ToList();
            Assert.Greater(hood.Count, 10, "V4 carries a hood region");
            float lo = hood.Min(e => e.p.y), hi = hood.Max(e => e.p.y);
            var back = core.Where(e => Mathf.RoundToInt(e.c.b * 8) == 0 && e.p.y >= lo && e.p.y <= hi).ToList();
            float hoodFree = hood.Max(e => e.c.r), hoodMean = hood.Average(e => e.c.r), backMean = back.Average(e => e.c.r);
            Debug.Log($"V4 hood: free end {hoodFree:F2}, mean {hoodMean:F2}; the jacket at its heights {backMean:F2}");
            Assert.GreaterOrEqual(hoodFree, 0.8f, "the hood's free end sways nearly fully");
            Assert.GreaterOrEqual(hoodMean - backMean, 0.15f, "the hood sways more than the jacket round it, so it reads");
        }

        [Test]
        public void EachPartTakesItsReach()
        {
            RiderView.Flutter = WindTune.Parse("sleeve=0.021,torso=0.032,legs=0.043");
            var rig = Rig(RiderModel.Original);
            float neck = NeckY(rig), hips = rig.body.InverseTransformPoint(rig[B.Hips].position).y;
            float elbow = rig.body.InverseTransformPoint(rig[B.LeftForeArm].position).y;
            float wrist = rig.body.InverseTransformPoint(rig[B.LeftHand].position).y;
            var limbs = rig.body.Find("body limbs").GetComponent<SkinnedMeshRenderer>().sharedMesh;
            var core = Jacket(rig, "body core");
            var forearm = Jacket(rig, "body limbs").Where(e => e.p.y > wrist + 0.01f && e.p.y < elbow - 0.03f).ToList();
            var chest = core.Where(e => e.p.y < neck - 0.15f && e.p.y > neck - 0.3f).ToList();
            var v = limbs.vertices;
            var c = limbs.colors;
            var shins = new HashSet<int>(limbs.GetTriangles((int)M.Pants)).Where(i => v[i].y < hips - 0.6f && c[i].r > 0).ToList();
            Assert.Greater(forearm.Count, 4, "forearm");
            Assert.Greater(chest.Count, 4, "chest");
            Assert.Greater(shins.Count, 4, "shins");
            foreach (var e in forearm) Assert.AreEqual(0.021f, e.c.a, 1e-4f, $"the forearm at {e.p}");
            foreach (var e in chest) Assert.AreEqual(0.032f, e.c.a, 1e-4f, $"the chest at {e.p}");
            foreach (int i in shins) Assert.AreEqual(0.043f, c[i].a, 1e-4f, $"the shin at {v[i]}");
        }

        [Test]
        public void TheInsideOfAModelledShellMovesOut()
        {
            var rig = Rig(RiderModel.V4);
            var sleeve = Jacket(rig, "body limbs").Where(e => e.c.r > 0).ToList();
            var inside = sleeve.Where(e => e.c.a < 0).ToList();
            Assert.Greater(inside.Count, 10, "V4's sleeves are a shell: the faces inside it carry a negative reach");
            Assert.Greater(sleeve.Count(e => e.c.a > 0), inside.Count, "and the outside, the most of it, a positive one");
        }

        [Test]
        public void TopZeroKeepsTheTorsoStill()
        {
            RiderView.Flutter = WindTune.Parse("top=0");
            var rig = Rig(RiderModel.Original);
            float neck = NeckY(rig);
            foreach (var (p, c) in Jacket(rig, "body core").Where(e => e.p.y > neck - 0.3f))
                Assert.AreEqual(0, c.r, 1e-4f, $"the chest at {p}");
        }
    }
}

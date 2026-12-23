using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using M = SnowboardAnywhere.Game.RiderBody.RiderRig.M;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The modelled riders (Settings > Rider model) on the shipped rig: each round imports readable on RiderRig's bones in
    /// its bind pose, builds the head, torso and limbs renderers, uses what it carries (the variants, the cloth chains,
    /// the correctives, LOD1, v3's binding) and skips the rest, takes the outfit's colours, switches live, hides the head
    /// and torso in first person, keeps the skier's poles in the gloves, and never destroys the imported asset; a squat opens
    /// the knees.
    /// </summary>
    public sealed class RiderModelTests
    {
        readonly List<Object> made = new List<Object>();
        readonly List<RiderRig> rigs = new List<RiderRig>();
        readonly List<RiderView> views = new List<RiderView>();

        [TearDown]
        public void TearDown()
        {
            foreach (var r in rigs) r.Destroy();
            foreach (var v in views) v.Destroy();
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            rigs.Clear(); views.Clear(); made.Clear();
        }

        static readonly RiderModel[] Rounds = { RiderModel.V1, RiderModel.V2, RiderModel.V3 };

        RiderRig Rig(RiderModel model, Discipline d = Discipline.Board, HeadPiece head = HeadPiece.Helmet,
            HandPiece hands = HandPiece.Gloves, bool farOnly = false)
        {
            var root = new GameObject("model check");
            made.Add(root);
            var mats = RiderRig.DefaultMaterials();
            made.AddRange(mats);
            var rig = new RiderRig(root.transform, mats, false, d, new RiderLook(head, hands).WithModel(model), farOnly);
            rigs.Add(rig);
            return rig;
        }

        RiderView View(RiderLook look)
        {
            var root = new GameObject("model view");
            made.Add(root);
            var v = new RiderView(root.transform);
            views.Add(v);
            v.SetLook(look);
            return v;
        }

        static SkinnedMeshRenderer Part(RiderRig rig, string name) => rig.body.Find(name)?.GetComponent<SkinnedMeshRenderer>();

        [Test]
        public void EveryRoundImportsOnTheRigsBones()
        {
            Assert.AreEqual(Enum.GetValues(typeof(RiderModel)).Length - 1, Rounds.Length, "a round per model after Original");
            var probe = Rig(RiderModel.Original);
            foreach (var m in Rounds)
            {
                var model = RiderModels.Get(m);
                Assert.IsNotNull(model, $"{m} is in Resources/RiderModels");
                var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Assert.GreaterOrEqual(skins.Length, 3, $"{m} imports skinned");
                foreach (var r in skins)
                {
                    Assert.IsTrue(r.sharedMesh.isReadable, $"{m} {r.name} readable in a player");
                    foreach (var bone in r.bones)
                    {
                        Assert.IsTrue(Enum.TryParse(bone.name, out B b), $"{m} {r.name}: {bone.name} is a RiderRig bone");
                        var want = probe.body.InverseTransformPoint(probe[b].position);
                        var got = model.transform.InverseTransformPoint(bone.position);
                        Assert.Less(Vector3.Distance(want, got), 0.005f, $"{m} {bone.name} at RiderRig's bind position");
                    }
                }
            }
        }

        [TestCaseSource(nameof(Rounds))]
        public void EachRoundBuildsItsBody(RiderModel m)
        {
            var rig = Rig(m);
            foreach (var n in new[] { "body head", "body core", "body limbs" })
                Assert.Greater(Part(rig, n).sharedMesh.triangles.Length, 300, $"{m} {n}");
            Assert.AreSame(Part(rig, "body head"), rig.head);
            Assert.AreSame(Part(rig, "body core"), rig.core);
            var head = rig.head.sharedMesh;
            Assert.Greater(head.GetTriangles((int)M.Helmet).Length, 0, "the helmet on the head");
            Assert.Greater(head.GetTriangles((int)M.Goggles).Length, 0, "the goggles on the head");
            float top = head.vertices.Max(v => v.y);
            Assert.That(top, Is.InRange(1.8f, 1.95f), "the helmet's top over RiderRig's head (in its bind pose)");
            foreach (var r in rig.body.GetComponentsInChildren<SkinnedMeshRenderer>())
                foreach (var w in r.sharedMesh.boneWeights)
                    Assert.AreEqual(1, w.weight0 + w.weight1 + w.weight2 + w.weight3, 1e-3f, $"{m} {r.name} weights sum to 1");
            var limbs = Part(rig, "body limbs").sharedMesh;
            foreach (var s in new[] { M.Jacket, M.Pants, M.Gloves, M.Boots })
                Assert.Greater(limbs.GetTriangles((int)s).Length, 0, $"{m}: the limbs have {s}");
        }

        [Test]
        public void EachRoundUsesWhatItCarries()
        {
            var v1 = Rig(RiderModel.V1);
            Assert.AreEqual(0, v1.Flaps.Count, "v1 carries no cloth chains: wind sway only");
            Assert.IsNull(v1.body.GetComponent<LODGroup>(), "v1 has no LOD1");
            Assert.AreEqual(96, v1.deck.Find("binding front").GetComponent<MeshFilter>().sharedMesh.vertexCount,
                "v1: the code-built binding boxes");
            foreach (var m in new[] { RiderModel.V2, RiderModel.V3 })
            {
                var rig = Rig(m);
                Assert.AreEqual(4, rig.Flaps.Count(f => f.Parent == rig[B.Hips]), $"{m}: the hem's four quadrants");
                Assert.AreEqual(1, rig.Flaps.Count(f => f.Parent == rig[B.LeftLeg]), $"{m}: the left cuff");
                Assert.AreEqual(1, rig.Flaps.Count(f => f.Parent == rig[B.RightLeg]), $"{m}: the right cuff");
                Assert.IsTrue(rig.Flaps.All(f => f.Chain.Joints == 2));
                var core = rig.core;
                Assert.Greater(core.bones.Length, 18, "the cloth bones after the 18");
                Assert.IsTrue(core.sharedMesh.boneWeights.Any(w => Mathf.Max(w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3) >= 18),
                    $"{m}: the hem hangs on its chains");
                var lod = rig.body.GetComponent<LODGroup>();
                Assert.IsNotNull(lod, $"{m}: far riders take LOD1");
                var far = lod.GetLODs()[1].renderers.Single();
                Assert.Less(far.GetComponent<SkinnedMeshRenderer>().sharedMesh.triangles.Length / 3, 3000);
                int keys = rig.core.sharedMesh.blendShapeCount + Part(rig, "body limbs").sharedMesh.blendShapeCount;
                Assert.Greater(keys, 0, $"{m}: the correctives");
            }
            var v3 = Rig(RiderModel.V3);
            var bind = v3.deck.Find("binding front").GetComponent<MeshRenderer>();
            Assert.Greater(bind.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3, 500, "v3: the modelled binding");
            Assert.AreEqual(3, bind.sharedMaterials.Length, "plate, highback, straps");
            Assert.AreEqual(96, Rig(RiderModel.V2).deck.Find("binding back").GetComponent<MeshFilter>().sharedMesh.vertexCount,
                "v2 has no binding");
        }

        [Test]
        public void VariantsReplaceTheirPiece()
        {
            int Helmet(RiderRig r) => r.head.sharedMesh.GetTriangles((int)M.Helmet).Length;
            int Gloves(RiderRig r) => Part(r, "body limbs").sharedMesh.GetTriangles((int)M.Gloves).Length;
            RiderRig plain = Rig(RiderModel.V3), dressed = Rig(RiderModel.V3, head: HeadPiece.Beanie, hands: HandPiece.Mitts);
            Assert.AreNotEqual(Helmet(plain), Helmet(dressed), "the beanie in place of the helmet");
            Assert.AreNotEqual(Gloves(plain), Gloves(dressed), "the mitts in place of the gloves");
            Assert.AreEqual(Helmet(Rig(RiderModel.V1)), Helmet(Rig(RiderModel.V1, head: HeadPiece.Beanie)), "v1 has no beanie: its helmet");
            Assert.AreEqual(Helmet(plain), Helmet(Rig(RiderModel.V3, head: HeadPiece.Hood)), "no modelled hood: the helmet");
            // the settings offer what the files carry: the same variants the rig swaps in
            Assert.AreEqual(((true, true), (false, false)), (RiderModels.Variants(RiderModel.V3), RiderModels.Variants(RiderModel.V1)));
            Assert.AreEqual(new[] { HeadPiece.Helmet, HeadPiece.Beanie }, RiderPieces.Of(RiderModel.V3).Heads, "read from the file in play mode");
        }

        [Test]
        public void CorrectivesFollowTheBend()
        {
            var rig = Rig(RiderModel.V3);
            var pants = Part(rig, "body limbs");
            int knee = pants.sharedMesh.GetBlendShapeIndex("Knee_L");
            Assert.GreaterOrEqual(knee, 0, "the knee key on the legs");
            rig.DriveCorrectives();
            Assert.AreEqual(0, pants.GetBlendShapeWeight(knee), 0.1f, "straight leg: none");
            rig[B.LeftLeg].localRotation = RigMath.Euler(-110 * RigMath.D2R, 0, 0);
            rig.DriveCorrectives();
            Assert.AreEqual(100, pants.GetBlendShapeWeight(knee), 0.5f, "bent 110 degrees: all in");
            rig[B.LeftLeg].localRotation = Quaternion.identity;
            rig[B.LeftUpLeg].localRotation = RigMath.Euler(45 * RigMath.D2R, 0, 0);
            rig.DriveCorrectives();
            var hipOn = new[] { rig.core, pants }.Select(r => (r, i: r.sharedMesh.GetBlendShapeIndex("Hip_L"))).First(e => e.i >= 0);
            Assert.AreEqual(50, hipOn.r.GetBlendShapeWeight(hipOn.i), 1, "the thigh 45 degrees forward: half");
        }

        [Test]
        public void OutfitColoursApply()
        {
            var rig = Rig(RiderModel.V3);
            RiderRig.SetOutfit(rig.mats, "#00ff00", "#0000ff", "#ffffff", "#ff00ff", "#ffff00");
            Assert.AreEqual(Color.green, rig.core.sharedMaterials[(int)M.Jacket].GetColor("_BaseColor"));
            Assert.AreEqual(Color.blue, Part(rig, "body limbs").sharedMaterials[(int)M.Pants].GetColor("_BaseColor"));
        }

        [Test]
        public void EveryBodyWearsTheLens([Values] RiderModel model)
        {
            var v = View(RiderLook.Default);
            var seen = new HashSet<Color>();
            foreach (string lens in Lenses.Specs.Keys.Where(l => l != "off"))
            {
                v.SetLens(lens);
                v.SetLook(RiderLook.Default); // a new body keeps the lens worn
                v.SetLook(RiderLook.Default.WithModel(model));
                var goggles = v.Group.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(r => r.sharedMaterials)
                    .Where(m => m != null && m.name == "goggles").Distinct().Single();
                int rgb = Lenses.Swatch(lens);
                var want = (Color)new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                Assert.AreEqual((Color32)want, (Color32)goggles.GetColor("_BaseColor"), lens); // a material rounds a colour's last digits
                Assert.AreEqual(Lenses.Finish(lens), (goggles.GetFloat("_Metallic"), goggles.GetFloat("_Smoothness")), lens);
                seen.Add(want);
            }
            Assert.AreEqual(Lenses.Specs.Count - 1, seen.Count, "each lens its own colour");
        }

        [Test]
        public void SwitchesLiveAndFirstPersonHidesHeadAndTorso()
        {
            var view = View(RiderLook.Default);
            view.FirstPerson = true;
            var original = view.Rig;
            view.SetLook(RiderLook.Default.WithModel(RiderModel.V3));
            Assert.AreNotSame(original, view.Rig, "a model pick rebuilds the rig");
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, view.Rig.head.shadowCastingMode, "the model's head hidden in first person");
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, view.Rig.core.shadowCastingMode, "and its torso");
            Assert.AreEqual(ShadowCastingMode.On, Part(view.Rig, "body limbs").shadowCastingMode, "the arms and legs stay in view");
            var v3 = view.Rig;
            view.SetLook(RiderLook.Default.WithModel(RiderModel.V3));
            Assert.AreSame(v3, view.Rig, "the same pick keeps the rig");
            view.SetLook(RiderLook.Default);
            Assert.AreEqual(RiderModel.Original, view.Rig.Look.Model);
        }

        [Test]
        public void DestroyKeepsTheImportedModel()
        {
            Rig(RiderModel.V3).Destroy();
            rigs.Clear();
            var model = RiderModels.Get(RiderModel.V3);
            Assert.IsTrue(model.GetComponentsInChildren<SkinnedMeshRenderer>(true).All(r => r.sharedMesh != null),
                "the asset's meshes survive a rig");
            Assert.IsNotNull(model.GetComponentsInChildren<MeshFilter>(true).Single(f => f.name == "Binding").sharedMesh);
        }

        [Test]
        public void SkierKeepsThePolesInTheGloves()
        {
            var rig = Rig(RiderModel.V3, Discipline.Ski);
            var limbs = Part(rig, "body limbs");
            var gloves = new HashSet<int>(limbs.sharedMesh.GetTriangles((int)M.Gloves));
            var v = limbs.sharedMesh.vertices;
            foreach (var (pole, hand) in new[] { (rig.poleL, B.LeftHand), (rig.poleR, B.RightHand) })
            {
                Assert.AreSame(rig[hand], pole.parent, "the grip hangs from the hand");
                var grip = limbs.transform.InverseTransformPoint(pole.position);
                Assert.Less(gloves.Min(i => Vector3.Distance(v[i], grip)), 0.08f, "the grip in the glove");
            }
        }

        [Test]
        public void SquatOpensTheKnees()
        {
            var view = View(RiderLook.Default);
            float Gap(bool squat)
            {
                var r = new Rider(new PlaneGround(0), null);
                r.Surface.Groomed = 1;
                r.Reset(0, 0, 0);
                r.Squat = squat ? 1 : 0;
                for (int i = 0; i < 60; i++) view.Update(r, 1 / 60f, false, false);
                return Vector3.Distance(view.Rig[B.LeftLeg].position, view.Rig[B.RightLeg].position);
            }
            float stand = Gap(false), squat = Gap(true);
            Assert.Greater(squat, stand + 0.1f, "the knees open apart in a squat, over each foot's end of the board");
            Assert.Less(view.FootGap, 0.01f, "the boots still on the bindings");
        }
    }
}

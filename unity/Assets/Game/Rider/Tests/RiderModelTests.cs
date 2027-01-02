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
    /// The modelled rider (Settings > Rider model) on the shipped rig: it imports readable on RiderRig's bones in its bind
    /// pose, builds the head, torso and limbs renderers, uses what it carries (the texture set, the variants, the cloth
    /// chains, the hands' keys, LOD1, the binding), takes the outfit's colours, switches live, hides the head and torso in
    /// first person, keeps the skier's poles in the gloves, and never destroys the imported asset; a squat opens the knees.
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

        RiderRig Rig(RiderModel model, Discipline d = Discipline.Board, HeadPiece head = HeadPiece.Helmet,
            HandPiece hands = HandPiece.Gloves, bool farOnly = false, FacePiece face = FacePiece.Bare)
        {
            var root = new GameObject("model check");
            made.Add(root);
            var mats = RiderRig.DefaultMaterials();
            made.AddRange(mats);
            var rig = new RiderRig(root.transform, mats, false, d, new RiderLook(head, hands, model: model, face: face), farOnly);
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

        static readonly RiderLook Original = RiderLook.Default.WithModel(RiderModel.Original);

        [Test]
        public void ImportsOnTheRigsBones()
        {
            var probe = Rig(RiderModel.Original);
            var model = RiderModels.Get(RiderModel.V4);
            Assert.IsNotNull(model, "the model is in Resources/RiderModels");
            foreach (var r in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Assert.IsTrue(r.sharedMesh.isReadable, $"{r.name} readable in a player");
                Assert.AreEqual(r.sharedMesh.vertexCount, r.sharedMesh.tangents.Length, $"{r.name}: tangents for the normal map");
                foreach (var bone in r.bones)
                {
                    Assert.IsTrue(Enum.TryParse(bone.name, out B b), $"{r.name}: {bone.name} is a RiderRig bone");
                    var want = probe.body.InverseTransformPoint(probe[b].position);
                    var got = model.transform.InverseTransformPoint(bone.position);
                    Assert.Less(Vector3.Distance(want, got), 0.005f, $"{bone.name} at RiderRig's bind position");
                }
            }
        }

        [Test]
        public void BuildsItsBody()
        {
            var rig = Rig(RiderModel.V4);
            foreach (var n in new[] { "body head", "body core", "body limbs" })
                Assert.Greater(Part(rig, n).sharedMesh.triangles.Length, 300, n);
            Assert.AreSame(Part(rig, "body head"), rig.head);
            Assert.AreSame(Part(rig, "body core"), rig.core);
            var head = rig.head.sharedMesh;
            Assert.Greater(head.GetTriangles((int)M.Helmet).Length, 0, "the helmet on the head");
            Assert.Greater(head.GetTriangles((int)M.Goggles).Length, 0, "the goggles on the head");
            float top = head.vertices.Max(v => v.y);
            Assert.That(top, Is.InRange(1.8f, 1.95f), "the helmet's top over RiderRig's head (in its bind pose)");
            foreach (var r in rig.body.GetComponentsInChildren<SkinnedMeshRenderer>())
                foreach (var w in r.sharedMesh.boneWeights)
                    Assert.AreEqual(1, w.weight0 + w.weight1 + w.weight2 + w.weight3, 1e-3f, $"{r.name} weights sum to 1");
            var limbs = Part(rig, "body limbs").sharedMesh;
            foreach (var s in new[] { M.Jacket, M.Pants, M.Gloves, M.Boots })
                Assert.Greater(limbs.GetTriangles((int)s).Length, 0, $"the limbs have {s}");
        }

        [Test]
        public void UsesWhatItCarries()
        {
            Assert.AreEqual(96, Rig(RiderModel.Original).deck.Find("binding front").GetComponent<MeshFilter>().sharedMesh.vertexCount,
                "Original: the code-built binding boxes");
            var rig = Rig(RiderModel.V4);
            Assert.AreEqual(4, rig.Flaps.Count(f => f.Parent == rig[B.Hips]), "the hem's four quadrants");
            Assert.AreEqual(1, rig.Flaps.Count(f => f.Parent == rig[B.LeftLeg]), "the left cuff");
            Assert.AreEqual(1, rig.Flaps.Count(f => f.Parent == rig[B.RightLeg]), "the right cuff");
            Assert.AreEqual(1, rig.Flaps.Count(f => f.Parent == rig[B.Spine2]), "the hood");
            Assert.IsTrue(rig.Flaps.All(f => f.Chain.Joints == 2));
            Assert.Greater(rig.core.bones.Length, 20, "the cloth bones after the 20");
            Assert.IsTrue(rig.core.sharedMesh.boneWeights.Any(w => Mathf.Max(w.boneIndex0, w.boneIndex1, w.boneIndex2, w.boneIndex3) >= 20),
                "the hem hangs on its chains");
            var lod = rig.body.GetComponent<LODGroup>();
            Assert.IsNotNull(lod, "far riders take LOD1");
            var far = lod.GetLODs()[1].renderers.Single();
            Assert.Less(far.GetComponent<SkinnedMeshRenderer>().sharedMesh.triangles.Length / 3, 3500);
            var keys = Part(rig, "body limbs").sharedMesh;
            CollectionAssert.AreEquivalent(new[] { "Grip_L", "Grip_R" },
                Enumerable.Range(0, keys.blendShapeCount).Select(keys.GetBlendShapeName),
                "the hands' keys, and none on a joint the spread bones already fill");
            var bind = rig.deck.Find("binding front").GetComponent<MeshRenderer>();
            Assert.Greater(bind.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3, 500, "the modelled binding");
            Assert.AreEqual(3, bind.sharedMaterials.Length, "plate, highback, straps");
        }

        /// <summary>the crowd's body in every head and hand piece keeps to the far body's triangles</summary>
        [Test]
        public void EveryFarBodyIsLight()
        {
            foreach (var head in new[] { HeadPiece.Helmet, HeadPiece.Beanie })
                foreach (var hands in new[] { HandPiece.Gloves, HandPiece.Mitts })
                {
                    var mesh = Rig(RiderModel.V4, Discipline.Board, head, hands, true).core.sharedMesh;
                    int Of(M slot) => mesh.GetTriangles((int)slot).Length / 3;
                    string at = $"{head} {hands}: helmet slot {Of(M.Helmet)}, gloves slot {Of(M.Gloves)}, all {mesh.triangles.Length / 3}";
                    TestContext.WriteLine(at);
                    Assert.Less(mesh.triangles.Length / 3, 3500, at);
                    Assert.Greater(Of(M.Helmet), 100, at);
                    Assert.Greater(Of(M.Gloves), 60, at);
                }
        }

        /// <summary>the texture set on the player's rider and the gear room's, never on a ghost's or the crowd's far bake</summary>
        [Test]
        public void WearsTheTextureSet()
        {
            var rig = Rig(RiderModel.V4);
            var bind = rig.deck.Find("binding front");
            foreach (var r in rig.body.GetComponentsInChildren<SkinnedMeshRenderer>().Cast<Renderer>().Append(bind.GetComponent<MeshRenderer>()))
            {
                var mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(mesh.vertexCount, mesh.uv.Length, $"{r.name}: the atlas");
                Assert.AreEqual(mesh.vertexCount, mesh.tangents.Length, $"{r.name}: tangents");
                foreach (var m in r.sharedMaterials)
                {
                    Assert.IsTrue(m.IsKeywordEnabled("_RIDER_KIT"), $"{r.name} {m.name}");
                    foreach (string map in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_DetailNormalMap" })
                        Assert.IsNotNull(m.GetTexture(map), $"{m.name} {map}");
                    Assert.AreEqual(1, m.GetFloat("_ClearCoatMask"), "plain Lit materials: indoors, none of the ride's wind or snow");
                }
            }
            var menu = RiderRig.DefaultMaterials("RiderGhost");
            var kit = RiderKit.Over(menu);
            made.AddRange(menu.Concat(kit));
            Assert.That(kit.All(m => m.IsKeywordEnabled("_RIDER_KIT") && m.GetFloat("_ClearCoatMask") == 1),
                "the menu's riders too, indoors as well");
            var player = View(RiderLook.Default.WithModel(RiderModel.V4)).Rig;
            Assert.AreEqual(0, player.worn[0].GetFloat("_ClearCoatMask"), "the player's: outdoors");
            Assert.AreSame(Rig(RiderModel.Original).mats[0].shader, rig.mats[0].shader, "the board and the poles stay plain");
            var crowd = Rig(RiderModel.V4, farOnly: true);
            Assert.AreSame(crowd.mats, crowd.worn, "the crowd bakes each slot's plain colour");
            Assert.AreEqual("Binding_far", crowd.deck.Find("binding front").GetComponent<MeshFilter>().sharedMesh.name,
                "and the light bindings");
            var original = Rig(RiderModel.Original);
            Assert.AreSame(original.mats, original.worn);
        }

        [Test]
        public void VariantsReplaceTheirPiece()
        {
            int Helmet(RiderRig r) => r.head.sharedMesh.GetTriangles((int)M.Helmet).Length;
            int Gloves(RiderRig r) => Part(r, "body limbs").sharedMesh.GetTriangles((int)M.Gloves).Length;
            RiderRig plain = Rig(RiderModel.V4), dressed = Rig(RiderModel.V4, head: HeadPiece.Beanie, hands: HandPiece.Mitts);
            Assert.AreNotEqual(Helmet(plain), Helmet(dressed), "the beanie in place of the helmet");
            Assert.AreNotEqual(Gloves(plain), Gloves(dressed), "the mitts in place of the gloves");
            Assert.AreEqual(Helmet(plain), Helmet(Rig(RiderModel.V4, head: HeadPiece.Hood)), "no modelled hood: the helmet");
            // the settings offer what the file carries: the same variants the rig swaps in
            Assert.AreEqual((true, true), RiderModels.Variants(RiderModel.V4));
            Assert.AreEqual(new[] { HeadPiece.Helmet, HeadPiece.Beanie }, RiderPieces.Of(RiderModel.V4).Heads, "read from the file in play mode");
        }

        /// <summary>on in the face's place with its colour, a new colour painted on the same rig, off with the skin back</summary>
        [Test]
        public void WearsABalaclava()
        {
            RiderLook Face(FacePiece f, int rgb = 0) =>
                new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, model: RiderModel.V4, face: f, faceColour: rgb);
            int Tris(RiderRig r) => r.head.sharedMesh.GetTriangles((int)M.Skin).Length;
            var view = View(RiderLook.Default.WithModel(RiderModel.V4));
            Color Worn() => view.Rig.worn[(int)M.Skin].GetColor("_BaseColor");
            var skin = Worn();
            int bare = Tris(view.Rig);
            view.SetLook(Face(FacePiece.Custom, 0x3366cc));
            Assert.AreNotEqual(bare, Tris(view.Rig), "the knit in place of the face");
            Assert.Greater(Tris(view.Rig), 900);
            Assert.AreEqual(0xcc / 255f, Worn().b, 0.02f, "in the picked colour");
            var rig = view.Rig;
            view.SetLook(Face(FacePiece.Custom, 0xcc6633));
            Assert.AreSame(rig, view.Rig, "a colour alone keeps the rig");
            Assert.AreEqual(0xcc / 255f, Worn().r, 0.02f, "and paints it");
            view.SetLook(Face(FacePiece.Rainbow));
            Assert.AreNotSame(rig, view.Rig);
            Assert.Greater(Tris(view.Rig), 900);
            view.SetLook(RiderLook.Default.WithModel(RiderModel.V4));
            Assert.AreEqual(bare, Tris(view.Rig));
            Assert.AreEqual(skin, Worn(), "his own skin again");
        }

        [Test]
        public void OutfitColoursApply()
        {
            var view = View(RiderLook.Default.WithModel(RiderModel.V4));
            Color Worn(M slot, string property) => view.Rig.worn[(int)slot].GetColor(property);
            view.SetOutfit("#808000", "#000000", "#ffffff", "#ff00ff", "#4060a0");
            void Same(string hex, Color got, string what)
            {
                ColorUtility.TryParseHtmlString(hex, out var want);
                for (int i = 0; i < 3; i++) Assert.AreEqual(want[i], got[i], 0.17f, $"{what} {i}"); // Worn keeps it off pure black and white
            }
            Same("#808000", Worn(M.Jacket, "_BaseColor"), "jacket");
            Assert.Greater(Worn(M.Pants, "_BaseColor").linear.r, RiderKit.Darkest * 0.95f, "black pants keep room for their folds");
            Assert.Less(Worn(M.Helmet, "_BaseColor").linear.r, RiderKit.Lightest * 1.05f, "a white helmet does not burn out");
            foreach (var slot in new[] { M.Jacket, M.Pants, M.Helmet }) Same("#4060a0", Worn(slot, "_SpecColor"), $"the gloves' colour as {slot}'s accent");
            view.SetLens("blue");
            Same("#2f7bff", Worn(M.Goggles, "_BaseColor"), "the lens");
            view.SetLook(Original);
            view.SetLook(RiderLook.Default.WithModel(RiderModel.V4));
            Same("#808000", Worn(M.Jacket, "_BaseColor"), "the outfit on a rebuilt rig");
        }

        /// <summary>the lens worn stays on the goggles' own material through every other change of gear, on the far body too</summary>
        [Test]
        public void TheLensStaysThroughEveryChangeOfGear()
        {
            var view = View(Original);
            string worn = "blue";
            view.SetLens(worn);
            void Lens(string after)
            {
                int rgb = Lenses.Swatch(worn);
                Color want = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                foreach (var r in view.Rig.body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (r.sharedMesh.subMeshCount <= (int)M.Goggles || r.sharedMesh.GetTriangles((int)M.Goggles).Length == 0) continue;
                    var got = r.sharedMaterials[(int)M.Goggles].GetColor("_BaseColor");
                    for (int i = 0; i < 3; i++) Assert.AreEqual(want[i], got[i], 0.01f, $"{after}, {r.name} {i}");
                }
            }
            view.SetLook(RiderLook.Default.WithModel(RiderModel.V4));
            Lens("Original to v4");
            view.SetOutfit("#ff7a00", "#111827", "#ffffff", "#111827", "#ff7a00");
            Lens("another outfit");
            view.SetLook(new RiderLook(HeadPiece.Beanie, HandPiece.Gloves, model: RiderModel.V4, face: FacePiece.Custom));
            Lens("a beanie and a balaclava");
            view.SetLook(new RiderLook(HeadPiece.Beanie, HandPiece.Gloves, model: RiderModel.V4, face: FacePiece.Custom, faceColour: 0x112233));
            Lens("the balaclava's colour");
            view.SetLens(worn = "yellow");
            Lens("another lens");
        }

        [Test]
        public void EveryBodyWearsTheLens([Values] RiderModel model)
        {
            var v = View(Original);
            var seen = new HashSet<Color>();
            string slot = model == RiderModel.Original ? "goggles" : "goggles kit"; // the textured body's own material over it
            foreach (string lens in Lenses.Specs.Keys.Where(l => l != "off"))
            {
                v.SetLens(lens);
                v.SetLook(Original); // a new body keeps the lens worn
                v.SetLook(RiderLook.Default.WithModel(model));
                var goggles = v.Group.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(r => r.sharedMaterials)
                    .Where(m => m != null && m.name == slot).Distinct().Single();
                int rgb = Lenses.Swatch(lens);
                var want = (Color)new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
                Assert.AreEqual((Color32)want, (Color32)goggles.GetColor("_BaseColor"), lens); // a material rounds a colour's last digits
                Assert.AreEqual(Lenses.Finish(lens), (goggles.GetFloat("_Metallic"), goggles.GetFloat("_Smoothness")), lens);
                seen.Add(want);
            }
            Assert.AreEqual(Lenses.Specs.Count - 1, seen.Count, "each lens its own colour");
        }

        [Test]
        public void SwitchesLiveAndFirstPersonHidesTheHeadOnly()
        {
            var view = View(Original);
            view.FirstPerson = true;
            var original = view.Rig;
            view.SetLook(RiderLook.Default.WithModel(RiderModel.V4));
            Assert.AreNotSame(original, view.Rig, "a model pick rebuilds the rig");
            Assert.AreEqual(ShadowCastingMode.ShadowsOnly, view.Rig.head.shadowCastingMode, "the model's head hidden in first person");
            Assert.AreEqual(ShadowCastingMode.On, view.Rig.core.shadowCastingMode, "its torso in view");
            Assert.AreEqual(ShadowCastingMode.On, Part(view.Rig, "body limbs").shadowCastingMode, "the arms and legs stay in view");
            var v4 = view.Rig;
            view.SetLook(RiderLook.Default.WithModel(RiderModel.V4));
            Assert.AreSame(v4, view.Rig, "the same pick keeps the rig");
            view.SetLook(Original);
            Assert.AreEqual(RiderModel.Original, view.Rig.Look.Model);
        }

        /// <summary>
        /// the modelled jacket's hood is the head's, whole, and its collar the torso's: the torso reaches up round the neck,
        /// and no hood is left on it
        /// </summary>
        [Test]
        public void TheHoodGoesWithTheHeadAndTheCollarStays()
        {
            var rig = Rig(RiderModel.V4);
            var colours = rig.core.sharedMesh.colors;
            Assert.Zero(rig.core.sharedMesh.GetTriangles((int)RiderRig.M.Jacket).Count(i => Mathf.RoundToInt(colours[i].b * 8) == 7),
                "no hood on the torso");
            var head = rig.head.sharedMesh;
            Assert.Greater(head.GetTriangles((int)RiderRig.M.Jacket).Length / 3, 1500, "the hood whole, its lining with it");
            float neck = rig.body.InverseTransformPoint(rig[B.Neck].position).y;
            var v = rig.core.sharedMesh.vertices;
            float top = rig.core.sharedMesh.GetTriangles((int)RiderRig.M.Jacket).Max(i => v[i].y);
            Assert.Greater(top, neck + 0.03f, "the collar stands round the neck on the torso");
            Assert.LessOrEqual(rig.core.sharedMesh.subMeshCount, (int)M.Skin, "and no gaiter, which goes with the head");
        }

        /// <summary>first person looks over the collar with the head away: a lid meets its lip all round, whatever covers the face</summary>
        [Test]
        public void TheCollarIsClosedAtItsLip([Values(FacePiece.Bare, FacePiece.Black, FacePiece.Rainbow)] FacePiece face)
        {
            var rig = Rig(RiderModel.V4, face: face);
            var mesh = rig.core.sharedMesh;
            var v = mesh.vertices;
            var tris = mesh.GetTriangles((int)M.Jacket);
            float neck = rig.body.InverseTransformPoint(rig[B.Neck].position).y;
            for (int way = 0; way < 12; way++)
                foreach (float out_ in new[] { 0f, 0.03f, 0.055f })
                {
                    float a = way * Mathf.PI / 6, x = Mathf.Cos(a) * out_, z = Mathf.Sin(a) * out_, top = 0;
                    bool up = false;
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        Vector3 p = v[tris[t]], q = v[tris[t + 1]] - p, r = v[tris[t + 2]] - p;
                        float area = q.x * r.z - q.z * r.x;
                        if (Mathf.Abs(area) < 1e-12f) continue;
                        float s = ((x - p.x) * r.z - (z - p.z) * r.x) / area, u = (q.x * (z - p.z) - q.z * (x - p.x)) / area;
                        if (s < 0 || u < 0 || s + u > 1 || p.y + s * q.y + u * r.y <= top) continue;
                        (top, up) = (p.y + s * q.y + u * r.y, area < 0);
                    }
                    Assert.Greater(top, neck + 0.045f, $"{face}: under the lip {way * 30} degrees round, {out_ * 100:F1} cm out");
                    Assert.IsTrue(up, $"{face}: and it faces the eye over it, {way * 30} degrees round, {out_ * 100:F1} cm out");
                }
        }

        [Test]
        public void DestroyKeepsTheImportedModel()
        {
            Rig(RiderModel.V4).Destroy();
            rigs.Clear();
            var model = RiderModels.Get(RiderModel.V4);
            Assert.IsTrue(model.GetComponentsInChildren<SkinnedMeshRenderer>(true).All(r => r.sharedMesh != null),
                "the asset's meshes survive a rig");
            Assert.IsNotNull(model.GetComponentsInChildren<MeshFilter>(true).Single(f => f.name == "Binding").sharedMesh);
        }

        [Test]
        public void SkierKeepsThePolesInTheGloves()
        {
            var rig = Rig(RiderModel.V4, Discipline.Ski);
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
            var view = View(Original);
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

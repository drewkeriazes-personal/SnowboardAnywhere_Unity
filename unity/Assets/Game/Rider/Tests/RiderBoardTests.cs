using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using M = SnowboardAnywhere.Game.RiderBody.RiderRig.M;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The modelled boards and the strapless boots on the shipped rig: who wears which, at what size, the nose the right way
    /// round, the bindings on the top sheet and still there through a bend and the camber, and the colours they take.
    /// </summary>
    public sealed class RiderBoardTests
    {
        static readonly BoardArt[] Arts = (BoardArt[])Enum.GetValues(typeof(BoardArt));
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

        static RiderLook Look(RiderModel model, BoardArt art = BoardArt.Plain, BootPick boots = BootPick.Standard) =>
            new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, board: art, boots: boots).WithModel(model);

        RiderRig Rig(RiderLook look, bool goofy = false, Discipline d = Discipline.Board, bool farOnly = false)
        {
            var root = new GameObject("board check");
            made.Add(root);
            var mats = RiderRig.DefaultMaterials();
            made.AddRange(mats);
            var rig = new RiderRig(root.transform, mats, goofy, d, look, farOnly);
            rigs.Add(rig);
            return rig;
        }

        static Mesh Deck(RiderRig rig) => rig.deck.GetComponent<MeshFilter>().sharedMesh;
        static Material[] Paint(RiderRig rig) => rig.deck.GetComponent<MeshRenderer>().sharedMaterials;

        [Test]
        public void EachBoardIsItsOwnShape()
        {
            foreach (var art in Arts)
            {
                var mesh = RiderRig.BoardMesh(art);
                made.Add(mesh);
                var v = mesh.vertices;
                float length = BoardShape.Of(art)?.Length ?? 2 * RiderRig.BOARD_HALF, half = v.Max(p => p.z);
                Assert.AreEqual(length, half - v.Min(p => p.z), 0.002f, $"{art}: its length");
                float Width(float from, float to) => 2 * v.Where(p => p.z >= from * half && p.z <= to * half).Max(p => p.x);
                Assert.Greater(Width(0.55f, 0.85f) - Width(-0.1f, 0.1f), 0.015f, $"{art}: a waist");
                Assert.Less(Width(0.985f, 1), 0.6f * Width(0.55f, 0.85f), $"{art}: a round nose");
                Assert.That(v.Where(p => Mathf.Abs(p.z) < 0.3f * half).Max(p => p.y), Is.EqualTo(0.015f).Within(0.001f), $"{art}: its top");
                Assert.Greater(v.Where(p => p.z > 0.97f * half).Min(p => p.y), 0.025f, $"{art}: the nose is up");
                Assert.AreEqual(v.Length, mesh.tangents.Length, $"{art}: tangents for its normal map");
                var tris = mesh.triangles;
                var n = mesh.normals;
                int outward = 0;
                for (int t = 0; t < tris.Length; t += 3)
                    if (Vector3.Dot(Vector3.Cross(v[tris[t + 1]] - v[tris[t]], v[tris[t + 2]] - v[tris[t]]), n[tris[t]]) > 0) outward++;
                Assert.Greater(outward, 0.98f * tris.Length / 3, $"{art}: wound outward");
                float most = 0;
                var z = v.Select(p => p.z).Distinct().OrderBy(q => q).ToArray();
                for (int i = 1; i < z.Length; i++) most = Mathf.Max(most, z[i] - z[i - 1]);
                Assert.Less(most, 0.04f, $"{art}: rows close enough to bend round");
            }
        }

        [Test]
        public void TheShadeUnderABoardEndsInsideItsRoundEnds()
        {
            foreach (var art in Arts)
            {
                var rig = Rig(Look(RiderModel.V4, art));
                float along = RiderJointsOf.Read(rig).Plate.Along.Length(), half = BoardShape.Of(art)?.Length / 2 ?? RiderRig.BOARD_HALF;
                Assert.That(along, Is.InRange(half - 0.06f, half - 0.02f), $"{art}");
            }
        }

        [Test]
        public void WhoWearsWhich()
        {
            Assert.AreEqual(2, Deck(Rig(Look(RiderModel.Original))).subMeshCount, "Original keeps its own plain strip");
            var plain = Rig(Look(RiderModel.V4));
            Assert.AreEqual("Board_Plain", Deck(plain).name);
            Assert.IsTrue(Paint(plain).Single().IsKeywordEnabled("_RIDER_KIT"));
            foreach (var model in new[] { RiderModel.Original, RiderModel.V4 })
                foreach (var art in Arts.Where(a => a != BoardArt.Plain))
                {
                    var rig = Rig(Look(model, art));
                    Assert.AreEqual("Board_" + art, Deck(rig).name, $"{model}");
                    foreach (string map in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap" })
                        StringAssert.StartsWith("Board_" + art, Paint(rig).Single().GetTexture(map).name, $"{model}");
                    Assert.AreEqual(BoardShape.Of(art).Value.Length / 2, rig.BoardHalf);
                }
            var crowd = Rig(Look(RiderModel.V4, BoardArt.NightMoon, BootPick.Strapless), farOnly: true);
            Assert.AreEqual("Board_Plain_far", Deck(crowd).name, "a crowd's riders have the plain one");
            Assert.Less(Deck(crowd).triangles.Length / 3, 500);
            Assert.AreSame(crowd.mats[(int)M.Board], Paint(crowd).Single(), "in a colour the bake can read");
            Assert.IsNull(crowd.body.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f => f.name.StartsWith("Boot_")));
            Assert.IsNull(Rig(Look(RiderModel.V4, BoardArt.NightMoon), d: Discipline.Ski).deck, "skis are skis");
        }

        [Test]
        public void GoofyTurnsTheBoardRoundAndNotTheMirrorOfIt()
        {
            Vector3[] a = Deck(Rig(Look(RiderModel.V4, BoardArt.RetroStripes))).vertices,
                b = Deck(Rig(Look(RiderModel.V4, BoardArt.RetroStripes), goofy: true)).vertices;
            for (int i = 0; i < a.Length; i += 17) Assert.Less(Vector3.Distance(new Vector3(-a[i].x, a[i].y, -a[i].z), b[i]), 1e-4f);
        }

        [Test]
        public void HeStandsSetBackOnABoardBuiltSo([Values] bool goofy)
        {
            foreach (var model in new[] { RiderModel.Original, RiderModel.V4 })
                foreach (var art in Arts.Where(a => a != BoardArt.Plain))
                {
                    var rig = Rig(Look(model, art), goofy);
                    var z = Deck(rig).vertices.Select(p => p.z * (goofy ? -1 : 1)).ToArray();
                    var shape = BoardShape.Of(art).Value;
                    Assert.AreEqual(shape.Length, z.Max() - z.Min(), 0.002f, $"{model} {art}: its length");
                    Assert.AreEqual(shape.Setback, (z.Max() + z.Min()) / 2, 0.001f, $"{model} {art}: more nose than tail");
                    var plate = RiderJointsOf.Read(rig).Plate.Middle;
                    var middle = rig.deck.TransformPoint(0, 0, rig.BoardAhead);
                    Assert.Less(Vector3.Distance(middle, new Vector3(plate.X, plate.Y, plate.Z)), 0.001f, $"{model} {art}: its shade goes with it");
                }
            Assert.AreEqual(0.03f, BoardShape.Of(BoardArt.MountainRepair).Value.Length - BoardShape.Of(BoardArt.RetroStripes).Value.Length, 1e-4f);
        }

        [Test]
        public void TheCamberComesOutWithNoWeightAndTheFeetStay()
        {
            var rig = Rig(Look(RiderModel.V4));
            var mesh = Deck(rig);
            var rest = mesh.vertices;
            var feet = (rig.ankleL.position, rig.ankleR.position);
            float Low(Vector3[] v, float from, float to) => v.Where(p => p.z >= from && p.z <= to).Min(p => p.y);
            rig.flex.Bend(0, -1, 1);
            var free = mesh.vertices;
            Assert.That(Low(free, -0.05f, 0.05f) - Low(free, 0.5f, 0.6f), Is.InRange(0.005f, 0.012f), "the middle stands off the snow");
            Assert.Less(Vector3.Distance(feet.Item1, rig.ankleL.position) + Vector3.Distance(feet.Item2, rig.ankleR.position), 1e-4f, "the bindings do not move");
            rig.flex.Bend(0, -1);
            for (int i = 0; i < rest.Length; i++) Assert.Less(Vector3.Distance(rest[i], mesh.vertices[i]), 1e-5f, "flat again under weight");
            var original = Rig(Look(RiderModel.Original));
            var strip = Deck(original).vertices;
            original.flex.Bend(0, -1, 1);
            var after = Deck(original).vertices;
            Assert.AreEqual(strip.Length, after.Length);
            for (int i = 0; i < strip.Length; i++) Assert.Less(Vector3.Distance(strip[i], after[i]), 1e-5f, "Original's strip has none");
        }

        [Test]
        public void APressBendsItSmoothlyWithTheBindingsOnIt()
        {
            foreach (var art in new[] { BoardArt.Plain, BoardArt.TealLeaves })
            {
                var rig = Rig(Look(RiderModel.V4, art));
                rig.flex.Bend(1, -1);
                var v = Deck(rig).vertices;
                foreach (string which in new[] { "front", "back" })
                {
                    var bind = rig.deck.Find("binding " + which);
                    // under the plate's middle, 1 cm down its own up
                    var foot = bind.localPosition - bind.localRotation * Vector3.up * 0.01f;
                    var near = v.Where(p => Mathf.Abs(p.x) < 0.001f && (p - foot).magnitude < 0.05f).ToArray();
                    Assert.That(near.Min(p => (p - foot).magnitude), Is.LessThan(0.025f), $"{art} {which}: on the top sheet");
                }
                Assert.Greater(v.Max(p => p.y), 0.2f, $"{art}: the nose is up");
            }
        }

        [Test]
        public void ThePlainBoardTakesTheColourPickedAndADesignNever()
        {
            RiderView View(RiderLook look)
            {
                var root = new GameObject("board view");
                made.Add(root);
                var v = new RiderView(root.transform);
                views.Add(v);
                v.SetLook(look);
                v.SetOutfit("#ff0000", "#00ff00", "#0000ff", "#ff8800", "#ffffff");
                return v;
            }
            // a material keeps a colour in linear light, so it comes back rounded
            void Same(Color want, Material m, string why) => Assert.AreEqual((Color32)want, (Color32)m.GetColor("_BaseColor"), why);
            ColorUtility.TryParseHtmlString("#ff8800", out var orange);
            var plain = View(Look(RiderModel.V4));
            Same(RiderKit.Worn(orange), Paint(plain.Rig).Single(), "the plain board wears the picked colour");
            Assert.AreEqual(0, Paint(plain.Rig).Single().GetFloat("_ClearCoatMask"), "outdoors: it takes the snow");
            plain.SetLook(Look(RiderModel.V4, BoardArt.TealLeaves));
            ColorUtility.TryParseHtmlString(BoardShape.Of(BoardArt.TealLeaves).Value.Colour, out var teal);
            Same(teal, plain.Rig.mats[(int)M.Board], "the gondola's rack draws its main colour");
            plain.SetLook(Look(RiderModel.V4));
            Same(RiderKit.Worn(orange), Paint(plain.Rig).Single(), "and the picked one comes back");
        }

        [Test]
        public void StraplessBootsReplaceTheOutfitsOwn()
        {
            foreach (var model in new[] { RiderModel.Original, RiderModel.V4 })
            {
                RiderRig standard = Rig(Look(model)), own = Rig(Look(model, boots: BootPick.Strapless));
                int Boots(RiderRig r) => r.body.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => s.name != "body far")
                    .Sum(s => s.sharedMesh.subMeshCount > (int)M.Boots ? s.sharedMesh.GetTriangles((int)M.Boots).Length : 0);
                Assert.Greater(Boots(standard), 0, $"{model}");
                Assert.AreEqual(0, Boots(own), $"{model}: none of the old ones under them");
                Assert.AreEqual(2, Strapless(own).Length, $"{model}");
                Assert.AreEqual("StepIn", own.deck.Find("binding front").GetComponent<MeshFilter>().sharedMesh.name, $"{model}");
                var ski = Rig(Look(model, boots: BootPick.Strapless), d: Discipline.Ski);
                Assert.AreEqual(0, Strapless(ski).Length, $"{model}: skis take ski boots");
            }
        }

        static SkinnedMeshRenderer[] Strapless(RiderRig r) =>
            r.body.GetComponentsInChildren<SkinnedMeshRenderer>().Where(s => s.name.StartsWith("Boot_")).ToArray();

        [Test]
        public void AStraplessBootBendsWithTheShin()
        {
            var rig = Rig(Look(RiderModel.V4, boots: BootPick.Strapless));
            var boot = Strapless(rig).Single(s => s.name == "Boot_L");
            Vector3[] Drawn()
            {
                var m = new Mesh();
                boot.BakeMesh(m);
                var v = m.vertices;
                Object.DestroyImmediate(m);
                return v;
            }
            var rest = Drawn();
            // the shin leaned 34 degrees over the toes, the foot flat where it was
            var foot = rig[B.LeftFoot];
            var (place, turn) = (foot.position, foot.rotation);
            var lean = Quaternion.AngleAxis(34, rig.body.right);
            rig[B.LeftLeg].rotation = lean * rig[B.LeftLeg].rotation;
            rig[B.LeftLeg].position += place - foot.position;
            foot.rotation = turn;
            var bent = Drawn();
            for (int i = 0; i < rest.Length; i++)
            {
                if (rest[i].y < 0.08f) Assert.Less((bent[i] - rest[i]).magnitude, 1e-4f, "the sole stays in the binding");
                if (rest[i].y > 0.22f)
                    Assert.Less((bent[i] - (place + lean * (rest[i] - place))).magnitude, 1e-3f, "the shaft goes with the shin");
            }
        }
    }
}

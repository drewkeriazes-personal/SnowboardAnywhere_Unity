using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.People.Tests
{
    /// <summary>
    /// FEAT-596: the baked people inherit the rider's default fit (baggy, the flared hem) and its colour stream, and still
    /// bake: a skier and a sitter each come out as one mesh and one draw, coloured from their row of the palette
    /// </summary>
    public sealed class PeopleBakeFitTests
    {
        static bool Has(Mesh m, PersonPart part, int row) =>
            System.Array.Exists(m.uv, at => Vector2.Distance(at, PeopleBake.Texel(part, row)) < 1e-4f);

        [Test]
        public void BakesWithTheDefaultFit()
        {
            var root = new GameObject("bake check");
            var bake = new PeopleBake(root.transform);
            const int outfit = 0;
            try
            {
                bake.Skier(Matrix4x4.identity, outfit, 0.2f, 1, 0);
                var skier = bake.Take("skier");
                bake.Sitter(Matrix4x4.identity, outfit, 0.2f);
                var sitter = bake.Take("sitter");
                foreach (var m in new[] { skier, sitter })
                {
                    Assert.Greater(m.vertexCount, 1000, m.name);
                    Assert.AreEqual(1, m.subMeshCount, m.name);
                    foreach (PersonPart part in System.Enum.GetValues(typeof(PersonPart)))
                        Assert.IsTrue(Has(m, part, outfit), $"{m.name}: {part}");
                    Object.DestroyImmediate(m);
                }
            }
            finally
            {
                bake.Destroy();
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// the lift riders' seated bake: sitting lower than a standing skier, the gear hung from the feet on a chair and
        /// left out in a cabin (it rides in the rack outside), for both gears
        /// </summary>
        [Test]
        public void SeatedStowsTheGearInACabin()
        {
            var root = new GameObject("bake check");
            var bake = new PeopleBake(root.transform);
            const int outfit = 0;
            (Bounds bounds, bool gear) Bake(bool skis, bool cabin)
            {
                bake.Seated(Matrix4x4.identity, outfit, skis, cabin);
                var mesh = bake.Take("seated");
                var r = (mesh.bounds, Has(mesh, PersonPart.Board, outfit));
                Object.DestroyImmediate(mesh);
                return r;
            }
            try
            {
                bake.Skier(Matrix4x4.identity, outfit, 0, 1, 0);
                var standing = bake.Take("standing");
                float tall = standing.bounds.max.y;
                Object.DestroyImmediate(standing);
                foreach (bool skis in new[] { false, true })
                {
                    var chair = Bake(skis, false);
                    var cabin = Bake(skis, true);
                    string gear = skis ? "skis" : "board";
                    Assert.True(chair.gear, $"on a chair the {gear} hangs from the feet");
                    Assert.False(cabin.gear, $"in a cabin the {gear} is in the rack");
                    Assert.Less(chair.bounds.min.y, cabin.bounds.min.y - 0.05f, $"the {gear} hangs below the boots");
                    Assert.Less(cabin.bounds.max.y, tall - 0.3f, "seated, lower than standing");
                    Assert.Greater(cabin.bounds.max.y, 0.9f, "sitting up");
                }
            }
            finally
            {
                bake.Destroy();
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>
        /// a crowd mesh has every head and hand piece, so one serves every outfit; no gear in a cabin; the poles are not part of
        /// what is on the head
        /// </summary>
        [TestCase(RiderModel.Original)]
        [TestCase(RiderModel.V4)]
        public void OneMeshServesEveryOutfit(RiderModel model)
        {
            var root = new GameObject("bake check");
            var bake = new PeopleBake(root.transform) { Model = model };
            try
            {
                foreach (bool skis in new[] { false, true })
                {
                    bake.Riding(Matrix4x4.identity, null, skis, (skis ? Poses.Ski : Poses.Board).neutral);
                    var mesh = bake.TakePieces("everyone", out var pieces);
                    CollectionAssert.AreEqual(System.Enum.GetValues(typeof(PersonPiece)), pieces);
                    int Sub(PersonPiece piece) => System.Array.IndexOf(pieces, piece);
                    foreach (var piece in new[] { PersonPiece.Helmet, PersonPiece.Beanie })
                        Assert.Greater(mesh.GetSubMesh(Sub(piece)).bounds.min.y, 1, $"no pole in the {piece}");
                    int Corners(PersonPiece piece) => mesh.GetTriangles(Sub(piece)).Length;
                    Assert.AreNotEqual(Corners(PersonPiece.Helmet), Corners(PersonPiece.Beanie), "two head pieces, not one twice");
                    var (uv, at) = (mesh.uv, mesh.vertices);
                    foreach (int i in mesh.GetTriangles(0))
                        Assert.That(uv[i].x, Is.Not.EqualTo(PeopleBake.Texel(PersonPart.Head, 0).x).Within(1e-4f),
                            "the body has no head piece");
                    // where a sleeve meets the jacket there are two vertices in one place, and no crease
                    var chest = new Dictionary<Vector3, Vector3>();
                    var normals = mesh.normals;
                    float jacket = PeopleBake.Texel(PersonPart.Jacket, 0).x, sleeve = PeopleBake.Texel(PersonPart.Sleeves, 0).x;
                    for (int i = 0; i < at.Length; i++) if (Mathf.Abs(uv[i].x - jacket) < 1e-4f) chest[at[i]] = normals[i];
                    int seam = 0;
                    for (int i = 0; i < at.Length; i++)
                        if (Mathf.Abs(uv[i].x - sleeve) < 1e-4f && chest.TryGetValue(at[i], out var n)
                            && Vector3.Distance(n, normals[i]) < 1e-3f) seam++;
                    Assert.Greater(seam, 5);
                    Object.DestroyImmediate(mesh);
                    bake.Seated(Matrix4x4.identity, null, skis, true);
                    var cabin = bake.TakePieces("cabin", out _);
                    Assert.IsFalse(Has(cabin, PersonPart.Board, 0));
                    Object.DestroyImmediate(cabin);
                }
            }
            finally
            {
                bake.Destroy();
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>each part's texel is its colour in the wardrobe, its smoothness in the alpha</summary>
        [Test]
        public void ThePaletteIsTheWardrobe()
        {
            var root = new GameObject("bake check");
            var bake = new PeopleBake(root.transform);
            try
            {
                Assert.IsTrue(bake.Material.enableInstancing);
                var map = (Texture2D)bake.Material.GetTexture("_BaseMap");
                for (int row = 0; row < Wardrobe.Rows; row++)
                    foreach (PersonPart part in System.Enum.GetValues(typeof(PersonPart)))
                    {
                        var at = PeopleBake.Texel(part, row);
                        Color32 got = map.GetPixel(Mathf.FloorToInt(at.x * map.width), Mathf.FloorToInt(at.y * map.height));
                        string hex = "#" + ColorUtility.ToHtmlStringRGB(got).ToLowerInvariant();
                        Assert.AreEqual(Wardrobe.Colour(row, part), hex, $"{row} {part}");
                        Assert.AreEqual(Wardrobe.Gloss(row, part), got.a / 255.0, 0.003, $"{row} {part}");
                    }
            }
            finally
            {
                bake.Destroy();
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>a modelled round bakes from its far mesh (Rider_LOD1) where it has one, the full body where not (v1)</summary>
        [Test]
        public void BakesTheModelsFarMesh()
        {
            var root = new GameObject("bake check");
            var bake = new PeopleBake(root.transform);
            const int outfit = 0;
            int Tris(RiderModel m)
            {
                bake.Model = m;
                bake.Sitter(Matrix4x4.identity, outfit, 0.3f);
                var mesh = bake.Take("check");
                int n = mesh.triangles.Length / 3;
                Object.DestroyImmediate(mesh);
                return n;
            }
            try
            {
                Assert.That(Tris(RiderModel.V4), Is.InRange(3000, 4500), "LOD1 (about 3k), the plain bindings and the deck");
            }
            finally
            {
                bake.Destroy();
                Object.DestroyImmediate(root);
            }
        }

        /// <summary>a modelled boarder in the crowd stands in a light copy of the modelled binding, not the code-built boxes</summary>
        [Test]
        public void TheCrowdsBoardersHaveTheModelledBindingsShape()
        {
            var root = new GameObject("binding check");
            var mats = RiderRig.DefaultMaterials();
            var rig = new RiderRig(root.transform, mats, false, Discipline.Board, RiderLook.Default, farOnly: true);
            foreach (string end in new[] { "front", "back" })
            {
                var mesh = rig.deck.Find("binding " + end).GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual("Binding_far", mesh.name);
                Assert.Less(mesh.triangles.Length / 3, 300, end);
                var (at, normal, t) = (mesh.vertices, mesh.normals, mesh.triangles);
                for (int i = 0; i < t.Length; i += 3)
                    Assert.Greater(Vector3.Dot(Vector3.Cross(at[t[i + 1]] - at[t[i]], at[t[i + 2]] - at[t[i]]), normal[t[i]]), -1e-9f,
                        "a face the camera sees from outside");
                var high = System.Array.FindAll(mesh.vertices, v => v.y > 0.2f);
                float Depth(float side) => System.Array.FindAll(high, v => Mathf.Abs(v.z) >= side).Max(v => v.x);
                Assert.Greater(Depth(0.08f), high.Min(v => v.x) + 0.04f, "a highback that curves round the calf");
            }
            rig.Destroy();
            Object.DestroyImmediate(root);
            foreach (var m in mats) Object.DestroyImmediate(m);
        }

        /// <summary>a turn round his length keeps his feet where they are; a flip goes round his middle and ends as it began</summary>
        [Test]
        public void ASpinAndAFlipComeOutSquare()
        {
            var at = new Vector3(3, 50, -7);
            var slope = Quaternion.Euler(20, 35, 0);
            Vector3 Feet(float turned, float flipped) => CrowdView.Turned(at, slope, turned, flipped).MultiplyPoint3x4(Vector3.zero);
            Vector3 Nose(float turned, float flipped) => CrowdView.Turned(at, slope, turned, flipped).MultiplyVector(Vector3.forward);
            foreach (float turn in new[] { 0f, 90, 180, 540 }) Assert.Less(Vector3.Distance(Feet(turn, 0), at), 1e-4f, $"{turn}");
            foreach (float flip in new[] { -360f, 360 })
            {
                Assert.Less(Vector3.Distance(Feet(0, flip), at), 1e-4f);
                Assert.Less(Vector3.Distance(Nose(0, flip), slope * Vector3.forward), 1e-4f);
            }
            Assert.Less(Vector3.Distance(Nose(180, 0), slope * Vector3.back), 1e-4f, "switch");
            Assert.Greater(Vector3.Dot(Nose(90, 0), slope * Vector3.right), 0.99f, "+ to his right");
            Assert.Greater(Vector3.Dot(Feet(0, 180) - at, slope * Vector3.up), 1, "upside down his board is over him");
            Assert.Less(Vector3.Dot(Nose(0, 90), slope * Vector3.up), -0.99f, "+ forward");
        }

        /// <summary>every body of a jump bakes on both gears, folded lower over the lip than riding along, and none kneels</summary>
        [Test]
        public void AParkRidersBodiesBake()
        {
            var root = new GameObject("bake check");
            var bake = new PeopleBake(root.transform);
            var pose = new RiderBody.Pose();
            try
            {
                var missed = new List<string>();
                foreach (bool skis in new[] { false, true })
                {
                    var table = skis ? Poses.Ski : Poses.Board;
                    float Top(ParkBody body)
                    {
                        bake.Riding(Matrix4x4.identity, 0, skis, ParkPoses.Of(skis, body, pose), body);
                        var mesh = bake.Take(body.ToString());
                        float top = mesh.bounds.max.y;
                        Object.DestroyImmediate(mesh);
                        return top;
                    }
                    foreach (var body in ParkBody.All())
                    {
                        float lean = bake.Riding(Matrix4x4.identity, 0, skis, ParkPoses.Of(skis, body, pose), body);
                        var mesh = bake.Take(body.ToString());
                        Assert.LessOrEqual(lean, RiderView.Boot.forward + 1, $"{body}, skis {skis}: his shins stand in his boots");
                        if (body.Step == 0 && bake.GrabMiss > 0.05f) missed.Add($"{body}, skis {skis}: {bake.GrabMiss:F2} m");
                        Assert.Greater(mesh.vertexCount, 1000, mesh.name);
                        Object.DestroyImmediate(mesh);
                    }
                    float rides = ParkPoses.Of(skis, ParkBody.OnSnow(double.PositiveInfinity, 100), pose).hipsY;
                    float folds = ParkPoses.Of(skis, ParkBody.OnSnow(0, 100), pose).hipsY;
                    Assert.Less(folds, rides - 0.1f);
                    Assert.Less(Top(ParkBody.OnSnow(0, 100)), Top(ParkBody.OnSnow(double.PositiveInfinity, 100)) - 0.1f, "drawn lower too");
                    Assert.AreEqual(table.neutral.hipsY, rides, 1e-5f, "the player's own table is left alone");
                }
                Assert.IsEmpty(missed, "every grab gets hold of the board");
            }
            finally
            {
                bake.Destroy();
                Object.DestroyImmediate(root);
            }
        }
    }
}

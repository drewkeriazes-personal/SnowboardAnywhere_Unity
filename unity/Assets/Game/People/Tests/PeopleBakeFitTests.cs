using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.RiderBody;
using UnityEngine;

namespace SnowboardAnywhere.Game.People.Tests
{
    /// <summary>
    /// FEAT-596: the baked people inherit the rider's default fit (baggy, the flared hem) and its colour stream, and still
    /// bake: a skier and a sitter each come out as one mesh with triangles in every outfit colour
    /// </summary>
    public sealed class PeopleBakeFitTests
    {
        [Test]
        public void BakesWithTheDefaultFit()
        {
            var root = new GameObject("bake check");
            var bake = new PeopleBake(root.transform);
            var outfit = new Outfit("check", "#ef4444", "#1f2937", "#111111", "#1d4ed8", "#111111");
            try
            {
                bake.Skier(Matrix4x4.identity, outfit, 0.2f, 1, 0);
                var skier = bake.Take("skier", out var skierMats);
                bake.Sitter(Matrix4x4.identity, outfit, 0.2f);
                var sitter = bake.Take("sitter", out var sitterMats);
                foreach (var (m, mats) in new[] { (skier, skierMats), (sitter, sitterMats) })
                {
                    Assert.Greater(m.vertexCount, 1000, m.name);
                    Assert.AreEqual(mats.Length, m.subMeshCount, m.name);
                    for (int i = 0; i < m.subMeshCount; i++) Assert.Greater(m.GetTriangles(i).Length, 0, $"{m.name} {mats[i].name}");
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
            var outfit = new Outfit("check", "#ff0000", "#00ff00", "#0000ff", "#123456", "#000000");
            (Bounds bounds, bool gear) Bake(bool skis, bool cabin)
            {
                bake.Seated(Matrix4x4.identity, outfit, skis, cabin);
                var mesh = bake.Take("seated", out var mats);
                var r = (mesh.bounds, System.Array.Exists(mats, m => m.name.Contains("123456")));
                Object.DestroyImmediate(mesh);
                return r;
            }
            try
            {
                bake.Skier(Matrix4x4.identity, outfit, 0, 1, 0);
                var standing = bake.Take("standing", out _);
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
        /// a crowd mesh has every part anybody wears, so one serves every outfit, and an outfit colours one head and one hand piece;
        /// no gear in a cabin; the poles are never the head's colour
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
                    var mesh = bake.TakeParts("everyone", out var parts);
                    CollectionAssert.AreEquivalent(System.Enum.GetValues(typeof(PersonPart)), parts);
                    float Low(PersonPart part) => mesh.GetSubMesh(System.Array.IndexOf(parts, part)).bounds.min.y;
                    Assert.Greater(Low(PersonPart.Helmet), 1, "no pole in it");
                    Assert.Greater(Low(PersonPart.Beanie), 1, "nor in this");
                    int Corners(PersonPart part) => mesh.GetTriangles(System.Array.IndexOf(parts, part)).Length;
                    Assert.AreNotEqual(Corners(PersonPart.Helmet), Corners(PersonPart.Beanie), "two head pieces, not one twice");
                    Object.DestroyImmediate(mesh);
                    bake.Seated(Matrix4x4.identity, null, skis, true);
                    Object.DestroyImmediate(bake.TakeParts("cabin", out parts));
                    CollectionAssert.DoesNotContain(parts, PersonPart.Board);
                }
                foreach (var o in Wardrobe.All)
                {
                    var paints = bake.Paints(o);
                    bool beanie = o.HeadPiece == HeadPiece.Beanie, mitts = o.HandPiece == HandPiece.Mitts;
                    Color Of(PersonPart part) => paints[(int)part].GetColor("_BaseColor");
                    ColorUtility.TryParseHtmlString(o.Head, out var head);
                    Assert.AreEqual(head, Of(beanie ? PersonPart.Beanie : PersonPart.Helmet), o.Name);
                    Assert.IsNull(paints[(int)(beanie ? PersonPart.Helmet : PersonPart.Beanie)], o.Name);
                    Assert.IsNull(paints[(int)(mitts ? PersonPart.Gloves : PersonPart.Mitts)], o.Name);
                    Assert.IsTrue(System.Array.TrueForAll(paints, m => m == null || m.enableInstancing), o.Name);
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
            var outfit = new Outfit("check", "#ff0000", "#00ff00", "#0000ff", "#ffffff", "#000000");
            int Tris(RiderModel m)
            {
                bake.Model = m;
                bake.Sitter(Matrix4x4.identity, outfit, 0.3f);
                var mesh = bake.Take("check", out _);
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
                        bake.Riding(Matrix4x4.identity, Wardrobe.All[0], skis, ParkPoses.Of(skis, body, pose), body);
                        var mesh = bake.Take(body.ToString(), out _);
                        float top = mesh.bounds.max.y;
                        Object.DestroyImmediate(mesh);
                        return top;
                    }
                    foreach (var body in ParkBody.All())
                    {
                        float lean = bake.Riding(Matrix4x4.identity, Wardrobe.All[0], skis, ParkPoses.Of(skis, body, pose), body);
                        var mesh = bake.Take(body.ToString(), out _);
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

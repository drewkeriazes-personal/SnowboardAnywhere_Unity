using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    public sealed partial class FirstPersonViewTests
    {
        /// <summary>the picture the looks are drawn to, 16:9</summary>
        const int Wide = 192, High = 108;
        /// <summary>m; nearer than any near plane, and only so that a triangle can be divided by its depth</summary>
        const float Nearest0 = 0.01f;

        /// <summary>
        /// The shares of the picture whose nearest triangle is the torso's, and is the inside of the torso or the head, each
        /// drawn whichever way it faces: an inside seen first is a hole in the game, which draws one side.
        /// </summary>
        static (float torso, float inside) Seen(RiderView view, Camera cam)
        {
            var depth = new float[Wide * High]; // one over it, which runs straight across a triangle
            var what = new byte[Wide * High]; // 1 the torso, 2 an inside
            float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * Wide / High;
            var verts = new List<Vector3>();
            var poly = new List<Vector3>(4);
            var baked = new Mesh();
            try
            {
                foreach (var rend in view.Group.GetComponentsInChildren<Renderer>())
                {
                    if (!rend.enabled || rend.shadowCastingMode == ShadowCastingMode.ShadowsOnly || rend.name == "body far") continue;
                    Mesh mesh = baked;
                    if (rend is SkinnedMeshRenderer skin) skin.BakeMesh(baked, true);
                    else if (rend.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh != null) mesh = mf.sharedMesh;
                    else continue;
                    bool body = rend == view.Rig.core || rend == view.Rig.head, torso = rend == view.Rig.core;
                    mesh.GetVertices(verts);
                    for (int i = 0; i < verts.Count; i++)
                        verts[i] = cam.transform.InverseTransformPoint(rend.transform.TransformPoint(verts[i]));
                    bool mirrored = rend.transform.localToWorldMatrix.determinant < 0;
                    var tris = mesh.triangles;
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        Vector3 a = verts[tris[t]], b = verts[tris[t + 1]], c = verts[tris[t + 2]];
                        bool faces = Vector3.Dot(a, Vector3.Cross(b, c)) < 0 != mirrored; // Unity's front winds clockwise
                        InFront(a, b, c, poly);
                        for (int k = 2; k < poly.Count; k++)
                            Fill(poly[0], poly[k - 1], poly[k], tanH, tanV, depth, what, (byte)(!body ? 0 : !faces ? 2 : torso ? 1 : 0));
                    }
                }
            }
            finally { Object.DestroyImmediate(baked); }
            float Share(byte kind) => Array.FindAll(what, w => w == kind).Length / (float)what.Length;
            return (Share(1), Share(2));
        }

        /// <summary>the part of a triangle in front of the eye, as a polygon</summary>
        static void InFront(Vector3 a, Vector3 b, Vector3 c, List<Vector3> into)
        {
            into.Clear();
            var corners = (a, b, c);
            for (int i = 0; i < 3; i++)
            {
                var (p, q) = i == 0 ? (corners.a, corners.b) : i == 1 ? (corners.b, corners.c) : (corners.c, corners.a);
                if (p.z >= Nearest0) into.Add(p);
                if (p.z >= Nearest0 != q.z >= Nearest0) into.Add(Vector3.Lerp(p, q, (Nearest0 - p.z) / (q.z - p.z)));
            }
        }

        static void Fill(Vector3 a, Vector3 b, Vector3 c, float tanH, float tanV, float[] depth, byte[] what, byte kind)
        {
            Vector3 On(Vector3 p) => new Vector3((p.x / (p.z * tanH) + 1) * Wide / 2, (p.y / (p.z * tanV) + 1) * High / 2, 1 / p.z);
            (a, b, c) = (On(a), On(b), On(c));
            float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            if (Mathf.Abs(area) < 1e-9f) return;
            Vector3 low = Vector3.Min(a, Vector3.Min(b, c)), high = Vector3.Max(a, Vector3.Max(b, c));
            int x0 = (int)Mathf.Max(0, low.x), x1 = (int)Mathf.Min(Wide - 1, high.x);
            int y0 = (int)Mathf.Max(0, low.y), y1 = (int)Mathf.Min(High - 1, high.y);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    float u = ((px - a.x) * (c.y - a.y) - (py - a.y) * (c.x - a.x)) / area;
                    float v = ((b.x - a.x) * (py - a.y) - (b.y - a.y) * (px - a.x)) / area;
                    if (u < 0 || v < 0 || u + v > 1) continue;
                    float near = a.z + u * (b.z - a.z) + v * (c.z - a.z);
                    if (near <= depth[y * Wide + x]) continue;
                    depth[y * Wide + x] = near;
                    what[y * Wide + x] = kind;
                }
        }

        /// <summary>
        /// settled into the riding: on a board the torso is in the picture looking all the way down, and no look shows its inside.
        /// A skier's eye is ahead of his chest: he finds his gloves and his skis
        /// </summary>
        void LooksDown(Riding how, RiderModel model, Discipline discipline = Discipline.Board, bool goofy = false,
            FacePiece face = FacePiece.Bare)
        {
            var (ride, rig) = Make(CameraMode.fp, discipline, goofy, model, how, face);
            rig.camera.aspect = (float)Wide / High;
            rig.speedFov = false;
            int frame = 0;
            (float torso, float inside) Look(CameraInput look, int frames)
            {
                float torso = 0, inside = 0;
                for (int i = 0; i < frames; i++)
                {
                    rig.glance = look.glance;
                    Hold(ride, how, frame++);
                    Frame(ride, rig, look);
                    if (i % 15 != 14) continue;
                    var seen = Seen(ride.View, rig.camera);
                    (torso, inside) = (Mathf.Max(torso, seen.torso), Mathf.Max(inside, seen.inside));
                }
                return (torso, inside);
            }
            string who = $"{model} {discipline}{(goofy ? " goofy" : "")} {face} {how}";
            Look(default, 90);
            var down = Look(new CameraInput { looking = true, lookDy = 1e4f }, 60);
            var left = Look(new CameraInput { looking = true, lookDx = -1e4f }, 30);
            var right = Look(new CameraInput { looking = true, lookDx = 1e4f }, 30);
            Look(default, 60);
            var behind = Look(new CameraInput { glance = true }, 60);
            TestContext.WriteLine($"{who}: the torso {down.torso:P1} of the picture looking down; its inside {down.inside:P2}, "
                + $"{left.inside:P2} and {right.inside:P2} over each shoulder, {behind.inside:P2} behind");
            if (discipline == Discipline.Board)
                Assert.Greater(down.torso, model == RiderModel.V4 ? 0.02f : 0.005f, $"{who}: his own torso, looking down");
            Assert.Less(Mathf.Max(down.inside, behind.inside, left.inside, right.inside), 0.001f, $"{who}: no inside of it");
        }

        [Test]
        public void LookingDownShowsTheTorso([ValueSource(nameof(AllRiding))] Riding how,
            [Values(RiderModel.Original, RiderModel.V4)] RiderModel model) => LooksDown(how, model);

        /// <summary>cruising, both hands hang forward of where the helmet camera's do, and still under a look ahead</summary>
        [Test]
        public void HangingHandsComeForwardForTheEyeAlone()
        {
            (float ahead, bool seen)[] Hands(CameraMode mode)
            {
                var (ride, rig) = Make(mode, Discipline.Board, false, RiderModel.V4);
                rig.camera.aspect = (float)Wide / High;
                rig.speedFov = false;
                for (int i = 0; i < 90; i++)
                {
                    Hold(ride, Riding.Straight, i);
                    Frame(ride, rig, default);
                }
                var ahead = Vector3.ProjectOnPlane(rig.camera.transform.forward, Vector3.up).normalized;
                return Array.ConvertAll(new[] { RiderRig.B.LeftHand, RiderRig.B.RightHand }, hand =>
                {
                    var at = ride.View.Rig[hand].position;
                    var on = rig.camera.WorldToViewportPoint(at);
                    return (Vector3.Dot(at - ride.View.Eye(), ahead), on.z > 0 && on.y > 0 && on.y < 1 && on.x > 0 && on.x < 1);
                });
            }
            var eye = Hands(CameraMode.fp);
            var helmet = Hands(CameraMode.helmet);
            for (int i = 0; i < 2; i++)
            {
                Assert.Greater(eye[i].ahead, helmet[i].ahead + 0.08f, $"hand {i} in front of the eye, m");
                Assert.IsFalse(eye[i].seen, $"hand {i} looking ahead");
            }
        }

        [Test]
        public void LookingDownShowsTheTorsoGoofyAndOnSkis([Values(Riding.Straight, Riding.Tuck, Riding.ToeCarve)] Riding how,
            [Values(RiderModel.Original, RiderModel.V4)] RiderModel model)
        {
            LooksDown(how, model, goofy: true);
            LooksDown(how, model, Discipline.Ski);
        }

        /// <summary>and the same with the knit over the face, which goes with the head</summary>
        [Test]
        public void TheNeckIsClosedUnderABalaclava([Values(FacePiece.Black, FacePiece.Rainbow)] FacePiece face) =>
            LooksDown(Riding.Straight, RiderModel.V4, face: face);
    }
}

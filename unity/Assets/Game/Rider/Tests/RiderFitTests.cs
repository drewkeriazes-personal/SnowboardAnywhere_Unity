using System.Collections.Generic;
using NUnit.Framework;
using SnowboardAnywhere.Sim;
using UnityEngine;
using B = SnowboardAnywhere.Game.RiderBody.RiderRig.B;
using M = SnowboardAnywhere.Game.RiderBody.RiderRig.M;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody.Tests
{
    /// <summary>
    /// The fit on the shipped rig and view (FEAT-596): baggy wider than slim, the hems lower by the fit, one-piece in the
    /// jacket, the colour stream on every rider mesh, the hem swinging with the thighs, the baggy knees clear of each
    /// other and the cuffs over the deck, and a fit change rebuilding only when it changes.
    /// </summary>
    public sealed class RiderFitTests
    {
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in made) Object.DestroyImmediate(o);
            made.Clear();
        }

        static SkinnedMeshRenderer Part(RiderRig rig, string name) => rig.body.Find(name).GetComponent<SkinnedMeshRenderer>();

        RiderRig Rig(RiderLook look)
        {
            var root = new GameObject("fit check");
            made.Add(root);
            var mats = RiderRig.DefaultMaterials();
            made.AddRange(mats);
            var rig = new RiderRig(root.transform, mats, false, Discipline.Board, look);
            foreach (var n in new[] { "body head", "body core", "body limbs" }) made.Add(Part(rig, n).sharedMesh);
            return rig;
        }

        /// <summary>the code-built body, which these numbers are of</summary>
        static readonly RiderLook Original = RiderLook.Default.WithModel(RiderModel.Original);

        static RiderLook Fit(TopFit top, BottomFit bottom, bool onePiece = false) =>
            new RiderLook(HeadPiece.Helmet, HandPiece.Gloves, top, bottom, onePiece, RiderModel.Original);

        /// <summary>the vertices of a submesh</summary>
        static List<Vector3> Sub(Mesh m, int sub)
        {
            var v = m.vertices;
            var o = new List<Vector3>();
            foreach (int i in new HashSet<int>(m.GetTriangles(sub))) o.Add(v[i]);
            return o;
        }

        [Test]
        public void BaggyWiderThanSlim()
        {
            float Width(BottomFit b)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var v in Sub(Part(Rig(Fit(TopFit.Shell, b)), "body limbs").sharedMesh, (int)M.Pants)) { lo = Mathf.Min(lo, v.x); hi = Mathf.Max(hi, v.x); }
                return hi - lo;
            }
            float baggy = Width(BottomFit.Baggy), shell = Width(BottomFit.Shell), slim = Width(BottomFit.Slim);
            Assert.Greater(baggy, shell + 0.03f);
            Assert.Greater(shell, slim + 0.01f);
        }

        [Test]
        public void HemDrops()
        {
            float Hem(TopFit t)
            {
                float lo = float.MaxValue;
                foreach (var v in Sub(Part(Rig(Fit(t, BottomFit.Shell)), "body core").sharedMesh, (int)M.Jacket)) lo = Mathf.Min(lo, v.y);
                return lo;
            }
            float shell = Hem(TopFit.Shell);
            Assert.AreEqual(0.08f, shell - Hem(TopFit.Hoodie), 1e-3f);
            Assert.AreEqual(0.25f, shell - Hem(TopFit.TallTee), 1e-3f);
            Assert.AreEqual(0, shell - Hem(TopFit.Puffy), 1e-3f);
        }

        [Test]
        public void OnePieceUsesTheJacket()
        {
            var rig = Rig(Fit(TopFit.Shell, BottomFit.Baggy, true));
            foreach (var n in new[] { "body core", "body limbs" })
            {
                // RigMesh.Build stops at the last slot used, so the core may end before the pants slot (the renderer's materials with it)
                var m = Part(rig, n).sharedMesh;
                Assert.That(m.subMeshCount <= (int)M.Pants || m.GetTriangles((int)M.Pants).Length == 0, $"{n}: no pants submesh");
            }
            var two = Rig(Original);
            Assert.AreEqual(Part(two, "body limbs").sharedMesh.vertexCount, Part(rig, "body limbs").sharedMesh.vertexCount, "the same legs");
        }

        [Test]
        public void ColourStream()
        {
            foreach (var look in new[] { Original, Fit(TopFit.Hoodie, BottomFit.Slim) })
            {
                var rig = Rig(look);
                foreach (var n in new[] { "body head", "body core", "body limbs" })
                {
                    var m = Part(rig, n).sharedMesh;
                    var c = m.colors;
                    Assert.AreEqual(m.vertexCount, c.Length, $"{look} {n}: a colour per vertex");
                    foreach (var k in c) Assert.That(k.r >= 0 && k.r <= 1 && k.g >= 0 && k.g <= 1, $"{look} {n}: {k}");
                }
                var core = Part(rig, "body core").sharedMesh;
                float hemSway = 0, collarSway = 1, low = float.MaxValue;
                var v = core.vertices; var cc = core.colors;
                var jacket = new HashSet<int>(core.GetTriangles((int)M.Jacket));
                foreach (int i in jacket) low = Mathf.Min(low, v[i].y);
                foreach (int i in jacket)
                {
                    if (v[i].y < low + 1e-3f) hemSway = Mathf.Max(hemSway, cc[i].r);
                    if (v[i].y > 1.4f) collarSway = Mathf.Min(collarSway, cc[i].r);
                }
                Assert.AreEqual(1, hemSway, 1e-3f, $"{look}: the hem sways");
                Assert.AreEqual(0, collarSway, 1e-3f, $"{look}: the collar does not");
                float minG = 1;
                foreach (var k in core.colors) minG = Mathf.Min(minG, k.g);
                Assert.Less(minG, 0.8f, $"{look}: the crotch is occluded");
            }
        }

        [Test]
        public void PieceWithoutColoursBuilds()
        {
            var m = new RigMesh();
            m.Add(0, RigMesh.Box(1, 1, 1)); // no colours, as a hand-made piece
            m.Add(1, RigMesh.Tube(new[] { new RigMesh.Ring { y = 1, rx = 0.1f, rz = 0.1f, w = new[] { (0, 1f) }, sway = 1 },
                new RigMesh.Ring { y = 0, rx = 0.1f, rz = 0.1f, w = new[] { (0, 1f) } } }));
            var mesh = m.Build("plain");
            made.Add(mesh);
            Assert.AreEqual(mesh.vertexCount, mesh.colors.Length);
            Assert.AreEqual(RigMesh.Plain, mesh.colors[0]);
        }

        RiderView View(RiderLook look)
        {
            var root = new GameObject("fit view");
            made.Add(root);
            var v = new RiderView(root.transform);
            v.SetLook(look);
            return v;
        }

        /// <summary>a rider held on the flat, squatting or not, the view eased into the pose over a second</summary>
        static Rider Hold(RiderView view, bool squat)
        {
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Squat = squat ? 1 : 0;
            for (int i = 0; i < 60; i++) view.Update(r, 1 / 60f, false, false);
            return r;
        }

        [Test]
        public void FitChangeRebuildsOnlyOnChange()
        {
            var view = View(Original);
            var rig = view.Rig;
            view.SetLook(Fit(TopFit.Shell, BottomFit.Baggy));
            Assert.AreSame(rig, view.Rig, "the same fit keeps the rig");
            view.SetLook(Fit(TopFit.Shell, BottomFit.Slim));
            Assert.AreNotSame(rig, view.Rig, "a new fit rebuilds it");
            Assert.AreEqual(BottomFit.Slim, view.Rig.Look.Bottom);
        }

        [Test]
        public void HemFollowsTheThighs()
        {
            var view = View(Fit(TopFit.TallTee, BottomFit.Baggy));
            Hold(view, true);
            var core = Part(view.Rig, "body core");
            var baked = new Mesh();
            made.Add(baked);
            core.BakeMesh(baked, true);
            var rest = core.sharedMesh.vertices;
            var posed = baked.vertices;
            var hips = core.bones[(int)B.Hips].localToWorldMatrix * core.sharedMesh.bindposes[(int)B.Hips];
            float low = float.MaxValue, moved = 0;
            var jacket = new HashSet<int>(core.sharedMesh.GetTriangles((int)M.Jacket));
            foreach (int i in jacket) low = Mathf.Min(low, rest[i].y);
            foreach (int i in jacket)
            {
                if (rest[i].y > low + 1e-3f || Mathf.Abs(rest[i].x) < 0.15f) continue; // the hem's sides, over the legs
                var onHips = hips.MultiplyPoint3x4(rest[i]);
                moved = Mathf.Max(moved, Vector3.Distance(core.transform.localToWorldMatrix.MultiplyPoint3x4(posed[i]), onHips));
            }
            Assert.Greater(moved, 0.02f, "the hem's sides went with the raised thighs, off where the pelvis alone puts them");
        }

        [TestCase(false, TestName = "baggy knees and shins clear each other standing")]
        [TestCase(true, TestName = "baggy knees and shins clear each other squatting")]
        public void BaggyKneesClearEachOther(bool squat)
        {
            var view = View(Original);
            Hold(view, squat);
            var fit = Original.Fit;
            Vector3 kl = view.Rig[B.LeftLeg].position, kr = view.Rig[B.RightLeg].position;
            Vector3 sl = (kl + view.Rig[B.LeftFoot].position) / 2, sr = (kr + view.Rig[B.RightFoot].position) / 2;
            Assert.Greater(Vector3.Distance(kl, kr), 2 * 0.074f * fit.Knee, "knees");
            Assert.Greater(Vector3.Distance(sl, sr), 2 * 0.075f * fit.Shin, "mid shins");
        }

        [TestCase(false, TestName = "baggy cuffs stay over the deck standing")]
        [TestCase(true, TestName = "baggy cuffs stay over the deck squatting")]
        public void BaggyCuffsStayOverTheDeck(bool squat)
        {
            var view = View(Original);
            Hold(view, squat);
            var limbs = Part(view.Rig, "body limbs");
            var baked = new Mesh();
            made.Add(baked);
            limbs.BakeMesh(baked, true);
            var v = baked.vertices;
            var weights = limbs.sharedMesh.boneWeights;
            var pants = new HashSet<int>(limbs.sharedMesh.GetTriangles((int)M.Pants));
            var toWorld = limbs.transform.localToWorldMatrix;
            float worst = float.MaxValue;
            foreach (int i in pants)
            {
                var bone = limbs.bones[weights[i].boneIndex0];
                if (bone.name.Contains("cloth")) bone = bone.parent; // a cuff's cloth bone hangs from the shin
                if (bone != view.Rig[B.LeftLeg] && bone != view.Rig[B.RightLeg] && bone != view.Rig[B.LeftFoot] && bone != view.Rig[B.RightFoot]) continue;
                var b = view.Rig.board.InverseTransformPoint(toWorld.MultiplyPoint3x4(v[i]));
                if (Mathf.Abs(b.x) > 0.15f || Mathf.Abs(b.z) > 0.75f) continue;
                worst = Mathf.Min(worst, b.y - 0.022f);
            }
            Assert.Greater(worst, 0.01f, "the lowest cuff vertex over the deck top");
        }
    }
}

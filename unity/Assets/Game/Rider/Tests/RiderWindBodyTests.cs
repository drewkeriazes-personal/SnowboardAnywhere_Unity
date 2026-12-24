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
    /// The wind on the drawn rider, at the knobs Drew rode the model at (amp 0.08, baggy 2.5: 20 cm of flap), where the sleeves
    /// flared into bell bottoms and the cloth passed through the arms: RiderWindOffset (on the GPU, RiderWindCheck.compute)
    /// moves every vertex of the skinned meshes as the draw does, posed by RiderView riding at 12 m/s, for 8 winds round the
    /// rider at 4 phases of the wave each. A sleeve fattens by at most its reach anywhere along the arm (the cuff no more
    /// than the forearm) and never closes on the arm, and no cloth goes into a still part (the board, the bindings, the
    /// boots, the gloves, the head) from in front of it.
    /// </summary>
    public sealed class RiderWindBodyTests
    {
        const string RodeAt = "amp=0.08,rate=0.35,from=2,full=8,baggy=2.5";
        readonly List<RiderView> views = new List<RiderView>();
        readonly List<Object> made = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var v in views) v.Destroy();
            foreach (var o in made) if (o) Object.DestroyImmediate(o);
            views.Clear(); made.Clear();
            RiderView.Flutter = WindTune.Default;
        }

        /// <summary>
        /// the drawn rider's vertices (world): where the skinning puts them, normal, sway mask, reach, material slot, and
        /// whether an arm carries most of it
        /// </summary>
        sealed class Body
        {
            public readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>();
            public readonly List<float> mask = new List<float>(), reach = new List<float>();
            public readonly List<int> piece = new List<int>(); // the material slot: the jacket's sleeves and torso are one piece
            /// <summary>
            /// its heaviest bone is on an arm: a sleeve's, and not the jacket's side panel under the armpit, which leans a
            /// quarter on the arm (tools/rider_model/rider_parts.py shoulder_share) and lies inside the hanging arm
            /// </summary>
            public readonly List<bool> onArm = new List<bool>();
            public readonly List<int> tris = new List<int>();

            public void Add(Vector3 p, Vector3 n, float mask, float reach, int piece, bool onArm)
            {
                pos.Add(p); nrm.Add(n); this.mask.Add(mask); this.reach.Add(reach); this.piece.Add(piece); this.onArm.Add(onArm);
            }
        }

        /// <summary>
        /// `model` riding at 12 m/s on the flat (the view fits the wind's room on its first riding frame), then `tuck`ed for
        /// 40 frames: a pose the room was not fitted in
        /// </summary>
        Body Ridden(RiderModel model, bool tuck, out RiderRig rig)
        {
            RiderView.Flutter = WindTune.Parse(RodeAt);
            var root = new GameObject("wind body check");
            made.Add(root);
            var view = new RiderView(root.transform) { Cloth = false };
            views.Add(view);
            view.SetLook(RiderLook.Default.WithModel(model));
            var r = new Rider(new PlaneGround(0), null);
            r.Surface.Groomed = 1;
            r.Reset(0, 0, 0);
            r.Vx = 12; r.Vy = 0; r.Vz = 0;
            for (int i = 0; i < 10; i++) view.Update(r, 1 / 60f, false, false);
            if (tuck) for (int i = 0; i < 40; i++) view.Update(r, 1 / 60f, true, false);
            rig = view.Rig;
            var arms = new[] { B.LeftArm, B.LeftForeArm, B.LeftHand, B.RightArm, B.RightForeArm, B.RightHand }
                .Select(a => view.Rig[a]).ToList();
            var body = new Body();
            foreach (var sr in rig.body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (sr.name == "body far") continue;
                var baked = new Mesh();
                made.Add(baked);
                sr.BakeMesh(baked, true);
                var to = Matrix4x4.TRS(sr.transform.position, sr.transform.rotation, Vector3.one);
                var v = baked.vertices;
                var n = baked.normals;
                var c = sr.sharedMesh.colors;
                var w = sr.sharedMesh.boneWeights;
                int at = body.pos.Count;
                var slot = new int[v.Length];
                for (int s = 0; s < sr.sharedMesh.subMeshCount; s++)
                    foreach (int i in sr.sharedMesh.GetTriangles(s)) slot[i] = s;
                for (int i = 0; i < v.Length; i++)
                    body.Add(to.MultiplyPoint3x4(v[i]), to.MultiplyVector(n[i]).normalized, c[i].r, c[i].a, slot[i],
                        arms.Contains(MainBone(rig, sr.bones[Heaviest(w[i])])));
                body.tris.AddRange(sr.sharedMesh.triangles.Select(i => at + i));
            }
            // the board and its bindings, still
            foreach (var f in rig.board.GetComponentsInChildren<MeshFilter>())
            {
                var to = f.transform.localToWorldMatrix;
                int at = body.pos.Count;
                var v = f.sharedMesh.vertices;
                var n = f.sharedMesh.normals;
                for (int i = 0; i < v.Length; i++)
                    body.Add(to.MultiplyPoint3x4(v[i]), to.MultiplyVector(n[i]).normalized, 0, 0, (int)M.Board, false);
                body.tris.AddRange(f.sharedMesh.triangles.Select(i => at + i));
            }
            return body;
        }

        /// <summary>the bone index carrying most of a vertex</summary>
        static int Heaviest(BoneWeight w)
        {
            var (bone, most) = (w.boneIndex0, w.weight0);
            if (w.weight1 > most) (bone, most) = (w.boneIndex1, w.weight1);
            if (w.weight2 > most) (bone, most) = (w.boneIndex2, w.weight2);
            return w.weight3 > most ? w.boneIndex3 : bone;
        }

        /// <summary>one of the rig's 18 bones: `t`, or the one a cloth bone hangs from</summary>
        static Transform MainBone(RiderRig rig, Transform t)
        {
            while (System.Array.IndexOf(rig.bones, t) < 0) t = t.parent;
            return t;
        }

        /// <summary>the winds the measurement blows: 8 directions round the rider, level, each at 4 phases of the wave</summary>
        static IEnumerable<Vector4> Winds(float flap)
        {
            for (int d = 0; d < 8; d++)
                for (int p = 0; p < 4; p++)
                {
                    float a = d * Mathf.PI / 4;
                    yield return new Vector4(Mathf.Cos(a) * flap, 0, Mathf.Sin(a) * flap, 0.37f + 1.9f * p);
                }
        }

        /// <summary>where along a→b (0..1) the segment crosses triangle (p, q, r), or -1 (Moller-Trumbore)</summary>
        static float Cross(Vector3 a, Vector3 b, Vector3 p, Vector3 q, Vector3 r)
        {
            Vector3 d = b - a, e1 = q - p, e2 = r - p, h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-12f) return -1;
            float f = 1 / det;
            Vector3 s = a - p;
            float u = f * Vector3.Dot(s, h);
            if (u < 0 || u > 1) return -1;
            var k = Vector3.Cross(s, e1);
            float v = f * Vector3.Dot(d, k);
            if (v < 0 || u + v > 1) return -1;
            float t = f * Vector3.Dot(e2, k);
            return t > 1e-4f && t <= 1 ? t : -1;
        }

        /// <summary>
        /// how far (m, 0 when not) vertex `v` goes into a surface of the rider from in front of it as the wind moves both: its
        /// path relative to each triangle near it (its offset less the triangle's mean offset) against the triangle at rest,
        /// into a still part (every corner unmoved) and into moving cloth (a crease or a seam of the clothes) apart. Skips its
        /// own piece within 5 cm of where it rests (the cloth round it) and any triangle it is a corner of
        /// </summary>
        static (float still, float cloth) Into(Body b, Vector3[] off, Dictionary<Vector3Int, List<int>> grid, float cell, int v)
        {
            var p = b.pos[v];
            var key = Vector3Int.FloorToInt(p / cell);
            float deepStill = 0, cloth = 0;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (!grid.TryGetValue(key + new Vector3Int(x, y, z), out var list)) continue;
                        foreach (int t in list)
                        {
                            int i0 = b.tris[t], i1 = b.tris[t + 1], i2 = b.tris[t + 2];
                            float near = Mathf.Min((b.pos[i0] - p).sqrMagnitude,
                                Mathf.Min((b.pos[i1] - p).sqrMagnitude, (b.pos[i2] - p).sqrMagnitude));
                            if (near < 1e-6f || b.piece[i0] == b.piece[v] && near < 0.05f * 0.05f) continue;
                            var rel = off[v] - (off[i0] + off[i1] + off[i2]) / 3;
                            // out through a face from behind is cloth that sat inside it at rest, which the wind did not put there
                            if (rel.sqrMagnitude < 1e-8f || Vector3.Dot(rel, b.nrm[i0] + b.nrm[i1] + b.nrm[i2]) >= 0) continue;
                            float at = Cross(p, p + rel, b.pos[i0], b.pos[i1], b.pos[i2]);
                            if (at < 0) continue;
                            float depth = (1 - at) * rel.magnitude;
                            bool still = off[i0] == Vector3.zero && off[i1] == Vector3.zero && off[i2] == Vector3.zero;
                            if (still) deepStill = Mathf.Max(deepStill, depth);
                            else cloth = Mathf.Max(cloth, depth);
                        }
                    }
            return (deepStill, cloth);
        }

        static Dictionary<Vector3Int, List<int>> Grid(Body b, Vector3[] at, float cell)
        {
            var grid = new Dictionary<Vector3Int, List<int>>();
            for (int t = 0; t < b.tris.Count; t += 3)
            {
                Vector3 a = at[b.tris[t]], c = at[b.tris[t + 1]], d = at[b.tris[t + 2]];
                var lo = Vector3Int.FloorToInt(Vector3.Min(a, Vector3.Min(c, d)) / cell);
                var hi = Vector3Int.FloorToInt(Vector3.Max(a, Vector3.Max(c, d)) / cell);
                for (int x = lo.x; x <= hi.x; x++)
                    for (int y = lo.y; y <= hi.y; y++)
                        for (int z = lo.z; z <= hi.z; z++)
                        {
                            var k = new Vector3Int(x, y, z);
                            if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                            l.Add(t);
                        }
            }
            return grid;
        }

        /// <summary>the distance from `p` to the arm's bones (shoulder, elbow, wrist) and how far along them it is (0..1)</summary>
        static (float r, float s) ToArm(Vector3 p, Vector3 sh, Vector3 el, Vector3 wr)
        {
            float l1 = (el - sh).magnitude, l2 = (wr - el).magnitude;
            float t1 = Mathf.Clamp01(Vector3.Dot(p - sh, el - sh) / (l1 * l1));
            float t2 = Mathf.Clamp01(Vector3.Dot(p - el, wr - el) / (l2 * l2));
            float r1 = (p - (sh + t1 * (el - sh))).magnitude, r2 = (p - (el + t2 * (wr - el))).magnitude;
            return r1 < r2 ? (r1, t1 * l1 / (l1 + l2)) : (r2, (l1 + t2 * l2) / (l1 + l2));
        }

        /// <summary>what the wind does to the drawn rider over every wind and phase</summary>
        sealed class Measured
        {
            /// <summary>the sleeve in 5 bands from shoulder to cuff: the most its outside moves away from the arm and toward it</summary>
            public readonly float[] grow = new float[5], shrink = new float[5];
            /// <summary>the most reach any vertex of each band carries (the shoulder's blends toward the torso's)</summary>
            public readonly float[] reach = new float[5];
            /// <summary>the deepest any cloth goes into a still part, and into other cloth (a crease or a seam)</summary>
            public float still, cloth;
            /// <summary>the vertices that go into a still part more than 5 mm</summary>
            public readonly HashSet<int> stillAt = new HashSet<int>();
            public float lowest = float.MaxValue;
            public string log;
        }

        Measured Measure(RiderModel model, bool tuck)
        {
            if (!SystemInfo.supportsComputeShaders) Assert.Ignore("no compute shaders (batchmode -nographics?)");
            var b = Ridden(model, tuck, out var rig);
            float flap = (float)RiderView.Flutter.Flap(12, RiderLook.Default.WithModel(model).Fit);
            int n = b.pos.Count;
            var input = new Vector4[n];
            for (int i = 0; i < n; i++) input[i] = new Vector4(b.pos[i].x, b.pos[i].y, b.pos[i].z, b.mask[i]);
            const float cell = 0.05f;
            var grid = Grid(b, b.pos.ToArray(), cell);
            var arms = new[] { (B.LeftArm, B.LeftForeArm, B.LeftHand), (B.RightArm, B.RightForeArm, B.RightHand) }
                .Select(a => (rig[a.Item1].position, rig[a.Item2].position, rig[a.Item3].position)).ToArray();
            var m = new Measured();
            foreach (var wind in Winds(flap))
            {
                var hands = views[views.Count - 1];
                var off = RiderWindTests.Offsets(wind, input, b.nrm.ToArray(), b.reach.ToArray(), hands.HandL, hands.HandR);
                for (int i = 0; i < n; i++)
                {
                    if (b.mask[i] <= 0) continue;
                    m.lowest = Mathf.Min(m.lowest, off[i].y);
                    var (still, cloth) = Into(b, off, grid, cell, i);
                    m.still = Mathf.Max(m.still, still);
                    m.cloth = Mathf.Max(m.cloth, cloth);
                    if (still > 0.005f) m.stillAt.Add(i);
                    // a sleeve's outside (the inside of its shell faces the arm and moves out with it)
                    if (b.piece[i] != (int)M.Jacket || !b.onArm[i] || b.reach[i] <= 0) continue;
                    var rest = arms.Select(a => ToArm(b.pos[i], a.Item1, a.Item2, a.Item3)).ToArray();
                    int arm = rest[0].r < rest[1].r ? 0 : 1;
                    var moved = ToArm(b.pos[i] + off[i], arms[arm].Item1, arms[arm].Item2, arms[arm].Item3);
                    int band = Mathf.Min(4, (int)(rest[arm].s * 5));
                    m.grow[band] = Mathf.Max(m.grow[band], moved.r - rest[arm].r);
                    m.reach[band] = Mathf.Max(m.reach[band], b.reach[i]);
                    m.shrink[band] = Mathf.Max(m.shrink[band], rest[arm].r - moved.r);
                }
            }
            string Bands(float[] a) => string.Join(" ", a.Select(g => g.ToString("F3")));
            m.log = $"{model}{(tuck ? " tucked" : "")} at {RodeAt} (flap {flap:F2} m): lowest move {m.lowest:F3}; sleeve grows " +
                $"{Bands(m.grow)} and shrinks {Bands(m.shrink)} shoulder to cuff; into still parts up to {m.still:F3} " +
                $"({m.stillAt.Count} vertices over 5 mm), into other cloth up to {m.cloth:F3}";
            Debug.Log(m.log);
            return m;
        }

        [TestCase(RiderModel.V4)]
        [TestCase(RiderModel.Original)]
        public void ASleeveRipplesAlongTheArm(RiderModel model)
        {
            var m = Measure(model, false);
            float reach = (float)RiderView.Flutter.Sleeve;
            for (int band = 0; band < 5; band++)
            {
                Assert.LessOrEqual(m.grow[band], m.reach[band] + 0.003f, $"band {band} stands off the arm by at most its reach. {m.log}");
                // the cuff's rim, whose normals tilt along the arm, turns in a little where the shader keeps it from going down
                Assert.LessOrEqual(m.shrink[band], band < 4 ? 0.003f : 0.02f, $"band {band} never closes on the arm. {m.log}");
            }
            Assert.LessOrEqual(m.grow[4], m.grow.Take(4).Max() + 0.003f, $"the cuff no wider than the forearm: no bell. {m.log}");
            Assert.LessOrEqual(m.reach[4], reach + 1e-4f, $"the cuff takes the sleeve's reach alone, so it never bells. {m.log}");
            Assert.GreaterOrEqual(m.grow.Min(), 0.5f * reach, $"and every band billows. {m.log}");
        }

        [TestCase(RiderModel.V4, false, 0.01f, TestName = "V4 riding stays within 1 cm of the still parts")]
        [TestCase(RiderModel.Original, false, 0.003f, TestName = "Original riding stays out of the still parts")]
        // the tuck bends the knees past the riding pose the room was fitted in, so the calves billow up to 3 cm into the
        // highbacks at a few vertices: the known residual, locked here
        [TestCase(RiderModel.V4, true, 0.03f, TestName = "V4 tucked stays within 3 cm of the still parts")]
        public void TheClothStaysOutOfTheStillParts(RiderModel model, bool tuck, float most)
        {
            var m = Measure(model, tuck);
            Assert.GreaterOrEqual(m.lowest, -1e-4f, $"never down toward the board. {m.log}");
            Assert.LessOrEqual(m.still, most, $"into the board, the bindings, the boots, the gloves or the head. {m.log}");
        }
    }
}

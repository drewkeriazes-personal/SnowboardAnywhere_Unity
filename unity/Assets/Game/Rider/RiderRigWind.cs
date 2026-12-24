using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// How far each vertex's cloth may billow in the wind (RiderWind.hlsl), baked into the colour stream's A once the rig
    /// is built: the part's reach from <see cref="WindTune"/> (sleeve, torso or legs by the vertex's skin weights), at most
    /// half the room in front of it, signed by which way it faces. The shader moves cloth out along its normal, so a vertex
    /// can only hit what lies in front of it: a sleeve's inside the torso, a glove the hip, a pants cuff the boot, a leg the
    /// other leg. Both sides of such a gap may billow toward each other, so each takes half of it. Measured in the bind
    /// pose, where the arms hang at the sides and the legs stand together, the closest the parts come while riding
    /// (RiderWindBodyTests checks the riding pose).
    /// </summary>
    public sealed partial class RiderRig
    {
        /// <summary>the cell of the triangle grid the room is measured in (m): more than any reach's ray</summary>
        const float RoomCell = 0.1f;

        /// <summary>each part's reach on every skinned body, as the rig is built (in the bind pose)</summary>
        void Billow()
        {
            var skin = SkinBones();
            var joint = Array.ConvertAll(bones, b => body.InverseTransformPoint(b.position));
            foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true)) Reach(r.sharedMesh, skin, joint);
        }

        /// <summary>
        /// the reach cut to the room in the bind pose, where the arms hang at the sides and the legs stand together, and in the
        /// pose drawn now, where bent knees press the calves to the highbacks and the hands come to the hips. RiderView calls
        /// it once, at the end of a new rig's first riding frame (after the corrective shape keys), for a view the wind moves
        /// (about 0.15 s on the model in the Editor, so never per frame)
        /// </summary>
        public void FitBillow()
        {
            Room(false);
            Room(true);
        }

        /// <summary>
        /// each swaying vertex's reach cut to half the room in front of it, in the bind pose or (`posed`) the pose drawn now:
        /// the nearest face of the near body's pieces and the board's along the way it billows, out to twice its reach; the
        /// far body against itself. A face turned away counts only on another piece (cloth that already sits inside a
        /// highback or a strap at rest stays inside it): on its own piece it is the far side of its own shell, which moves
        /// with it
        /// </summary>
        void Room(bool posed)
        {
            var near = new List<(Mesh m, Vector3[] pos, Vector3[] nrm)>();
            foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var at = (r.sharedMesh, r.sharedMesh.vertices, r.sharedMesh.normals);
                if (posed)
                {
                    var baked = new Mesh();
                    r.BakeMesh(baked);
                    at = (r.sharedMesh, baked.vertices, baked.normals);
                    Gone(baked);
                    HoldSlides(r, at.Item2, at.Item3);
                }
                if (r.name == "body far") Room(new List<(Mesh, Vector3[], Vector3[])> { at }, null);
                else near.Add(at);
            }
            Room(near, board);
        }

        /// <summary>how far toward the limb (of its whole move) a vertex may slide before it is held still</summary>
        const float SlideIn = 0.3f;

        /// <summary>
        /// the reach of cloth that would close on its limb, in the pose drawn now: a crease can turn toward the arm as the arm
        /// comes up, and the shader never moves cloth down, so one under the arm slides out level. The more a vertex's way out
        /// is toward the limb, the less it moves
        /// </summary>
        void HoldSlides(SkinnedMeshRenderer r, Vector3[] pos, Vector3[] nrm)
        {
            var m = r.sharedMesh;
            var col = m.colors;
            var w = m.boneWeights;
            if (col.Length != w.Length) return;
            var joint = Array.ConvertAll(bones, b => body.InverseTransformPoint(b.position));
            var mainOf = Array.ConvertAll(r.bones, b =>
            {
                int main;
                while ((main = Array.IndexOf(bones, b)) < 0) b = b.parent;
                return main;
            });
            for (int i = 0; i < col.Length; i++)
            {
                var d = col[i].a < 0 ? -nrm[i] : nrm[i];
                if (col[i].r <= 0) continue;
                d.y = Mathf.Max(d.y, 0);
                float toward = -Vector3.Dot(d, (pos[i] - OnBones(pos[i], joint, mainOf[Heaviest(w[i])])).normalized);
                if (toward > 0) col[i].a *= Mathf.Clamp01(1 - toward / SlideIn);
            }
            m.colors = col;
        }

        /// <summary>
        /// <see cref="Room(bool)"/> over `cloth` (each mesh with its vertices and normals in the body's frame) and the meshes
        /// under `rigid`
        /// </summary>
        void Room(List<(Mesh m, Vector3[] pos, Vector3[] nrm)> cloth, Transform rigid)
        {
            var tri = new List<(Vector3 a, Vector3 b, Vector3 c, Vector3 n, int slot)>();
            var slots = new List<int[]>();
            foreach (var (m, v, n) in cloth)
            {
                var slot = new int[v.Length];
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var idx = m.GetTriangles(s);
                    for (int i = 0; i < idx.Length; i += 3)
                    {
                        tri.Add((v[idx[i]], v[idx[i + 1]], v[idx[i + 2]], n[idx[i]] + n[idx[i + 1]] + n[idx[i + 2]], s));
                        slot[idx[i]] = slot[idx[i + 1]] = slot[idx[i + 2]] = s;
                    }
                }
                slots.Add(slot);
            }
            if (rigid != null)
                foreach (var f in rigid.GetComponentsInChildren<MeshFilter>(true))
                {
                    var to = body.worldToLocalMatrix * f.transform.localToWorldMatrix;
                    var v = Array.ConvertAll(f.sharedMesh.vertices, p => to.MultiplyPoint3x4(p));
                    var n = Array.ConvertAll(f.sharedMesh.normals, p => to.MultiplyVector(p));
                    var idx = f.sharedMesh.triangles;
                    for (int i = 0; i < idx.Length; i += 3)
                        tri.Add((v[idx[i]], v[idx[i + 1]], v[idx[i + 2]], n[idx[i]] + n[idx[i + 1]] + n[idx[i + 2]], -1));
                }
            var grid = new Dictionary<Vector3Int, List<int>>();
            for (int t = 0; t < tri.Count; t++)
            {
                var (a, b, c, _, _) = tri[t];
                var lo = Vector3Int.FloorToInt(Vector3.Min(a, Vector3.Min(b, c)) / RoomCell);
                var hi = Vector3Int.FloorToInt(Vector3.Max(a, Vector3.Max(b, c)) / RoomCell);
                for (int x = lo.x; x <= hi.x; x++)
                    for (int y = lo.y; y <= hi.y; y++)
                        for (int z = lo.z; z <= hi.z; z++)
                        {
                            var k = new Vector3Int(x, y, z);
                            if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                            l.Add(t);
                        }
            }
            for (int k = 0; k < cloth.Count; k++)
            {
                var (m, pos, nrm) = cloth[k];
                var col = m.colors;
                if (col.Length == 0) continue;
                var seen = new HashSet<int>();
                for (int i = 0; i < col.Length; i++)
                {
                    float reach = Mathf.Abs(col[i].a);
                    if (col[i].r <= 0 || reach <= 0) continue;
                    var d = col[i].a < 0 ? -nrm[i] : nrm[i];
                    d.y = Mathf.Max(d.y, 0); // as the shader moves it: a face turned down slides out level, into a boot's strap
                    float room = 2 * reach;
                    Vector3 from = pos[i], to = pos[i] + room * d;
                    var lo = Vector3Int.FloorToInt(Vector3.Min(from, to) / RoomCell);
                    var hi = Vector3Int.FloorToInt(Vector3.Max(from, to) / RoomCell);
                    seen.Clear();
                    for (int x = lo.x; x <= hi.x; x++)
                        for (int y = lo.y; y <= hi.y; y++)
                            for (int z = lo.z; z <= hi.z; z++)
                            {
                                if (!grid.TryGetValue(new Vector3Int(x, y, z), out var l)) continue;
                                foreach (int t in l)
                                {
                                    if (!seen.Add(t) || Vector3.Dot(d, tri[t].n) >= 0 && tri[t].slot == slots[k][i]) continue;
                                    float at = Hit(from, d, tri[t].a, tri[t].b, tri[t].c);
                                    if (at > 1e-4f && at < room) room = at;
                                }
                            }
                    col[i].a = Mathf.Sign(col[i].a) * Mathf.Min(reach, room / 2);
                }
                m.colors = col;
            }
        }

        /// <summary>
        /// A on one mesh: <see cref="WindTune.Sleeve"/>, <see cref="WindTune.Legs"/> or <see cref="WindTune.Torso"/> by the
        /// share of the vertex's weight on the arms, the legs or the trunk (a cloth bone counts as the bone it hangs from),
        /// so the reach changes as smoothly as the skinning where a sleeve meets the shoulder or the hem the thighs. The armpit's
        /// and the shoulder's cloth, held by an arm and the trunk at once, stays put, all of it where each has half: out from
        /// the chest is into the arm once the arm comes forward. Negative
        /// on a face turned toward the bones (the inside of a modelled garment's shell), which the shader moves against its
        /// normal: out with the face over it, never into the body
        /// </summary>
        void Reach(Mesh mesh, Transform[] skin, Vector3[] joint)
        {
            var t = RiderView.Flutter;
            var reach = new float[skin.Length];
            var mainOf = new int[skin.Length];
            var arm = new float[skin.Length];
            for (int i = 0; i < skin.Length; i++)
            {
                var b = skin[i];
                int main;
                while ((main = Array.IndexOf(bones, b)) < 0) b = b.parent;
                mainOf[i] = main;
                reach[i] = (float)((B)main switch
                {
                    B.LeftArm or B.LeftForeArm or B.LeftHand or B.RightArm or B.RightForeArm or B.RightHand => t.Sleeve,
                    B.LeftUpLeg or B.LeftLeg or B.LeftFoot or B.RightUpLeg or B.RightLeg or B.RightFoot => t.Legs,
                    _ => t.Torso,
                });
                arm[i] = (B)main >= B.LeftArm && (B)main <= B.RightHand ? 1 : 0;
            }
            var col = mesh.colors;
            var w = mesh.boneWeights;
            if (col.Length != w.Length) return;
            var pos = mesh.vertices;
            var nrm = mesh.normals;
            for (int i = 0; i < col.Length; i++)
            {
                float r = w[i].weight0 * reach[w[i].boneIndex0] + w[i].weight1 * reach[w[i].boneIndex1]
                    + w[i].weight2 * reach[w[i].boneIndex2] + w[i].weight3 * reach[w[i].boneIndex3];
                float held = w[i].weight0 * arm[w[i].boneIndex0] + w[i].weight1 * arm[w[i].boneIndex1]
                    + w[i].weight2 * arm[w[i].boneIndex2] + w[i].weight3 * arm[w[i].boneIndex3];
                r *= (2 * held - 1) * (2 * held - 1);
                col[i].a = Vector3.Dot(nrm[i], pos[i] - OnBones(pos[i], joint, mainOf[Heaviest(w[i])])) < 0 ? -r : r;
            }
            mesh.colors = col;
        }

        /// <summary>the bone that carries most of a vertex</summary>
        static int Heaviest(BoneWeight w)
        {
            int best = w.boneIndex0;
            float most = w.weight0;
            if (w.weight1 > most) { best = w.boneIndex1; most = w.weight1; }
            if (w.weight2 > most) { best = w.boneIndex2; most = w.weight2; }
            return w.weight3 > most ? w.boneIndex3 : best;
        }

        /// <summary>
        /// the nearest point to `p` on the bone segments that meet at `bone` (to its parent and from its children), all in the
        /// body's frame: the vertex's own limb, so the inside of a baggy leg is never read against the other leg
        /// </summary>
        static Vector3 OnBones(Vector3 p, Vector3[] joint, int bone)
        {
            var best = joint[bone];
            for (int i = 0; i < joint.Length; i++)
            {
                if (!(Parent[i] is B up) || (i != bone && (int)up != bone)) continue;
                Vector3 a = joint[(int)up], d = joint[i] - a;
                var q = a + Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-8f)) * d;
                if ((p - q).sqrMagnitude < (p - best).sqrMagnitude) best = q;
            }
            return best;
        }

        /// <summary>how far along the unit ray from `o` toward `d` it meets triangle (a, b, c), or -1 (Moller-Trumbore)</summary>
        static float Hit(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 e1 = b - a, e2 = c - a, h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-12f) return -1;
            float f = 1 / det;
            Vector3 s = o - a;
            float u = f * Vector3.Dot(s, h);
            if (u < 0 || u > 1) return -1;
            var q = Vector3.Cross(s, e1);
            float v = f * Vector3.Dot(d, q);
            if (v < 0 || u + v > 1) return -1;
            return f * Vector3.Dot(e2, q);
        }
    }
}

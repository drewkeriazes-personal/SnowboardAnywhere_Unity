using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The rig's body from the Blender model (<see cref="RiderModel"/>, tools/rider_model/README.md) instead of the
    /// code-built tubes: each garment mesh moved into the body's frame and bound by bone name to the rig's own 18 bones
    /// (the FBX's bone axes are Blender's, so only their names are used), then split by each triangle's main bone into the
    /// same head, torso and limbs renderers the code-built rider has, so first person hides what it hides today. It uses what
    /// the file carries: the texture set's UV0, the variants (RiderModels), the cloth chains (vertex colour B the region,
    /// UV1 u the chain's share and v the place along it), the corrective shape keys, Rider_LOD1 for far riders and the Binding.
    /// </summary>
    public sealed partial class RiderRig
    {
        /// <summary>a cloth region in the model's vertex colour B (times 8)</summary>
        enum Region { None, HemFront, HemBack, HemLeft, HemRight, CuffLeft, CuffRight, Hood }

        /// <summary>which renderer a triangle goes to, by the bones that carry it</summary>
        enum Part { Head, Core, Limbs }

        /// <summary>
        /// the riders drawn from this far take Rider_LOD1: under this share of the screen's height (about 17 m at 60 degrees,
        /// taste call)
        /// </summary>
        const float FarAt = 0.1f;

        /// <summary>a model mesh in the body's frame (Unity), its weights on the 18 bones (the cloth bones added later)</summary>
        sealed class Source
        {
            public Vector3[] pos, nrm;
            public Color[] col;
            public Vector2[] uv, cloth;
            public Vector4[] tan;
            public BoneWeight[] w;
            public (int slot, int[] tris)[] subs;
            public (string name, Vector3[] d, Vector3[] n)[] shapes;
        }

        /// <summary>the model this rig was built from (null: the code-built body)</summary>
        readonly GameObject model;
        /// <summary>each cloth region's chain: the bone of segment 0 and 1 (null where the model carries none)</summary>
        readonly int[][] regionChain = new int[8][];
        /// <summary>each corrective key on a renderer, as (renderer, its blend shape index, the index into CorrectiveKeys)</summary>
        readonly List<(SkinnedMeshRenderer r, int shape, int key)> correctives = new List<(SkinnedMeshRenderer, int, int)>();
        /// <summary>each hand (left, right) from its loose fist (0) to open round a board's edge (1)</summary>
        public readonly float[] HandOpen = new float[2];
        /// <summary>each key's value this frame, worked out once for all the renderers that carry it</summary>
        readonly float[] correctiveValues = new float[CorrectiveKeys.Length];

        /// <summary>the rig's body from the model: the head and torso renderers (the same one far-only)</summary>
        (SkinnedMeshRenderer head, SkinnedMeshRenderer core) ModelBody(bool farOnly)
        {
            var root = model.transform;
            var all = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            SkinnedMeshRenderer Named(string n) => Array.Find(all, r => r.name == n);
            var lod = Named("Rider_LOD1");
            var near = all.Where(r => r != lod && !NotWorn(r.name)).ToList();
            void Swap(string piece, string variant)
            {
                var v = Named(variant);
                if (v == null) return;
                near.RemoveAll(r => r.name == piece);
                near.Add(v);
            }
            if (Look.Head == HeadPiece.Beanie) Swap("Rider_Helmet", RiderModels.Beanie);
            if (Look.Hands == HandPiece.Mitts) Swap("Rider_Gloves", RiderModels.Mitts);
            if (Look.Face != FacePiece.Bare)
                Swap("Rider_Skin", Look.Face == FacePiece.Rainbow ? RiderModels.Rainbow : RiderModels.Balaclava);
            var parts = near.Select(r => Import(root, r)).ToList();
            var far = lod != null ? Import(root, lod) : null;
            BuildChains(farOnly && far != null ? new List<Source> { far } : parts);
            if (farOnly)
            {
                var one = Skin("body far", Assemble(far != null ? new List<Source> { far } : parts, null));
                return (one, one);
            }
            var head = Skin("body head", Assemble(parts, Part.Head));
            var core = Skin("body core", Assemble(parts, Part.Core));
            var limbs = Skin("body limbs", Assemble(parts, Part.Limbs));
            if (far != null)
            {
                var lods = body.gameObject.AddComponent<LODGroup>();
                var farBody = Skin("body far", Assemble(new List<Source> { far }, null));
                lods.SetLODs(new[] { new LOD(FarAt, new Renderer[] { head, core, limbs }), new LOD(0, new Renderer[] { farBody }) });
                lods.RecalculateBounds();
            }
            return (head, core);
        }

        /// <summary>a variant piece (worn only in place of the default one) or the hidden reference body: never drawn as is</summary>
        static bool NotWorn(string name) => name is RiderModels.Beanie or RiderModels.Mitts
            or RiderModels.Balaclava or RiderModels.Rainbow or "Body";

        /// <summary>one model mesh into the body's frame through its bind matrix, its bones and slots by name</summary>
        Source Import(Transform root, SkinnedMeshRenderer r)
        {
            var mesh = r.sharedMesh;
            var bones = new int[r.bones.Length];
            for (int i = 0; i < bones.Length; i++)
                bones[i] = Enum.TryParse(r.bones[i].name, out B b) && Enum.IsDefined(typeof(B), b)
                    ? (int)b : throw new InvalidDataException($"{model.name}/{r.name}: bone {r.bones[i].name} is not one of RiderRig's");
            var m = root.worldToLocalMatrix * r.bones[0].localToWorldMatrix * mesh.bindposes[0];
            var s = new Source
            {
                pos = Array.ConvertAll(mesh.vertices, v => m.MultiplyPoint3x4(v)),
                nrm = Array.ConvertAll(mesh.normals, n => m.MultiplyVector(n).normalized),
                col = mesh.colors.Length == mesh.vertexCount ? mesh.colors : Enumerable.Repeat(RigMesh.Plain, mesh.vertexCount).ToArray(),
                uv = mesh.uv,
                tan = Array.ConvertAll(mesh.tangents, t => Turned(m, t)),
                cloth = mesh.uv2.Length == mesh.vertexCount ? mesh.uv2 : new Vector2[mesh.vertexCount],
                w = Array.ConvertAll(mesh.boneWeights, w => new BoneWeight
                {
                    boneIndex0 = bones[w.boneIndex0], weight0 = w.weight0, boneIndex1 = bones[w.boneIndex1], weight1 = w.weight1,
                    boneIndex2 = bones[w.boneIndex2], weight2 = w.weight2, boneIndex3 = bones[w.boneIndex3], weight3 = w.weight3,
                }),
            };
            if (r.name == "Rider_Jacket") JacketSway(s, mesh.triangles);
            var mats = r.sharedMaterials;
            s.subs = new (int, int[])[mesh.subMeshCount];
            for (int i = 0; i < s.subs.Length; i++) s.subs[i] = (Slot(mats[i].name, $"{model.name}/{r.name}"), mesh.GetTriangles(i));
            s.shapes = new (string, Vector3[], Vector3[])[mesh.blendShapeCount];
            for (int k = 0; k < s.shapes.Length; k++)
            {
                Vector3[] d = new Vector3[mesh.vertexCount], n = new Vector3[mesh.vertexCount];
                mesh.GetBlendShapeFrameVertices(k, mesh.GetBlendShapeFrameCount(k) - 1, d, n, null);
                for (int i = 0; i < d.Length; i++) { d[i] = m.MultiplyVector(d[i]); n[i] = m.MultiplyVector(n[i]); }
                string name = mesh.GetBlendShapeName(k);
                if (name.StartsWith("Grip")) n = NormalsMoved(s.pos, d, mesh.triangles);
                s.shapes[k] = (name, d, n);
            }
            return s;
        }

        /// <summary>a tangent through `m`, which flips its handedness when it mirrors</summary>
        static Vector4 Turned(Matrix4x4 m, Vector4 t)
        {
            Vector4 v = m.MultiplyVector(t).normalized;
            v.w = m.determinant < 0 ? -t.w : t.w;
            return v;
        }

        /// <summary>the model's own sway mask is kept up to this far over the hips (m): above its hem's and sleeves' ramps</summary>
        const float OwnSwayTo = 0.2f;
        /// <summary>
        /// the jacket's mask is averaged with its neighbours this many times, so the hood's edge on the back (one surface,
        /// where its region ends) stretches over a few cells instead of tearing (taste call)
        /// </summary>
        const int SwayBlur = 3;

        /// <summary>
        /// a modelled jacket's sway mask as the code-built jacket's: the whole top's share below the collar (<see cref="TopSway"/>),
        /// the hood's free end by its own chain (0 at the pivot by the collar to 1 at the bottom), and below the chest the
        /// model's own mask (the hem, the sleeves' cuffs). Its mask above the chest is dropped: the back must not move with the
        /// hood, or the hood never reads on its own
        /// </summary>
        void JacketSway(Source s, int[] tris)
        {
            float chest = BindY(B.Hips) + OwnSwayTo;
            for (int i = 0; i < s.col.Length; i++)
            {
                var c = s.col[i];
                float y = s.pos[i].y;
                float own = RegionOf(c) == Region.Hood && s.cloth[i].x > 0 ? s.cloth[i].y : y > chest ? 0 : c.r;
                c.r = Mathf.Max(own, TopSway(y));
                s.col[i] = c;
            }
            Blur(s.col, s.pos, tris, SwayBlur);
        }

        /// <summary>
        /// the colours' R averaged with the vertices they share a triangle with, `passes` times; vertices at one place (split
        /// at a normal or UV seam) count as one, so a seam never opens
        /// </summary>
        static void Blur(Color[] col, Vector3[] pos, int[] tris, int passes)
        {
            var of = Welded(pos, out int places);
            var near = new HashSet<int>[places];
            for (int i = 0; i < near.Length; i++) near[i] = new HashSet<int>();
            for (int t = 0; t < tris.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    near[of[tris[t + k]]].Add(of[tris[t + (k + 1) % 3]]);
                    near[of[tris[t + (k + 1) % 3]]].Add(of[tris[t + k]]);
                }
            var r = new float[near.Length];
            for (int i = 0; i < pos.Length; i++) r[of[i]] = col[i].r;
            for (int p = 0; p < passes; p++)
            {
                var next = new float[r.Length];
                for (int i = 0; i < r.Length; i++)
                {
                    float sum = r[i];
                    foreach (int j in near[i]) sum += r[j];
                    next[i] = sum / (near[i].Count + 1);
                }
                r = next;
            }
            for (int i = 0; i < pos.Length; i++) col[i].r = r[of[i]];
        }

        /// <summary>each vertex's place, those split at a normal or UV seam sharing one, and how many places there are</summary>
        static int[] Welded(Vector3[] pos, out int places)
        {
            var at = new Dictionary<Vector3Int, int>();
            var of = new int[pos.Length];
            for (int i = 0; i < pos.Length; i++)
            {
                var key = Vector3Int.RoundToInt(pos[i] * 1e4f); // 0.1 mm
                if (!at.TryGetValue(key, out of[i])) at[key] = of[i] = at.Count;
            }
            places = at.Count;
            return of;
        }

        /// <summary>
        /// what a shape key does to the normals: the file carries none, and an opened finger turns through 60 degrees, so it
        /// would keep the fist's light
        /// </summary>
        static Vector3[] NormalsMoved(Vector3[] pos, Vector3[] moved, int[] tris)
        {
            var of = Welded(pos, out int places);
            Vector3[] a = new Vector3[places], b = new Vector3[places];
            for (int t = 0; t < tris.Length; t += 3)
            {
                int i = tris[t], j = tris[t + 1], k = tris[t + 2];
                Vector3 u = pos[j] - pos[i], v = pos[k] - pos[i];
                Vector3 was = Vector3.Cross(u, v), now = Vector3.Cross(u + moved[j] - moved[i], v + moved[k] - moved[i]);
                foreach (int c in new[] { of[i], of[j], of[k] }) { a[c] += was; b[c] += now; }
            }
            return Array.ConvertAll(of, c => b[c].normalized - a[c].normalized);
        }

        /// <summary>a model material's rig slot by its name (the pants in the jacket's on a one-piece)</summary>
        int Slot(string name, string where) => name switch
        {
            "Jacket" => (int)M.Jacket,
            "Pants" => PantsSlot,
            "Helmet" => (int)M.Helmet,
            "Gloves" => (int)M.Gloves,
            "Boots" => (int)M.Boots,
            "Skin" => (int)M.Skin,
            "Goggles" => (int)M.Goggles,
            _ => throw new InvalidDataException($"{where}: material {name} is not one of RiderRig's slots"),
        };

        static Region RegionOf(Color c) => (Region)Mathf.Clamp(Mathf.RoundToInt(c.b * 8), 0, 7);

        /// <summary>
        /// the chains the model's regions hang on, each from the mean of its region's lowest tenth along the chain (the
        /// pivot) to the mean of its highest (the free edge), with a joint halfway, as the code-built chains: the hem's four
        /// quadrants on the hips (only with all four), each cuff on its shin, the hood on the chest
        /// </summary>
        void BuildChains(List<Source> parts)
        {
            var at = new List<(Vector3 p, float along)>[8];
            for (int g = 0; g < 8; g++) at[g] = new List<(Vector3, float)>();
            foreach (var s in parts)
                for (int i = 0; i < s.pos.Length; i++)
                    if (s.cloth[i].x > 0) at[(int)RegionOf(s.col[i])].Add((s.pos[i], s.cloth[i].y));
            var hem = new[] { Region.HemRight, Region.HemBack, Region.HemLeft, Region.HemFront };
            if (hem.All(g => ChainPoints(at[(int)g]) != null))
                foreach (var g in hem) regionChain[(int)g] = Chain(B.Hips, true, ChainPoints(at[(int)g]));
            var single = new[]
            {
                (Region.CuffLeft, B.LeftLeg, false), (Region.CuffRight, B.RightLeg, false), (Region.Hood, B.Spine2, true),
            };
            foreach (var (g, parent, onCore) in single)
            {
                var pts = ChainPoints(at[(int)g]);
                if (pts != null) regionChain[(int)g] = Chain(parent, onCore, pts);
            }
        }

        /// <summary>a region's pivot, middle and free end in three.js's frame (Chain's), or null when it has no length</summary>
        static Vector3[] ChainPoints(List<(Vector3 p, float along)> v)
        {
            if (v.Count == 0) return null;
            var sorted = v.OrderBy(e => e.along).ToList();
            int n = Mathf.Max(1, sorted.Count / 10);
            Vector3 Mean(IEnumerable<(Vector3 p, float along)> e) => e.Aggregate(Vector3.zero, (a, x) => a + x.p) / n;
            Vector3 pivot = Mean(sorted.Take(n)), end = Mean(sorted.Skip(sorted.Count - n));
            if ((end - pivot).magnitude < 0.01f) return null;
            Vector3 J(Vector3 u) => new Vector3(u.x, u.y, -u.z);
            return new[] { J(pivot), J((pivot + end) / 2), J(end) };
        }

        /// <summary>
        /// a vertex's skin with its cloth share: the body bones times 1 - u, u on its chain's segment (v under half the
        /// first), the hem's split between its two nearest quadrants by cos^2 and sin^2 round the hips (RigMesh.Flap)
        /// </summary>
        BoneWeight Clothed(Source s, int i)
        {
            float u = s.cloth[i].x;
            var g = RegionOf(s.col[i]);
            bool hem = g >= Region.HemFront && g <= Region.HemRight;
            var chain = regionChain[(int)(hem ? Region.HemFront : g)];
            if (u <= 0 || g == Region.None || chain == null) return s.w[i];
            int seg = s.cloth[i].y < 0.5f ? 0 : 1;
            var w = s.w[i];
            var ws = new List<(int bone, float w)>
            {
                (w.boneIndex0, w.weight0 * (1 - u)), (w.boneIndex1, w.weight1 * (1 - u)),
                (w.boneIndex2, w.weight2 * (1 - u)), (w.boneIndex3, w.weight3 * (1 - u)),
            };
            if (!hem) ws.Add((chain[seg], u));
            else
            {
                float a = Mathf.Atan2(-s.pos[i].z, s.pos[i].x), c = Mathf.Cos(a), sn = Mathf.Sin(a); // three.js: +z the back
                foreach (var (q, k) in new[] { (Region.HemRight, Mathf.Max(0, c)), (Region.HemBack, Mathf.Max(0, sn)),
                    (Region.HemLeft, Mathf.Max(0, -c)), (Region.HemFront, Mathf.Max(0, -sn)) })
                    ws.Add((regionChain[(int)q][seg], u * k * k));
            }
            return RigMesh.Weights(ws.ToArray());
        }

        /// <summary>a triangle's renderer: the group carrying most of its three vertices' weight on the 18 bones</summary>
        static Part PartOf(Source s, int a, int b, int c)
        {
            var sum = new float[3];
            foreach (int i in new[] { a, b, c })
            {
                var w = s.w[i];
                sum[(int)PartOf(w.boneIndex0)] += w.weight0; sum[(int)PartOf(w.boneIndex1)] += w.weight1;
                sum[(int)PartOf(w.boneIndex2)] += w.weight2; sum[(int)PartOf(w.boneIndex3)] += w.weight3;
            }
            return sum[0] >= sum[1] && sum[0] >= sum[2] ? Part.Head : sum[1] >= sum[2] ? Part.Core : Part.Limbs;
        }

        static Part PartOf(int bone) => (B)bone switch
        {
            B.Neck or B.Head => Part.Head,
            B.Hips or B.Spine or B.Spine1 or B.Spine2 => Part.Core,
            _ => Part.Limbs,
        };

        /// <summary>the triangles of `only` (or all) from the parts as one mesh, a submesh per slot, with their shape keys</summary>
        Mesh Assemble(List<Source> parts, Part? only)
        {
            var pos = new List<Vector3>();
            var nrm = new List<Vector3>();
            var col = new List<Color>();
            var uv = new List<Vector2>();
            var tan = new List<Vector4>();
            var w = new List<BoneWeight>();
            var subs = new List<int>[Enum.GetValues(typeof(M)).Length];
            var shapes = new Dictionary<string, (List<Vector3> d, List<Vector3> n)>();
            foreach (var s in parts)
            {
                int start = pos.Count;
                var map = new Dictionary<int, int>();
                int Take(int i)
                {
                    if (map.TryGetValue(i, out int o)) return o;
                    map[i] = o = pos.Count;
                    pos.Add(s.pos[i]); nrm.Add(s.nrm[i]); col.Add(s.col[i]); w.Add(Clothed(s, i));
                    uv.Add(s.uv[i]); tan.Add(s.tan[i]);
                    return o;
                }
                foreach (var (slot, tris) in s.subs)
                    for (int t = 0; t < tris.Length; t += 3)
                    {
                        if (only.HasValue && PartOf(s, tris[t], tris[t + 1], tris[t + 2]) != only.Value) continue;
                        (subs[slot] ??= new List<int>()).AddRange(new[] { Take(tris[t]), Take(tris[t + 1]), Take(tris[t + 2]) });
                    }
                foreach (var (name, d, n) in s.shapes)
                {
                    if (!shapes.TryGetValue(name, out var into)) shapes[name] = into = (new List<Vector3>(), new List<Vector3>());
                    Pad(into.d, start);
                    Pad(into.n, start);
                    foreach (var kv in map.OrderBy(e => e.Value)) { into.d.Add(d[kv.Key]); into.n.Add(n[kv.Key]); }
                }
            }
            var mesh = new Mesh { name = "rider model" };
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetColors(col);
            mesh.SetUVs(0, uv);
            mesh.SetTangents(tan);
            mesh.boneWeights = w.ToArray();
            int count = Array.FindLastIndex(subs, l => l != null) + 1;
            mesh.subMeshCount = count;
            for (int i = 0; i < count; i++) mesh.SetTriangles(subs[i] ?? new List<int>(), i);
            foreach (var kv in shapes)
            {
                Pad(kv.Value.d, pos.Count);
                Pad(kv.Value.n, pos.Count);
                if (kv.Value.d.Any(v => v.sqrMagnitude > 0))
                    mesh.AddBlendShapeFrame(kv.Key, 100, kv.Value.d.ToArray(), kv.Value.n.ToArray(), null);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>zeros up to `n` (the vertices of a part without the key)</summary>
        static void Pad(List<Vector3> l, int n) { while (l.Count < n) l.Add(Vector3.zero); }

        /// <summary>
        /// the corrective shape keys and what drives each (tools/rider_model/correctives.py): the knee's by its bend, all
        /// in at 110 degrees; the hip's by the thigh's swing forward in the pelvis's frame, all in at 90; the shoulder's by
        /// the upper arm's rise from hanging in the chest's frame (any way: out, forward, up), from 20 degrees, all in at 130;
        /// a hand's grip (grip.py) by <see cref="HandOpen"/>.
        /// A key a mesh does not carry is skipped.
        /// </summary>
        static readonly (string key, Func<RiderRig, float> value)[] CorrectiveKeys =
        {
            ("Knee_L", r => r.Knee(B.LeftUpLeg, B.LeftLeg, B.LeftFoot)),
            ("Knee_R", r => r.Knee(B.RightUpLeg, B.RightLeg, B.RightFoot)),
            ("Hip_L", r => r.Hip(B.LeftUpLeg, B.LeftLeg)),
            ("Hip_R", r => r.Hip(B.RightUpLeg, B.RightLeg)),
            ("Shoulder_L", r => r.Shoulder(B.LeftArm, B.LeftForeArm)),
            ("Shoulder_R", r => r.Shoulder(B.RightArm, B.RightForeArm)),
            ("Grip_L", r => r.HandOpen[0]), ("Grip_R", r => r.HandOpen[1]),
        };

        const float KneeFull = 110, HipFull = 90, ShoulderFrom = 20, ShoulderFull = 130;

        float Knee(B upLeg, B leg, B foot) =>
            Mathf.Clamp01(Vector3.Angle(this[leg].position - this[upLeg].position, this[foot].position - this[leg].position) / KneeFull);

        float Hip(B upLeg, B leg)
        {
            var t = this[B.Hips].InverseTransformDirection(this[leg].position - this[upLeg].position);
            return Mathf.Clamp01(Mathf.Atan2(t.z, -t.y) * Mathf.Rad2Deg / HipFull);
        }

        float Shoulder(B arm, B foreArm)
        {
            var up = this[B.Spine2].InverseTransformDirection(this[foreArm].position - this[arm].position);
            return Mathf.Clamp01((Vector3.Angle(up, Vector3.down) - ShoulderFrom) / (ShoulderFull - ShoulderFrom));
        }

        /// <summary>find each corrective key on the rig's renderers</summary>
        void FindCorrectives()
        {
            foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>())
                for (int k = 0; k < CorrectiveKeys.Length; k++)
                {
                    int i = r.sharedMesh.GetBlendShapeIndex(CorrectiveKeys[k].key);
                    if (i >= 0) correctives.Add((r, i, k));
                }
        }

        /// <summary>the corrective shape keys for the bones as posed now (after the pose, the IK and the ragdoll)</summary>
        public void DriveCorrectives()
        {
            if (correctives.Count == 0) return;
            for (int k = 0; k < CorrectiveKeys.Length; k++) correctiveValues[k] = CorrectiveKeys[k].value(this);
            foreach (var (r, shape, key) in correctives) r.SetBlendShapeWeight(shape, 100 * correctiveValues[key]);
        }

        /// <summary>
        /// the model's binding, in the binding transform's frame (tools/rider_model/binding.py: the same ankle anchor,
        /// so no IK change): the plate and the straps in the boots' material, the highback in the helmet's (taste call).
        /// Null when the model has none.
        /// </summary>
        (Mesh mesh, Material[] mats)? ModelBinding()
        {
            var f = model == null ? null : Array.Find(model.GetComponentsInChildren<MeshFilter>(true), m => m.name == "Binding");
            if (f == null) return null;
            var src = f.sharedMesh;
            var m = model.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
            var mesh = new Mesh { name = "binding" };
            mesh.SetVertices(Array.ConvertAll(src.vertices, v => m.MultiplyPoint3x4(v)));
            mesh.SetNormals(Array.ConvertAll(src.normals, n => m.MultiplyVector(n).normalized));
            if (src.colors.Length == src.vertexCount) mesh.SetColors(src.colors);
            mesh.uv = src.uv;
            mesh.tangents = Array.ConvertAll(src.tangents, t => Turned(m, t));
            mesh.subMeshCount = src.subMeshCount;
            var slots = new Material[src.subMeshCount];
            var names = f.GetComponent<MeshRenderer>().sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                mesh.SetTriangles(src.GetTriangles(i), i);
                slots[i] = worn[names[i].name == "BindingHighback" ? (int)M.Helmet : (int)M.Boots];
            }
            mesh.RecalculateBounds();
            return (mesh, slots);
        }
    }
}

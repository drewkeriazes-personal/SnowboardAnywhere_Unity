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
    /// code-built tubes: each garment mesh moved into the body's frame and bound by bone name to the rig's own bones
    /// (the FBX's bone axes are Blender's, so only their names are used), then split by each triangle's main bone into the
    /// same head, torso and limbs renderers the code-built rider has, so first person hides the same of it (the
    /// pieces round the neck whole, RiderRigSewn.cs). It uses what the file carries: the texture set's UV0, the
    /// variants (RiderModels), the cloth chains (vertex colour B the region, UV1 u the chain's share and v the place along it), the hands' shape keys, Rider_LOD1 for far riders and the Binding.
    /// </summary>
    public sealed partial class RiderRig
    {
        /// <summary>a cloth region in the model's vertex colour B (times 8)</summary>
        enum Region { None, HemFront, HemBack, HemLeft, HemRight, CuffLeft, CuffRight, Hood }

        /// <summary>which renderer a triangle goes to, by the bones that carry it</summary>
        internal enum Part { Head, Core, Limbs }

        /// <summary>
        /// the riders drawn from this far take Rider_LOD1: under this share of the screen's height (about 17 m at 60 degrees,
        /// taste call)
        /// </summary>
        const float FarAt = 0.1f;

        /// <summary>a model mesh in the body's frame (Unity), its weights on the rig's bones (the cloth bones added later)</summary>
        sealed class Source
        {
            public Vector3[] pos, nrm;
            public Color[] col;
            public Vector2[] uv, cloth;
            /// <summary>a person's second tone (RiderRigPeople), null for one colour a slot</summary>
            public Vector2[] tone;
            public Vector4[] tan;
            public BoneWeight[] w;
            /// <summary>the jacket's vertices: what they hang on a thigh hangs on its lap (RiderRigSpread), and is the torso's</summary>
            public bool[] jacket;
            /// <summary>the renderer of a vertex on a piece sewn on whole (<see cref="SewnOn"/>), null where the bones say</summary>
            public Part?[] sewn;
            public (int slot, int[] tris)[] subs;
            public (string name, Vector3[] d, Vector3[] n)[] shapes;
        }

        /// <summary>the model this rig was built from (null: the code-built body)</summary>
        readonly GameObject model;
        /// <summary>each cloth region's chain: the bone of segment 0 and 1 (null where the model carries none)</summary>
        readonly int[][] regionChain = new int[8][];
        /// <summary>where each region's chain runs, or null for none (<see cref="RegionPoints"/>)</summary>
        Vector3[][] chainPoints;
        /// <summary>each hand's shape key on a renderer, as (renderer, its blend shape index, the hand)</summary>
        readonly List<(SkinnedMeshRenderer r, int shape, int hand)> grips = new List<(SkinnedMeshRenderer, int, int)>();
        /// <summary>each hand (left, right) from its loose fist (0) to open round a board's edge (1)</summary>
        public readonly float[] HandOpen = new float[2];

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
            if (person != null) near.RemoveAll(r => Array.IndexOf(Replaced, r.name) >= 0);
            if (boots != null) near.RemoveAll(r => r.name == "Rider_Boots");
            if (Look.Head == HeadPiece.Beanie && person == null) Swap("Rider_Helmet", RiderModels.Beanie);
            if (Look.Hands == HandPiece.Mitts) Swap("Rider_Gloves", RiderModels.Mitts);
            if (Look.Face != FacePiece.Bare)
                Swap("Rider_Skin", Look.Face == FacePiece.Rainbow ? RiderModels.Rainbow : RiderModels.Balaclava);
            // a body another rig wears needs only its bones: the meshes and the chains' places are made
            var parts = sharedBody != null ? null : near.Select(r => Import(root, r)).ToList();
            if (parts != null) parts.Add(CollarLid(parts));
            var far = sharedBody != null || lod == null ? null : new List<Source> { Import(root, lod) };
            if (person != null && parts != null) PutOnHead(parts, far);
            // the far body has the helmet and the gloves in its one mesh: off with them, and the look's own beside it
            void FarSwap(M slot, string variant)
            {
                var v = Named(variant);
                if (far == null || v == null) return;
                far[0].subs = far[0].subs.Where(s => s.slot != (int)slot).ToArray();
                far.Add(Thinned(Import(root, v), FarCell));
            }
            if (boots == SkiBoot && far != null) far[0].subs = far[0].subs.Where(s => s.slot != (int)M.Boots).ToArray();
            chainPoints = sharedBody?.ChainPoints ?? RegionPoints(farOnly && far != null ? far : parts);
            BuildChains();
            SpreadJoints();
            SkinnedMeshRenderer Worn(string name, List<Source> from, Part? only) =>
                Skin(name, sharedBody != null ? sharedBody.Meshes[name] : Assemble(from, only));
            if (farOnly)
            {
                if (Look.Head == HeadPiece.Beanie && person == null) FarSwap(M.Helmet, RiderModels.Beanie);
                if (Look.Hands == HandPiece.Mitts) FarSwap(M.Gloves, RiderModels.Mitts);
                var one = Worn("body far", far ?? parts, null);
                HangBoots(true, true);
                return (one, one);
            }
            var head = Worn("body head", parts, Part.Head);
            var core = Worn("body core", parts, Part.Core);
            var limbs = Worn("body limbs", parts, Part.Limbs);
            if (lod == null) HangBoots();
            else
            {
                var lods = body.gameObject.AddComponent<LODGroup>();
                var farBody = Worn("body far", far, null);
                lods.SetLODs(new[] { new LOD(FarAt, new Renderer[] { head, core, limbs }.Concat(HangBoots()).ToArray()),
                    new LOD(0, new Renderer[] { farBody }.Concat(Strapless ? new Renderer[0] : HangBoots(true)).ToArray()) });
                lods.RecalculateBounds();
            }
            return (head, core);
        }

        /// <summary>a far beanie or mitt is its near one thinned to this cell (m), about what the far helmet and gloves take</summary>
        const float FarCell = 0.04f;

        /// <summary>
        /// The vertices in each `cell` (m) become one, at their middle; triangles that close up go, and so do two back to back,
        /// where a lining met its cloth
        /// </summary>
        static Source Thinned(Source s, float cell)
        {
            var first = new Dictionary<Vector3Int, int>();
            var sum = new Dictionary<int, (Vector3 at, int n)>();
            var of = new int[s.pos.Length];
            for (int i = 0; i < of.Length; i++)
            {
                var key = Vector3Int.FloorToInt(s.pos[i] / cell);
                if (!first.TryGetValue(key, out of[i])) first[key] = of[i] = i;
                var (at, n) = sum.TryGetValue(of[i], out var was) ? was : default;
                sum[of[i]] = (at + s.pos[i], n + 1);
            }
            foreach (var kv in sum) s.pos[kv.Key] = kv.Value.at / kv.Value.n;
            for (int k = 0; k < s.subs.Length; k++)
            {
                var kept = new HashSet<(int, int, int)>();
                var tris = s.subs[k].tris;
                for (int t = 0; t < tris.Length; t += 3)
                {
                    var (a, b, c) = (of[tris[t]], of[tris[t + 1]], of[tris[t + 2]]);
                    if (a == b || b == c || c == a) continue;
                    while (a > b || a > c) (a, b, c) = (b, c, a); // the lowest first, still wound the same way
                    if (!kept.Remove((a, c, b))) kept.Add((a, b, c));
                }
                s.subs[k].tris = kept.SelectMany(t => new[] { t.Item1, t.Item2, t.Item3 }).ToArray();
            }
            return s;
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
            s.jacket = new bool[mesh.vertexCount];
            for (int i = 0; i < s.subs.Length; i++)
                if (mats[i].name == "Jacket") foreach (int v in s.subs[i].tris) s.jacket[v] = true;
            s.sewn = r.name == "Rider_Jacket" || mats.Any(m => m.name == "Skin") ? SewnOn(s, mesh.triangles) : new Part?[mesh.vertexCount];
            s.shapes = new (string, Vector3[], Vector3[])[mesh.blendShapeCount];
            for (int k = 0; k < s.shapes.Length; k++)
            {
                var d = new Vector3[mesh.vertexCount];
                mesh.GetBlendShapeFrameVertices(k, mesh.GetBlendShapeFrameCount(k) - 1, d, null, null);
                for (int i = 0; i < d.Length; i++) d[i] = m.MultiplyVector(d[i]);
                s.shapes[k] = (mesh.GetBlendShapeName(k), d, NormalsMoved(s.pos, d, mesh.triangles));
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
        void BuildChains()
        {
            var hem = new[] { Region.HemRight, Region.HemBack, Region.HemLeft, Region.HemFront };
            if (hem.All(g => chainPoints[(int)g] != null))
                foreach (var g in hem) regionChain[(int)g] = Chain(B.Hips, Part.Core, chainPoints[(int)g]);
            var single = new[]
            {
                (Region.CuffLeft, B.LeftLeg, Part.Limbs), (Region.CuffRight, B.RightLeg, Part.Limbs), (Region.Hood, B.Spine2, Part.Head),
            };
            foreach (var (g, parent, on) in single)
            {
                var pts = chainPoints[(int)g];
                if (pts != null) regionChain[(int)g] = Chain(parent, on, pts);
            }
        }

        /// <summary>each region's chain points in the parts (<see cref="ChainPoints"/>), by its number</summary>
        static Vector3[][] RegionPoints(List<Source> parts)
        {
            var at = new List<(Vector3 p, float along)>[8];
            for (int g = 0; g < 8; g++) at[g] = new List<(Vector3, float)>();
            foreach (var s in parts)
                for (int i = 0; i < s.pos.Length; i++)
                    if (s.cloth[i].x > 0) at[(int)RegionOf(s.col[i])].Add((s.pos[i], s.cloth[i].y));
            return Array.ConvertAll(at, ChainPoints);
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
        /// a vertex's skin with its cloth share: the body bones, the joints spread, times 1 - u, u on its chain's segment (v under half the
        /// first), the hem's split between its two nearest quadrants by cos^2 and sin^2 round the hips (RigMesh.Flap)
        /// </summary>
        BoneWeight Clothed(Source s, int i)
        {
            float u = s.cloth[i].x;
            var g = RegionOf(s.col[i]);
            bool hem = g >= Region.HemFront && g <= Region.HemRight;
            var chain = regionChain[(int)(hem ? Region.HemFront : g)];
            var ws = SpreadOver(s.w[i], s.jacket[i]);
            if (u <= 0 || g == Region.None || chain == null) return RigMesh.Weights(ws.ToArray());
            int seg = s.cloth[i].y < 0.5f ? 0 : 1;
            for (int k = 0; k < ws.Count; k++) ws[k] = (ws[k].bone, ws[k].w * (1 - u));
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

        /// <summary>a triangle's renderer: the group carrying most of its three vertices' weight on the rig's bones</summary>
        static Part PartOf(Source s, int a, int b, int c)
        {
            if (s.sewn[a] is Part whole) return whole;
            var sum = new float[3];
            foreach (int i in new[] { a, b, c })
            {
                var w = s.w[i];
                bool coat = s.jacket[i];
                sum[(int)PartOf(w.boneIndex0, coat)] += w.weight0; sum[(int)PartOf(w.boneIndex1, coat)] += w.weight1;
                sum[(int)PartOf(w.boneIndex2, coat)] += w.weight2; sum[(int)PartOf(w.boneIndex3, coat)] += w.weight3;
            }
            return sum[0] >= sum[1] && sum[0] >= sum[2] ? Part.Head : sum[1] >= sum[2] ? Part.Core : Part.Limbs;
        }

        static Part PartOf(int bone, bool jacket) => (B)bone switch
        {
            B.LeftUpLeg or B.RightUpLeg when jacket => Part.Core,
            B.Neck or B.Head => Part.Head,
            B.Hips or B.Spine or B.Spine1 or B.Spine2 or B.LeftShoulder or B.RightShoulder => Part.Core,
            _ => Part.Limbs,
        };

        /// <summary>the triangles of `only` (or all) from the parts as one mesh, a submesh per slot, with their shape keys</summary>
        Mesh Assemble(List<Source> parts, Part? only)
        {
            var pos = new List<Vector3>();
            var nrm = new List<Vector3>();
            var col = new List<Color>();
            var uv = new List<Vector2>();
            var tone = new List<Vector2>();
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
                    uv.Add(s.uv[i]); tan.Add(s.tan[i]); tone.Add(s.tone?[i] ?? default);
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
            if (person != null) mesh.SetUVs(1, tone);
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

        /// <summary>the hands' shape keys (tools/rider_model/grip.py), left and right, driven by <see cref="HandOpen"/></summary>
        static readonly string[] GripKeys = { "Grip_L", "Grip_R" };

        /// <summary>find each hand's key on the rig's renderers</summary>
        void FindGrips()
        {
            foreach (var r in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                for (int k = 0; k < GripKeys.Length; k++)
                {
                    int i = r.sharedMesh.GetBlendShapeIndex(GripKeys[k]);
                    if (i >= 0) grips.Add((r, i, k));
                }
        }

        /// <summary>the skin fitted to the bones as posed now, after the pose, the IK and the ragdoll: the joints and the hands</summary>
        public void FinishPose()
        {
            TurnJoints();
            foreach (var (r, shape, hand) in grips) r.SetBlendShapeWeight(shape, 100 * HandOpen[hand]);
        }

        /// <summary>
        /// the model's binding, in the binding transform's frame (tools/rider_model/binding.py: the same ankle anchor,
        /// so no IK change): the plate and the straps in the boots' material, the highback in the helmet's (taste call), or
        /// the boots' for a person, whose helmet is on a texture set of his own.
        /// Null when the model has none.
        /// </summary>
        (Mesh mesh, Material[] mats)? ModelBinding()
        {
            var f = model == null ? null : Array.Find(model.GetComponentsInChildren<MeshFilter>(true), m => m.name == "Binding");
            if (f == null) return null;
            var mesh = Copied(model, f);
            var slots = Array.ConvertAll(f.GetComponent<MeshRenderer>().sharedMaterials,
                m => worn[m.name == "BindingHighback" && person == null ? (int)M.Helmet : (int)M.Boots]);
            return (mesh, slots);
        }

        /// <summary>the same binding for a crowd, a tenth of its triangles in one dark colour; null for the code-built rider</summary>
        (Mesh mesh, Material[] mats)? FarBinding() =>
            model == null || GearFile == null ? ((Mesh, Material[])?)null : (GearMesh("Binding_far"), new[] { mats[(int)M.Boots] });

        /// <summary>a file's rigid mesh as one of the rig's own (it destroys its meshes), in the frame of the file's root</summary>
        static Mesh Copied(GameObject file, MeshFilter f)
        {
            var src = f.sharedMesh;
            var m = file.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
            var mesh = new Mesh { name = f.name };
            mesh.SetVertices(Array.ConvertAll(src.vertices, v => m.MultiplyPoint3x4(v)));
            mesh.SetNormals(Array.ConvertAll(src.normals, n => m.MultiplyVector(n).normalized));
            if (src.colors.Length == src.vertexCount) mesh.SetColors(src.colors);
            mesh.uv = src.uv;
            mesh.tangents = Array.ConvertAll(src.tangents, t => Turned(m, t));
            mesh.subMeshCount = src.subMeshCount;
            for (int i = 0; i < src.subMeshCount; i++) mesh.SetTriangles(src.GetTriangles(i), i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

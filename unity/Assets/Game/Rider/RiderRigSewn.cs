using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The modelled body's pieces round the neck, which first person looks down on: each goes to one renderer whole, where the
    /// bones alone would cut it through and show its inside. The hood, the face (or the knit over it) and the gaiter go with
    /// the head, which first person hides. The collar stays on the torso, and a lid closes it.
    /// </summary>
    public sealed partial class RiderRig
    {
        /// <summary>the renderer of each vertex's piece (a shell of the mesh, its seams closed), or null where the bones say</summary>
        static Part?[] SewnOn(Source s, int[] tris)
        {
            var of = Welded(s.pos, out int places);
            var piece = Enumerable.Range(0, places).ToArray();
            int Piece(int at)
            {
                while (piece[at] != at) at = piece[at] = piece[piece[at]];
                return at;
            }
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = Piece(of[tris[t]]);
                piece[Piece(of[tris[t + 1]])] = a;
                piece[Piece(of[tris[t + 2]])] = a;
            }
            HashSet<int> head = new HashSet<int>(), other = new HashSet<int>();
            for (int i = 0; i < s.pos.Length; i++)
            {
                int p = Piece(of[i]);
                if (s.jacket[i] ? RegionOf(s.col[i]) == Region.Hood : Carries(s.w[i], b => b == B.Head)) head.Add(p);
                if (Carries(s.w[i], b => b != B.Neck && b != B.Spine2)) other.Add(p);
            }
            return of.Select((at, i) =>
            {
                int p = Piece(at);
                return head.Contains(p) ? Part.Head : other.Contains(p) ? (Part?)null : s.jacket[i] ? Part.Core : Part.Head;
            }).ToArray();
        }

        static bool Carries(BoneWeight w, Func<B, bool> bone) =>
            w.weight0 > 0 && bone((B)w.boneIndex0) || w.weight1 > 0 && bone((B)w.boneIndex1)
            || w.weight2 > 0 && bone((B)w.boneIndex2) || w.weight3 > 0 && bone((B)w.boneIndex3);

        /// <summary>
        /// The neck closed for the eye over it: a low dome of the jacket's cloth across the collar, sewn to the top of its lip
        /// all the way round, so no look reaches the collar's inside. The neck and what is worn on it stand through it. The
        /// kit's occlusion was baked with the head on, which leaves the collar's inside and the gaiter near black with the head
        /// away, so the dome takes the most open place on the lip for all of it.
        /// </summary>
        Source CollarLid(List<Source> parts)
        {
            const int Round = 16;
            const float Rise = 0.012f, Inside = 0.97f, Under = 0.002f, Inner = 0.6f; // m, and shares of the way out
            var coat = parts.First(s => s.jacket.Contains(true));
            var lip = Enumerable.Range(0, coat.pos.Length).Where(i => coat.jacket[i] && coat.sewn[i] == Part.Core)
                .GroupBy(i => (int)((Mathf.Atan2(coat.pos[i].z, coat.pos[i].x) / (2 * Mathf.PI) + 1) * Round) % Round)
                .OrderBy(way => way.Key).Select(way => way.OrderByDescending(i => coat.pos[i].y).First()).ToArray();
            int n = lip.Length, open = lip.OrderByDescending(i => coat.col[i].g).First();
            // the rim is in the lip's own wall, just under its top
            var rim = Array.ConvertAll(lip, i => Vector3.Scale(coat.pos[i], new Vector3(Inside, 1, Inside)) + Vector3.down * Under);
            var middle = rim.Aggregate(Vector3.zero, (a, b) => a + b) / n;
            var pos = rim.Concat(rim.Select(p => Vector3.Lerp(middle, p, Inner) + Vector3.up * (Rise * (1 - Inner * Inner))))
                .Append(middle + Vector3.up * Rise).ToArray();
            var tris = new List<int>();
            for (int k = 0; k < n; k++)
            {
                int next = (k + 1) % n;
                tris.AddRange(new[] { k, n + k, next, next, n + k, n + next, n + k, 2 * n, n + next }); // faces up
            }
            T[] Each<T>(T v) => Enumerable.Repeat(v, pos.Length).ToArray();
            T[] AsLip<T>(Func<int, T> of, T mid) => lip.Concat(lip).Select(of).Append(mid).ToArray();
            return new Source
            {
                pos = pos, tan = Each(new Vector4(1, 0, 0, 1)), uv = Each(coat.uv[open]), cloth = Each(Vector2.zero),
                nrm = Array.ConvertAll(pos, p => (Vector3.up + 2 * Rise / (0.08f * 0.08f) * Flat(p - middle)).normalized),
                col = AsLip(i => coat.col[i], coat.col[open]), jacket = Each(false), sewn = Each<Part?>(Part.Core),
                w = AsLip(i => coat.w[i], RigMesh.Weights(new[] { ((int)B.Spine2, 0.5f), ((int)B.Neck, 0.5f) })),
                subs = new[] { ((int)M.Jacket, tris.ToArray()) }, shapes = Array.Empty<(string, Vector3[], Vector3[])>(),
            };
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
    }
}

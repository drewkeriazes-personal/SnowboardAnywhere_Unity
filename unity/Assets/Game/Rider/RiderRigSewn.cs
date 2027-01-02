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
            const float Rise = 0.012f, Inner = 0.6f; // m, and the share of the way out
            var coat = parts.First(s => s.jacket.Contains(true));
            var (lip, rim) = CollarLip(coat);
            int n = lip.Length, open = MostOpen(coat);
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

        /// <summary>
        /// The collar's top edge where planes through the neck cross its cloth, evenly round: inside its wall, just under the
        /// top, and the nearest vertex to each. Its vertices are too far apart at the front, where a line from one to the next
        /// leaves a gap a centimetre wide.
        /// </summary>
        static (int[] near, Vector3[] at) CollarLip(Source coat)
        {
            const int Round = 32;
            const float Collar = 0.06f, Lip = 0.008f, Under = 0.003f; // m: how far down to look, the lip's own depth, and the rim under it
            bool Torso(int i) => coat.jacket[i] && coat.sewn[i] == Part.Core;
            float low = Enumerable.Range(0, coat.pos.Length).Where(Torso).Max(i => coat.pos[i].y) - Collar;
            var edges = new List<(int a, int b)>();
            foreach (var (_, tris) in coat.subs)
                for (int t = 0; t < tris.Length; t++)
                {
                    int a = tris[t], b = tris[t % 3 == 2 ? t - 2 : t + 1];
                    if (Torso(a) && Torso(b) && coat.pos[a].y > low && coat.pos[b].y > low) edges.Add((a, b));
                }
            var near = new int[Round];
            var at = new Vector3[Round];
            var wall = new List<(Vector3 at, int near)>();
            for (int k = 0; k < Round; k++)
            {
                float turn = 2 * Mathf.PI * k / Round;
                Vector3 way = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)), across = new Vector3(-way.z, 0, way.x);
                wall.Clear();
                foreach (var (a, b) in edges)
                {
                    float from = Vector3.Dot(coat.pos[a], across), to = Vector3.Dot(coat.pos[b], across);
                    if (from < 0 == to < 0) continue;
                    float along = from / (from - to);
                    var p = Vector3.Lerp(coat.pos[a], coat.pos[b], along);
                    if (Vector3.Dot(p, way) > 0) wall.Add((p, along < 0.5f ? a : b));
                }
                var top = wall.OrderByDescending(p => p.at.y).First();
                var lip = wall.Where(p => p.at.y > top.at.y - Lip).Select(p => Vector3.Dot(p.at, way)).ToList();
                near[k] = top.near;
                at[k] = way * ((lip.Min() + lip.Max()) / 2) + Vector3.up * (top.at.y - Under);
            }
            return (near, at);
        }

        /// <summary>of the highest vertices round the collar, the one the baked occlusion leaves lightest</summary>
        static int MostOpen(Source coat)
        {
            const int Round = 16;
            return Enumerable.Range(0, coat.pos.Length).Where(i => coat.jacket[i] && coat.sewn[i] == Part.Core)
                .GroupBy(i => (int)((Mathf.Atan2(coat.pos[i].z, coat.pos[i].x) / (2 * Mathf.PI) + 1) * Round) % Round)
                .OrderBy(way => way.Key).Select(way => way.OrderByDescending(i => coat.pos[i].y).First())
                .OrderByDescending(i => coat.col[i].g).First();
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);
    }
}

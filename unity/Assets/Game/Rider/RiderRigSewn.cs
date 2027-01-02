using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The modelled body's pieces round the neck, which first person looks down on: each goes to one renderer whole, where the
    /// bones alone would cut it through and show its inside. The hood and the face (or the knit over it) go with the head,
    /// which first person hides. The collar and the gaiter stay on the torso, where they close the jacket's neck.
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
            return Array.ConvertAll(of, at =>
            {
                int p = Piece(at);
                return head.Contains(p) ? Part.Head : other.Contains(p) ? (Part?)null : Part.Core;
            });
        }

        static bool Carries(BoneWeight w, Func<B, bool> bone) =>
            w.weight0 > 0 && bone((B)w.boneIndex0) || w.weight1 > 0 && bone((B)w.boneIndex1)
            || w.weight2 > 0 && bone((B)w.boneIndex2) || w.weight3 > 0 && bone((B)w.boneIndex3);

        /// <summary>
        /// The neck closed under a balaclava, which has no gaiter: a disc across the inside of the collar, its rim in the
        /// collar's wall, in the knit's own colour. The knit round the neck covers it from outside.
        /// </summary>
        Source NeckPlug(List<Source> parts)
        {
            const int Round = 12;
            const float Wide = 0.083f, Deep = 0.0915f, Ahead = 0.0055f; // m, between the collar's two walls
            var knit = parts.First(s => s.subs.Any(e => e.slot == (int)M.Skin));
            int low = Array.IndexOf(knit.pos, knit.pos.OrderBy(p => p.y).First());
            var at = new Vector3(0, BindY(B.Neck) + 0.03f, Ahead);
            var pos = new Vector3[Round + 1];
            var tris = new int[3 * Round];
            pos[Round] = at;
            for (int k = 0; k < Round; k++)
            {
                float a = k * 2 * Mathf.PI / Round;
                pos[k] = at + new Vector3(Mathf.Cos(a) * Wide, 0, Mathf.Sin(a) * Deep);
                (tris[3 * k], tris[3 * k + 1], tris[3 * k + 2]) = (Round, (k + 1) % Round, k); // faces up
            }
            T[] Each<T>(T v) => Enumerable.Repeat(v, pos.Length).ToArray();
            return new Source
            {
                pos = pos, nrm = Each(Vector3.up), tan = Each(new Vector4(1, 0, 0, 1)), uv = Each(knit.uv[low]),
                col = Each(new Color(TopSway(at.y), 1, 0, 1)), cloth = Each(Vector2.zero), jacket = Each(false),
                sewn = Each<Part?>(Part.Core), w = Each(RigMesh.Weights(new[] { ((int)B.Spine2, 0.7f), ((int)B.Neck, 0.3f) })),
                subs = new[] { ((int)M.Skin, tris) }, shapes = Array.Empty<(string, Vector3[], Vector3[])>(),
            };
        }
    }
}

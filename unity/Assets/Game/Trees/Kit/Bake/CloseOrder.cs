using System;
using System.Linq;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// The order a close tree's triangles are drawn in: its parts (a spray, a lump of snow) from the camera's side of the tree to
    /// the far one, so the depth test skips most of what they hide. Two orders, for a camera on either side, shade
    /// within 14 % of what a full sort does; the order they were built in shades 50 to 80 % more.
    /// </summary>
    public static class CloseOrder
    {
        /// <summary>
        /// <paramref name="m"/>'s indices with the parts nearest +z first (<paramref name="front"/>) or last; every part keeps its
        /// own triangles in their order
        /// </summary>
        public static int[] Of(KitMesh m, bool front)
        {
            int[] part = Parts(m);
            var z = new double[m.VertexCount];
            var n = new int[m.VertexCount];
            for (int i = 0; i < part.Length; i++) { z[part[i]] += m.Pos[i * 3 + 2]; n[part[i]]++; }
            double Depth(int triangle)
            {
                int p = part[m.Idx[triangle * 3]];
                return (front ? -1 : 1) * z[p] / n[p];
            }
            // by part after depth: two parts at one depth stay whole
            return Enumerable.Range(0, m.Triangles).OrderBy(Depth).ThenBy(t => part[m.Idx[t * 3]])
                .SelectMany(t => new[] { m.Idx[t * 3], m.Idx[t * 3 + 1], m.Idx[t * 3 + 2] }).ToArray();
        }

        /// <summary>for each vertex the first vertex of its part: the triangles that share vertices are one</summary>
        static int[] Parts(KitMesh m)
        {
            int[] up = Enumerable.Range(0, m.VertexCount).ToArray();
            int Top(int a)
            {
                while (up[a] != a) a = up[a] = up[up[a]];
                return a;
            }
            void Join(int a, int b)
            {
                a = Top(a); b = Top(b);
                up[Math.Max(a, b)] = Math.Min(a, b);
            }
            for (int i = 0; i < m.Idx.Length; i += 3) { Join(m.Idx[i], m.Idx[i + 1]); Join(m.Idx[i + 1], m.Idx[i + 2]); }
            return up.Select((_, i) => Top(i)).ToArray();
        }
    }
}

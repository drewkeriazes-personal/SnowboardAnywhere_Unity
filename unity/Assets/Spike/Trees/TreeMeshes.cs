using System.Collections.Generic;
using UnityEngine;

namespace SnowboardAnywhere.Spike.Trees
{
    /// <summary>
    /// Stand-in meshes per species, built at unit height: crown vertices (colour alpha 1) at unit crown radius, trunk
    /// vertices (alpha 0) in units of the height, so TreeMesh.shader sizes each part from the tree's height and crown radius.
    /// Simple stacked cones and ellipsoids sized like the TS kit (trees/species.ts), not its branch cards; Phase 4 replaces them.
    /// </summary>
    public static class TreeMeshes
    {
        const int Sides = 8;

        sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<int> T = new List<int>();

            void Ring(float y, float r, Vector3 slope, Color c)
            {
                for (int i = 0; i < Sides; i++)
                {
                    float a = i * Mathf.PI * 2 / Sides, s = Mathf.Sin(a), k = Mathf.Cos(a);
                    V.Add(new Vector3(k * r, y, s * r));
                    N.Add(new Vector3(k * slope.x, slope.y, s * slope.x).normalized);
                    C.Add(c);
                }
            }

            void Band(int a, int b)
            {
                for (int i = 0; i < Sides; i++)
                {
                    int j = (i + 1) % Sides;
                    T.AddRange(new[] { a + i, b + i, a + j, a + j, b + i, b + j });
                }
            }

            /// <summary>a cone frustum from (y0, r0) to (y1, r1) with a flat underside</summary>
            public void Cone(float y0, float y1, float r0, float r1, Color c)
            {
                var slope = new Vector3(y1 - y0, r0 - r1, 0);
                int a = V.Count; Ring(y0, r0, slope, c);
                int b = V.Count; Ring(y1, r1, slope, c);
                Band(a, b);
                int under = V.Count; Ring(y0, r0, Vector3.down, c);
                V.Add(new Vector3(0, y0, 0)); N.Add(Vector3.down); C.Add(c);
                for (int i = 0; i < Sides; i++) T.AddRange(new[] { under + i, under + (i + 1) % Sides, under + Sides });
            }

            /// <summary>an ellipsoid spanning y0..y1 with radius r</summary>
            public void Ellipsoid(float y0, float y1, float r, Color c)
            {
                const int rings = 6;
                float mid = (y0 + y1) / 2, half = (y1 - y0) / 2;
                int first = V.Count;
                for (int k = 0; k <= rings; k++)
                {
                    float t = Mathf.PI * k / rings, sy = -Mathf.Cos(t), sr = Mathf.Sin(t);
                    Ring(mid + sy * half, Mathf.Max(1e-3f, sr) * r, new Vector3(sr / r, sy / half, 0), c);
                }
                for (int k = 0; k < rings; k++) Band(first + k * Sides, first + (k + 1) * Sides);
            }

            public Mesh Mesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetTriangles(T, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        static Color Lin(uint rgb, float a)
        {
            var c = new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f).linear;
            c.a = a;
            return c;
        }

        public static Mesh Build(int species)
        {
            var s = TreeKit.All[species];
            var b = new Builder();
            Color crown = Lin(s.Needles, 1), bark = Lin(s.Bark, 0);
            float cb = s.CrownBase, trunk = s.Trunk * (s.Form == TreeKit.Form.Snag ? 1.5f : 1);
            bool bare = s.Form == TreeKit.Form.Bare || s.Form == TreeKit.Form.Snag;
            b.Cone(-0.05f, bare ? 1f : Mathf.Max(cb, 0.6f), trunk, trunk * (bare ? 0.25f : 0.6f), bark);
            switch (s.Form)
            {
                case TreeKit.Form.Cone: // spruce, Douglas-fir, hemlock: three tiers, widest at the bottom
                    b.Cone(cb, cb + (1 - cb) * 0.55f, 0.8f, 0.35f, crown);
                    b.Cone(cb + (1 - cb) * 0.35f, cb + (1 - cb) * 0.8f, 0.6f, 0.15f, crown);
                    b.Cone(cb + (1 - cb) * 0.65f, 1f, 0.38f, 0f, crown);
                    break;
                case TreeKit.Form.Spire: // subalpine fir: narrow, two tiers
                    b.Cone(cb, cb + (1 - cb) * 0.65f, 0.8f, 0.4f, crown);
                    b.Cone(cb + (1 - cb) * 0.45f, 1f, 0.55f, 0f, crown);
                    break;
                case TreeKit.Form.Tuft: // lodgepole: a narrow spire on top of a bare stem
                    b.Cone(cb - 0.15f, 0.8f, 0.75f, 0.35f, crown);
                    b.Cone(0.7f, 1f, 0.45f, 0f, crown);
                    break;
                case TreeKit.Form.Mound: // krummholz: a low wide mat
                    b.Ellipsoid(-0.2f, 1f, 1f, crown);
                    break;
                case TreeKit.Form.Round: // limber pine
                    b.Ellipsoid(cb, 1f, 1f, crown);
                    break;
                case TreeKit.Form.Bare: // aspen, bare hardwood: a thin grey twig crown
                    b.Ellipsoid(cb - 0.1f, 1f, 0.45f, crown);
                    break;
            }
            return b.Mesh(s.Name);
        }

        /// <summary>the impostor quad: x -1..1 across the crown, y 0..1 up the tree</summary>
        public static Mesh Quad()
        {
            var m = new Mesh { name = "impostor" };
            m.SetVertices(new List<Vector3> { new Vector3(-1, 0, 0), new Vector3(1, 0, 0), new Vector3(-1, 1, 0), new Vector3(1, 1, 0) });
            m.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) });
            m.SetTriangles(new[] { 0, 2, 1, 1, 2, 3 }, 0);
            return m;
        }
    }
}

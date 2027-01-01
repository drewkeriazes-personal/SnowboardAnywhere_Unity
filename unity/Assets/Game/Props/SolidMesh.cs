using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>boxes, rods and sheets anywhere in Unity space gathered into one mesh, each face painted from a place in an atlas</summary>
    sealed class SolidMesh
    {
        readonly List<Vector3> _pos = new List<Vector3>(), _nrm = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<int> _tri = new List<int>();

        /// <summary>a flat sheet from its foot's left corner, `right` across and `up` high as seen from its face</summary>
        public void Sheet(Vector3 foot, Vector3 right, Vector3 up, Rect uv) => Quad(foot, foot + up, foot + up + right, foot + right, uv);

        /// <summary>four corners as seen from its face: the left's foot and top, then the right's top and foot</summary>
        public void Quad(Vector3 left, Vector3 leftTop, Vector3 rightTop, Vector3 right, Rect uv)
        {
            int o = _pos.Count;
            var n = Vector3.Cross(leftTop - left, right - left).normalized;
            _pos.Add(left); _pos.Add(leftTop); _pos.Add(rightTop); _pos.Add(right);
            _uv.Add(new Vector2(uv.xMin, uv.yMin)); _uv.Add(new Vector2(uv.xMin, uv.yMax));
            _uv.Add(new Vector2(uv.xMax, uv.yMax)); _uv.Add(new Vector2(uv.xMax, uv.yMin));
            for (int i = 0; i < 4; i++) _nrm.Add(n);
            _tri.AddRange(new[] { o, o + 1, o + 2, o, o + 2, o + 3 });
        }

        /// <summary>a sheet seen from both sides, its picture mirrored from behind</summary>
        public void TwoSided(Vector3 foot, Vector3 right, Vector3 up, Rect uv)
        {
            Sheet(foot, right, up, uv);
            Sheet(foot + right, -right, up, new Rect(uv.xMax, uv.yMin, -uv.width, uv.height));
        }

        /// <summary>
        /// a box about `centre` with full edges `right`, `up` and `deep` (away from the reader): `face` on its near side,
        /// `rest` on the others
        /// </summary>
        public void Box(Vector3 centre, Vector3 right, Vector3 up, Vector3 deep, Rect face, Rect rest)
        {
            Vector3 r = right / 2, u = up / 2, d = deep / 2;
            Sheet(centre - r - u - d, right, up, face);
            Sheet(centre + r - u + d, -right, up, rest);
            Sheet(centre - r - u + d, -deep, up, rest);
            Sheet(centre + r - u - d, deep, up, rest);
            Sheet(centre - r + u - d, right, deep, rest);
            Sheet(centre - r - u + d, right, -deep, rest);
        }

        /// <summary>a round plate about `centre`, its near face the picture `face` and its rim and back `rest`</summary>
        public void Disc(Vector3 centre, Vector3 right, Vector3 up, Vector3 deep, float radius, int sides, Rect face, Vector2 rest)
        {
            Rod(centre - deep / 2, centre + deep / 2, radius, sides, rest, true);
            int c = Vert(centre - deep / 2, -deep.normalized, face.center);
            for (int i = 0; i <= sides; i++)
            {
                float a = 2 * Mathf.PI * i / sides, x = Mathf.Cos(a), y = Mathf.Sin(a);
                Vert(centre - deep / 2 + (right * x + up * y) * radius, -deep.normalized,
                    face.center + new Vector2(x * face.width, y * face.height) / 2);
                if (i > 0) _tri.AddRange(new[] { c, c + 1 + i, c + i });
            }
        }

        /// <summary>a round rod from a to b with `sides` sides, its far end closed when `cap`</summary>
        public void Rod(Vector3 a, Vector3 b, float radius, int sides, Vector2 uv, bool cap = false)
        {
            var axis = (b - a).normalized;
            var x = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var y = Vector3.Cross(axis, x);
            int o = _pos.Count;
            for (int i = 0; i <= sides; i++)
            {
                float t = 2 * Mathf.PI * i / sides;
                var n = x * Mathf.Cos(t) + y * Mathf.Sin(t);
                Vert(a + n * radius, n, uv); Vert(b + n * radius, n, uv);
                if (i == sides) break;
                int k = o + 2 * i;
                _tri.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
            }
            if (!cap) return;
            int c = Vert(b, axis, uv);
            for (int i = 0; i <= sides; i++) Vert(_pos[o + 2 * i + 1], axis, uv);
            for (int i = 0; i < sides; i++) _tri.AddRange(new[] { c, c + 1 + i, c + 2 + i });
        }

        /// <summary>
        /// a smooth curved sheet: `at` gives its points, u 0..1 to the right and v 0..1 up as seen from its face. It is read a
        /// little past u's ends for the shading there, so a closed ring meets itself without a seam
        /// </summary>
        public void Patch(int across, int up, Func<float, float, Vector3> at, Vector2 uv)
        {
            const float Step = 0.004f;
            int o = _pos.Count;
            for (int j = 0; j <= up; j++)
                for (int i = 0; i <= across; i++)
                {
                    float u = i / (float)across, v = j / (float)up, inner = Mathf.Clamp(v, 0.02f, 0.98f); // a pole has no slope across
                    var n = Vector3.Cross(at(u, inner + Step) - at(u, inner - Step), at(u + Step, inner) - at(u - Step, inner));
                    Vert(at(u, v), (n * 1e6f).normalized, uv); // Unity calls a short vector zero, and a bulb's steps are short
                    if (i == across || j == up) continue;
                    int k = o + j * (across + 1) + i;
                    _tri.AddRange(new[] { k, k + across + 1, k + across + 2, k, k + across + 2, k + 1 });
                }
        }

        int Vert(Vector3 p, Vector3 n, Vector2 uv) { _pos.Add(p); _nrm.Add(n); _uv.Add(uv); return _pos.Count - 1; }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = _pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(_pos); m.SetNormals(_nrm); m.SetUVs(0, _uv); m.SetTriangles(_tri, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}

using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The park's rails and boxes as drawn (FEAT-555), one mesh each, built from their <see cref="JibShape"/> so the
    /// drawn top is the one the board grinds. A rail is a round steel tube in park paint with the paint worn to bare steel
    /// along its top where boards slide, its uphill end bent down into the snow ramp, on square posts in its paint sunk into the deck.
    /// A box is a white plastic top with steel coping along both edges and a painted skirt down into the snow. Looks from
    /// park photos: a painted flat-down rail and flat bar on short legs, ends in the snow (RIT Freeze Fest 2019 rail jam),
    /// and a coping-edged box with a dark skirt and buried ends (Timberline S-rail, Wikimedia Commons).
    /// </summary>
    public sealed class ParkJibs
    {
        const int RailSides = 12;
        /// <summary>post section (m), spacing along the feature (m), and how deep posts and skirts sink under the deck</summary>
        const float PostW = 0.06f, PostEvery = 2.5f, Sink = 0.35f;
        /// <summary>the box's top plate thickness and its coping's angle section (m)</summary>
        const float Plate = 0.03f, Coping = 0.035f;
        /// <summary>the uphill end's bend into the ramp: back along the line and down from the top (m)</summary>
        const float NoseBack = 0.35f, NoseDown = 0.3f;

        /// <summary>
        /// park paint as the photos show it: red, yellow, orange and blue rails; a box's skirt dark with its coping in a park
        /// colour (the Timberline box's orange coping over a black skirt)
        /// </summary>
        static readonly string[] RailPaint = { "#c8282c", "#f0b81c", "#e8641c", "#2f63c0" };
        static readonly string[] SkirtPaint = { "#2a3d63", "#3a3b3e", "#a32b22" };
        static readonly string[] CopingPaint = { "#e8641c", "#f0b81c", "#c8282c" };

        public readonly GameObject root = new GameObject("park jibs");
        static Material _worn, _plastic;
        static readonly Dictionary<string, Material> _paint = new Dictionary<string, Material>();

        public ParkJibs(IReadOnlyList<JibShape> jibs)
        {
            for (int i = 0; i < jibs.Count; i++)
            {
                var j = jibs[i];
                var origin = WorldFrame.ToUnity(j.X, j.Y, j.TopAt(0, out _));
                var b = new Builder(j, origin);
                if (j.Type == JibType.Rail) b.Rail(); else b.Box();
                var mesh = b.ToMesh($"{j.Type} {i}");
                var mats = j.Type == JibType.Rail
                    ? new[] { Paint(RailPaint[Pick(j, RailPaint.Length)]), Worn }
                    : new[] { Paint(SkirtPaint[Pick(j, SkirtPaint.Length)]), Plastic, Paint(CopingPaint[Pick(j, CopingPaint.Length, 1)]) };
                var go = PropMaterial.Part(root.transform, mesh.name, mesh, true, mats);
                go.transform.localPosition = origin;
            }
        }

        /// <summary>a paint picked from the feature's place, so a park's colours stay put from run to run</summary>
        static int Pick(JibShape j, int n, int salt = 0) =>
            (int)((uint)(Math.Floor(j.X) * 73856093 + Math.Floor(j.Y) * 19349663 + salt * 83492791) % (uint)n);

        /// <summary>enamel over steel: a dielectric coat, so not metallic, with a soft gloss</summary>
        static Material Paint(string hex) =>
            _paint.TryGetValue(hex, out var m) ? m : _paint[hex] = PropMaterial.Lit("jib paint " + hex, hex, 0.45f, 0);
        static Material Worn => _worn ??= PropMaterial.Lit("jib worn steel", "#b7bbbf", 0.3f, 1);
        /// <summary>HDPE: off-white, a soft sheen, scuffed</summary>
        static Material Plastic => _plastic ??= PropMaterial.Lit("jib top", "#e4e3dc", 0.5f, 0);

        /// <summary>one jib's mesh in Unity space about `origin` (its uphill end's top): paint, then the top (worn steel or plastic), then a box's coping</summary>
        sealed class Builder
        {
            readonly JibShape _j;
            readonly Vector3 _origin;
            readonly List<Vector3> _pos = new List<Vector3>(), _nrm = new List<Vector3>();
            readonly List<int>[] _tris = { new List<int>(), new List<int>(), new List<int>() };

            public Builder(JibShape j, Vector3 origin) { _j = j; _origin = origin; }

            /// <summary>the point `t` m right of the line at plan distance `s`, `dz` m over the top there (clamped to the feature)</summary>
            Vector3 At(double s, double t, double dz)
            {
                _j.Point(s, t, out double x, out double y);
                double top = _j.TopAt(Math.Max(0, Math.Min(_j.PlanLength, s)), out _);
                return WorldFrame.ToUnity(x, y, top + dz) - _origin;
            }

            /// <summary>the plan distances to sweep at: every kink, and every 25 cm between for the stand's rise</summary>
            List<double> Samples()
            {
                var s = new List<double>();
                for (double d = 0; d < _j.PlanLength; d += 0.25) s.Add(d);
                foreach (double b in _j.Breaks) s.Add(b);
                s.Sort();
                for (int i = s.Count - 1; i > 0; i--) if (s[i] - s[i - 1] < 1e-3) s.RemoveAt(i);
                return s;
            }

            Vector3 Right => WorldFrame.Dir(Math.Cos(_j.Heading), -Math.Sin(_j.Heading), 0);

            public void Rail()
            {
                var line = new List<Vector3> { At(-NoseBack, 0, -NoseDown - RailR) };
                foreach (double s in Samples()) line.Add(At(s, 0, -RailR));
                line.Add(At(_j.PlanLength, 0, -RailR));
                Tube(line);
                for (double s = 0.5; s < _j.PlanLength - 0.2; s += PostEvery) RailPost(s);
                RailPost(_j.PlanLength - 0.15);
            }

            void RailPost(double s)
            {
                float down = (float)_j.StandAt(s) + Sink;
                var top = At(s, 0, -RailR);
                Cuboid(0, top + Vector3.down * (down / 2), Right * PostW, Vector3.up * down, Fwd(s) * PostW);
            }

            Vector3 Fwd(double s) => (At(s + 0.05, 0, 0) - At(s - 0.05, 0, 0)).normalized;

            float RailR => (float)_j.HalfTop;

            /// <summary>a round tube through `line`: paint below, worn bare steel over the top third</summary>
            void Tube(List<Vector3> line)
            {
                var right = Right;
                int start = _pos.Count;
                for (int i = 0; i < line.Count; i++)
                {
                    var a = line[Math.Max(0, i - 1)];
                    var b = line[Math.Min(line.Count - 1, i + 1)];
                    var t = (b - a).normalized;
                    var up = Vector3.Cross(t, right).normalized;
                    if (up.y < 0) up = -up;
                    for (int k = 0; k <= RailSides; k++)
                    {
                        double ang = 2 * Math.PI * k / RailSides;
                        var n = right * (float)Math.Sin(ang) + up * (float)Math.Cos(ang);
                        _pos.Add(line[i] + n * RailR); _nrm.Add(n);
                    }
                }
                int ring = RailSides + 1;
                for (int i = 0; i < line.Count - 1; i++)
                    for (int k = 0; k < RailSides; k++)
                    {
                        int a = start + i * ring + k, b = a + 1, c = a + ring, d = c + 1;
                        // the top third (the faces either side of straight up) is worn to steel
                        bool top = k < 2 || k >= RailSides - 2;
                        var tris = _tris[top ? 1 : 0];
                        Wind(tris, a, c, b, _pos[a] + _nrm[a]);
                        Wind(tris, b, c, d, _pos[b] + _nrm[b]);
                    }
                Cap(line[line.Count - 1], (line[line.Count - 1] - line[line.Count - 2]).normalized, right);
            }

            void Cap(Vector3 c, Vector3 n, Vector3 right)
            {
                var up = Vector3.Cross(n, right).normalized;
                int center = Vert(c, n);
                int first = _pos.Count;
                for (int k = 0; k <= RailSides; k++)
                {
                    double ang = 2 * Math.PI * k / RailSides;
                    Vert(c + (right * (float)Math.Sin(ang) + up * (float)Math.Cos(ang)) * RailR, n);
                }
                for (int k = 0; k < RailSides; k++) Wind(_tris[1], center, first + k, first + k + 1, c + n);
            }

            public void Box()
            {
                float half = (float)_j.HalfTop;
                var samples = Samples();
                for (int i = 0; i < samples.Count - 1; i++)
                {
                    double s0 = samples[i], s1 = samples[i + 1];
                    var up = Vector3.up;
                    // the plastic top, and its plate edge
                    Quad(1, At(s0, -half, 0), At(s1, -half, 0), At(s1, half, 0), At(s0, half, 0), up);
                    // the coping, an angle along each edge: its top and its outer face
                    foreach (int side in new[] { -1, 1 })
                    {
                        var outward = Right * side;
                        double tIn = side * (half - 0.01), tOut = side * (half + Coping - 0.01);
                        Quad(2, At(s0, tIn, 0.005), At(s1, tIn, 0.005), At(s1, tOut, 0.005), At(s0, tOut, 0.005), up);
                        Quad(2, At(s0, tOut, 0.005), At(s1, tOut, 0.005), At(s1, tOut, -Coping), At(s0, tOut, -Coping), outward);
                        // the skirt down into the snow, set in under the coping
                        double tSk = side * (half + 0.005);
                        double b0 = -(_j.StandAt(s0) + Sink), b1 = -(_j.StandAt(s1) + Sink);
                        Quad(0, At(s0, tSk, -Coping), At(s1, tSk, -Coping), At(s1, tSk, b1), At(s0, tSk, b0), outward);
                    }
                }
                // the end faces: the buried nose and the open tail, painted
                foreach (double s in new[] { 0.0, _j.PlanLength })
                {
                    var outward = (s == 0 ? -1 : 1) * Fwd(s);
                    double tOut = half + Coping, bottom = -(_j.StandAt(s) + Sink);
                    Quad(0, At(s, -tOut, 0.005), At(s, tOut, 0.005), At(s, tOut, bottom), At(s, -tOut, bottom), outward);
                }
                for (double s = 0.6; s < _j.PlanLength - 0.2; s += PostEvery)
                {
                    float down = (float)_j.StandAt(s) + Sink;
                    Cuboid(2, At(s, 0, -Plate) + Vector3.down * (down / 2), Right * (2 * half - 0.05f), Vector3.up * down, Fwd(s) * PostW);
                }
            }

            int Vert(Vector3 p, Vector3 n) { _pos.Add(p); _nrm.Add(n); return _pos.Count - 1; }

            /// <summary>a flat quad (a, b, c, d round its edge) with its face toward `outward`</summary>
            void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
            {
                var n = Vector3.Cross(b - a, d - a).normalized;
                if (Vector3.Dot(n, outward) < 0) n = -n;
                int ia = Vert(a, n), ib = Vert(b, n), ic = Vert(c, n), id = Vert(d, n);
                var o = a + n;
                Wind(_tris[sub], ia, ib, ic, o);
                Wind(_tris[sub], ia, ic, id, o);
            }

            /// <summary>a box round `c` with half-edges `x`, `y`, `z` (full edges given), its faces out</summary>
            void Cuboid(int sub, Vector3 c, Vector3 x, Vector3 y, Vector3 z)
            {
                x /= 2; y /= 2; z /= 2;
                foreach (var (n, u, v) in new[] { (x, y, z), (-x, y, z), (z, x, y), (-z, x, y), (y, x, z), (-y, x, z) })
                {
                    var f = c + n;
                    Quad(sub, f - u - v, f + u - v, f + u + v, f - u + v, n);
                }
            }

            /// <summary>a triangle wound clockwise seen from `outside` (Unity's front face)</summary>
            void Wind(List<int> tris, int a, int b, int c, Vector3 outside)
            {
                var n = Vector3.Cross(_pos[b] - _pos[a], _pos[c] - _pos[a]);
                bool front = Vector3.Dot(n, outside - _pos[a]) > 0;
                tris.Add(a);
                if (front) { tris.Add(b); tris.Add(c); } else { tris.Add(c); tris.Add(b); }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = _pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(_pos); m.SetNormals(_nrm);
                int used = _tris.Length;
                while (used > 1 && _tris[used - 1].Count == 0) used--; // a rail draws no coping: one material per submesh
                m.subMeshCount = used;
                for (int i = 0; i < used; i++) m.SetTriangles(_tris[i], i);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}

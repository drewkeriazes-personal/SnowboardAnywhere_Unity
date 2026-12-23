using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The park's rails and boxes as drawn (FEAT-555), one mesh each, built from their <see cref="JibShape"/> so the
    /// drawn top is the one the board grinds. A rail is a round steel tube, a flat bar or two tubes side by side, in park paint
    /// worn to bare steel along its top where boards slide, its uphill end bent down into the snow ramp, on square posts sunk
    /// into the deck. A tube is one fat pipe lying in the snow. A box is a white plastic top on a black steel frame with
    /// painted panels between its posts, down into the snow. Looks from park photos: a painted flat-down rail and flat bar on
    /// short legs, ends in the snow (RIT Freeze Fest 2019 rail jam, Wikimedia Commons); boxes with blue and red panels in black
    /// frames, and a weathered steel pipe half in the snow (rabbithill.com, terrain park).
    /// </summary>
    public sealed class ParkJibs
    {
        const int RailSides = 12, TubeSides = 28;
        /// <summary>a double rail's pipes, and a flat bar's depth (m)</summary>
        const float PipeR = 0.03f, BarDeep = 0.05f;
        /// <summary>post section (m), spacing along the feature (m), and how deep posts and skirts sink under the deck</summary>
        const float PostW = 0.06f, PostEvery = 2.5f, Sink = 0.35f;
        /// <summary>the box's top plate thickness and the sections of its coping and its frame (m)</summary>
        const float Plate = 0.03f, Coping = 0.035f, FrameW = 0.05f;
        /// <summary>the uphill end's bend into the ramp: back along the line and down from the top (m)</summary>
        const float NoseBack = 0.35f, NoseDown = 0.3f;

        /// <summary>
        /// park paint as the photos show it: red, yellow, orange and blue rails; a box's panels blue or red in a black frame; a
        /// tube bare weathered steel or red
        /// </summary>
        static readonly string[] RailPaint = { "#c8282c", "#f0b81c", "#e8641c", "#2f63c0" };
        static readonly string[] PanelPaint = { "#2467b0", "#b8322a", "#2f8fc8" };
        static readonly string[] TubePaint = { "#6e5d50", "#a8302a" };
        const string FramePaint = "#26272a";

        public readonly GameObject root = new GameObject("park jibs");
        static Material _worn, _plastic;
        static readonly Dictionary<string, Material> _paint = new Dictionary<string, Material>();

        /// <param name="heroes">draw the first flat bar in real materials (-heroes), for its look to be judged before the rest get it</param>
        public ParkJibs(IReadOnlyList<JibShape> jibs, bool heroes = false)
        {
            for (int i = 0; i < jibs.Count; i++)
            {
                var j = jibs[i];
                var origin = WorldFrame.ToUnity(j.X, j.Y, j.TopAt(0, out _));
                if (heroes && j.Type == JibType.Rail && j.Top == RailTop.FlatBar)
                {
                    heroes = false;
                    var bar = BuiltLook.ToMesh(RailKit.FlatBar(j, (j.X, j.Y, j.TopAt(0, out _))), $"hero rail {i}");
                    PropMaterial.Part(root.transform, bar.name, bar, true, BuiltLook.Material).transform.localPosition = origin;
                    continue;
                }
                var b = new Builder(j, origin);
                if (j.Type == JibType.Rail) b.Rail(); else b.Box();
                var mesh = b.ToMesh($"{j.Type} {i}");
                var paint = j.Type == JibType.Box ? PanelPaint : j.Top == RailTop.Tube ? TubePaint : RailPaint;
                var coat = Paint(paint[Pick(j, paint.Length)]);
                var mats = j.Type == JibType.Rail ? new[] { coat, Worn } : new[] { coat, Plastic, Paint(FramePaint) };
                var go = PropMaterial.Part(root.transform, mesh.name, mesh, true, mats);
                go.transform.localPosition = origin;
            }
        }

        /// <summary>a paint picked from the feature's place, so a park's colours stay put from run to run</summary>
        static int Pick(JibShape j, int n) => (int)((uint)(long)(Math.Floor(j.X) * 73856093 + Math.Floor(j.Y) * 19349663) % (uint)n);

        /// <summary>enamel over steel: a dielectric coat, so not metallic, with a soft gloss</summary>
        static Material Paint(string hex) =>
            _paint.TryGetValue(hex, out var m) ? m : _paint[hex] = PropMaterial.Lit("jib paint " + hex, hex, 0.45f, 0);
        static Material Worn => _worn ??= PropMaterial.Lit("jib worn steel", "#b7bbbf", 0.3f, 1);
        /// <summary>HDPE: off-white, a soft sheen, scuffed</summary>
        static Material Plastic => _plastic ??= PropMaterial.Lit("jib top", "#e4e3dc", 0.5f, 0);

        /// <summary>one jib's mesh in Unity space about `origin` (its uphill end's top): paint, the worn or plastic top, a box's frame</summary>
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
                float half = (float)_j.HalfTop, under = half;
                switch (_j.Top)
                {
                    case RailTop.Tube: // it lies in the snow: no posts, and only a strip along the top is worn
                        Tube(Line(0, half), half, TubeSides, 1);
                        return;
                    case RailTop.FlatBar:
                        Bar(half);
                        under = BarDeep / 2;
                        break;
                    case RailTop.Double:
                        foreach (int side in new[] { -1, 1 }) Tube(Line(side * (half - PipeR), PipeR), PipeR, RailSides, 2);
                        under = PipeR;
                        break;
                    default:
                        Tube(Line(0, half), half, RailSides, 2);
                        break;
                }
                for (double s = 0.5; s < _j.PlanLength - 0.2; s += PostEvery) RailPost(s, under);
                RailPost(_j.PlanLength - 0.15, under);
            }

            /// <summary>a tube's middle, `r` under the top and `t` to the right, its uphill end bent down into the ramp</summary>
            List<Vector3> Line(double t, double r)
            {
                var line = new List<Vector3> { At(-NoseBack, t, -NoseDown - r) };
                foreach (double s in Samples()) line.Add(At(s, t, -r));
                line.Add(At(_j.PlanLength, t, -r));
                return line;
            }

            void RailPost(double s, float under)
            {
                float down = (float)_j.StandAt(s) + Sink;
                var top = At(s, 0, -under);
                Cuboid(0, top + Vector3.down * (down / 2), Right * PostW, Vector3.up * down, Fwd(s) * PostW);
                if (_j.Top == RailTop.Double) Cuboid(0, top, Right * (float)(2 * (_j.HalfTop - PipeR)), Vector3.up * 0.03f, Fwd(s) * PostW);
            }

            Vector3 Fwd(double s) => (At(s + 0.05, 0, 0) - At(s - 0.05, 0, 0)).normalized;

            /// <summary>a flat steel bar: worn on top, paint on its sides, its end closed</summary>
            void Bar(float half)
            {
                List<Vector3> l = Line(-half, 0), r = Line(half, 0);
                var deep = Vector3.down * BarDeep;
                int n = l.Count - 1;
                for (int i = 0; i < n; i++)
                {
                    if ((l[i + 1] - l[i]).sqrMagnitude < 1e-8f) continue;
                    Quad(i == 0 ? 0 : 1, l[i], l[i + 1], r[i + 1], r[i], Vector3.up); // no board slides on the bent end
                    Quad(0, l[i], l[i + 1], l[i + 1] + deep, l[i] + deep, -Right);
                    Quad(0, r[i], r[i + 1], r[i + 1] + deep, r[i] + deep, Right);
                    Quad(0, l[i] + deep, l[i + 1] + deep, r[i + 1] + deep, r[i] + deep, Vector3.down);
                }
                Quad(0, l[n], r[n], r[n] + deep, l[n] + deep, Fwd(_j.PlanLength));
            }

            /// <summary>a round tube of radius `r` through `line`: paint, worn to bare steel `worn` faces either side of its top</summary>
            void Tube(List<Vector3> line, float r, int sides, int worn)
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
                    for (int k = 0; k <= sides; k++)
                    {
                        double ang = 2 * Math.PI * k / sides;
                        var n = right * (float)Math.Sin(ang) + up * (float)Math.Cos(ang);
                        _pos.Add(line[i] + n * r); _nrm.Add(n);
                    }
                }
                int ring = sides + 1;
                for (int i = 0; i < line.Count - 1; i++)
                    for (int k = 0; k < sides; k++)
                    {
                        int a = start + i * ring + k, b = a + 1, c = a + ring, d = c + 1;
                        bool top = k < worn || k >= sides - worn;
                        var tris = _tris[top ? 1 : 0];
                        Wind(tris, a, c, b, _pos[a] + _nrm[a]);
                        Wind(tris, b, c, d, _pos[b] + _nrm[b]);
                    }
                Cap(line[line.Count - 1], Fwd(_j.PlanLength), right, r, sides);
            }

            void Cap(Vector3 c, Vector3 n, Vector3 right, float r, int sides)
            {
                var up = Vector3.Cross(n, right).normalized;
                int center = Vert(c, n);
                int first = _pos.Count;
                for (int k = 0; k <= sides; k++)
                {
                    double ang = 2 * Math.PI * k / sides;
                    Vert(c + (right * (float)Math.Sin(ang) + up * (float)Math.Cos(ang)) * r, n);
                }
                for (int k = 0; k < sides; k++) Wind(_tris[0], center, first + k, first + k + 1, c + n);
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
                // the end faces: the buried nose and the open tail, a panel in its frame
                foreach (double s in new[] { 0.0, _j.PlanLength })
                {
                    var outward = (s == 0 ? -1 : 1) * Fwd(s);
                    double tOut = half + 0.005, bottom = -(_j.StandAt(s) + Sink);
                    Quad(0, At(s, -tOut, 0), At(s, tOut, 0), At(s, tOut, bottom), At(s, -tOut, bottom), outward);
                    Cuboid(2, At(s, 0, 0.005 - Coping / 2), Right * (2 * (half + Coping)), Vector3.up * Coping, Fwd(s) * Coping);
                    foreach (int side in new[] { -1, 1 }) Post(s, side * half, FrameW);
                }
                for (double s = PostEvery; s < _j.PlanLength - PostEvery / 2; s += PostEvery) Post(s, 0, 2 * half + FrameW);
            }

            /// <summary>the box's frame at `s`, `wide` across: a post, or a hoop that shows as one each side</summary>
            void Post(double s, double t, float wide)
            {
                float down = (float)_j.StandAt(s) + Sink;
                Cuboid(2, At(s, t, -Plate) + Vector3.down * (down / 2), Right * wide, Vector3.up * down, Fwd(s) * FrameW);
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

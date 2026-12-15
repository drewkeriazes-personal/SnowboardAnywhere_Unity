using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// The mazes' meshes: posts, rope beams, painted lines and the name board, one mesh per maze under <see cref="Root"/>.
    /// </summary>
    public sealed partial class LiftLines
    {
        static readonly Color C_POST = new Color(0.18f, 0.19f, 0.21f), C_OUTER = new Color(0.95f, 0.45f, 0.08f),
            C_INNER = new Color(0.12f, 0.33f, 0.75f), C_LOAD = new Color(0.1f, 0.25f, 0.7f), C_WAIT = new Color(0.8f, 0.12f, 0.1f);

        public readonly GameObject Root = new GameObject("lift lines");
        readonly Material mat = NewMaterial();

        public LiftLines(PackStream stream, IReadOnlyList<LiftRuntime> lifts, LiftLineColliders colliders, Transform parent)
            : this(stream, lifts, colliders)
        {
            Root.transform.SetParent(parent, false);
        }

        static Material NewMaterial()
        {
            var m = new Material(Resources.Load<Shader>("Lift"));
            m.SetFloat("_Metallic", 0);
            m.SetFloat("_Smoothness", 0.2f);
            return m;
        }

        partial void ShowMeshes(bool on) => Root.SetActive(on);

        partial void Draw(Maze m, List<RopeLine> ropes)
        {
            var pos = new List<Vector3>();
            var nor = new List<Vector3>();
            var col = new List<Color>();
            var idx = new List<int>();
            var origin = WorldFrame.ToUnity(m.bx, m.by, Ground(m.bx, m.by));
            Func<double, double, double> G = GroundOrDem;
            // a box stretched from p to q (pack x, y, z), w wide and h tall, on its base
            void Beam(double[] p, double[] q, double w, double h, Color c)
            {
                double dx = q[0] - p[0], dy = q[1] - p[1], dz = q[2] - p[2];
                double dLen = Geom2D.Length(dx, dy), l = dLen > 0 ? dLen : 1e-6, sx = -dy / l * w / 2, sy = dx / l * w / 2;
                var v = new[]
                {
                    new[] { p[0] - sx, p[1] - sy, p[2] }, new[] { p[0] + sx, p[1] + sy, p[2] },
                    new[] { q[0] + sx, q[1] + sy, q[2] }, new[] { q[0] - sx, q[1] - sy, q[2] },
                };
                var top = v.Select(a => new[] { a[0], a[1], a[2] + h }).ToArray();
                var faces = new (double[][] quad, double[] n)[]
                {
                    (new[] { top[0], top[1], top[2], top[3] }, new double[] { 0, 0, 1 }),
                    (new[] { v[1], v[2], top[2], top[1] }, new[] { -dy / l, dx / l, 0 }),
                    (new[] { v[3], v[0], top[0], top[3] }, new[] { dy / l, -dx / l, 0 }),
                    (new[] { v[0], v[1], top[1], top[0] }, new[] { -dx / l, -dy / l, -dz / l }),
                    (new[] { v[2], v[3], top[3], top[2] }, new[] { dx / l, dy / l, dz / l }),
                };
                foreach (var (quad, n) in faces)
                {
                    int i0 = pos.Count;
                    foreach (var a in quad)
                    {
                        pos.Add(WorldFrame.ToUnity(a[0], a[1], a[2]) - origin);
                        nor.Add(WorldFrame.Dir(n));
                        col.Add(c);
                    }
                    // TS winds these counter-clockwise in three.js space; Unity's mirrored z reverses them
                    idx.AddRange(new[] { i0, i0 + 2, i0 + 1, i0, i0 + 3, i0 + 2 });
                }
            }
            void Post(double x, double y)
            {
                double z = G(x, y);
                Beam(new[] { x - 0.04, y, z - 0.3 }, new[] { x + 0.04, y, z - 0.3 }, 0.08, ROPE_H + 0.35, C_POST);
            }
            // a rope along the points on a post at each, sagging between them (its walls are the core's AddWalls)
            void Rope(IList<double[]> pts, Color c, bool wide)
            {
                double px = pts[0][0], py = pts[0][1], pz = G(px, py) + ROPE_H;
                Post(px, py);
                for (int i = 1; i < pts.Count; i++)
                {
                    double x = pts[i][0], y = pts[i][1], z = G(x, y) + ROPE_H;
                    Post(x, y);
                    // three pieces per span, the middle 0.12 m lower
                    double mx = (px + x) / 2, my = (py + y) / 2, mz = (pz + z) / 2 - 0.12;
                    var q1 = new[] { px + (mx - px) * 0.5, py + (my - py) * 0.5, (pz + mz) / 2 - 0.04 };
                    var q2 = new[] { mx + (x - mx) * 0.5, my + (y - my) * 0.5, (mz + z) / 2 - 0.04 };
                    var e = new[] { x, y, z };
                    foreach (var (s, f) in new[] { (new[] { px, py, pz }, q1), (q1, q2), (q2, e) })
                        Beam(s, f, wide ? 0.04 : 0.025, wide ? 0.08 : 0.025, c);
                    px = x; py = y; pz = z;
                }
            }
            foreach (var r in ropes) Rope(r.Points, r.Outer ? C_OUTER : C_INNER, r.Outer);
            var p = m.path;
            double halfW = m.halfW;
            // painted lines on the snow: red "wait here" at the stop line, blue "load here" where the chair comes
            void Paint(double s, Color c)
            {
                var a = p.At(s, -halfW - 0.5);
                var b = p.At(s, halfW + 0.5);
                Beam(new[] { a[0], a[1], G(a[0], a[1]) + 0.03 }, new[] { b[0], b[1], G(b[0], b[1]) + 0.03 }, 0.35, 0.01, c);
            }
            Paint(0, C_WAIT);
            Paint(-STOP, C_LOAD);
            var mesh = new Mesh
            {
                name = $"lift line {m.lift.feature.Name}",
                indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16,
            };
            mesh.SetVertices(pos);
            mesh.SetNormals(nor);
            mesh.SetColors(col);
            mesh.SetTriangles(idx, 0);
            var go = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(Root.transform, false);
            go.transform.position = origin;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            Sign(m, p.At(0, halfW + 1.2), G);
        }

        /// <summary>the lift's name board on two posts at the front corner of the maze, facing back down the line</summary>
        void Sign(Maze m, double[] p, Func<double, double, double> G)
        {
            string name = m.lift.feature.Name ?? "Chairlift";
            double z = G(p[0], p[1]);
            var board = Primitive(PrimitiveType.Quad, new Color(0.17f, 0.11f, 0.07f));
            board.name = $"lift sign {name}";
            board.transform.position = WorldFrame.ToUnity(p[0], p[1], z + 1.9);
            // a quad faces -z; turned to face back down the line, toward riders arriving
            board.transform.rotation = Quaternion.Euler(0, (float)(Math.Atan2(m.ux, m.uy) * 180 / Math.PI), 0);
            board.transform.localScale = new Vector3(2.4f, 0.6f, 1);
            var text = new GameObject("name", typeof(TextMesh)).GetComponent<TextMesh>();
            text.transform.SetParent(board.transform, false);
            text.transform.localPosition = new Vector3(0, 0, -0.01f);
            text.transform.localScale = new Vector3(1 / 2.4f, 1 / 0.6f, 1) * 0.05f;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
            text.text = name;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 48;
            text.characterSize = Math.Min(1f, 40f / Math.Max(1, name.Length));
            text.color = new Color(0.96f, 0.92f, 0.82f);
            for (int s = -1; s <= 1; s += 2)
            {
                var leg = Primitive(PrimitiveType.Cube, C_POST);
                leg.transform.position = WorldFrame.ToUnity(p[0] + m.uy * s, p[1] - m.ux * s, z + 0.95);
                leg.transform.localScale = new Vector3(0.08f, 1.9f, 0.08f);
            }
        }

        /// <summary>a Unity primitive under Root without its collider, painted one colour (the material reads vertex colours)</summary>
        GameObject Primitive(PrimitiveType type, Color c)
        {
            var g = GameObject.CreatePrimitive(type);
            UnityEngine.Object.DestroyImmediate(g.GetComponent<UnityEngine.Collider>());
            g.transform.SetParent(Root.transform, false);
            var mf = g.GetComponent<MeshFilter>();
            var mesh = UnityEngine.Object.Instantiate(mf.sharedMesh);
            mesh.colors = Enumerable.Repeat(c, mesh.vertexCount).ToArray();
            mf.sharedMesh = mesh;
            g.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return g;
        }
    }
}

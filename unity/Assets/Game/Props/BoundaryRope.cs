using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// U-55: FEAT-305's orange boundary rope (TS world/BoundaryRope.ts) on the posts of the sim's <see cref="Boundary"/>
    /// (U-25), the same posts its crossings are rolled against: a post wherever a span beside it has rope, and one rope
    /// per span, sagging and lifted CLEAR m over any ground that rises under it. Two meshes (posts, rope; TS two
    /// InstancedMeshes), no shadows, nothing past DRAW m, refilled round the rider when it has moved REFILL m and every
    /// REHEIGHT s while it stands, so the posts settle onto the fine terrain. Not a collider: you can duck it.
    /// Far off, where either is under two pixels wide, its shader draws it as a line (Resources/BoundaryRope.shader).
    /// </summary>
    public sealed class BoundaryRope
    {
        const double DRAW = 700, REFILL = 30, REHEIGHT = 1.5;
        const int MAX_POSTS = 1400, SUB = 4;
        const double POST_H = 1.25, ROPE_H = 1.05, SAG = 0.22, CLEAR = 0.3;
        const float POST_R = 0.035f, ROPE_R = 0.03f;

        public readonly GameObject root = new GameObject("boundary rope");
        public readonly Boundary boundary;
        /// <summary>after a fill: each post's base (pack x, y, z), and each rope piece from a to b (pack metres)</summary>
        public readonly List<Vector3d> posts = new List<Vector3d>();
        public readonly List<(Vector3d a, Vector3d b)> pieces = new List<(Vector3d, Vector3d)>();
        readonly IPropGround ground;
        readonly Mesh postMesh = new Mesh { name = "boundary posts", indexFormat = IndexFormat.UInt32 };
        readonly Mesh ropeMesh = new Mesh { name = "boundary rope", indexFormat = IndexFormat.UInt32 };
        readonly Geo postGeo = Geo.Cylinder(POST_R, POST_R * 1.2f, 1, 6).Translate(0, 0.5f, 0);
        readonly Geo ropeGeo = Geo.Cylinder(ROPE_R, ROPE_R, 1, 5, true).Translate(0, 0.5f, 0);
        readonly List<Vector3> pv = new List<Vector3>(), pn = new List<Vector3>();
        readonly List<Vector4> along = new List<Vector4>();
        readonly List<Vector2> radii = new List<Vector2>();
        readonly List<int> pi = new List<int>(); // Draw's buffers, kept between refills
        double fx = double.PositiveInfinity, fy = double.PositiveInfinity, t;
        bool on = true;

        public struct Vector3d { public double x, y, z; public Vector3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; } }

        public BoundaryRope(Boundary boundary, IPropGround ground)
        {
            this.boundary = boundary; this.ground = ground;
            // the bright orange of boundary rope, a touch of its own glow so it still reads in the shade
            var ropeMat = PropMaterial.Lit("boundary rope", "#ff6a00", 0.7f, 0, null, "#ff5200", null, 0.35f);
            var postMat = PropMaterial.Lit("boundary posts", "#e8681a", 0.6f);
            ropeMat.shader = postMat.shader = Resources.Load<Shader>("BoundaryRope")
                ?? throw new MissingReferenceException("Resources/BoundaryRope.shader is missing");
            PropMaterial.Part(root.transform, "boundary posts", postMesh, false, postMat);
            PropMaterial.Part(root.transform, "boundary rope", ropeMesh, false, ropeMat);
        }

        public bool Visible
        {
            get => on && boundary != null;
            set { on = value; root.SetActive(value); if (value) fx = double.PositiveInfinity; }
        }

        /// <summary>per frame from the streaming step: refill round (x, y) when it has moved, or now and then for the heights</summary>
        public void Update(double dt, double x, double y)
        {
            if (!on || boundary == null) return;
            t += dt;
            if (Math.Sqrt((x - fx) * (x - fx) + (y - fy) * (y - fy)) < REFILL && t < REHEIGHT) return;
            fx = x; fy = y; t = 0;
            Fill(x, y);
            Draw();
        }

        /// <summary>the posts within DRAW m of (x, y) and the rope on the spans between them (the first MAX_POSTS)</summary>
        public void Fill(double x, double y)
        {
            posts.Clear(); pieces.Clear();
            double R2 = DRAW * DRAW;
            for (int ri = 0; ri < boundary.rings.Length; ri++)
            {
                double[] r = boundary.rings[ri];
                byte[] open = boundary.open[ri];
                int n = r.Length / 2;
                for (int i = 0; i < n; i++)
                {
                    double px = r[2 * i], py = r[2 * i + 1];
                    if ((px - x) * (px - x) + (py - y) * (py - y) > R2) continue;
                    int j = (i + 1) % n;
                    double qx = r[2 * j], qy = r[2 * j + 1];
                    double gp = ground.Height(px, py);
                    if (double.IsNaN(gp)) continue;
                    if ((open[i] == 0 || open[(i + n - 1) % n] == 0) && posts.Count < MAX_POSTS) posts.Add(new Vector3d(px, py, gp - 0.05));
                    if (open[i] != 0 || pieces.Count + SUB > MAX_POSTS * SUB) continue;
                    double gq = ground.Height(qx, qy);
                    if (double.IsNaN(gq)) continue;
                    // the span: a sagging line from post top to post top, kept CLEAR m over the snow under it
                    var prev = new Vector3d(px, py, gp + ROPE_H);
                    for (int k = 1; k <= SUB; k++)
                    {
                        double u = (double)k / SUB, sx = px + (qx - px) * u, sy = py + (qy - py) * u;
                        double z = gp + (gq - gp) * u + ROPE_H - SAG * 4 * u * (1 - u);
                        if (k < SUB) { double g = ground.Height(sx, sy); if (!double.IsNaN(g)) z = Math.Max(z, g + CLEAR); }
                        var next = new Vector3d(sx, sy, z);
                        pieces.Add((prev, next));
                        prev = next;
                    }
                }
            }
        }

        static Vector3 U(Vector3d p) => WorldFrame.ToUnity(p.x, p.y, p.z);

        void Draw()
        {
            foreach (var p in posts) Add(postGeo, POST_R, U(p), U(p) + Vector3.up * (float)POST_H, Vector3.up, Vector3.up);
            Set(postMesh);
            for (int i = 0; i < pieces.Count; i++)
            {
                Vector3 way = Way(i);
                Add(ropeGeo, ROPE_R, U(pieces[i].a), U(pieces[i].b), Joint(i - 1, i, way), Joint(i, i + 1, way));
            }
            Set(ropeMesh);
        }

        Vector3 Way(int piece)
        {
            Vector3 d = U(pieces[piece].b) - U(pieces[piece].a);
            return d.sqrMagnitude > 0 ? d.normalized : Vector3.up;
        }

        /// <summary>
        /// the rope's way where one piece meets the next, half of each one's, so both end in the same ring and far off no pixel falls
        /// between them or in both; `own` at an end of the rope or a sharp corner
        /// </summary>
        Vector3 Joint(int piece, int next, Vector3 own)
        {
            if (piece < 0 || next >= pieces.Count || (U(pieces[piece].b) - U(pieces[next].a)).sqrMagnitude > 1e-6f) return own;
            Vector3 a = Way(piece), b = Way(next);
            return Vector3.Dot(a, b) > 0.5f ? (a + b).normalized : own;
        }

        /// <summary>a unit piece (along +y, base at the origin) from a to b, its ends square to the ways `atA` and `atB`</summary>
        void Add(Geo g, float radius, Vector3 a, Vector3 b, Vector3 atA, Vector3 atB)
        {
            int o = pv.Count;
            Quaternion qa = Quaternion.FromToRotation(Vector3.up, atA), qb = Quaternion.FromToRotation(Vector3.up, atB);
            for (int k = 0; k < g.Count; k++)
            {
                var p = g.pos[k];
                bool end = p.y > 0.5f;
                Quaternion q = end ? qb : qa;
                Vector3 way = end ? atB : atA;
                pv.Add((end ? b : a) + q * new Vector3(p.x, 0, -p.z));
                pn.Add(q * new Vector3(g.nrm[k].x, g.nrm[k].y, -g.nrm[k].z));
                along.Add(new Vector4(way.x, way.y, way.z, 1));
                radii.Add(new Vector2(radius, 0));
            }
            g.Tris(offset: o, into: pi);
        }

        /// <summary>the mesh takes the buffers, which are then empty for the next</summary>
        void Set(Mesh m)
        {
            m.Clear();
            m.SetVertices(pv); m.SetNormals(pn); m.SetTangents(along); m.SetUVs(0, radii); m.SetTriangles(pi, 0);
            m.RecalculateBounds();
            pv.Clear(); pn.Clear(); along.Clear(); radii.Clear(); pi.Clear();
        }
    }
}

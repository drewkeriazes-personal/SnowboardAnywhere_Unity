using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// Mesh pieces for the procedural rider (TS RiderRig.ts tube and rigid, and the three.js Sphere, Box and Cylinder
    /// geometries it uses), written in three.js's frame. Add stores them mirrored into Unity's frame: z negated, and each
    /// triangle's winding reversed so its front face stays outside.
    /// </summary>
    public sealed class RigMesh
    {
        /// <summary>
        /// a ring of a tube: height, radii across (x) and through (z), centre offset, bone weights. FEAT-596: `sway` and
        /// `occ` go into the colour stream (R the sway mask, G = 1 - occ the baked occlusion); `split` gives each vertex
        /// that share of weight from the leg bone on its side (`legL` at -x, `legR` at +x), so a hem swings with the thighs.
        /// `flaps` hand a share of the ring's own weight (not the leg's) to cloth bones (RiderRigCloth.cs)
        /// </summary>
        public struct Ring
        {
            public float y, rx, rz, x, z, sway, occ, split;
            public int legL, legR;
            public (int bone, float w)[] w;
            public Flap[] flaps;
        }

        /// <summary>
        /// a share of a ring's weight on four cloth bones by quadrant: right (three.js +x), back (+z), left, front. A vertex
        /// at angle a gives each cos^2 or sin^2 of a on its side, which sum to 1; a centred piece names one bone four times.
        /// </summary>
        public struct Flap
        {
            public int right, back, left, front;
            public float share;

            public Flap(float share, int right, int back, int left, int front)
            {
                this.share = share; this.right = right; this.back = back; this.left = left; this.front = front;
            }

            public Flap(float share, int bone) : this(share, bone, bone, bone, bone) { }

            public Flap Scaled(float k) => new Flap(share * k, right, back, left, front);
        }

        /// <summary>a vertex's colour where nothing is marked: no sway, no occlusion</summary>
        public static readonly Color Plain = new Color(0, 1, 0, 1);

        /// <summary>one piece in three.js's frame, before it is mirrored in</summary>
        public sealed class Piece
        {
            public readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>();
            public readonly List<int> idx = new List<int>();
            public readonly List<BoneWeight> w = new List<BoneWeight>();
            /// <summary>the colour stream, one per vertex, or empty for <see cref="Plain"/></summary>
            public readonly List<Color> col = new List<Color>();

            public void Translate(Vector3 d) { for (int i = 0; i < pos.Count; i++) pos[i] += d; }

            /// <summary>stretch about the origin by `s` per axis; the normals by its inverse, so they stay normal to the surface</summary>
            public Piece Scale(Vector3 s)
            {
                var inv = new Vector3(1 / s.x, 1 / s.y, 1 / s.z);
                for (int i = 0; i < pos.Count; i++) pos[i] = Vector3.Scale(pos[i], s);
                for (int i = 0; i < nrm.Count; i++) nrm[i] = Vector3.Scale(nrm[i], inv).normalized;
                return this;
            }

            /// <summary>area-weighted vertex normals (three.js computeVertexNormals)</summary>
            public void Normals()
            {
                var n = new Vector3[pos.Count];
                for (int i = 0; i < idx.Count; i += 3)
                {
                    int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                    var f = Vector3.Cross(pos[c] - pos[b], pos[a] - pos[b]);
                    n[a] += f; n[b] += f; n[c] += f;
                }
                nrm.Clear();
                nrm.AddRange(n.Select(v => v.normalized));
            }

            /// <summary>turn each triangle so its front face is on the side its vertex normals point (pieces built in any order)</summary>
            public void Orient()
            {
                for (int i = 0; i < idx.Count; i += 3)
                {
                    int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                    var f = Vector3.Cross(pos[c] - pos[b], pos[a] - pos[b]);
                    if (Vector3.Dot(f, nrm[a] + nrm[b] + nrm[c]) < 0) { idx[i + 1] = c; idx[i + 2] = b; }
                }
            }

            /// <summary>skin every vertex fully to one bone</summary>
            public Piece Rigid(int bone, Vector3 at)
            {
                Translate(at);
                w.Clear();
                for (int i = 0; i < pos.Count; i++) w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1 });
                return this;
            }
        }

        // ---- the mesh being built: vertices in Unity's frame, one triangle list per submesh
        readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>();
        readonly List<BoneWeight> w = new List<BoneWeight>();
        readonly List<Color> col = new List<Color>();
        readonly List<List<int>> subs = new List<List<int>>();

        public void Add(int sub, Piece p)
        {
            while (subs.Count <= sub) subs.Add(new List<int>());
            int b = pos.Count;
            foreach (var v in p.pos) pos.Add(new Vector3(v.x, v.y, -v.z));
            foreach (var v in p.nrm) nrm.Add(new Vector3(v.x, v.y, -v.z));
            if (p.w.Count > 0) w.AddRange(p.w);
            if (p.col.Count == p.pos.Count) col.AddRange(p.col);
            else for (int i = 0; i < p.pos.Count; i++) col.Add(Plain);
            var t = subs[sub];
            for (int i = 0; i < p.idx.Count; i += 3) t.AddRange(new[] { p.idx[i] + b, p.idx[i + 2] + b, p.idx[i + 1] + b });
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            m.SetVertices(pos);
            m.SetNormals(nrm);
            m.SetColors(col);
            if (w.Count == pos.Count) m.boneWeights = w.ToArray();
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
            m.RecalculateBounds();
            return m;
        }

        // ---- pieces (three.js frame)

        /// <summary>
        /// TS tube: rings stacked along y (every bone segment is vertical in the bind pose), `sub` rows between rings with
        /// the radii and weights blended, both ends capped. Weights: the four largest per vertex, normalised.
        /// </summary>
        public static Piece Tube(Ring[] rings, int radial = 12, int sub = 2)
        {
            var all = new List<Ring>();
            for (int i = 0; i < rings.Length - 1; i++)
            {
                Ring a = rings[i], b = rings[i + 1];
                for (int s = 0; s < sub; s++)
                {
                    float t = (float)s / sub;
                    all.Add(new Ring
                    {
                        y = a.y + (b.y - a.y) * t, rx = a.rx + (b.rx - a.rx) * t, rz = a.rz + (b.rz - a.rz) * t,
                        x = a.x + (b.x - a.x) * t, z = a.z + (b.z - a.z) * t,
                        sway = a.sway + (b.sway - a.sway) * t, occ = a.occ + (b.occ - a.occ) * t, split = a.split + (b.split - a.split) * t,
                        legL = a.split > 0 ? a.legL : b.legL, legR = a.split > 0 ? a.legR : b.legR,
                        w = a.w.Select(e => (e.bone, e.w * (1 - t))).Concat(b.w.Select(e => (e.bone, e.w * t))).ToArray(),
                        flaps = Blend(a.flaps, 1 - t, b.flaps, t),
                    });
                }
            }
            all.Add(rings[rings.Length - 1]);
            var p = new Piece();
            foreach (var r in all)
                for (int k = 0; k < radial; k++)
                {
                    float a = (float)k / radial * Mathf.PI * 2;
                    p.pos.Add(new Vector3(r.x + Mathf.Cos(a) * r.rx, r.y, r.z + Mathf.Sin(a) * r.rz));
                    float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    p.w.Add(Weights(Split(r, Flapped(r, Mathf.Max(0, c), Mathf.Max(0, sn), Mathf.Max(0, -c), Mathf.Max(0, -sn)), c)));
                    p.col.Add(new Color(r.sway, 1 - r.occ, 0, 1));
                }
            for (int i = 0; i < all.Count - 1; i++)
                for (int k = 0; k < radial; k++)
                {
                    int a = i * radial + k, b = i * radial + (k + 1) % radial, c = a + radial, d = b + radial;
                    p.idx.AddRange(new[] { a, b, c, b, d, c });
                }
            foreach (var (ri, last) in new[] { (0, false), (all.Count - 1, true) })
            {
                var r = all[ri];
                int ci = p.pos.Count;
                p.pos.Add(new Vector3(r.x, r.y, r.z)); p.w.Add(Weights(Flapped(r, 0.5f, 0.5f, 0.5f, 0.5f))); p.col.Add(new Color(r.sway, 1 - r.occ, 0, 1));
                for (int k = 0; k < radial; k++)
                {
                    int a = ri * radial + k, b = ri * radial + (k + 1) % radial;
                    if (last) p.idx.AddRange(new[] { ci, a, b }); else p.idx.AddRange(new[] { ci, b, a });
                }
            }
            // rings must go downward for outward faces with this winding; flip otherwise
            if (all[0].y < all[all.Count - 1].y)
                for (int i = 0; i < p.idx.Count; i += 3) (p.idx[i + 1], p.idx[i + 2]) = (p.idx[i + 2], p.idx[i + 1]);
            p.Normals();
            return p;
        }

        /// <summary>
        /// weights `w` at a vertex `side` across the ring (cos of its angle, -1 the left): `split` of them to that side's leg
        /// </summary>
        static (int bone, float w)[] Split(Ring r, (int bone, float w)[] w, float side)
        {
            if (r.split <= 0) return w;
            float s = r.split * Mathf.Abs(side);
            var o = new (int bone, float w)[w.Length + 1];
            for (int i = 0; i < w.Length; i++) o[i] = (w[i].bone, w[i].w * (1 - s));
            o[w.Length] = (side < 0 ? r.legL : r.legR, s);
            return o;
        }

        /// <summary>
        /// a ring's weights with its flaps' shares moved onto their cloth bones, the quadrant roots (cos and sin of the
        /// vertex's angle, each clamped to its side) squared so the four sum to 1; (0.5, 0.5, 0.5, 0.5) for a centre
        /// </summary>
        static (int bone, float w)[] Flapped(Ring r, float right, float back, float left, float front)
        {
            if (r.flaps == null || r.flaps.Length == 0) return r.w;
            float total = r.flaps.Sum(f => f.share);
            var o = new List<(int bone, float w)>(r.w.Length + 4 * r.flaps.Length);
            foreach (var e in r.w) o.Add((e.bone, e.w * (1 - total)));
            foreach (var f in r.flaps)
            {
                o.Add((f.right, f.share * right * right)); o.Add((f.back, f.share * back * back));
                o.Add((f.left, f.share * left * left)); o.Add((f.front, f.share * front * front));
            }
            return o.ToArray();
        }

        /// <summary>two rings' flaps between them, each share scaled by its ring's part</summary>
        static Flap[] Blend(Flap[] a, float ka, Flap[] b, float kb)
        {
            if (a == null && b == null) return null;
            return (a ?? new Flap[0]).Select(f => f.Scaled(ka)).Concat((b ?? new Flap[0]).Select(f => f.Scaled(kb))).ToArray();
        }

        /// <summary>a vertex's skin: the four largest weights, normalised</summary>
        public static BoneWeight Weights((int bone, float w)[] ws)
        {
            var e = ws.GroupBy(x => x.bone).Select(g => (bone: g.Key, w: g.Sum(x => x.w))).OrderByDescending(x => x.w).Take(4).ToArray();
            float s = e.Sum(x => x.w);
            if (s == 0) s = 1;
            (int bone, float w) At(int k) => k < e.Length ? (e[k].bone, e[k].w / s) : (0, 0);
            return new BoneWeight
            {
                boneIndex0 = At(0).bone, weight0 = At(0).w, boneIndex1 = At(1).bone, weight1 = At(1).w,
                boneIndex2 = At(2).bone, weight2 = At(2).w, boneIndex3 = At(3).bone, weight3 = At(3).w,
            };
        }

        /// <summary>three.js SphereGeometry (theta from the top; a theta length under PI leaves the bottom open)</summary>
        public static Piece Sphere(float r, int ws, int hs, float thetaLength = Mathf.PI)
        {
            var p = new Piece();
            float thetaEnd = Mathf.Min(thetaLength, Mathf.PI);
            for (int iy = 0; iy <= hs; iy++)
                for (int ix = 0; ix <= ws; ix++)
                {
                    float u = (float)ix / ws * Mathf.PI * 2, v = (float)iy / hs * thetaLength;
                    var n = new Vector3(-Mathf.Cos(u) * Mathf.Sin(v), Mathf.Cos(v), Mathf.Sin(u) * Mathf.Sin(v));
                    p.pos.Add(n * r); p.nrm.Add(n);
                }
            int G(int iy, int ix) => iy * (ws + 1) + ix;
            for (int iy = 0; iy < hs; iy++)
                for (int ix = 0; ix < ws; ix++)
                {
                    int a = G(iy, ix + 1), b = G(iy, ix), c = G(iy + 1, ix), d = G(iy + 1, ix + 1);
                    if (iy != 0) p.idx.AddRange(new[] { a, b, d });
                    if (iy != hs - 1 || thetaEnd < Mathf.PI) p.idx.AddRange(new[] { b, c, d });
                }
            return p;
        }

        /// <summary>a box (w, h, d) about its centre, flat faces</summary>
        public static Piece Box(float wx, float hy, float dz)
        {
            var p = new Piece();
            var half = new Vector3(wx, hy, dz) / 2;
            foreach (var n in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                var v = Mathf.Abs(n.y) > 0 ? Vector3.forward : Vector3.up;
                var u = Vector3.Cross(v, n); // u x v = n (counter-clockwise seen from outside)
                Vector3 c = Vector3.Scale(n, half), U = Vector3.Scale(u, half), Vv = Vector3.Scale(v, half);
                int b = p.pos.Count;
                p.pos.AddRange(new[] { c - U - Vv, c + U - Vv, c + U + Vv, c - U + Vv });
                p.nrm.AddRange(new[] { n, n, n, n });
                p.idx.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }
            return p;
        }

        /// <summary>three.js CylinderGeometry: a capped frustum along y about its centre</summary>
        public static Piece Cylinder(float rTop, float rBottom, float h, int radial)
        {
            var p = new Piece();
            float slope = (rBottom - rTop) / h;
            for (int row = 0; row <= 1; row++)
                for (int x = 0; x <= radial; x++)
                {
                    float th = (float)x / radial * Mathf.PI * 2, r = row == 0 ? rTop : rBottom;
                    p.pos.Add(new Vector3(r * Mathf.Sin(th), h / 2 - row * h, r * Mathf.Cos(th)));
                    p.nrm.Add(new Vector3(Mathf.Sin(th), slope, Mathf.Cos(th)).normalized);
                }
            for (int x = 0; x < radial; x++)
            {
                int a = x, b = radial + 1 + x, c = radial + 2 + x, d = x + 1;
                p.idx.AddRange(new[] { a, b, d, b, c, d });
            }
            foreach (bool top in new[] { true, false })
            {
                float s = top ? 1 : -1, r = top ? rTop : rBottom;
                int centre = p.pos.Count;
                p.pos.Add(new Vector3(0, s * h / 2, 0)); p.nrm.Add(new Vector3(0, s, 0));
                for (int x = 0; x <= radial; x++)
                {
                    float th = (float)x / radial * Mathf.PI * 2;
                    p.pos.Add(new Vector3(r * Mathf.Sin(th), s * h / 2, r * Mathf.Cos(th))); p.nrm.Add(new Vector3(0, s, 0));
                }
                for (int x = 0; x < radial; x++)
                {
                    int i = centre + 1 + x;
                    if (top) p.idx.AddRange(new[] { i, i + 1, centre }); else p.idx.AddRange(new[] { i + 1, i, centre });
                }
            }
            return p;
        }

        /// <summary>
        /// three.js ExtrudeGeometry of a convex outline (x, z), from y0 up to y1, no bevel: flat top and base, flat sides
        /// </summary>
        public static Piece Prism(IList<Vector2> outline, float y0, float y1)
        {
            var p = new Piece();
            int n = outline.Count;
            var mid = Vector2.zero;
            foreach (var o in outline) mid += o / n;
            foreach (var (y, up) in new[] { (y1, Vector3.up), (y0, Vector3.down) })
            {
                int c = p.pos.Count;
                p.pos.Add(new Vector3(mid.x, y, mid.y)); p.nrm.Add(up);
                foreach (var o in outline) { p.pos.Add(new Vector3(o.x, y, o.y)); p.nrm.Add(up); }
                for (int i = 0; i < n; i++) p.idx.AddRange(new[] { c, c + 1 + i, c + 1 + (i + 1) % n });
            }
            for (int i = 0; i < n; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % n];
                var side = new Vector3(b.y - a.y, 0, a.x - b.x).normalized;
                if (Vector2.Dot(new Vector2(side.x, side.z), (a + b) / 2 - mid) < 0) side = -side;
                int k = p.pos.Count;
                p.pos.AddRange(new[]
                {
                    new Vector3(a.x, y0, a.y), new Vector3(b.x, y0, b.y), new Vector3(b.x, y1, b.y), new Vector3(a.x, y1, a.y),
                });
                p.nrm.AddRange(new[] { side, side, side, side });
                p.idx.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            }
            p.Orient();
            return p;
        }

        /// <summary>three.js TorusGeometry turned flat (its axis along y): ring radius r, tube radius t</summary>
        public static Piece Torus(float r, float t, int radial, int tubular)
        {
            var p = new Piece();
            for (int j = 0; j <= radial; j++)
                for (int i = 0; i <= tubular; i++)
                {
                    float u = (float)i / tubular * Mathf.PI * 2, v = (float)j / radial * Mathf.PI * 2;
                    var centre = new Vector3(r * Mathf.Cos(u), 0, r * Mathf.Sin(u));
                    var n = new Vector3(Mathf.Cos(v) * Mathf.Cos(u), Mathf.Sin(v), Mathf.Cos(v) * Mathf.Sin(u));
                    p.pos.Add(centre + n * t); p.nrm.Add(n);
                }
            for (int j = 1; j <= radial; j++)
                for (int i = 1; i <= tubular; i++)
                {
                    int row = (tubular + 1) * j, prev = (tubular + 1) * (j - 1);
                    int a = row + i - 1, b = prev + i - 1, c = prev + i, d = row + i;
                    p.idx.AddRange(new[] { a, b, d, b, c, d });
                }
            p.Orient();
            return p;
        }

        /// <summary>
        /// FEAT-118 flexStrip: a closed strip along the board (top, base, both edges), one row of vertices per station,
        /// so a later story can bend it. Half-width w(z), from y0 to y1, over z in [z0, z1].
        /// </summary>
        public static Piece Strip(System.Func<float, float> w, float y0, float y1, float z0, float z1, int rows)
        {
            var p = new Piece();
            void Face(float x0, float ya, float x1, float yb, Vector3 n, bool flip)
            {
                int b = p.pos.Count;
                for (int i = 0; i < rows; i++)
                {
                    float z = z0 + (z1 - z0) * i / (rows - 1), ww = w(z);
                    p.pos.Add(new Vector3(x0 * ww, ya, z)); p.pos.Add(new Vector3(x1 * ww, yb, z)); p.nrm.Add(n); p.nrm.Add(n);
                    if (i == 0) continue;
                    int a = b + 2 * (i - 1), bb = a + 1, c = a + 2, d = a + 3;
                    p.idx.AddRange(flip ? new[] { a, bb, c, bb, d, c } : new[] { a, c, bb, bb, c, d });
                }
            }
            Face(-1, y1, 1, y1, Vector3.up, false);
            Face(-1, y0, 1, y0, Vector3.down, true);
            Face(1, y0, 1, y1, Vector3.right, true);
            Face(-1, y0, -1, y1, Vector3.left, false);
            return p;
        }
    }
}

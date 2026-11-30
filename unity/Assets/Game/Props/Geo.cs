using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// U-55: the three.js geometry the TS props are built from (BoxGeometry, SphereGeometry, PlaneGeometry,
    /// CylinderGeometry, computeVertexNormals, mergeGeometries), with the same vertex order, UVs and index order, so a
    /// port of a TS builder reads line for line. Built in three's frame (y up, -z ahead); <see cref="ToMesh"/> mirrors z
    /// into Unity's (+z ahead). A mirrored face looks the same from its new side as before, so three's counter-clockwise
    /// front faces stay counter-clockwise; Unity's are clockwise, so <see cref="Tris"/> swaps each triangle's last two.
    /// </summary>
    public sealed class Geo
    {
        public readonly List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> idx = new List<int>();
        /// <summary>index ranges per material slot (three's groups); empty: one slot</summary>
        public readonly List<(int start, int count, int mat)> groups = new List<(int, int, int)>();

        public int Count => pos.Count;

        public static Geo Box(float width, float height, float depth, int ws = 1, int hs = 1, int ds = 1)
        {
            var g = new Geo();
            g.Plane(2, 1, 0, -1, -1, depth, height, width, ds, hs, 0); // px
            g.Plane(2, 1, 0, 1, -1, depth, height, -width, ds, hs, 1); // nx
            g.Plane(0, 2, 1, 1, 1, width, depth, height, ws, ds, 2); // py
            g.Plane(0, 2, 1, 1, -1, width, depth, -height, ws, ds, 3); // ny
            g.Plane(0, 1, 2, 1, -1, width, height, depth, ws, hs, 4); // pz
            g.Plane(0, 1, 2, -1, -1, width, height, -depth, ws, hs, 5); // nz
            return g;
        }

        void Plane(int u, int v, int w, float udir, float vdir, float width, float height, float depth, int gx, int gy, int mat)
        {
            float sw = width / gx, sh = height / gy;
            int gx1 = gx + 1, n0 = Count, i0 = idx.Count;
            var vec = new float[3];
            for (int iy = 0; iy <= gy; iy++)
            {
                float y = iy * sh - height / 2;
                for (int ix = 0; ix <= gx; ix++)
                {
                    float x = ix * sw - width / 2;
                    vec[u] = x * udir; vec[v] = y * vdir; vec[w] = depth / 2;
                    pos.Add(new Vector3(vec[0], vec[1], vec[2]));
                    vec[u] = 0; vec[v] = 0; vec[w] = depth > 0 ? 1 : -1;
                    nrm.Add(new Vector3(vec[0], vec[1], vec[2]));
                    uv.Add(new Vector2((float)ix / gx, 1 - (float)iy / gy));
                }
            }
            for (int iy = 0; iy < gy; iy++)
                for (int ix = 0; ix < gx; ix++)
                {
                    int a = n0 + ix + gx1 * iy, b = n0 + ix + gx1 * (iy + 1), c = n0 + ix + 1 + gx1 * (iy + 1), d = n0 + ix + 1 + gx1 * iy;
                    idx.Add(a); idx.Add(b); idx.Add(d);
                    idx.Add(b); idx.Add(c); idx.Add(d);
                }
            groups.Add((i0, idx.Count - i0, mat));
        }

        /// <summary>three PlaneGeometry(w, h): in x, y, facing +z</summary>
        public static Geo Quad(float w, float h)
        {
            var g = new Geo();
            for (int iy = 0; iy <= 1; iy++)
                for (int ix = 0; ix <= 1; ix++)
                {
                    g.pos.Add(new Vector3(ix * w - w / 2, -(iy * h - h / 2), 0));
                    g.nrm.Add(Vector3.forward);
                    g.uv.Add(new Vector2(ix, 1 - iy));
                }
            g.idx.AddRange(new[] { 0, 2, 1, 2, 3, 1 });
            return g;
        }

        /// <summary>three SphereGeometry(r, ws, hs)</summary>
        public static Geo Sphere(float r, int ws, int hs)
        {
            var g = new Geo();
            var grid = new List<int[]>();
            int index = 0;
            for (int iy = 0; iy <= hs; iy++)
            {
                var row = new int[ws + 1];
                float v = (float)iy / hs, uOff = iy == 0 ? 0.5f / ws : iy == hs ? -0.5f / ws : 0;
                for (int ix = 0; ix <= ws; ix++)
                {
                    float u = (float)ix / ws;
                    double phi = u * Math.PI * 2, th = v * Math.PI;
                    var p = new Vector3((float)(-r * Math.Cos(phi) * Math.Sin(th)), (float)(r * Math.Cos(th)), (float)(r * Math.Sin(phi) * Math.Sin(th)));
                    g.pos.Add(p); g.nrm.Add(p.normalized); g.uv.Add(new Vector2(u + uOff, 1 - v));
                    row[ix] = index++;
                }
                grid.Add(row);
            }
            for (int iy = 0; iy < hs; iy++)
                for (int ix = 0; ix < ws; ix++)
                {
                    int a = grid[iy][ix + 1], b = grid[iy][ix], c = grid[iy + 1][ix], d = grid[iy + 1][ix + 1];
                    if (iy != 0) { g.idx.Add(a); g.idx.Add(b); g.idx.Add(d); }
                    if (iy != hs - 1) { g.idx.Add(b); g.idx.Add(c); g.idx.Add(d); }
                }
            return g;
        }

        /// <summary>three CylinderGeometry(rt, rb, h, rs, 1, open), centred on the origin along y</summary>
        public static Geo Cylinder(float rt, float rb, float h, int rs, bool open = false)
        {
            var g = new Geo();
            float slope = (rb - rt) / h;
            for (int y = 0; y <= 1; y++)
            {
                float r = y * (rb - rt) + rt;
                for (int x = 0; x <= rs; x++)
                {
                    double th = (double)x / rs * Math.PI * 2;
                    float s = (float)Math.Sin(th), c = (float)Math.Cos(th);
                    g.pos.Add(new Vector3(r * s, -y * h + h / 2, r * c));
                    g.nrm.Add(new Vector3(s, slope, c).normalized);
                    g.uv.Add(new Vector2((float)x / rs, 1 - y));
                }
            }
            for (int x = 0; x < rs; x++)
            {
                int a = x, b = rs + 1 + x, c = rs + 2 + x, d = x + 1;
                g.idx.Add(a); g.idx.Add(b); g.idx.Add(d); g.idx.Add(b); g.idx.Add(c); g.idx.Add(d);
            }
            if (open) return g;
            foreach (bool top in new[] { true, false })
            {
                float r = top ? rt : rb, sign = top ? 1 : -1;
                int c0 = g.Count;
                for (int x = 0; x < rs; x++) { g.pos.Add(new Vector3(0, h / 2 * sign, 0)); g.nrm.Add(new Vector3(0, sign, 0)); g.uv.Add(new Vector2(0.5f, 0.5f)); }
                int r0 = g.Count;
                for (int x = 0; x <= rs; x++)
                {
                    double th = (double)x / rs * Math.PI * 2;
                    float s = (float)Math.Sin(th), c = (float)Math.Cos(th);
                    g.pos.Add(new Vector3(r * s, h / 2 * sign, r * c)); g.nrm.Add(new Vector3(0, sign, 0)); g.uv.Add(new Vector2(c * 0.5f + 0.5f, s * 0.5f * sign + 0.5f));
                }
                for (int x = 0; x < rs; x++)
                {
                    int c = c0 + x, i = r0 + x;
                    if (top) { g.idx.Add(i); g.idx.Add(i + 1); g.idx.Add(c); }
                    else { g.idx.Add(i + 1); g.idx.Add(i); g.idx.Add(c); }
                }
            }
            return g;
        }

        public Geo Translate(float x, float y, float z)
        {
            var t = new Vector3(x, y, z);
            for (int i = 0; i < pos.Count; i++) pos[i] += t;
            return this;
        }

        /// <summary>three rotateZ (counter-clockwise looking down -z)</summary>
        public Geo RotateZ(double a)
        {
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            for (int i = 0; i < pos.Count; i++)
            {
                var p = pos[i]; pos[i] = new Vector3(p.x * c - p.y * s, p.x * s + p.y * c, p.z);
                var n = nrm[i]; nrm[i] = new Vector3(n.x * c - n.y * s, n.x * s + n.y * c, n.z);
            }
            return this;
        }

        /// <summary>three computeVertexNormals on an indexed geometry: area-weighted face normals summed per vertex</summary>
        public Geo ComputeVertexNormals()
        {
            var n = new Vector3[Count];
            for (int i = 0; i < idx.Count; i += 3)
            {
                int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                var cb = Vector3.Cross(pos[c] - pos[b], pos[a] - pos[b]);
                n[a] += cb; n[b] += cb; n[c] += cb;
            }
            for (int i = 0; i < Count; i++) nrm[i] = n[i].normalized;
            return this;
        }

        /// <summary>three mergeGeometries (no groups kept)</summary>
        public static Geo Merge(IEnumerable<Geo> gs)
        {
            var m = new Geo();
            foreach (var g in gs)
            {
                int o = m.Count;
                m.pos.AddRange(g.pos); m.nrm.AddRange(g.nrm); m.uv.AddRange(g.uv);
                foreach (int i in g.idx) m.idx.Add(i + o);
            }
            return m;
        }

        /// <summary>the indices from `start` (or all of them) wound for Unity: each triangle's last two swapped, appended to `into` when given</summary>
        public List<int> Tris(int start = 0, int count = -1, int offset = 0, List<int> into = null)
        {
            if (count < 0) count = idx.Count - start;
            var t = into ?? new List<int>(count);
            for (int i = start; i < start + count; i += 3) { t.Add(idx[i] + offset); t.Add(idx[i + 2] + offset); t.Add(idx[i + 1] + offset); }
            return t;
        }

        /// <summary>a Unity mesh: z mirrored; with `slots`, one submesh per material slot from the groups</summary>
        public Mesh ToMesh(string name, int slots = 1)
        {
            var mesh = new Mesh { name = name, indexFormat = Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            var p = new Vector3[Count]; var n = new Vector3[Count];
            for (int i = 0; i < Count; i++) { p[i] = new Vector3(pos[i].x, pos[i].y, -pos[i].z); n[i] = new Vector3(nrm[i].x, nrm[i].y, -nrm[i].z); }
            mesh.SetVertices(p); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            mesh.subMeshCount = slots;
            if (slots == 1) mesh.SetTriangles(Tris(), 0);
            else
                for (int s = 0; s < slots; s++)
                {
                    var t = new List<int>();
                    foreach (var gr in groups) if (gr.mat == s || (s == slots - 1 && gr.mat > s)) t.AddRange(Tris(gr.start, gr.count));
                    mesh.SetTriangles(t, s);
                }
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}

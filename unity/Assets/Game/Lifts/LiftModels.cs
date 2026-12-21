using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using LiftKind = SnowboardAnywhere.Sim.LiftKind;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>
    /// FEAT-441 (U-52): the TS world/LiftModels.ts meshes, built from the same boxes and cylinders with the same sizes and
    /// paint. Parts are laid out in three.js model space (+y up, the line along -z) as TS writes them, then mirrored once
    /// into Unity's (z flipped, winding reversed), so every number below is the TS one. Flat shaded like TS's non-indexed
    /// merge, vertex colours carry the paint (linear, as three reads them), one material draws everything.
    /// </summary>
    public static class LiftModels
    {
        static readonly Color GREY = new Color(0.45f, 0.47f, 0.5f), DARK = new Color(0.14f, 0.15f, 0.17f),
            STEEL = new Color(0.6f, 0.62f, 0.66f), RED = new Color(0.75f, 0.12f, 0.14f), GLASS = new Color(0.35f, 0.5f, 0.65f),
            CREAM = new Color(0.9f, 0.88f, 0.82f);

        /// <summary>triangles of a model in three.js space, outward faces counter-clockwise</summary>
        sealed class Parts
        {
            public readonly List<Vector3> pos = new List<Vector3>();
            public readonly List<Color> col = new List<Color>();

            /// <summary>add a convex primitive's triangles, each turned to face away from its centre, then rotated and moved</summary>
            void Add(List<Vector3> tris, Vector3 centre, Quaternion rot, Vector3 at, Color c)
            {
                for (int i = 0; i < tris.Count; i += 3)
                {
                    Vector3 a = tris[i], b = tris[i + 1], d = tris[i + 2];
                    if (Vector3.Dot(Vector3.Cross(b - a, d - a), (a + b + d) / 3 - centre) < 0) (b, d) = (d, b);
                    foreach (var p in new[] { a, b, d }) { pos.Add(rot * p + at); col.Add(c); }
                }
            }

            public void Box(float w, float h, float d, float x, float y, float z, Color c, float ry = 0, float rz = 0)
            {
                var v = new Vector3[8];
                for (int i = 0; i < 8; i++) v[i] = new Vector3((i & 1) == 0 ? -w / 2 : w / 2, (i & 2) == 0 ? -h / 2 : h / 2, (i & 4) == 0 ? -d / 2 : d / 2);
                int[] q = { 0, 1, 3, 2, 4, 5, 7, 6, 0, 1, 5, 4, 2, 3, 7, 6, 0, 2, 6, 4, 1, 3, 7, 5 };
                var tris = new List<Vector3>();
                for (int f = 0; f < 24; f += 4) tris.AddRange(new[] { v[q[f]], v[q[f + 1]], v[q[f + 2]], v[q[f]], v[q[f + 2]], v[q[f + 3]] });
                Add(tris, Vector3.zero, Rot(0, ry, rz), new Vector3(x, y, z), c);
            }

            /// <summary>three.js CylinderGeometry(rTop, rBot, h, seg) (vertex i at angle 2 pi i / seg, x = r sin, z = r cos), rotated about x then z</summary>
            public void Cyl(float rTop, float rBot, float h, float x, float y, float z, Color c, int seg = 8, float rx = 0, float rz = 0)
            {
                var tris = new List<Vector3>();
                Vector3 P(float r, float yy, int i) { double t = 2 * Math.PI * i / seg; return new Vector3((float)(r * Math.Sin(t)), yy, (float)(r * Math.Cos(t))); }
                for (int i = 0; i < seg; i++)
                {
                    Vector3 t0 = P(rTop, h / 2, i), t1 = P(rTop, h / 2, i + 1), b0 = P(rBot, -h / 2, i), b1 = P(rBot, -h / 2, i + 1);
                    tris.AddRange(new[] { t0, b0, t1, b0, b1, t1, new Vector3(0, h / 2, 0), t0, t1, new Vector3(0, -h / 2, 0), b0, b1 });
                }
                Add(tris, Vector3.zero, Rot(rx, 0, rz), new Vector3(x, y, z), c);
            }

            /// <summary>three's rotateX, then rotateY, then rotateZ on the geometry (radians, three.js space)</summary>
            static Quaternion Rot(float rx, float ry, float rz) =>
                Quaternion.AngleAxis(rz * Mathf.Rad2Deg, Vector3.forward) * Quaternion.AngleAxis(ry * Mathf.Rad2Deg, Vector3.up) * Quaternion.AngleAxis(rx * Mathf.Rad2Deg, Vector3.right);

            /// <summary>into Unity space: z mirrored, so the winding flips; one flat normal per triangle</summary>
            public Mesh Build(string name)
            {
                int n = pos.Count;
                var v = new Vector3[n];
                var nor = new Vector3[n];
                var idx = new int[n];
                for (int i = 0; i < n; i += 3)
                {
                    Vector3 a = M(pos[i]), b = M(pos[i + 2]), c = M(pos[i + 1]);
                    var fn = Vector3.Cross(b - a, c - a).normalized;
                    v[i] = a; v[i + 1] = b; v[i + 2] = c;
                    nor[i] = nor[i + 1] = nor[i + 2] = fn;
                    idx[i] = i; idx[i + 1] = i + 1; idx[i + 2] = i + 2;
                }
                var cols = new Color[n];
                for (int i = 0; i < n; i += 3) { cols[i] = col[i]; cols[i + 1] = col[i + 2]; cols[i + 2] = col[i + 1]; }
                var m = new Mesh { name = name, indexFormat = n > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16, vertices = v, normals = nor, colors = cols };
                m.SetIndices(idx, MeshTopology.Triangles, 0);
                m.RecalculateBounds();
                return m;
            }

            static Vector3 M(Vector3 p) => new Vector3(p.x, p.y, -p.z);
        }

        /// <summary>tapered mast, 1 m tall (scaled by the tower height); the head is separate so it does not stretch</summary>
        public static Mesh Tower()
        {
            var p = new Parts();
            p.Cyl(0.32f, 0.5f, 1, 0, 0.5f, 0, GREY, 10);
            return p.Build("lift tower");
        }

        /// <summary>crossarm, sheave trains 1.6 m each side (the rope offset), cap and work platform</summary>
        public static Mesh TowerHead()
        {
            var p = new Parts();
            p.Box(4.4f, 0.32f, 0.38f, 0, 0, 0, GREY);
            p.Box(0.7f, 0.5f, 0.5f, 0, -0.35f, 0, GREY);
            foreach (float side in new[] { -1.6f, 1.6f })
            {
                p.Box(0.22f, 0.2f, 1.9f, side, 0.1f, 0, DARK);
                foreach (float dz in new[] { -0.7f, -0.23f, 0.23f, 0.7f }) p.Cyl(0.17f, 0.17f, 0.1f, side, 0.3f, dz, STEEL, 10, 0, Mathf.PI / 2);
            }
            p.Box(1.2f, 0.08f, 0.9f, 0, -0.9f, 0, DARK);
            return p.Build("lift tower head");
        }

        public static Mesh Footing()
        {
            var p = new Parts();
            p.Box(1.6f, 0.6f, 1.6f, 0, 0.3f, 0, CREAM);
            return p.Build("lift tower footing");
        }

        /// <summary>detachable chair for `seats` riders: grip, hanger, bench, backrest, armrests, bail bar; origin at the cable</summary>
        public static Mesh Chair(int seats)
        {
            var p = new Parts();
            float w = (float)LiftRuntime.ChairWidth(seats), seatY = -(float)LiftRuntime.SEAT_DROP;
            p.Box(0.36f, 0.26f, 0.6f, 0, -0.1f, 0, DARK);
            p.Cyl(0.05f, 0.05f, 1.7f, 0, -1.05f, 0, DARK, 6);
            p.Box(w, 0.08f, 0.5f, 0, seatY, 0.05f, DARK);
            p.Box(w, 0.6f, 0.08f, 0, seatY + 0.35f, -0.2f, DARK);
            foreach (int s in new[] { -1, 1 }) p.Box(0.08f, 0.5f, 0.5f, s * (w / 2 - 0.04f), seatY + 0.3f, 0.05f, DARK);
            p.Box(w - 0.1f, 0.06f, 0.06f, 0, seatY + 0.95f, 0.28f, STEEL);
            p.Cyl(0.04f, 0.04f, 0.5f, 0, seatY + 0.05f, 0.2f, DARK, 6);
            for (int i = 1; i < seats; i++) p.Box(0.04f, 0.5f, 0.06f, -w / 2 + w / seats * i, seatY + 0.35f, -0.17f, GREY);
            return p.Build($"chair {seats}");
        }

        /// <summary>
        /// 8-person cabin: grip, arm, red roof, red lower body, door pillars, floor skid, and a window band left open for
        /// <see cref="CabinGlass"/> (drawn see-through over it), so the riders inside show: framed by corner posts and rails,
        /// a dark head band under the roof and a light lining on the lower body's top. Origin at the cable.
        /// </summary>
        public static Mesh Gondola()
        {
            var p = new Parts();
            const float top = -1.2f, h = 2.3f, w = Cabin.W, d = Cabin.D, sillY = Cabin.SillY, headY = Cabin.HeadY;
            p.Box(0.4f, 0.3f, 0.7f, 0, -0.1f, 0, DARK);
            p.Cyl(0.07f, 0.07f, 0.9f, 0, -0.65f, 0, DARK, 6);
            p.Box(w, 0.25f, d, 0, top, 0, RED);
            const float roofBottom = top - 0.125f;
            p.Box(w, roofBottom - headY, d, 0, (roofBottom + headY) / 2, 0, DARK); // head band, its underside the ceiling
            p.Box(w + 0.02f, h * 0.55f, d + 0.02f, 0, top - 0.25f - h * 0.45f - h * 0.275f, 0, RED);
            p.Box(w - 0.1f, 0.02f, d - 0.1f, 0, sillY + 0.01f, 0, INSIDE); // the lower body's top, seen through the glass
            foreach (int s in new[] { -1, 1 }) p.Box(0.06f, h, 0.06f, s * (w / 2), top - 0.25f - h / 2, d / 2, DARK);
            foreach (int s in new[] { -1, 1 })
            {
                p.Box(0.06f, headY - sillY, 0.06f, s * (w / 2), (headY + sillY) / 2, -d / 2, DARK); // back corner posts
                p.Box(0.06f, 0.05f, d + 0.04f, s * (w / 2), sillY + 0.025f, 0, DARK); // sill rails
                p.Box(w + 0.04f, 0.05f, 0.06f, 0, sillY + 0.025f, s * (d / 2), DARK);
            }
            p.Box(w * 0.6f, 0.08f, d * 0.6f, 0, top - 0.25f - h - 0.04f, 0, DARK);
            return p.Build("gondola");
        }

        /// <summary>
        /// BUG-058: the rider's own gondola cabin's sizes (m, three.js model space, origin at the grip, the line along z):
        /// width, depth, the bench seat's depth out from its end wall, the window band's sill and head, and the board rack's
        /// centre outside the doors on the +x side. The floor and the bench height are LiftRuntime's (the sim's seat drop).
        /// </summary>
        public static class Cabin
        {
            public const float W = (float)LiftRuntime.CABIN_W, D = (float)LiftRuntime.CABIN_D, BenchD = (float)LiftRuntime.CABIN_BENCH_D;
            public const float SillY = -2.485f, HeadY = -1.45f;
            public const float FloorY = (float)LiftRuntime.CABIN_FLOOR_Y, BenchH = (float)LiftRuntime.CABIN_BENCH_H;
            public const float RackX = W / 2 + 0.09f, RackY = -2.85f, RackZ = 0.5f;
        }

        static readonly Color INSIDE = new Color(0.72f, 0.74f, 0.76f), SEAT = new Color(0.2f, 0.24f, 0.32f);

        /// <summary>
        /// BUG-058: the rider's own gondola cabin, which must read from inside as well as out (the line's cabins are single
        /// boxes seen from outside). Thin panels, so every wall has faces both sides: red lower body, a window band (its glass
        /// is <see cref="CabinGlass"/>), a red roof; inside a floor, two benches facing each other across the line, grey
        /// linings, window frames and mullions, a ceiling with a grab rail, the doors on the +x side and the board rack
        /// outside them. Origin at the grip.
        /// </summary>
        public static Mesh CabinShell()
        {
            const float w = Cabin.W, d = Cabin.D, floorY = Cabin.FloorY, benchH = Cabin.BenchH, benchD = Cabin.BenchD;
            const float sillY = Cabin.SillY, headY = Cabin.HeadY, t = 0.04f, bottom = floorY - 0.05f;
            const float lowH = sillY - bottom, winH = headY - sillY, lowY = bottom + lowH / 2, winY = sillY + winH / 2;
            var p = new Parts();
            p.Box(0.4f, 0.3f, 0.7f, 0, -0.1f, 0, DARK); // grip
            p.Cyl(0.07f, 0.07f, 0.9f, 0, -0.65f, 0, DARK, 6); // arm
            p.Box(w + 0.02f, 0.25f, d + 0.02f, 0, headY + 0.125f, 0, RED); // roof
            p.Box(w - 0.1f, 0.03f, d - 0.1f, 0, headY - 0.03f, 0, INSIDE); // ceiling lining
            p.Box(w * 0.6f, 0.08f, d * 0.6f, 0, bottom - 0.04f, 0, DARK); // floor skid
            p.Box(w, 0.05f, d, 0, floorY - 0.025f, 0, GREY); // floor
            foreach (int s in new[] { -1, 1 })
            {
                // lower walls: red outside, light grey lining inside
                p.Box(t, lowH, d + 0.02f, s * (w / 2 + 0.01f - t / 2), lowY, 0, RED);
                p.Box(w + 0.02f, lowH, t, 0, lowY, s * (d / 2 + 0.01f - t / 2), RED);
                p.Box(0.02f, lowH - 0.06f, d - 0.1f, s * (w / 2 - t - 0.01f), lowY + 0.02f, 0, INSIDE);
                p.Box(w - 0.1f, lowH - 0.06f, 0.02f, 0, lowY + 0.02f, s * (d / 2 - t - 0.01f), INSIDE);
            }
            // window frames: sill and head rails all round, corner posts, two mullions a side
            foreach (float y in new[] { sillY + 0.03f, headY - 0.03f })
                foreach (int s in new[] { -1, 1 })
                {
                    p.Box(0.07f, 0.06f, d + 0.04f, s * (w / 2), y, 0, DARK);
                    p.Box(w + 0.04f, 0.06f, 0.07f, 0, y, s * (d / 2), DARK);
                }
            foreach (int sx in new[] { -1, 1 })
                foreach (int sz in new[] { -1, 1 }) p.Box(0.08f, winH, 0.08f, sx * (w / 2), winY, sz * (d / 2), DARK);
            foreach (int s in new[] { -1, 1 })
                foreach (int k in new[] { -1, 1 })
                {
                    p.Box(0.04f, winH, 0.04f, s * (w / 2), winY, k * d / 6, DARK);
                    p.Box(0.04f, winH, 0.04f, k * w / 6, winY, s * (d / 2), DARK);
                }
            // benches against both end walls, facing each other across the cabin
            foreach (int s in new[] { -1, 1 })
            {
                float zc = s * (d / 2 - t - benchD / 2);
                p.Box(w - 0.2f, 0.07f, benchD, 0, floorY + benchH - 0.035f, zc, SEAT); // seat
                p.Box(w - 0.2f, benchH - 0.07f, 0.03f, 0, floorY + (benchH - 0.07f) / 2, zc - s * (benchD / 2 - 0.05f), GREY); // skirt
                p.Box(w - 0.2f, 0.5f, 0.06f, 0, floorY + benchH + 0.3f, s * (d / 2 - t - 0.04f), SEAT); // back cushion
            }
            // grab rail along the ceiling, on two drop rods
            p.Cyl(0.02f, 0.02f, d - 0.6f, 0, headY - 0.2f, 0, STEEL, 6, Mathf.PI / 2);
            foreach (int s in new[] { -1, 1 }) p.Cyl(0.015f, 0.015f, 0.17f, 0, headY - 0.115f, s * (d / 2 - 0.4f), STEEL, 6);
            // doors on the +x side: the seams and the handles
            foreach (float z in new[] { -0.5f, 0, 0.5f }) p.Box(0.012f, lowH - 0.1f, 0.02f, w / 2 + 0.012f, lowY, z, DARK);
            foreach (float z in new[] { -0.12f, 0.12f }) p.Box(0.04f, 0.03f, 0.2f, w / 2 + 0.03f, sillY - 0.2f, z, STEEL);
            // the board rack: two hooks the board stands in (the board is the rider's, RiderChair)
            foreach (float y in new[] { Cabin.RackY - 0.55f, Cabin.RackY + 0.35f })
            {
                p.Box(0.12f, 0.04f, 0.34f, w / 2 + 0.06f, y, Cabin.RackZ, DARK);
                p.Box(0.03f, 0.08f, 0.34f, Cabin.RackX + 0.04f, y + 0.02f, Cabin.RackZ, DARK);
            }
            return p.Build("rider cabin");
        }

        /// <summary>the cabin's glass in the window band, one pane a wall (drawn with its own see-through material)</summary>
        public static Mesh CabinGlass()
        {
            const float w = Cabin.W, d = Cabin.D, winH = Cabin.HeadY - Cabin.SillY, winY = Cabin.SillY + winH / 2;
            var p = new Parts();
            foreach (int s in new[] { -1, 1 })
            {
                p.Box(0.01f, winH - 0.06f, d - 0.04f, s * (w / 2), winY, 0, GLASS);
                p.Box(w - 0.04f, winH - 0.06f, 0.01f, 0, winY, s * (d / 2), GLASS);
            }
            return p.Build("rider cabin glass");
        }

        /// <summary>the rider's chair's extra hanger for the loading dip: 1 m tall about its middle, scaled to the gap</summary>
        public static Mesh Hanger()
        {
            var p = new Parts();
            p.Cyl(0.05f, 0.05f, 1, 0, 0, 0, ((Color)new Color32(0x22, 0x25, 0x2b, 0xff)).linear, 6);
            return p.Build("rider chair hanger");
        }

        /// <summary>
        /// BUG-058: the rider's board standing on its tail in the cabin's rack: three.js CapsuleGeometry(0.135, 1.25, 4, 12)
        /// (rounded nose and tail) scaled to 0.12 across, its thin side along x, about its centre; smooth shaded
        /// </summary>
        public static Mesh RackedBoard()
        {
            const float r = 0.135f, half = 0.625f, thin = 0.12f;
            const int caps = 4, radial = 12;
            var pos = new List<Vector3>();
            var nrm = new List<Vector3>();
            // rings from the top pole down: the top cap, then the bottom cap (the straight side joins them)
            for (int i = 0; i <= 2 * caps + 1; i++)
            {
                bool top = i <= caps;
                float phi = Mathf.PI / 2 * (top ? i : i - 1) / caps, cy = top ? half : -half;
                for (int j = 0; j < radial; j++)
                {
                    float th = 2 * Mathf.PI * j / radial;
                    var n = new Vector3(Mathf.Sin(phi) * Mathf.Sin(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Cos(th));
                    pos.Add(new Vector3(r * n.x * thin, cy + r * n.y, r * n.z));
                    nrm.Add(new Vector3(n.x / thin, n.y, n.z).normalized);
                }
            }
            var idx = new List<int>();
            void Tri(int a, int b, int c)
            {
                // Unity's front face: Cross(b - a, c - a) points out
                var outward = nrm[a] + nrm[b] + nrm[c];
                if (Vector3.Dot(Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]), outward) < 0) (b, c) = (c, b);
                idx.Add(a); idx.Add(b); idx.Add(c);
            }
            for (int i = 0; i < 2 * caps + 1; i++)
                for (int j = 0; j < radial; j++)
                {
                    int a = i * radial + j, b = i * radial + (j + 1) % radial, c = a + radial, d = b + radial;
                    Tri(a, c, b); Tri(b, c, d);
                }
            var m = new Mesh { name = "racked board" };
            m.SetVertices(pos);
            m.SetNormals(nrm);
            m.SetTriangles(idx, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>platter or T-bar hanger from the low cable; origin at the cable</summary>
        public static Mesh SurfaceHanger(bool tbar)
        {
            var p = new Parts();
            p.Box(0.2f, 0.2f, 0.3f, 0, -0.05f, 0, DARK);
            p.Cyl(0.025f, 0.025f, 2.4f, 0, -1.3f, 0, STEEL, 6);
            if (tbar) p.Box(1.2f, 0.06f, 0.08f, 0, -2.5f, 0, DARK);
            else p.Cyl(0.2f, 0.2f, 0.05f, 0, -2.5f, 0, DARK, 12);
            return p.Build(tbar ? "t-bar" : "platter");
        }

        /// <summary>station: legs, machinery housing, pitched roof, bull wheel at the line end, loading platform, operator hut</summary>
        public static Mesh Terminal(LiftKind kind)
        {
            var p = new Parts();
            if (kind == LiftKind.surface)
            {
                p.Cyl(0.3f, 0.3f, 4.5f, 0, 2.25f, 0, GREY, 8);
                p.Cyl(1.2f, 1.2f, 0.3f, 0, 3.6f, 0, DARK, 16);
                p.Box(1.4f, 0.9f, 1.2f, 0, 0.45f, 1.2f, GREY);
                return p.Build("surface terminal");
            }
            float L = kind == LiftKind.gondola ? 20 : 14, W = kind == LiftKind.gondola ? 9 : 7, H = 6.5f;
            foreach (float z in new[] { 0, L * 0.4f, -L * 0.4f })
                foreach (int s in new[] { -1, 1 }) p.Box(0.5f, H, 0.5f, s * (W / 2 - 0.3f), H / 2, z, GREY);
            p.Box(W, 1.2f, L, 0, H + 0.6f, 0, DARK);
            foreach (int s in new[] { -1, 1 }) p.Box(W / 2 + 0.6f, 0.18f, L + 1, s * (W / 4 + 0.1f), H + 1.2f + 0.9f, 0, RED, 0, s * 0.42f);
            p.Cyl(2.2f, 2.2f, 0.3f, 0, H + 1.2f, -L / 2 + 2.5f, STEEL, 24);
            p.Box(W - 1.5f, 0.12f, 6, 0, 0.06f, L / 2 - 3, DARK);
            p.Box(3, 2.4f, 2.4f, -W / 2 + 1.6f, 1.2f, L / 2 - 1.5f, CREAM);
            return p.Build($"{kind} terminal");
        }

        /// <summary>magic carpet belt with side rails, 1 m long (scaled along z)</summary>
        public static Mesh Carpet()
        {
            var p = new Parts();
            p.Box(1.6f, 0.12f, 1, 0, 0.06f, 0, DARK);
            p.Box(0.08f, 0.5f, 1, -0.84f, 0.25f, 0, STEEL);
            p.Box(0.08f, 0.5f, 1, 0.84f, 0.25f, 0, STEEL);
            return p.Build("carpet");
        }
    }
}

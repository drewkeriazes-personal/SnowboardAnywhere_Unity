using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>a double 3-vector, for the few THREE.Vector3 calls generate.ts makes</summary>
    public struct V3
    {
        public double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) => new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator *(V3 a, double k) => new V3(a.X * k, a.Y * k, a.Z * k);
        public double LengthSq => X * X + Y * Y + Z * Z;
        public V3 Normalized() { double l = Math.Sqrt(LengthSq); return l > 0 ? this * (1 / l) : this; }
        public static V3 Cross(V3 a, V3 b) => new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
        public static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        /// <summary>THREE applyAxisAngle: about the unit axis k by a</summary>
        public V3 Rotate(V3 k, double a)
        {
            double c = Math.Cos(a), s = Math.Sin(a);
            return this * c + Cross(k, this) * s + k * (Dot(k, this) * (1 - c));
        }
    }

    /// <summary>a linear RGB colour (THREE.Color: a hex is sRGB and converts to linear)</summary>
    public struct Rgb
    {
        public double R, G, B;
        public Rgb(double r, double g, double b) { R = r; G = g; B = b; }
        static double Lin(double c) => c < 0.04045 ? c * 0.0773993808 : Math.Pow(c * 0.9478672986 + 0.0521327014, 2.4);
        public static Rgb Hex(uint h) => new Rgb(Lin((h >> 16 & 255) / 255.0), Lin((h >> 8 & 255) / 255.0), Lin((h & 255) / 255.0));
        public Rgb Lerp(Rgb o, double t) => new Rgb(R + (o.R - R) * t, G + (o.G - G) * t, B + (o.B - B) * t);
        public static Rgb operator *(Rgb a, double k) => new Rgb(a.R * k, a.G * k, a.B * k);
        public static Rgb operator *(Rgb a, double[] k) => new Rgb(a.R * k[0], a.G * k[1], a.B * k[2]);
    }

    /// <summary>
    /// One built LOD mesh in the TS kit's frame (three.js: x east, y up, z = -north), unit height, crown radius 1: per
    /// vertex position, normal, uv, colour (linear, the tint over the atlas cell mean times the baked AO), snowHold, kCore
    /// (natural crown radius / height, core radius, lean x and z per unit height) and kRoot (1 on the trunk's base ring).
    /// The first CastCount indices cast shadows; the rest sit inside the shell (FEAT-158).
    /// </summary>
    public sealed class KitMesh
    {
        public float[] Pos, Nor, Uv, Col, Hold, Core, Root;
        /// <summary>
        /// how snow lies on each vertex's part: <see cref="BranchCard"/> along the card's stems (<see cref="SnowCatch"/>),
        /// <see cref="NearTrunk"/> down the trunk's windward side, <see cref="Plain"/> in round patches; null: all plain
        /// </summary>
        public float[] Kind;
        public const float Plain = 0, BranchCard = 1, NearTrunk = -1;
        /// <summary>
        /// a close tree's snow itself, on its spray at no depth: uv is how deep it gets (crown radii) and the load it starts at, the
        /// colour its shade (red) and the place on its lump along and across it (green and blue, 0.5 the middle)
        /// </summary>
        public const float SnowCap = 2;
        public int[] Idx;
        public int CastCount;
        public int Triangles => Idx.Length / 3;
        public int VertexCount => Pos.Length / 3;
    }

    /// <summary>TS generate.ts Builder: accumulates one mesh in the unit-height tree frame (natural radius)</summary>
    public sealed class KitBuilder
    {
        public readonly List<double> Pos = new List<double>(), Nor = new List<double>(), Uv = new List<double>(), Col = new List<double>(), Hold = new List<double>();
        public readonly List<int> Idx = new List<int>(), IdxInner = new List<int>(), RootV = new List<int>();
        public double HoldK = 1;
        /// <summary>the <see cref="KitMesh.Kind"/> of the vertices added from here on</summary>
        public float Kind = KitMesh.Plain;
        readonly List<float> kinds = new List<float>();
        /// <summary>FEAT-298: natural crown radius / height, core radius, lean x, lean z per unit height; null: none</summary>
        public double[] Core;
        public double NormR = 0.15, NormY = 0.5;
        /// <summary>
        /// a bent branch card as one quad from its root to its tip (the mid-distance cards): two triangles in place of four,
        /// the same random draws, so the tree keeps its plan and only the kink at each card's middle goes. Trunks get at most
        /// 4 sides (TreeShapes)
        /// </summary>
        public bool Chords;

        public int Count => Pos.Count / 3;

        public int Vert(double x, double y, double z, double nx, double ny, double nz, double u, double v, Rgb c, double ao, double hold = 1)
        {
            double l = Geom2D.Length(nx, ny, nz);
            if (l == 0) l = 1;
            Pos.Add(x); Pos.Add(y); Pos.Add(z); Nor.Add(nx / l); Nor.Add(ny / l); Nor.Add(nz / l); Uv.Add(u); Uv.Add(v);
            Col.Add(c.R * ao); Col.Add(c.G * ao); Col.Add(c.B * ao);
            Hold.Add(HoldK * hold);
            kinds.Add(Kind);
            return Count - 1;
        }

        /// <summary>the soft crown normal: outward from the trunk, tilted up, the same for both LODs</summary>
        public (double, double, double) Bent(double x, double y, double z) => (x / NormR, 0.55 + 0.35 * (y - NormY) / Math.Max(0.2, 1 - NormY), z / NormR);

        public void Tri(int a, int b, int c) { Idx.Add(a); Idx.Add(b); Idx.Add(c); }
        public void Inner(int a, int b, int c) { IdxInner.Add(a); IdxInner.Add(b); IdxInner.Add(c); }
        public int Triangles => (Idx.Count + IdxInner.Count) / 3;

        /// <summary>normalise to crown radius 1 and height 1 at the highest point (normals by the inverse transpose)</summary>
        public KitMesh Build(double radius)
        {
            int n = Count;
            float[] p = new float[n * 3], nr = new float[n * 3];
            for (int i = 0; i < p.Length; i++) { p[i] = (float)Pos[i]; nr[i] = (float)Nor[i]; }
            double top = 0;
            for (int i = 1; i < p.Length; i += 3) top = Math.Max(top, p[i]);
            if (top == 0) top = 1;
            for (int i = 0; i < p.Length; i += 3)
            {
                p[i] = (float)(p[i] / radius); p[i + 1] = (float)(p[i + 1] / top); p[i + 2] = (float)(p[i + 2] / radius);
                double nx = nr[i] * radius, ny = nr[i + 1] * top, nz = nr[i + 2] * radius, l = Geom2D.Length(nx, ny, nz);
                if (l == 0) l = 1;
                nr[i] = (float)(nx / l); nr[i + 1] = (float)(ny / l); nr[i + 2] = (float)(nz / l);
            }
            var kc = new float[n * 4];
            if (Core != null)
                for (int i = 0; i < kc.Length; i += 4)
                {
                    kc[i] = (float)Core[0]; kc[i + 1] = (float)(Core[1] / radius); kc[i + 2] = (float)(Core[2] * top / radius); kc[i + 3] = (float)(Core[3] * top / radius);
                }
            var kr = new float[n];
            foreach (int i in RootV) kr[i] = 1;
            var idx = new int[Idx.Count + IdxInner.Count];
            Idx.CopyTo(idx); IdxInner.CopyTo(idx, Idx.Count);
            float[] F(List<double> l) { var a = new float[l.Count]; for (int i = 0; i < a.Length; i++) a[i] = (float)l[i]; return a; }
            return new KitMesh
            {
                Pos = p, Nor = nr, Uv = F(Uv), Col = F(Col), Hold = F(Hold), Core = kc, Root = kr, Kind = kinds.ToArray(), Idx = idx,
                CastCount = Idx.Count,
            };
        }
    }

    /// <summary>a path point: position and radius</summary>
    public struct Pt
    {
        public double X, Y, Z, R;
        public Pt(double x, double y, double z, double r) { X = x; Y = y; Z = z; R = r; }
    }

    /// <summary>TS generate.ts tube, card, starCone and blob</summary>
    public static class KitParts
    {
        /// <summary>FEAT-157: snow hold on bark, and the share a branch card keeps at its tip</summary>
        public const double TUBE_HOLD = 0.2, TIP_HOLD = 0.4;
        /// <summary>a chord card's root width, in card widths: the mean of the bent card's root half (0.55 to 1)</summary>
        const double CHORD_ROOT = 0.775;

        public static double Lerp(double a, double b, double t) => a + (b - a) * t;
        public static double Clamp01(double v) => Math.Max(0, Math.Min(1, v));

        /// <summary>a tapered tube along a polyline; each segment maps the bark swatch once. hold: per path point 0..1 (null: bark's thin line)</summary>
        public static void Tube(KitBuilder b, IList<Pt> path, int sides, UvRect uv, Rgb c, Func<double, double> ao, bool close = false, Func<double, double> hold = null)
        {
            for (int s = 0; s < path.Count - 1; s++)
            {
                Pt p0 = path[s], p1 = path[s + 1];
                double ax = p1.X - p0.X, ay = p1.Y - p0.Y, az = p1.Z - p0.Z, al = Geom2D.Length(ax, ay, az);
                if (al == 0) al = 1;
                double dx = ax / al, dy = ay / al, dz = az / al;
                double ux = 0, uy = 0, uz = 1;
                if (Math.Abs(dz) > 0.9) { ux = 1; uz = 0; }
                double px = dy * uz - dz * uy, py = dz * ux - dx * uz, pz = dx * uy - dy * ux;
                double pl = Geom2D.Length(px, py, pz); px /= pl; py /= pl; pz /= pl;
                double qx = dy * pz - dz * py, qy = dz * px - dx * pz, qz = dx * py - dy * px;
                int bas = b.Count;
                for (int ring = 0; ring < 2; ring++)
                {
                    var p = ring == 1 ? p1 : p0;
                    double hd = hold != null ? hold((double)(s + ring) / (path.Count - 1)) : TUBE_HOLD;
                    for (int i = 0; i <= sides; i++)
                    {
                        double a = (double)i / sides * Math.PI * 2, ca = Math.Cos(a), sa = Math.Sin(a);
                        double nx = px * ca + qx * sa, ny = py * ca + qy * sa, nz = pz * ca + qz * sa;
                        b.Vert(p.X + nx * p.R, p.Y + ny * p.R, p.Z + nz * p.R, nx, ny, nz, Lerp(uv.U0, uv.U1, (double)i / sides), ring == 1 ? uv.V1 : uv.V0, c, ao(p.Y), hd);
                    }
                }
                for (int i = 0; i < sides; i++)
                {
                    int a = bas + i, bb = bas + i + 1, c0 = bas + sides + 1 + i, d = bas + sides + 2 + i;
                    b.Tri(a, c0, bb); b.Tri(bb, c0, d);
                }
            }
            if (close)
            {
                var e = path[path.Count - 1];
                int tip = b.Vert(e.X, e.Y + e.R * 1.5, e.Z, 0, 1, 0, (uv.U0 + uv.U1) / 2, uv.V1, c, ao(e.Y), TUBE_HOLD);
                int ring0 = b.Count - 1 - (sides + 1);
                for (int i = 0; i < sides; i++) b.Tri(ring0 + i, ring0 + i + 1, tip);
            }
        }

        public delegate double CardAo(double x, double y, double z, double t);

        /// <summary>a branch card from o along dir for len, width across, rolled about its axis, the outer half bent down by bend</summary>
        public static void Card(KitBuilder b, V3 o, V3 dir, double len, double width, double roll, double bend, UvRect uv, Rgb c, CardAo ao, bool single = false, bool flipV = false)
        {
            var d = dir.Normalized();
            var side = new V3(-d.Z, 0, d.X);
            if (side.LengthSq < 1e-6) side = new V3(1, 0, 0);
            side = side.Normalized().Rotate(d, roll);
            var down = V3.Cross(side, d).Normalized();
            if (down.Y > 0) down = down * -1;
            int segs = single ? 1 : 2;
            var pts = new List<V3> { o };
            V3 cur = o, cd = d;
            for (int s = 0; s < segs; s++)
            {
                if (s == 1) cd = (cd * Math.Cos(bend) + down * Math.Sin(bend)).Normalized();
                cur = cur + cd * (len / segs);
                pts.Add(cur);
            }
            // a chord's root is as wide as the bent card's root half on average, so the quad covers the same area
            bool chord = b.Chords && segs == 2;
            if (chord) { pts.RemoveAt(1); segs = 1; }
            int bas = b.Count;
            for (int s = 0; s <= segs; s++)
            {
                double t = (double)s / segs, w = width * (s == 0 ? (chord ? CHORD_ROOT : 0.55) : 1) * 0.5;
                for (int k = 0; k < 2; k++)
                {
                    int sgn = k == 1 ? 1 : -1;
                    var p = pts[s] + side * (sgn * w);
                    var (nx, ny, nz) = b.Bent(p.X, p.Y, p.Z);
                    double u = Lerp(uv.U0, uv.U1, t), v = flipV ? Lerp(uv.V1, uv.V0, k) : Lerp(uv.V0, uv.V1, k);
                    b.Vert(p.X, p.Y, p.Z, nx, ny, nz, u, v, c, ao(p.X, p.Y, p.Z, t), 1 - (1 - TIP_HOLD) * t * t);
                }
            }
            for (int s = 0; s < segs; s++)
            {
                int a = bas + s * 2;
                b.Tri(a, a + 1, a + 2); b.Tri(a + 1, a + 3, a + 2);
            }
        }

        /// <summary>a star-edged cone (LOD1 tier): points tips drooping by droop, apex at top, a concave underside</summary>
        public static void StarCone(KitBuilder b, double y0, double top, double r, int points, double rot, double droop, UvRect uv, Rgb c, double aoLo, double cx = 0, double cz = 0, double under = 0.25)
        {
            int n = points * 2, apex = b.Count;
            var (anx, any, anz) = b.Bent(cx, top, cz);
            b.Vert(cx, top, cz, anx, any, anz, (uv.U0 + uv.U1) / 2, uv.V1, c, 1);
            int ring = b.Count;
            for (int i = 0; i < n; i++)
            {
                double a = rot + (double)i / n * Math.PI * 2, rr = i % 2 == 1 ? r * 0.7 : r, yy = y0 - (i % 2 == 1 ? 0 : droop * r);
                double x = cx + Math.Cos(a) * rr, z = cz + Math.Sin(a) * rr;
                var (nx, ny, nz) = b.Bent(x, yy, z);
                b.Vert(x, yy, z, nx, ny, nz, Lerp(uv.U0, uv.U1, (double)i / n), uv.V0, c, aoLo, i % 2 == 1 ? 0.85 : TIP_HOLD + 0.1);
            }
            int hub = b.Count;
            b.Vert(cx, y0 + (top - y0) * under, cz, 0, -1, 0, (uv.U0 + uv.U1) / 2, (uv.V0 + uv.V1) / 2, c, aoLo * 0.6, 0);
            for (int i = 0; i < n; i++)
            {
                int a = ring + i, bb = ring + (i + 1) % n;
                b.Tri(apex, bb, a); b.Inner(hub, a, bb);
            }
        }

        /// <summary>a blob (LOD1 clump): a star ring with an apex above and below</summary>
        public static void Blob(KitBuilder b, double cx, double cy, double cz, double r, double hUp, double hDown, int points, double rot, UvRect uv, Rgb c)
        {
            int n = points * 2, top = b.Count;
            var (tnx, tny, tnz) = b.Bent(cx, cy + hUp, cz);
            b.Vert(cx, cy + hUp, cz, tnx, tny, tnz, (uv.U0 + uv.U1) / 2, uv.V1, c, 1);
            int ring = b.Count;
            for (int i = 0; i < n; i++)
            {
                double a = rot + (double)i / n * Math.PI * 2, rr = i % 2 == 1 ? r * 0.75 : r;
                double x = cx + Math.Cos(a) * rr, z = cz + Math.Sin(a) * rr, y = cy - (i % 2 == 1 ? 0 : 0.15 * hDown);
                var (nx, ny, nz) = b.Bent(x, y, z);
                b.Vert(x, y, z, nx, ny, nz, Lerp(uv.U0, uv.U1, (double)i / n), (uv.V0 + uv.V1) / 2, c, 0.85, 0.7);
            }
            int bot = b.Count;
            b.Vert(cx, cy - hDown, cz, 0, -1, 0, (uv.U0 + uv.U1) / 2, uv.V0, c, 0.55, 0);
            for (int i = 0; i < n; i++)
            {
                int a = ring + i, bb = ring + (i + 1) % n;
                b.Tri(top, bb, a); b.Tri(bot, a, bb);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using SimBuildings = SnowboardAnywhere.Sim.Buildings;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>mesh buffers in pack metres (x east, y north, z up); <see cref="Buildings"/> turns them into Unity meshes</summary>
    public sealed class MeshBuf
    {
        public readonly List<double> pos = new List<double>(), nor = new List<double>();
        public readonly List<float> col = new List<float>();
        public readonly List<int> idx = new List<int>();
        public int Count => pos.Count / 3;

        public void Vert(double x, double y, double z, double nx, double ny, double nz, float[] c)
        {
            pos.Add(x); pos.Add(y); pos.Add(z);
            nor.Add(nx); nor.Add(ny); nor.Add(nz);
            col.Add(c[0]); col.Add(c[1]); col.Add(c[2]);
        }

        public void Quad(double[][] q, double nx, double ny, double nz, float[] c)
        {
            int v0 = Count;
            foreach (var p in q) Vert(p[0], p[1], p[2], nx, ny, nz, c);
            idx.Add(v0); idx.Add(v0 + 1); idx.Add(v0 + 2); idx.Add(v0); idx.Add(v0 + 2); idx.Add(v0 + 3);
        }
    }

    /// <summary>a building in real materials, its meshes (<see cref="BuiltDetail"/>'s levels) about `Origin` (pack metres)</summary>
    public readonly struct DressedBuilding
    {
        public readonly BuiltMesh[] Levels;
        public readonly (double x, double y, double z) Origin;

        public DressedBuilding(BuiltMesh[] levels, (double x, double y, double z) origin) { Levels = levels; Origin = origin; }
    }

    /// <summary>where a building stops the rider: a post (TS Collider.add) or a footprint, counter-clockwise (addFootprint)</summary>
    public interface IBuildingColliders
    {
        void Post(double x, double y, double radius, double zBase, double zTop);
        void Footprint(double[][] pts, double zBase, double zTop);
    }

    /// <summary>
    /// FEAT-442 (U-53): TS Buildings.ts extrude, one building into a cell's buffers. FEAT-071 style classes set colours,
    /// a height when OSM has none, a steep snowy gable over a footprint that fills its rectangle, and facade bands;
    /// BUG-045 canopies (building=roof) and FEAT-323 station shelters are a roof on posts. The base is sunk SINK m below
    /// the pipeline's lowest ground (zBase). TS samples loaded tiles first, but the world builds before any tile has
    /// loaded, so it reads zBase and zMax too.
    /// </summary>
    public sealed class BuildingMesh
    {
        const double SINK = 2.5;
        /// <summary>BUG-045: a canopy's post width and the fascia depth under its roof edge (m)</summary>
        const double POST = 0.35, CANOPY_FASCIA = 0.6;
        /// <summary>a lean-to's roof falls this much across its depth at most (m), and the share of the depth it falls</summary>
        const double LEAN_RISE = 2.5, LEAN_PITCH = 0.3;
        /// <summary>edges shorter than this (m) get the plain wall quad only, no facade bands</summary>
        const double MIN_FACADE_EDGE = 3;
        const double STOREY = 3.2, STONE_H = 0.8, OVERHANG = 0.6, SNOW_T = 0.25;
        /// <summary>a footprint must fill this much of its rectangle to get a pitched roof</summary>
        const double MIN_FILL = 0.72;
        /// <summary>unnamed village blocks bigger than this (m2) keep a flat roof</summary>
        const double FLAT_BLOCK_M2 = 2500;
        /// <summary>buildings this far above the lowest building in the pack count as on the mountain (m)</summary>
        const double MOUNTAIN_ABOVE = 180;

        enum Style { Mountain, Village, Residential, Hut, Utility }
        static readonly HashSet<string> Residential = new HashSet<string> { "residential", "house", "detached", "semidetached_house", "terrace", "cabin", "apartments" };
        static readonly HashSet<string> UtilityKinds = new HashSet<string> { "industrial", "warehouse", "garage", "garages", "parking" };
        /// <summary>roof pitch as rise over half-span, by style</summary>
        static readonly double[] Pitch = { 0.75, 0.85, 0.8, 0.9, 0.3 };
        static readonly float[] Glass = { 0.11f, 0.13f, 0.17f }, RoofSnow = { 0.95f, 0.96f, 1.0f }, PostGrey = { 0.3f, 0.3f, 0.32f }, Eave = { 0.25f, 0.2f, 0.16f };
        /// <summary>wall, stone, trim, gable per style</summary>
        static readonly float[][][] Palette =
        {
            new[] { new[] { 0.36f, 0.25f, 0.17f }, new[] { 0.42f, 0.41f, 0.39f }, new[] { 0.22f, 0.15f, 0.1f }, new[] { 0.33f, 0.23f, 0.15f } },
            new[] { new[] { 0.86f, 0.81f, 0.7f }, new[] { 0.5f, 0.48f, 0.45f }, new[] { 0.3f, 0.2f, 0.13f }, new[] { 0.38f, 0.26f, 0.17f } },
            new[] { new[] { 0.58f, 0.45f, 0.32f }, new[] { 0.45f, 0.43f, 0.4f }, new[] { 0.26f, 0.18f, 0.12f }, new[] { 0.5f, 0.38f, 0.27f } },
            new[] { new[] { 0.42f, 0.3f, 0.2f }, new[] { 0.4f, 0.39f, 0.37f }, new[] { 0.24f, 0.16f, 0.1f }, new[] { 0.4f, 0.28f, 0.18f } },
            new[] { new[] { 0.58f, 0.56f, 0.53f }, new[] { 0.45f, 0.44f, 0.42f }, new[] { 0.3f, 0.3f, 0.3f }, new[] { 0.58f, 0.56f, 0.53f } },
        };

        /// <summary>the lowest building base in the pack (the village floor)</summary>
        readonly double valleyFloor;
        readonly Dictionary<BuildingFeature, Shelter> shelters;
        readonly IBuildingColliders colliders;
        /// <summary>BUG-024: the contract's big lodge, for packs with no zMax</summary>
        readonly BigLodgeRule bigLodge;
        /// <summary>where buildings drawn in real materials go instead of the cell (null: every building is drawn plain)</summary>
        readonly List<DressedBuilding> dressed;

        /// <summary>the one building -heroes draws in real materials, for its look to be judged before the rest get it</summary>
        public const string Hero = "Wall Street Building";

        public BuildingMesh(IReadOnlyList<BuildingFeature> all, Dictionary<BuildingFeature, Shelter> shelters, IBuildingColliders colliders,
            BigLodgeRule bigLodge, List<DressedBuilding> dressed = null)
        {
            double vf = double.PositiveInfinity;
            foreach (var b in all) if (!double.IsNaN(b.ZBase) && !double.IsInfinity(b.ZBase)) vf = Math.Min(vf, b.ZBase);
            valleyFloor = double.IsInfinity(vf) ? 0 : vf;
            this.shelters = shelters;
            this.colliders = colliders;
            this.bigLodge = bigLodge;
            this.dressed = dressed;
        }

        /// <summary>every building into its 1 km cell's buffers (binned by its first point), in the order TS makes its meshes</summary>
        public static List<((int x, int y) key, MeshBuf mesh)> Cells(Features f, Dictionary<BuildingFeature, Shelter> shelters,
            IBuildingColliders colliders, BigLodgeRule bigLodge, List<DressedBuilding> dressed = null)
        {
            var extrude = new BuildingMesh(f.Buildings, shelters, colliders, bigLodge, dressed);
            var cells = new List<((int, int), MeshBuf)>();
            var at = new Dictionary<(int, int), MeshBuf>();
            foreach (var b in f.Buildings)
            {
                if (b.Points.Length < 3) continue;
                var k = ((int)Math.Floor(b.Points[0][0] / 1000), (int)Math.Floor(b.Points[0][1] / 1000));
                if (!at.TryGetValue(k, out var m)) { at[k] = m = new MeshBuf(); cells.Add((k, m)); }
                extrude.Extrude(b, m);
            }
            cells.RemoveAll(c => c.Item2.Count == 0);
            return cells;
        }

        public void Extrude(BuildingFeature b, MeshBuf m)
        {
            var pts = new List<double[]>(b.Points);
            if (pts.Count > 3 && pts[0][0] == pts[pts.Count - 1][0] && pts[0][1] == pts[pts.Count - 1][1]) pts.RemoveAt(pts.Count - 1);
            if (pts.Count < 3) return;
            // BUG-024: the roof goes above the HIGHEST ground, or a big footprint on a slope is buried uphill
            double hi = b.ZMax ?? b.ZBase;
            double bse = b.ZBase - SINK;
            double sArea = Shelters.SignedArea2(pts), area = Math.Abs(sArea) / 2;
            string kind = b.Kind ?? "yes";
            bool named = !string.IsNullOrEmpty(b.Name);
            var style = StyleOf(b, kind, named, area);
            // a missing (0 or NaN) height falls back to 5 m
            double height = Math.Max(3, b.Height != 0 && !double.IsNaN(b.Height) ? b.Height : 5);
            // older packs: a big named lodge with only the 5.5 m default is 3 to 4 storeys (Eagle's Nest); packs with zMax
            // already apply this in MapPacker's build_pack.py
            if (b.ZMax == null && named && height <= 5.5 && area > bigLodge.MinArea) height = bigLodge.Height;
            // FEAT-071: the pipeline's untagged default becomes a height by class and size
            if (b.HeightDefault) height = ClassHeight(style, kind, area, named);
            double top = hi + height;
            var P = Palette[(int)style];
            float[] wall = P[0];
            if (sArea < 0) pts.Reverse(); // counter-clockwise so wall normals face out
            int n = pts.Count;
            shelters.TryGetValue(b, out var shelter);
            bool canopy = kind == "roof" || shelter != null;
            // the roof height at a point: level, or for a lean-to falling away from the wall it leans on
            Func<double, double, double> roofZ = (x, y) => top;
            double lnx = 0, lny = 0, lv0 = 0, lg = 0;
            bool lean = shelter != null && shelter.LeanTo;
            if (lean)
            {
                double cx = 0, cy = 0;
                foreach (var p in pts) { cx += p[0] / n; cy += p[1] / n; }
                double wx = cx, wy = cy, wd = double.PositiveInfinity;
                var w = shelter.wall;
                for (int i = 0; i < w.Length; i++)
                {
                    double[] a = w[i], c = w[(i + 1) % w.Length];
                    double dx = c[0] - a[0], dy = c[1] - a[1], l2 = dx * dx + dy * dy;
                    double t = Math.Max(0, Math.Min(1, ((cx - a[0]) * dx + (cy - a[1]) * dy) / (l2 > 0 ? l2 : 1)));
                    double qx = a[0] + dx * t, qy = a[1] + dy * t, d = Geom2D.Length(cx - qx, cy - qy);
                    if (d < wd) { wd = d; wx = qx; wy = qy; }
                }
                double nLen = Geom2D.Length(cx - wx, cy - wy), nl = nLen > 0 ? nLen : 1;
                lnx = (cx - wx) / nl; lny = (cy - wy) / nl;
                double v0 = double.PositiveInfinity, v1 = double.NegativeInfinity;
                foreach (var p in pts) { double v = p[0] * lnx + p[1] * lny; v0 = Math.Min(v0, v); v1 = Math.Max(v1, v); }
                double depth = Math.Max(1, v1 - v0), rise = Math.Min(LEAN_RISE, depth * LEAN_PITCH);
                lv0 = v0; lg = rise / depth;
                roofZ = (x, y) => top - lg * (x * lnx + y * lny - lv0);
            }
            if (canopy)
            {
                foreach (var p in Shelters.CanopyPosts(pts))
                {
                    // the way in and out along the lift's line stays clear, and a lean-to stands on its open side only
                    if (shelter != null && (!shelter.lines.TrueForAll(l => Math.Abs((p[0] - l.x) * l.uy - (p[1] - l.y) * l.ux) >= Shelters.LINE_CLEAR) ||
                                            lean && SimBuildings.polyDist(shelter.wall, p[0], p[1]) < Shelters.ATTACH_GAP)) continue;
                    double pt = roofZ(p[0], p[1]);
                    colliders?.Post(p[0], p[1], POST / 2 + 0.05, bse, pt);
                    for (int i = 0; i < 4; i++)
                    {
                        double a0 = i * Math.PI / 2 + Math.PI / 4, a1 = a0 + Math.PI / 2, r = POST * 0.71;
                        double x0 = p[0] + Math.Cos(a0) * r, y0 = p[1] + Math.Sin(a0) * r, x1 = p[0] + Math.Cos(a1) * r, y1 = p[1] + Math.Sin(a1) * r;
                        m.Quad(new[] { new[] { x0, y0, bse }, new[] { x1, y1, bse }, new[] { x1, y1, pt }, new[] { x0, y0, pt } },
                            Math.Cos(a0 + Math.PI / 4), Math.Sin(a0 + Math.PI / 4), 0, PostGrey);
                    }
                }
            }
            else colliders?.Footprint(pts.ConvertAll(p => new[] { p[0], p[1] }).ToArray(), bse, top);
            if (dressed != null && !canopy && b.Name == Hero)
            {
                (double x, double y, double z) origin = default;
                var levels = BuiltDetail.Make(finest => VillageKit.Build(pts, area, bse, hi, top, Pitch[(int)style], out origin, finest));
                dressed.Add(new DressedBuilding(levels, origin));
                return;
            }
            Walls(pts, m, canopy, roofZ, bse, top, hi, style, P);
            Roof(b, pts, m, canopy, shelter, lean ? new[] { lnx, lny, lg } : null, roofZ, top, area, style, P);
        }

        /// <summary>one quad per edge with a flat normal and FEAT-071 facade bands (a canopy only has a fascia under its roof edge)</summary>
        static void Walls(List<double[]> pts, MeshBuf m, bool canopy, Func<double, double, double> roofZ, double bse, double top, double g, Style style, float[][] P)
        {
            int n = pts.Count;
            int storeys = Math.Max(1, (int)Math.Floor((top - g) / STOREY + 0.5));
            for (int i = 0; i < n; i++)
            {
                double[] a = pts[i], c = pts[(i + 1) % n];
                double ex = c[0] - a[0], ey = c[1] - a[1], el = Geom2D.Length(ex, ey), len = el > 0 ? el : 1;
                double nx = ey / len, ny = -ex / len; // outward for a CCW footprint
                if (canopy)
                {
                    double za = roofZ(a[0], a[1]), zc = roofZ(c[0], c[1]);
                    m.Quad(new[] { new[] { a[0], a[1], za - CANOPY_FASCIA }, new[] { c[0], c[1], zc - CANOPY_FASCIA }, new[] { c[0], c[1], zc }, new[] { a[0], a[1], za } }, nx, ny, 0, P[0]);
                    continue;
                }
                m.Quad(new[] { new[] { a[0], a[1], bse }, new[] { c[0], c[1], bse }, new[] { c[0], c[1], top }, new[] { a[0], a[1], top } }, nx, ny, 0, P[0]);
                if (len < MIN_FACADE_EDGE) continue;
                // a stone base band up to the highest ground plus a little, a dark window band per storey (huts get one
                // small one), and a timber band under the eaves, just proud of the wall
                double ox = nx * 0.04, oy = ny * 0.04;
                void Band(double z0, double z1, double inset, float[] colour)
                {
                    if (len < 2 * inset + 0.8 || z1 <= z0) return;
                    double ux = ex / len, uy = ey / len, ax = a[0] + ux * inset + ox, ay = a[1] + uy * inset + oy, cx = c[0] - ux * inset + ox, cy = c[1] - uy * inset + oy;
                    m.Quad(new[] { new[] { ax, ay, z0 }, new[] { cx, cy, z0 }, new[] { cx, cy, z1 }, new[] { ax, ay, z1 } }, nx, ny, 0, colour);
                }
                Band(bse, g + STONE_H, 0, P[1]);
                for (int k = 0; k < storeys; k++)
                {
                    double z0 = g + k * STOREY + (k == 0 ? STONE_H + 0.3 : 0.9), z1 = g + k * STOREY + 2.2;
                    if (z1 < top - 0.4) Band(z0, z1, style == Style.Hut ? Math.Max(0.6, len / 2 - 0.5) : 0.7, Glass);
                }
                Band(top - 0.35, top, 0, P[2]);
            }
        }

        /// <summary>
        /// FEAT-071: a steep snowy gable over the footprint's rectangle (along its longest edge) when the footprint fills
        /// most of it; L and T shapes, big village blocks and utility sheds keep a flat snow roof with a dark eave strip.
        /// `lean` is a lean-to's (nx, ny, fall per metre).
        /// </summary>
        void Roof(BuildingFeature b, List<double[]> pts, MeshBuf m, bool canopy, Shelter shelter, double[] lean, Func<double, double, double> roofZ,
            double top, double area, Style style, float[][] P)
        {
            int n = pts.Count;
            float[] wall = P[0], under = { wall[0] * 0.6f, wall[1] * 0.6f, wall[2] * 0.6f };
            var box = new RoofBox(pts, area);
            bool pavilion = shelter != null && !shelter.LeanTo;
            bool flat = canopy && !pavilion || box.Fill < MIN_FILL || style == Style.Village && area > FLAT_BLOCK_M2 && string.IsNullOrEmpty(b.Name) || style == Style.Utility;
            var tris = Earcut.Triangulate(pts);
            if (!flat)
            {
                double pitch = Pitch[(int)style], ua = box.U0, ub = box.U1, va = box.V0, vb = box.V1, half = box.Half, mid = box.Mid, rise = box.Rise(pitch);
                var ((dx, dy), (qx, qy)) = (box.Along, box.Across);
                double peak = top + rise, e = OVERHANG, drop = e * pitch;
                // the two snow slopes from eave (overhang, a little lower) to the ridge, the snow's edge and a fascia under it
                foreach (int side in new[] { -1, 1 })
                {
                    double vE = side < 0 ? va - e : vb + e;
                    double[] q0 = box.At(ua - e, vE), q1 = box.At(ub + e, vE), q2 = box.At(ub + e, mid), q3 = box.At(ua - e, mid);
                    double nh = Geom2D.Length(rise, half);
                    double sx = qx * side * rise / nh, sy = qy * side * rise / nh, sz = half / nh, ez = top - drop;
                    m.Quad(side < 0
                        ? new[] { new[] { q0[0], q0[1], ez }, new[] { q1[0], q1[1], ez }, new[] { q2[0], q2[1], peak }, new[] { q3[0], q3[1], peak } }
                        : new[] { new[] { q1[0], q1[1], ez }, new[] { q0[0], q0[1], ez }, new[] { q3[0], q3[1], peak }, new[] { q2[0], q2[1], peak } }, sx, sy, sz, RoofSnow);
                    double[] f0 = side < 0 ? q0 : q1, f1 = side < 0 ? q1 : q0;
                    m.Quad(new[] { new[] { f0[0], f0[1], ez - SNOW_T }, new[] { f1[0], f1[1], ez - SNOW_T }, new[] { f1[0], f1[1], ez }, new[] { f0[0], f0[1], ez } }, qx * side, qy * side, 0, RoofSnow);
                    m.Quad(new[] { new[] { f0[0], f0[1], ez - SNOW_T - 0.25 }, new[] { f1[0], f1[1], ez - SNOW_T - 0.25 }, new[] { f1[0], f1[1], ez - SNOW_T }, new[] { f0[0], f0[1], ez - SNOW_T } }, qx * side, qy * side, 0, P[2]);
                }
                // gable ends: wall-coloured triangles from the eaves to the ridge
                foreach (int end in new[] { -1, 1 })
                {
                    double u = end < 0 ? ua : ub;
                    double[] l = box.At(u, va), r = box.At(u, vb), mm = box.At(u, mid);
                    int v0 = m.Count;
                    double[][] tri = end < 0
                        ? new[] { new[] { r[0], r[1], top }, new[] { l[0], l[1], top }, new[] { mm[0], mm[1], peak } }
                        : new[] { new[] { l[0], l[1], top }, new[] { r[0], r[1], top }, new[] { mm[0], mm[1], peak } };
                    foreach (var t in tri) m.Vert(t[0], t[1], t[2], dx * end, dy * end, 0, P[3]);
                    m.idx.Add(v0); m.idx.Add(v0 + 1); m.idx.Add(v0 + 2);
                }
                // a flat lid at the eave height, so a footprint narrower than its rectangle is closed
                Lid(pts, tris, m, (x, y) => top - 0.02, 0, 0, 1, RoofSnow, false);
                if (canopy) Lid(pts, tris, m, (x, y) => top - 0.06, 0, 0, -1, under, true); // FEAT-323: a pavilion's ceiling
                return;
            }
            // the roof's up normal: level, or for a lean-to tilted away from its wall
            double rl = lean != null ? Geom2D.Length(lean[2], 1) : 1;
            double rx = lean != null ? lean[2] * lean[0] / rl : 0, ry = lean != null ? lean[2] * lean[1] / rl : 0, rz = 1 / rl;
            if (canopy) Lid(pts, tris, m, (x, y) => roofZ(x, y) - CANOPY_FASCIA, -rx, -ry, -rz, under, true); // the underside, seen from the deck
            Lid(pts, tris, m, roofZ, rx, ry, rz, RoofSnow, false);
            if (lean != null) return; // a lean-to is the roof and its fascia, no eave strip
            // a dark eave strip just under the roof edge so flat roofs read as a building, not a snow pile
            for (int i = 0; i < n; i++)
            {
                double[] a = pts[i], c = pts[(i + 1) % n];
                double ex = c[0] - a[0], ey = c[1] - a[1], el = Geom2D.Length(ex, ey), len = el > 0 ? el : 1;
                double nx = ey / len, ny = -ex / len, ox = nx * 0.15, oy = ny * 0.15;
                m.Quad(new[] { new[] { a[0] + ox, a[1] + oy, top - 0.5 }, new[] { c[0] + ox, c[1] + oy, top - 0.5 }, new[] { c[0] + ox, c[1] + oy, top + 0.05 }, new[] { a[0] + ox, a[1] + oy, top + 0.05 } }, nx, ny, 0, Eave);
            }
        }

        /// <summary>the footprint as one triangulated sheet at roofZ; `down` reverses the winding to face the ground</summary>
        static void Lid(List<double[]> pts, List<int> tris, MeshBuf m, Func<double, double, double> z, double nx, double ny, double nz, float[] c, bool down)
        {
            int v0 = m.Count;
            foreach (var p in pts) m.Vert(p[0], p[1], z(p[0], p[1]), nx, ny, nz, c);
            for (int t = 0; t < tris.Count; t += 3)
            {
                m.idx.Add(v0 + tris[t]);
                m.idx.Add(v0 + tris[t + (down ? 2 : 1)]);
                m.idx.Add(v0 + tris[t + (down ? 1 : 2)]);
            }
        }

        Style StyleOf(BuildingFeature b, string kind, bool named, double area)
        {
            if (!named && area < 60) return Style.Hut;
            if (Residential.Contains(kind) && kind != "apartments") return Style.Residential;
            if (b.ZBase > valleyFloor + MOUNTAIN_ABOVE) return Style.Mountain;
            if (!named && UtilityKinds.Contains(kind)) return Style.Utility;
            return Style.Village;
        }

        /// <summary>height for a building with only the pipeline's default: by class, size and name (m, eave height)</summary>
        static double ClassHeight(Style style, string kind, double area, bool named)
        {
            if (style == Style.Hut) return 3;
            if (style == Style.Residential) return area > 250 ? 7 : 6.4;
            if (kind == "hotel" || kind == "apartments") return area > 1500 ? 16 : 13;
            if (style == Style.Mountain) return named && area > 1000 ? 12 : area > 300 ? 7 : 4.5;
            if (style == Style.Utility) return 6;
            return area > 1200 ? 12 : area > 300 ? 9.6 : 6.4; // village: 2 to 4 storeys
        }
    }
}

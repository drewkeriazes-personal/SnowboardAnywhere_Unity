using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-46 (TS FEAT-292, world/trees/clumps.ts): the far forest as clump impostors, the plain part. Stand patches (a disc of
    /// the kit's trees, RD in radius, whose rim thins so the discs on the Cell grid blend) at four crown covers and two
    /// seeds, in the pack's species mix; the bake frames; and the placement, one clump per forested Cell from the crown
    /// cover and the mid or far heights. The bake and the draw are the renderer's (Game/Trees/ClumpCanopy.cs).
    /// </summary>
    public static class Clumps
    {
        public const double Cell = 64;
        public const int BlockCells = 16;
        public const double Block = Cell * BlockCells;
        /// <summary>the baked disc's radius: past the circumscribed circle of a Cell square, so neighbours overlap</summary>
        public static readonly double RD = Cell * Math.Sqrt(0.5) * 1.2;
        const double RIM = 0.6, RIM_KEEP = 0.25;
        /// <summary>crown overhang past the disc and the tallest tree (m)</summary>
        public const double Over = 4, HMax = 30;
        /// <summary>the depth range the normal atlas's alpha holds (m either side of the card)</summary>
        public static readonly double DMax = RD + Over + HMax;
        /// <summary>crown cover of each baked class</summary>
        public static readonly double[] Shares = { 0.08, 0.18, 0.3, 0.48 };
        public const int Seeds = 2, Tile = 192;
        /// <summary>bake elevations (rad over the ground plane)</summary>
        public static readonly double[] Els = Array.ConvertAll(new double[] { 3, 12, 25, 45, 70 }, d => d * Math.PI / 180);
        public static int Cols => Els.Length;
        public static int Rows => Shares.Length * Seeds;
        /// <summary>card width (m)</summary>
        public static readonly double W = 2 * (RD + Over);
        /// <summary>the world elevation every tile is seen from; tile i's ground rises away by Tilt(i)</summary>
        public static readonly double Eye = 5 * Math.PI / 180;
        public static double Tilt(int i) => Els[i] - Eye;
        /// <summary>a clump's own height factor range</summary>
        public const double HsMin = 0.75, HsMax = 1.25;
        /// <summary>the share of the canopy the clumps carry (the terrain adds what they miss: TS TerrainMaterial uClump)</summary>
        public const double Rho = 0.7;
        /// <summary>m the clumps reach at least (TS CLUMP_FAR_MIN)</summary>
        public const double FarMin = 9000;
        /// <summary>floats per placed clump: three.js x, y, z; class row + height draw; slope x, y; flip; tint</summary>
        public const int Floats = 8;

        static readonly double[][] StandH = { new double[] { 14, 28 }, new double[] { 9, 17 }, new double[] { 1, 3 }, new double[] { 10, 22 }, new double[] { 12, 22 }, new double[] { 14, 28 }, new double[] { 5, 10 }, new double[] { 8, 18 }, new double[] { 13, 24 }, new double[] { 12, 24 } };
        const double MIX_MIN = 0.03, OPEN_H = 0.65;
        static readonly double[][] MixWest = { new double[] { 0, 0.45 }, new double[] { 3, 0.4 }, new double[] { 4, 0.15 } };
        static readonly double[][] MixEast = { new double[] { 8, 0.88 }, new double[] { 9, 0.12 } };

        /// <summary>one tree of a stand patch (patch metres, x east, y away from the camera)</summary>
        public struct PatchTree { public int S, V; public double X, Y, H, Cr, Yaw; }

        static double[][] MixOf(List<double[]> shares)
        {
            double total = 0;
            foreach (var s in shares) total += s[1];
            return shares.ConvertAll(s => new[] { s[0], s[1] / total, StandH[(int)s[0]][0], StandH[(int)s[0]][1] }).ToArray();
        }

        /// <summary>
        /// TS standMix: the stands' species (kit id, share, height range m) from the pipeline's counts (meta.vegetation's
        /// treeSpecies and farTreeSpecies; no krummholz), else the region's usual forest.
        /// </summary>
        public static double[][] StandMix(PackMeta meta, SpeciesRule species)
        {
            var v = meta.Vegetation;
            var w = new double[TreeSpecies.Count];
            int sets = 0;
            foreach (var src in new[] { v?.TreeSpecies, v?.FarTreeSpecies })
            {
                if (src == null) continue;
                bool any = false;
                foreach (var kv in src)
                {
                    int id = species.IdOf(kv.Key);
                    if (id < 0 || id == 2 || !(kv.Value > 0)) continue;
                    w[id] += kv.Value; any = true;
                }
                if (any) sets++;
            }
            var kept = new List<double[]>();
            if (sets > 0) for (int s = 0; s < TreeSpecies.Count; s++) if (w[s] / sets >= MIX_MIN) kept.Add(new double[] { s, w[s] });
            if (kept.Count > 0) return MixOf(kept);
            string region = v?.Region;
            double lon = meta.LonLat != null && meta.LonLat.Length > 0 ? meta.LonLat[0] : 0;
            return MixOf(new List<double[]>(region == "east" || (region == null && lon > -100) ? MixEast : MixWest));
        }

        /// <summary>the leaf-off share of the stand mix at which the far forest starts and ends reading as leafless</summary>
        const double BareFrom = 0.4, BareTo = 0.8;

        /// <summary>
        /// How leafless the pack's far forest reads, 0 (evergreen) .. 1 (a winter hardwood forest), from the leaf-off share of
        /// <see cref="StandMix"/>. A gate, not the share itself: a pack carries one mix, and a conifer resort's aspen grows in
        /// groves of its own, so its 10 to 20 % must not grey every spruce stand.
        /// </summary>
        public static double BareStand(PackMeta meta, SpeciesRule species)
        {
            double leafOff = 0;
            foreach (var m in StandMix(meta, species)) if (TreeSpecies.LeafOff(TreeSpecies.All[(int)m[0]].Form)) leafOff += m[1];
            return Geom2D.SmoothStep(leafOff, BareFrom, BareTo);
        }

        /// <summary>
        /// The mean needle colour (linear r, g, b) of the evergreens in <see cref="StandMix"/>, by their share: what the terrain
        /// paints the far forest. The leafless species are <see cref="BareStand"/>'s, so aspen groves do not grey the spruce; a
        /// mix with no evergreen takes the west's, which <see cref="BareStand"/> then hides.
        /// </summary>
        public static double[] NeedleTone(PackMeta meta, SpeciesRule species)
        {
            var sum = new double[3];
            double shares = AddNeedles(StandMix(meta, species), sum);
            if (shares <= 0) shares = AddNeedles(MixWest, sum);
            for (int c = 0; c < 3; c++) sum[c] /= shares;
            return sum;
        }

        static double AddNeedles(double[][] mix, double[] sum)
        {
            double shares = 0;
            foreach (var m in mix)
            {
                var s = TreeSpecies.All[(int)m[0]];
                if (TreeSpecies.LeafOff(s.Form)) continue;
                shares += m[1];
                foreach (uint hex in s.Needles)
                    for (int c = 0; c < 3; c++)
                        sum[c] += m[1] * TreeSpecies.NeedleDepth(s.Form)[c] * Linear((hex >> (16 - 8 * c)) & 255) / s.Needles.Length;
            }
            return shares;
        }

        /// <summary>an sRGB byte as linear light, 0..1</summary>
        static double Linear(uint srgb)
        {
            double v = srgb / 255.0;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        /// <summary>FEAT-298 openness 0 (crowded) .. 1 (open) from the neighbours' crown cover within 10 m (TS widths.ts)</summary>
        static double Openness(CrownWidthsMeta m, double cover10)
        {
            double u = Math.Max(0, Math.Min(1, (cover10 - m.Cover[0]) / Math.Max(1e-6, m.Cover[1] - m.Cover[0])));
            return 1 - u * u * (3 - 2 * u);
        }

        static bool Widens(CrownWidthsMeta m, int s) => Array.IndexOf(m.Widen, (double)s) >= 0;

        static double OpenFactor(CrownWidthsMeta m, SpeciesRule species, int s, double open)
        {
            if (!Widens(m, s)) return 1;
            double rr = species.CrownRatio[s];
            return 1 + (Math.Max(m.Open, rr) - rr) / rr * open;
        }

        static double GridKey(double x, double y) => (Math.Floor(x / 8) + 64) * 256 + Math.Floor(y / 8) + 64;

        /// <summary>
        /// TS genPatch: a stand patch at crown cover c, clustered trees of the mix in a disc of RD with a hard core so crowns
        /// stay apart; with the pack's crown widths the trees widen by their openness and the patch thins back to its area.
        /// </summary>
        public static List<PatchTree> Patch(double c, int seed, double[][] mix, CrownWidthsMeta widths, SpeciesRule species)
        {
            var r = TreeSpecies.Rng(seed);
            double hk = widths != null ? 1 - (1 - OPEN_H) * Openness(widths, c) : 1;
            double meanA = 0;
            foreach (var m in mix) { double h = (m[2] + m[3]) / 2 * hk, cr = species.CrownRatio[(int)m[0]] * h; meanA += m[1] * Math.PI * cr * cr; }
            // DetMath here and in the disc test below: the seeded patch plants TS's trees bit for bit
            int n = (int)DetMath.round(-Math.Log(1 - c) / meanA * Cell * Cell);
            double cluster = c < 0.6 ? 0.65 : 0.35;
            var trees = new List<PatchTree>();
            var grid = new Dictionary<double, List<PatchTree>>();
            for (int tries = 0; trees.Count < n && tries < n * 40; tries++)
            {
                double x, y;
                if (trees.Count > 0 && r() < cluster)
                {
                    var p = trees[(int)Math.Floor(r() * trees.Count)];
                    double a = r() * Math.PI * 2, d = 2 + r() * 5;
                    x = p.X + Math.Cos(a) * d; y = p.Y + Math.Sin(a) * d;
                }
                else { double a = r() * Math.PI * 2, d = RD * Math.Sqrt(r()); x = Math.Cos(a) * d; y = Math.Sin(a) * d; }
                double rr = DetMath.hypot(x, y) / RD;
                if (rr > 1 || r() > 1 - (1 - RIM_KEEP) * Math.Max(0, Math.Min(1, (rr - RIM) / (1 - RIM)))) continue;
                double u = r(), acc = 0;
                var mm = mix[0];
                foreach (var e in mix) { acc += e[1]; if (u < acc) { mm = e; break; } }
                int s = (int)mm[0];
                double ht = (mm[2] + (mm[3] - mm[2]) * r()) * hk, crn = species.CrownRatio[s] * ht;
                bool clash = false;
                for (int gx = -1; gx <= 1 && !clash; gx++)
                    for (int gy = -1; gy <= 1 && !clash; gy++)
                        if (grid.TryGetValue(GridKey(x + gx * 8, y + gy * 8), out var cell))
                            foreach (var t in cell)
                            {
                                double k = 0.45 * (t.Cr + crn);
                                if ((t.X - x) * (t.X - x) + (t.Y - y) * (t.Y - y) < k * k) { clash = true; break; }
                            }
                if (clash) continue;
                var wts = TreeSpecies.All[s].Weights;
                double vu = r(), va = 0;
                int v = 0;
                for (int i = 0; i < TreeSpecies.Variants; i++) { va += wts[i]; if (vu < va) { v = i; break; } }
                var tree = new PatchTree { S = s, V = v, X = x, Y = y, H = ht, Cr = crn, Yaw = r() * Math.PI * 2 };
                trees.Add(tree);
                double key = GridKey(x, y);
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<PatchTree>();
                list.Add(tree);
            }
            return widths != null ? Widen(trees, widths, species, r) : trees;
        }

        /// <summary>TS widenPatch: widen by openness and each tree's own draw, then thin back to the crown area</summary>
        static List<PatchTree> Widen(List<PatchTree> trees, CrownWidthsMeta m, SpeciesRule species, Func<double> r)
        {
            double a0 = 0, a1 = 0;
            var f = new double[trees.Count];
            for (int i = 0; i < trees.Count; i++)
            {
                var t = trees[i];
                double near = 0;
                for (int j = 0; j < trees.Count; j++)
                {
                    var o = trees[j];
                    if (j != i && (o.X - t.X) * (o.X - t.X) + (o.Y - t.Y) * (o.Y - t.Y) < 100) near += Math.PI * o.Cr * o.Cr;
                }
                double k = m.K != null && t.S < m.K.Length ? m.K[t.S] : 1;
                double w = OpenFactor(m, species, t.S, Openness(m, Math.Min(1, near / (Math.PI * 100)))) * k
                    * (Widens(m, t.S) ? 1 - m.Jitter + 2 * m.Jitter * r() : 1);
                a0 += t.Cr * t.Cr; a1 += t.Cr * t.Cr * w * w;
                f[i] = w;
            }
            double keep = a1 > 0 ? Math.Min(1, a0 / a1) : 1;
            var outp = new List<PatchTree>();
            for (int i = 0; i < trees.Count; i++)
            {
                if (!(r() < keep)) continue;
                var t = trees[i];
                t.Cr *= f[i];
                outp.Add(t);
            }
            return outp;
        }

        /// <summary>the vertical frame of tile i (m in the bake camera's up axis from the patch centre on the ground)</summary>
        public static double[] Frame(int i)
        {
            double r = RD + Over, k = Math.Abs(Math.Tan(Tilt(i)) * Math.Cos(Eye) + Math.Sin(Eye));
            return new[] { -r * k - 1, HMax * Math.Cos(Eye) + r * k + 1 };
        }

        /// <summary>the height set a block's ground comes from (TS heightSet): mid where it holds the block's centre, else far; null for none</summary>
        public static HeightSet BlockHeights(HeightSet mid, HeightSet far, int bx, int by)
        {
            double c = Block / 2, cx = bx * Block + c, cy = by * Block + c;
            if (mid != null && mid.Contains(cx, cy)) return mid;
            return far != null && far.Contains(cx, cy) ? far : null;
        }

        /// <summary>
        /// TS computeBlock: the clumps of block (bx, by), one per forested Cell, Floats each. Its class from the crown cover over
        /// the cell (7 x 7 reads of <paramref name="share"/>, leaning to the densest part), its height factor from the cover's
        /// canopy height, placed on the ground (<paramref name="height"/>, pack m) with its slope.
        /// </summary>
        public static float[] PlaceBlock(int bx, int by, Func<double, double, double> share, CoverSet cover, Func<double, double, double> height)
        {
            double x0 = bx * Block, y0 = by * Block;
            var outp = new float[BlockCells * BlockCells * Floats];
            var smp = new double[4];
            int n = 0, last = Shares.Length - 1;
            for (int j = 0; j < BlockCells; j++)
                for (int i = 0; i < BlockCells; i++)
                {
                    double cx = x0 + (i + 0.5) * Cell, cy = y0 + (j + 0.5) * Cell;
                    double sum = 0, max = 0;
                    for (int a = -3; a <= 3; a++)
                        for (int c = -3; c <= 3; c++) { double v = share(cx + a * 9, cy + c * 9); sum += v; max = Math.Max(max, v); }
                    double sh = 0.7 * (sum / 49) + 0.3 * max;
                    if (sh < 0.01) continue;
                    double hc = 0;
                    if (cover != null) { cover.Sample(cx, cy, smp); hc = smp[1]; }
                    double hk = Math.Max(HsMin, Math.Min(HsMax, (hc > 4 ? hc / 20 : 1) * (0.9 + 0.2 * TreeSpecies.Hash01(cx, cy, 77))));
                    int k = 0;
                    double u = TreeSpecies.Hash01(cx, cy, 71);
                    if (sh <= Shares[0]) { if (u > sh / Shares[0] * 1.2) continue; }
                    else if (sh >= Shares[last]) k = last;
                    else { while (sh > Shares[k + 1]) k++; k += u < (sh - Shares[k]) / (Shares[k + 1] - Shares[k]) ? 1 : 0; }
                    int seed = TreeSpecies.Hash01(cx, cy, 72) < 0.5 ? 0 : 1;
                    double px = cx + (TreeSpecies.Hash01(cx, cy, 73) - 0.5) * 36, py = cy + (TreeSpecies.Hash01(cx, cy, 74) - 0.5) * 36;
                    const double e = 24;
                    double h = height(px, py);
                    double hx = (height(px + e, py) - height(px - e, py)) / (2 * e), hy = (height(px, py + e) - height(px, py - e)) / (2 * e);
                    int o = n * Floats;
                    outp[o] = (float)px; outp[o + 1] = (float)h; outp[o + 2] = (float)-py;
                    outp[o + 3] = (float)(k * Seeds + seed + (hk - HsMin) / (HsMax - HsMin) * 0.98);
                    outp[o + 4] = (float)hx; outp[o + 5] = (float)hy;
                    outp[o + 6] = TreeSpecies.Hash01(cx, cy, 75) < 0.5 ? -1 : 1;
                    outp[o + 7] = (float)(0.92 + 0.16 * TreeSpecies.Hash01(cx, cy, 76));
                    n++;
                }
            Array.Resize(ref outp, n * Floats);
            return outp;
        }

        /// <summary>
        /// TS Vegetation.update's clump band for a Trees setting 0.25..1 (setVegetationDensity, not the Low preset): where the
        /// clumps fade in (near +- fade, over the trees' own far fade) and how far they reach (m), or false where the trees
        /// already reach about as far (High, density over about 0.87: no clumps, BUG-130). <paramref name="farMin"/>: how
        /// far they reach at least (TS CLUMP_FAR_MIN, or -clumpfar).
        /// </summary>
        public static bool Band(double density, out double near, out double fade, out double far, double farMin = FarMin)
        {
            double k = Math.Max(0.25, Math.Min(1, density)), farR = 4500 * k * 2, e1 = farR + 700, e0 = e1 - Math.Max(60, e1 * 0.2);
            far = Math.Max(farR, farMin);
            near = (e0 + e1) / 2; fade = (e1 - e0) / 2;
            return near + fade < far - 600;
        }

        /// <summary>
        /// TS cpuMips: an atlas's mip chain from its read-back level 0 (RGBA bytes, row 0 at the bottom), rgb box-filtered;
        /// alpha box-filtered and rescaled per tile so the share of texels over 0.5 stays what it is at full size (albedo, the
        /// coverage), or taken from the top-left texel (the snow atlas's tree id). Level 0 is the input itself.
        /// </summary>
        public static List<byte[]> Mips(byte[] base0, int w0, int h0, bool albedo)
        {
            int tilesX = w0 / Tile, tilesY = h0 / Tile;
            var share = new double[tilesX * tilesY];
            if (albedo)
                for (int ty = 0; ty < tilesY; ty++)
                    for (int tx = 0; tx < tilesX; tx++)
                    {
                        int n = 0;
                        for (int y = ty * Tile; y < (ty + 1) * Tile; y++) for (int x = tx * Tile; x < (tx + 1) * Tile; x++) if (base0[(y * w0 + x) * 4 + 3] >= 128) n++;
                        share[ty * tilesX + tx] = n / (double)(Tile * Tile);
                    }
            var mips = new List<byte[]> { base0 };
            byte[] prev = base0;
            int w = w0, h = h0, lvl = 0;
            var hist = new int[256];
            while (w > 1 || h > 1)
            {
                int nw = Math.Max(1, w >> 1), nh = Math.Max(1, h >> 1);
                var o8 = new byte[nw * nh * 4];
                lvl++;
                for (int y = 0; y < nh; y++)
                {
                    int y0 = Math.Min(h - 1, 2 * y), y1 = Math.Min(h - 1, 2 * y + 1);
                    for (int x = 0; x < nw; x++)
                    {
                        int x0 = Math.Min(w - 1, 2 * x), x1 = Math.Min(w - 1, 2 * x + 1);
                        int a = (y0 * w + x0) * 4, b = (y0 * w + x1) * 4, c = (y1 * w + x0) * 4, d = (y1 * w + x1) * 4, o = (y * nw + x) * 4;
                        for (int k = 0; k < 3; k++) o8[o + k] = (byte)((prev[a + k] + prev[b + k] + prev[c + k] + prev[d + k] + 2) >> 2);
                        o8[o + 3] = albedo ? (byte)((prev[a + 3] + prev[b + 3] + prev[c + 3] + prev[d + 3] + 2) >> 2) : prev[a + 3];
                    }
                }
                int ts = Tile >> lvl;
                if (albedo && ts >= 4 && ts << lvl == Tile)
                    for (int ty = 0; ty < tilesY; ty++)
                        for (int tx = 0; tx < tilesX; tx++)
                        {
                            Array.Clear(hist, 0, 256);
                            for (int y = ty * ts; y < (ty + 1) * ts; y++) for (int x = tx * ts; x < (tx + 1) * ts; x++) hist[o8[(y * nw + x) * 4 + 3]]++;
                            double want = share[ty * tilesX + tx] * ts * ts;
                            int acc = 0, cut = 255;
                            for (int v = 255; v > 0; v--) { acc += hist[v]; if (acc >= want) { cut = v; break; } }
                            double kk = 128.0 / Math.Max(1, cut);
                            for (int y = ty * ts; y < (ty + 1) * ts; y++)
                                for (int x = tx * ts; x < (tx + 1) * ts; x++) { int o = (y * nw + x) * 4 + 3; o8[o] = (byte)Math.Min(255, o8[o] * kk); }
                        }
                mips.Add(o8);
                prev = o8; w = nw; h = nh;
            }
            return mips;
        }
    }
}

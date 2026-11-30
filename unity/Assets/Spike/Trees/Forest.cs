using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Spike.Trees
{
    /// <summary>One tree on the GPU, 16 bytes: its base in the Unity frame (pack x, z, y) and the packed rest (see Pack)</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TreeGpu
    {
        public float X, Y, Z;
        public uint Bits;

        public const int Stride = 16;
        public const float HStep = 0.05f, RStep = 0.04f, GrowStep = 0.5f;

        /// <summary>height 10 bits (0.05 m), crown radius 9 bits (0.04 m), species 4, yaw 5, crown growth 4 (0.5); Trees.hlsl unpacks it</summary>
        public static uint Pack(double h, double r, int species, double yaw, double grow)
        {
            uint Q(double v, double step, uint max) => (uint)Math.Max(0, Math.Min(max, Math.Round(v / step)));
            double turns = yaw / (2 * Math.PI);
            return Q(h, HStep, 1023) | Q(r, RStep, 511) << 10 | (uint)species << 19
                | (uint)((int)Math.Round((turns - Math.Floor(turns)) * 32) & 31) << 23 | Q(grow, GrowStep, 15) << 28;
        }
    }

    /// <summary>
    /// Every tree of a pack, bucketed per 1 km instance cell (D5): the detected crowns (trees/), the far ring (farTrees/) and,
    /// for cells within StemReach of the camera, the stems the stand images ask for (FEAT-074). Pure C#, built off the main thread.
    /// </summary>
    public sealed class Forest
    {
        public struct Cell
        {
            public int Cx, Cy, Offset, Count, Stems;
            public float MinX, MinY, Size, ZMin, ZMax;
        }

        public TreeGpu[] Trees;
        public Cell[] Cells;
        public int Crowns, StemCount;

        static IEnumerable<string> Keys(string dir, string ext) =>
            Directory.Exists(dir) ? Directory.GetFiles(dir, "*" + ext).Select(f => Path.GetFileNameWithoutExtension(f)) : Enumerable.Empty<string>();

        public static Forest Load(PackReader pack, double camX, double camY, double stemReach)
        {
            var ins = pack.Meta.Instances;
            var raw = pack.Meta.Raw;
            var widths = CrownWidths.From(raw);
            var stands = CrownWidths.Get(raw, "stands") as Dictionary<string, object>;
            var b = CrownWidths.Get(raw, "bounds") as Dictionary<string, object>;
            double bx0 = CrownWidths.Num(b, "minX"), by0 = CrownWidths.Num(b, "minY"), bx1 = CrownWidths.Num(b, "maxX"), by1 = CrownWidths.Num(b, "maxY");
            double ring = Stems.STEM_GROW * Stems.STEM_GROW / (widths?.CrownArea ?? 1) - 1, growMax = Stems.GROW_MAX * Stems.GROW_MAX - 1;
            double cs = ins.CellSize;

            var keys = Keys(Path.Combine(pack.Dir, "trees"), ".bin").Union(Keys(Path.Combine(pack.Dir, "farTrees"), ".bin"))
                .Union(stands != null ? Keys(Path.Combine(pack.Dir, "stands"), ".png") : Enumerable.Empty<string>()).ToArray();
            var parts = new TreeGpu[keys.Length][];
            var cells = new Cell[keys.Length];

            Parallel.For(0, keys.Length, k =>
            {
                var xy = keys[k].Split('_');
                int cx = int.Parse(xy[0]), cy = int.Parse(xy[1]);
                double minX = ins.MinX + cx * cs, minY = ins.MinY + cy * cs;
                var own = pack.ReadRecords("trees", keys[k]);
                var far = pack.ReadRecords("farTrees", keys[k]);
                var d = own.Concat(far).ToArray();
                int nCrowns = d.Length / PackReader.RecordFloats;

                // the stand: its stems near the camera, and its stems' area for the crowns' growth past them (BUG-123)
                float[] area = null;
                List<float> stems = null;
                string sp = Path.Combine(pack.Dir, "stands", keys[k] + ".png");
                if (stands != null && File.Exists(sp))
                {
                    int size = (int)CrownWidths.Num(stands, "size");
                    var g = new StandGrid
                    {
                        Px = Png.DecodeRgba(File.ReadAllBytes(sp), out _, out _), Size = size, Res = CrownWidths.Num(stands, "res"),
                        MinX = minX, MinY = minY, ZBase = CrownWidths.Num(stands, "zBase"), ZScale = CrownWidths.Num(stands, "zScale"), HStep = CrownWidths.Num(stands, "hStep"),
                    };
                    area = Stems.Area(g, widths);
                    double ddx = Math.Max(0, Math.Max(minX - camX, camX - (minX + cs))), ddy = Math.Max(0, Math.Max(minY - camY, camY - (minY + cs)));
                    if (Math.Sqrt(ddx * ddx + ddy * ddy) < stemReach) stems = Stems.Generate(g, widths);
                }
                int nStems = stems == null ? 0 : stems.Count / PackReader.RecordFloats;

                var sp_ = new int[nCrowns];
                var cr = new double[nCrowns];
                for (int i = 0; i < nCrowns; i++)
                {
                    int o = i * PackReader.RecordFloats;
                    sp_[i] = TreeKit.SpeciesFor(d[o + 5]);
                    cr[i] = TreeKit.CrownRadius(sp_[i], d[o + 3], d[o + 4], widths != null);
                }
                // BUG-123: each crown grows by its 100 m block's stem area over its crowns' area; the far ring by one factor
                int nb = area == null ? 0 : (int)Math.Round(Math.Sqrt(area.Length));
                var crownArea = new double[nb * nb];
                int Block(int i) => Math.Min(nb - 1, Math.Max(0, (int)Math.Floor((d[i * 6 + 1] - minY) / Stems.GROW_BLOCK))) * nb
                    + Math.Min(nb - 1, Math.Max(0, (int)Math.Floor((d[i * 6] - minX) / Stems.GROW_BLOCK)));
                bool Inside(int i) => d[i * 6] >= bx0 && d[i * 6] <= bx1 && d[i * 6 + 1] >= by0 && d[i * 6 + 1] <= by1;
                if (nb > 0) for (int i = 0; i < nCrowns; i++) if (Inside(i)) crownArea[Block(i)] += Math.PI * cr[i] * cr[i];

                var outp = new TreeGpu[nCrowns + nStems];
                float zMin = float.MaxValue, zMax = float.MinValue;
                void Put(int at, double x, double y, double z, double h, double r, int s, double grow)
                {
                    outp[at] = new TreeGpu { X = (float)x, Y = (float)z, Z = (float)y, Bits = TreeGpu.Pack(h, r, s, TreeKit.Yaw(s, x, y), grow) };
                    zMin = Math.Min(zMin, (float)z); zMax = Math.Max(zMax, (float)(z + h));
                }
                for (int i = 0; i < nCrowns; i++)
                {
                    int o = i * 6;
                    double grow = !Inside(i) ? ring : nb > 0 ? Math.Min(growMax, area[Block(i)] / crownArea[Block(i)]) : 0;
                    Put(i, d[o], d[o + 1], d[o + 2], d[o + 3], cr[i], sp_[i], grow);
                }
                for (int i = 0; i < nStems; i++)
                {
                    int o = i * 6, s = TreeKit.SpeciesFor(stems[o + 5]);
                    Put(nCrowns + i, stems[o], stems[o + 1], stems[o + 2], stems[o + 3], TreeKit.CrownRadius(s, stems[o + 3], stems[o + 4], widths != null), s, 0);
                }
                parts[k] = outp;
                cells[k] = new Cell { Cx = cx, Cy = cy, Count = outp.Length, Stems = nStems, MinX = (float)minX, MinY = (float)minY, Size = (float)cs, ZMin = zMin, ZMax = zMax };
            });

            var f = new Forest { Trees = new TreeGpu[parts.Sum(p => p.Length)] };
            var kept = new List<Cell>();
            int at0 = 0;
            for (int k = 0; k < keys.Length; k++)
            {
                if (parts[k].Length == 0) continue;
                Array.Copy(parts[k], 0, f.Trees, at0, parts[k].Length);
                var c = cells[k];
                c.Offset = at0;
                at0 += c.Count;
                f.StemCount += c.Stems;
                kept.Add(c);
            }
            f.Cells = kept.ToArray();
            f.Crowns = f.Trees.Length - f.StemCount;
            return f;
        }
    }
}

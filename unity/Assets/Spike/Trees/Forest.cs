using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Trees;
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
            public int Offset, Count, Stems;
            public float MinX, MinY, Size, ZMin, ZMax;
        }

        public TreeGpu[] Trees;
        public Cell[] Cells;
        public int Crowns, StemCount;

        /// <summary>every cell's trees from the production generator (U-44): crowns everywhere, stems within stemReach of (camX, camY)</summary>
        public static Forest Load(TreeGenerator gen, double camX, double camY, double stemReach)
        {
            var keys = gen.Cells().ToArray();
            var parts = new TreeGpu[keys.Length][];
            var cells = new Cell[keys.Length];
            double cs = gen.Pack.Meta.Instances.CellSize;

            Parallel.For(0, keys.Length, k =>
            {
                var (cx, cy) = keys[k];
                var ins = gen.Pack.Meta.Instances;
                double minX = ins.MinX + cx * cs, minY = ins.MinY + cy * cs;
                double ddx = Math.Max(0, Math.Max(minX - camX, camX - (minX + cs))), ddy = Math.Max(0, Math.Max(minY - camY, camY - (minY + cs)));
                var c = gen.Build(cx, cy, Math.Sqrt(ddx * ddx + ddy * ddy) < stemReach ? 1 : 0, trim: false);
                var d = c.Records;
                var outp = new TreeGpu[c.Count];
                float zMin = float.MaxValue, zMax = float.MinValue;
                for (int i = 0; i < c.Count; i++)
                {
                    int o = i * PackReader.RecordFloats;
                    double x = d[o], y = d[o + 1], z = d[o + 2], h = d[o + 3];
                    outp[i] = new TreeGpu { X = (float)x, Y = (float)z, Z = (float)y, Bits = TreeGpu.Pack(h, c.Crown[i], c.Species[i], c.Yaw[i], c.Grow[i]) };
                    zMin = Math.Min(zMin, (float)z); zMax = Math.Max(zMax, (float)(z + h));
                }
                parts[k] = outp;
                cells[k] = new Cell { Count = outp.Length, Stems = c.StemCount, MinX = (float)minX, MinY = (float)minY, Size = (float)cs, ZMin = zMin, ZMax = zMax };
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

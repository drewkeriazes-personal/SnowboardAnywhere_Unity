using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// One terrain vertex as the GPU sees it. U-42's shader reads: the normal (central differences of the chunk's heights),
    /// the pack mask (R rock, G scree, B groomed, A canopy; zero on chunks coarser than 8 m), the chunk UV (0..1 across
    /// the chunk, south-west corner 0) and lod = (level, grid spacing in metres, 1 on skirt vertices, 0 elsewhere).
    /// The world position comes from the object transform; pack x, y = world x, z plus the global _TerrainPackOrigin.
    /// U-43: mogul = the mogul field's inputs (<see cref="TerrainMoguls.Vertex"/>: raw amplitude, draw path, downhill
    /// vector) and mogLine its tree line weight, zero on chunks coarser than 16 m.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TerrainVertex
    {
        public Vector3 pos, normal;
        public Color32 mask;
        public Vector2 uv;
        public Vector3 lod;
        public Vector4 mogul;
        public float mogLine;
    }

    /// <summary>
    /// FEAT-430 (U-41): the mesh of one chunk, built on a worker thread from the pack's height and mask sets (read only;
    /// <see cref="TerrainLod"/> applies new tiles only while no build runs). An N x N quad grid with a skirt. The vertex
    /// buffer starts with the perimeter (4N vertices, counter-clockwise from the south-west corner seen from above: south,
    /// east, north, west) and the skirt under it (4N), then the interior, so edge stitching rewrites one contiguous range.
    /// </summary>
    public static class ChunkMesh
    {
        public const int N = 32; // quads per chunk side, as TS
        public const int Ring = 4 * N;
        public const int VertexCount = 2 * Ring + (N - 1) * (N - 1);
        public const int IndexCount = N * N * 6 + Ring * 6;
        public const int GridSide = N + 1;

        public static readonly VertexAttributeDescriptor[] Layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord2, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 1),
        };

        /// <summary>the same for every chunk</summary>
        public static readonly ushort[] Indices = MakeIndices();

        /// <summary>vertex index of grid point (i, j), i east and j north, 0..N</summary>
        public static int Vi(int i, int j)
        {
            if (j == 0) return i;
            if (i == N) return N + j;
            if (j == N) return 2 * N + (N - i);
            if (i == 0) return 3 * N + (N - j);
            return 2 * Ring + (j - 1) * (N - 1) + (i - 1);
        }

        /// <summary>grid point of perimeter vertex k (0..Ring-1)</summary>
        public static (int i, int j) Perimeter(int k)
        {
            if (k < N) return (k, 0);
            if (k < 2 * N) return (N, k - N);
            if (k < 3 * N) return (3 * N - k, N);
            return (0, 4 * N - k);
        }

        static ushort[] MakeIndices()
        {
            var idx = new List<ushort>(IndexCount);
            void Tri(int a, int b, int c) { idx.Add((ushort)a); idx.Add((ushort)b); idx.Add((ushort)c); }
            // TS winds counter-clockwise seen from above in a right-handed frame; Unity is left-handed (z north), so each
            // triangle's last two indices swap (as U-11). The quad's diagonal runs south-west to north-east.
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    int a = Vi(i, j), b = Vi(i + 1, j), c = Vi(i, j + 1), d = Vi(i + 1, j + 1);
                    Tri(a, d, b);
                    Tri(a, c, d);
                }
            for (int k = 0; k < Ring; k++)
            {
                int e0 = k, e1 = (k + 1) % Ring;
                Tri(e0, e1, Ring + e0);
                Tri(e1, Ring + e1, Ring + e0);
            }
            return idx.ToArray();
        }

        /// <summary>
        /// The height sets a chunk of spacing <paramref name="res"/> reads, finest first: TS Pack.height's choice (a set
        /// no more than 16 times finer than the chunk, the coarsest always), with fine left to coarse for chunks of the
        /// coarse spacing and up (TS skips fine there wherever coarse has data). The chunk asks for every tile of these
        /// before it builds, so its heights never depend on what else happens to be loaded, and two chunks of one level
        /// agree on every shared vertex.
        /// </summary>
        public static HeightSet[] SetsFor(PackReader p, double res)
        {
            var o = new List<HeightSet>();
            for (int i = 0; i < p.Sets.Length; i++)
            {
                var s = p.Sets[i];
                if (s.Meta.Res * 16 < res && i != p.Sets.Length - 1) continue;
                if (s == p.Fine && p.Coarse != null && res >= p.Coarse.Meta.Res) continue;
                o.Add(s);
            }
            return o.ToArray();
        }

        /// <summary>the first of <paramref name="sets"/> with data at (x, y), else the floor of the pack's range</summary>
        public static double Height(HeightSet[] sets, double zMin, double x, double y)
        {
            foreach (var s in sets)
            {
                if (!s.Contains(x, y)) continue;
                double h = s.Sample(x, y);
                if (!double.IsNaN(h)) return h;
            }
            return zMin;
        }

        /// <summary>what a worker hands back: the vertices (pooled) and the chunk's own grid heights</summary>
        public sealed class Output
        {
            public TerrainVertex[] verts;
            public float[] grid; // GridSide * GridSide, row j north
            public float minY, maxY;
        }

        static readonly ConcurrentBag<TerrainVertex[]> pool = new ConcurrentBag<TerrainVertex[]>();
        public static TerrainVertex[] Rent() => pool.TryTake(out var a) ? a : new TerrainVertex[VertexCount];
        public static void Return(TerrainVertex[] a) { if (a != null) pool.Add(a); }

        [ThreadStatic] static double[] border;
        [ThreadStatic] static double[] cellTmp, sumTmp;

        /// <summary>
        /// Worker thread: heights (with a one-sample border for the normals), normals, masks, skirt of max(2, 3 * res) m.
        /// Positions are relative to the chunk's south-west corner, so they stay small floats. With `moguls` (U-43, TS
        /// Terrain.build): the tree lines' trench in every height on chunks of 2 m and finer, the bumps in the vertex
        /// heights only (normals from the surface without them), and the shader's mogul inputs on chunks up to 16 m. With
        /// `wells` (U-48, TerrainWells.Drawn): the tree wells in every height, normals included (TS tilts them in the shader).
        /// </summary>
        public static void Build(Output o, HeightSet[] sets, MaskSet mask, double zMin, double minX, double minY, double res, int level, TerrainMoguls moguls = null, TreeWells wells = null)
        {
            const int b = N + 3;
            var hb = border ??= new double[b * b];
            bool geo = moguls != null && moguls.Any && res <= DemGround.MOGUL_MAX_RES;
            DemGround g = geo ? moguls.Local : null;
            for (int j = -1; j <= N + 1; j++)
                for (int i = -1; i <= N + 1; i++)
                {
                    double x = minX + i * res, y = minY + j * res;
                    hb[(j + 1) * b + i + 1] = Height(sets, zMin, x, y) + (geo ? g.trenchAt(x, y) : 0) + (wells != null ? wells.at(x, y) : 0);
                }
            double H(int i, int j) => hb[(j + 1) * b + i + 1];

            var v = o.verts ??= Rent();
            var grid = o.grid ??= new float[GridSide * GridSide];
            cellTmp ??= new double[4];
            sumTmp ??= new double[4];
            float lo = float.MaxValue, hi = float.MinValue;
            for (int j = 0; j <= N; j++)
                for (int i = 0; i <= N; i++)
                {
                    double nx = -(H(i + 1, j) - H(i - 1, j)) / (2 * res), ny = -(H(i, j + 1) - H(i, j - 1)) / (2 * res);
                    double len = Math.Sqrt(nx * nx + ny * ny + 1);
                    double x = minX + i * res, y = minY + j * res;
                    float h = (float)(H(i, j) + (geo ? g.bumpAt(x, y) : 0));
                    var m = mask != null ? MaskAt(mask, x, y) : default;
                    float line = 0;
                    var mog = moguls != null ? moguls.Vertex(x, y, res, m.r / 255.0, out line) : default;
                    grid[j * GridSide + i] = h;
                    lo = Math.Min(lo, h); hi = Math.Max(hi, h);
                    v[Vi(i, j)] = new TerrainVertex
                    {
                        pos = new Vector3((float)(i * res), h, (float)(j * res)),
                        normal = new Vector3((float)(nx / len), (float)(1 / len), (float)(ny / len)),
                        mask = m,
                        uv = new Vector2((float)i / N, (float)j / N),
                        lod = new Vector3(level, (float)res, 0),
                        mogul = mog,
                        mogLine = line,
                    };
                }
            float skirt = Skirt(res);
            for (int k = 0; k < Ring; k++)
            {
                var s = v[k];
                s.pos.y -= skirt;
                s.lod.z = 1;
                v[Ring + k] = s;
            }
            o.minY = lo - skirt;
            o.maxY = hi;
        }

        public static float Skirt(double res) => (float)Math.Max(2, res * 3);

        /// <summary>
        /// MaskSet.SampleBilinear with buffers of this thread's own (the set's shared corner buffer would race across
        /// workers): the mask between the four nearest cell centres, as bytes.
        /// </summary>
        static Color32 MaskAt(MaskSet m, double x, double y)
        {
            double fx = (x - m.Meta.MinX) / m.Meta.Res - 0.5, fy = (y - m.Meta.MinY) / m.Meta.Res - 0.5;
            double x0 = Math.Floor(fx), y0 = Math.Floor(fy), tx = fx - x0, ty = fy - y0;
            var sum = sumTmp;
            sum[0] = sum[1] = sum[2] = sum[3] = 0;
            for (int k = 0; k < 4; k++)
            {
                double w = ((k & 1) != 0 ? tx : 1 - tx) * ((k >> 1) != 0 ? ty : 1 - ty);
                if (w == 0) continue;
                var c = m.Sample(m.Meta.MinX + (x0 + (k & 1) + 0.5) * m.Meta.Res, m.Meta.MinY + (y0 + (k >> 1) + 0.5) * m.Meta.Res, cellTmp);
                for (int ch = 0; ch < 4; ch++) sum[ch] += c[ch] * w;
            }
            byte B(double f) => (byte)Math.Round(Math.Max(0, Math.Min(1, f)) * 255);
            return new Color32(B(sum[0]), B(sum[1]), B(sum[2]), B(sum[3]));
        }
    }
}

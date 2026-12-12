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
    /// vector) and MogLine its tree line weight, zero on chunks coarser than 16 m. Track: the old tracks' travel direction
    /// (pack east, north; length the coherence) and density (<see cref="TerrainTracks"/>), zero on chunks coarser than 4 m.
    /// Exposure: the ridge scour (r, before its forest gate) and the talus apron (g, zero on chunks coarser than 8 m),
    /// <see cref="TerrainExposure"/>; zero where the build has none. Lift: how far the shader raises forested ground by its
    /// canopy past the drawn trees (m, <see cref="TerrainLift"/>), zero on chunks with the mask.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct TerrainVertex
    {
        public Vector3 Pos, Normal;
        public Color32 Mask;
        public Vector2 Uv;
        public Vector3 Lod;
        public Vector4 Mogul;
        public float MogLine;
        public Snorm8x4 Track;
        public Color32 Exposure;
        public float Lift;
    }

    /// <summary>four signed bytes the GPU reads as -1..1 (VertexAttributeFormat.SNorm8); zero is exact</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Snorm8x4
    {
        public sbyte X, Y, Z, W;

        public static Snorm8x4 From(Vector3 v) => new Snorm8x4 { X = B(v.x), Y = B(v.y), Z = B(v.z) };

        static sbyte B(float f) => (sbyte)Math.Round(Math.Max(-1f, Math.Min(1f, f)) * 127);

        public Vector3 ToVector3() => new Vector3(X / 127f, Y / 127f, Z / 127f);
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
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.SNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord5, VertexAttributeFormat.UNorm8, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord6, VertexAttributeFormat.Float32, 1),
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
            public TerrainVertex[] Verts;
            public float[] Grid; // GridSide * GridSide, row j north
            public float MinY, MaxY;
        }

        static readonly ConcurrentBag<TerrainVertex[]> pool = new ConcurrentBag<TerrainVertex[]>();
        public static TerrainVertex[] Rent() => pool.TryTake(out var a) ? a : new TerrainVertex[VertexCount];
        public static void Return(TerrainVertex[] a) { if (a != null) pool.Add(a); }

        [ThreadStatic] static double[] border, bareBorder;
        [ThreadStatic] static double[] maskTmp;

        /// <summary>
        /// Worker thread: heights (with a one-sample border for the normals), normals, masks, skirt of max(2, 3 * res) m.
        /// Positions are relative to the chunk's south-west corner, so they stay small floats. With `moguls` (U-43, TS
        /// Terrain.build): the tree lines' trench in every height on chunks of 2 m and finer, the bumps in the vertex
        /// heights only (normals from the surface without them), and the shader's mogul inputs on chunks up to 16 m. With
        /// `wells` (U-48, TerrainWells.Drawn): the tree wells in every height, normals included (TS tilts them in the shader).
        /// With `tracks`, on chunks of <see cref="TerrainTracks.MaxRes"/> m and finer: the old tracks' inputs. With `exposure`:
        /// the ridge and talus terms, from the heights without the wells (TS tilts the wells in the shader, so its exposure
        /// never sees them), and the mogul field's rock factor from the exposure's rock, as TS. With `cover` and no mask: the
        /// canopy lift, which the bounds' top includes.
        /// </summary>
        public static void Build(Output o, HeightSet[] sets, MaskSet mask, double zMin, double minX, double minY, double res, int level,
            TerrainMoguls moguls = null, TreeWells wells = null, TerrainTracks tracks = null, TerrainExposure exposure = null,
            CoverSet cover = null)
        {
            const int b = N + 3;
            var bare = bareBorder ??= new double[b * b];
            var hb = wells != null ? border ??= new double[b * b] : bare;
            bool geo = moguls != null && moguls.Any && res <= DemGround.MOGUL_MAX_RES;
            DemGround g = geo ? moguls.Local : null;
            for (int j = -1; j <= N + 1; j++)
                for (int i = -1; i <= N + 1; i++)
                {
                    double x = minX + i * res, y = minY + j * res;
                    int k = (j + 1) * b + i + 1;
                    bare[k] = Height(sets, zMin, x, y) + (geo ? g.trenchAt(x, y) : 0);
                    if (wells != null) hb[k] = bare[k] + wells.at(x, y);
                }
            double H(int i, int j) => hb[(j + 1) * b + i + 1];

            var v = o.Verts ??= Rent();
            var grid = o.Grid ??= new float[GridSide * GridSide];
            if (res > TerrainTracks.MaxRes) tracks = null;
            if (mask != null) cover = null;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int j = 0; j <= N; j++)
                for (int i = 0; i <= N; i++)
                {
                    double nx = -(H(i + 1, j) - H(i - 1, j)) / (2 * res), ny = -(H(i, j + 1) - H(i, j - 1)) / (2 * res);
                    double len = Math.Sqrt(nx * nx + ny * ny + 1);
                    double x = minX + i * res, y = minY + j * res;
                    float h = (float)(H(i, j) + (geo ? g.bumpAt(x, y) : 0));
                    var m = mask != null ? MaskAt(mask, x, y) : default;
                    double rock = m.r / 255.0;
                    var expo = exposure != null ? Exposed(exposure, sets, bare, b, x, y, i, j, res, m, mask != null, out rock) : default;
                    float line = 0;
                    var mog = moguls != null ? moguls.Vertex(x, y, res, rock, out line) : default;
                    var track = tracks != null ? Snorm8x4.From(tracks.Vertex(x, y, m.b / 255.0, mog)) : default;
                    float lift = cover != null ? (float)TerrainLift.At(cover, x, y) : 0;
                    grid[j * GridSide + i] = h;
                    lo = Math.Min(lo, h); hi = Math.Max(hi, h + lift);
                    v[Vi(i, j)] = new TerrainVertex
                    {
                        Pos = new Vector3((float)(i * res), h, (float)(j * res)),
                        Normal = new Vector3((float)(nx / len), (float)(1 / len), (float)(ny / len)),
                        Mask = m,
                        Uv = new Vector2((float)i / N, (float)j / N),
                        Lod = new Vector3(level, (float)res, 0),
                        Mogul = mog,
                        MogLine = line,
                        Track = track,
                        Exposure = expo,
                        Lift = lift,
                    };
                }
            float skirt = Skirt(res);
            for (int k = 0; k < Ring; k++)
            {
                var s = v[k];
                s.Pos.y -= skirt;
                s.Lod.z = 1;
                v[Ring + k] = s;
            }
            o.MinY = lo - skirt;
            o.MaxY = hi;
        }

        /// <summary><see cref="TerrainExposure.Vertex"/> at grid point (i, j) from the bare heights (border layout, `b` a side)</summary>
        static Color32 Exposed(TerrainExposure e, HeightSet[] sets, double[] bare, int b, double x, double y, int i, int j, double res,
            Color32 m, bool masked, out double rock)
        {
            int k = (j + 1) * b + i + 1;
            double east = bare[k + 1], west = bare[k - 1], north = bare[k + b], south = bare[k - b];
            double nx = -(east - west) / (2 * res), ny = -(north - south) / (2 * res);
            return e.Vertex(sets, x, y, bare[k], nx, ny, res, 0.25 * (east + west + north + south), m.r / 255.0,
                masked ? m.a / 255.0 : double.NaN, out rock);
        }

        public static float Skirt(double res) => (float)Math.Max(2, res * 3);

        /// <summary>the mask between the four nearest cell centres, as bytes</summary>
        static Color32 MaskAt(MaskSet m, double x, double y)
        {
            var c = m.SampleBilinear(x, y, maskTmp ??= new double[4]);
            return new Color32(Unorm8(c[0]), Unorm8(c[1]), Unorm8(c[2]), Unorm8(c[3]));
        }

        /// <summary>0..1 as the byte a UNorm8 attribute holds</summary>
        public static byte Unorm8(double f) => (byte)Math.Round(Math.Max(0, Math.Min(1, f)) * 255);
    }
}

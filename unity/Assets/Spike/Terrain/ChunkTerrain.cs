using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Spike.Terrain
{
    /// <summary>
    /// FEAT-403 (U-11 spike, D4): chunked quadtree LOD terrain straight from the pack's fine, coarse, mid and far height
    /// sets. A port of the TS game/src/terrain/Terrain.ts chunk selection, height choice and skirts, without the masks'
    /// shading extras (moguls, tracks, cover, AO). The root covers the far set (262 km on Vail); each chunk is an N x N quad
    /// grid with a skirt hiding the cracks between levels. Pack x east, y north, z up maps to Unity (x, z, y). Each chunk's
    /// GameObject sits at its south-west corner so its vertices stay small floats.
    /// </summary>
    public sealed class ChunkTerrain : MonoBehaviour
    {
        const int N = 32; // quads per chunk side, as TS
        const double SplitK = 2.6; // split when the camera is nearer than size * SplitK
        const int MaxLevel = 14;
        const int EvictFrames = 600;

        public Material material;
        [Tooltip("The packs folder; empty: the SBA_PACKS environment variable, else ../packs beside the repo")]
        public string packsDir = "";
        public string slug = "vail";
        [Tooltip("Chunk builds per Tick (TS MAX_BUILDS_PER_FRAME)")]
        public int maxBuilds = 10;
        [Tooltip("The transform whose position picks the LOD; empty: the main camera")]
        public Transform focus;

        sealed class Chunk
        {
            public int level, x, y;
            public double minX, minY, size, res;
            public GameObject go;
            public int lastUsed;
        }

        public PackReader Pack { get; private set; }
        public TileStreamer Tiles { get; private set; }
        readonly Dictionary<(int, int, int), Chunk> chunks = new Dictionary<(int, int, int), Chunk>();
        readonly List<Chunk> visible = new List<Chunk>();
        readonly HashSet<Chunk> show = new HashSet<Chunk>();
        readonly List<(int, int, int)> evict = new List<(int, int, int)>();
        double rootMinX, rootMinY, rootSize;
        int frame;
        long buildTicks;
        readonly double[] maskTmp = new double[4];

        /// <summary>selected chunks still to build after the last Tick (0 and no tiles pending: settled)</summary>
        public int Unbuilt { get; private set; }
        public int Selected => visible.Count;
        public int Built { get; private set; }
        public int Triangles { get; private set; }
        public int MaxLevelSelected { get; private set; }
        /// <summary>selected chunks coarse enough to read the far set (the ring out to the root's 262 km edge)</summary>
        public int FarChunks { get; private set; }
        public double BuildMs => buildTicks * 1000.0 / Stopwatch.Frequency;
        public bool Settled => Pack != null && Unbuilt == 0 && Tiles.Pending == 0;

        public static string DefaultPacksDir()
        {
            string env = Environment.GetEnvironmentVariable("SBA_PACKS");
            return !string.IsNullOrEmpty(env) ? env : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "packs"));
        }

        public void Init()
        {
            string dir = Path.Combine(string.IsNullOrEmpty(packsDir) ? DefaultPacksDir() : packsDir, slug);
            Pack = PackReader.Load(dir);
            Tiles = new TileStreamer();
            var far = Pack.Far ?? Pack.Mid ?? Pack.Fine;
            rootMinX = far.Meta.MinX; rootMinY = far.Meta.MinY; // TS gridOrigin
            rootSize = Math.Max(far.Meta.MaxX - far.Meta.MinX, far.Meta.MaxY - far.Meta.MinY);
        }

        void Start() { if (Pack == null) Init(); }

        void Update()
        {
            var f = focus != null ? focus : Camera.main != null ? Camera.main.transform : null;
            if (f != null) Tick(f.position);
        }

        /// <summary>One frame: take the decoded tiles, select chunks for a Unity-space focus point, build up to maxBuilds.</summary>
        public void Tick(Vector3 focusUnity)
        {
            frame++;
            Tiles.Apply();
            visible.Clear();
            MaxLevelSelected = 0;
            Select(0, 0, 0, rootMinX, rootMinY, rootSize, focusUnity.x, focusUnity.z, focusUnity.y);
            int builds = 0, unbuilt = 0, far = 0;
            foreach (var c in visible)
            {
                c.lastUsed = frame;
                if (Pack.Far != null && SetFor(c.res) == Pack.Far) far++;
                if (c.go != null) continue;
                if (builds < maxBuilds && TilesIn(c)) { Build(c); builds++; } else unbuilt++;
            }
            Unbuilt = unbuilt;
            FarChunks = far;
            // a chunk shows when selected and built; a selected unbuilt one shows its nearest built ancestor instead
            show.Clear();
            foreach (var c in visible)
            {
                var a = c;
                while (a != null && a.go == null) a = a.level == 0 ? null : Get(a.level - 1, a.x >> 1, a.y >> 1);
                if (a != null) show.Add(a);
            }
            evict.Clear();
            int built = 0;
            foreach (var kv in chunks)
            {
                var c = kv.Value;
                if (frame - c.lastUsed > EvictFrames && !show.Contains(c)) { evict.Add(kv.Key); continue; }
                if (c.go == null) continue;
                bool on = show.Contains(c);
                if (c.go.activeSelf != on) c.go.SetActive(on);
                if (on) built++;
            }
            foreach (var k in evict) { DestroyChunk(chunks[k]); chunks.Remove(k); }
            Built = built;
            Triangles = built * (N * N * 2 + 4 * N * 2);
        }

        Chunk Get(int level, int x, int y) => chunks.TryGetValue((level, x, y), out var c) ? c : null;

        /// <summary>TS finestChunkRes: 1 m inside the fine set, half the mid set's spacing inside it, else half the far set's</summary>
        double MinRes(double x, double y)
        {
            if (Pack.Fine != null && Pack.Fine.Contains(x, y)) return Pack.Fine.Meta.Res;
            if (Pack.Mid != null && Pack.Mid.Contains(x, y)) return Pack.Mid.Meta.Res / 2;
            return (Pack.Far?.Meta.Res ?? 128) / 2;
        }

        void Select(int level, int x, int y, double minX, double minY, double size, double cx, double cy, double cz)
        {
            double dx = Math.Max(Math.Max(minX - cx, 0), cx - (minX + size));
            double dy = Math.Max(Math.Max(minY - cy, 0), cy - (minY + size));
            double zmid = (Pack.Meta.ZMin + Pack.Meta.ZMax) / 2;
            double dz = Math.Max(0, Math.Abs(cz - zmid) - (Pack.Meta.ZMax - Pack.Meta.ZMin) / 2);
            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            double res = size / N;
            if (res > MinRes(minX + size / 2, minY + size / 2) && level < MaxLevel && dist < size * SplitK)
            {
                double h = size / 2;
                Select(level + 1, x * 2, y * 2, minX, minY, h, cx, cy, cz);
                Select(level + 1, x * 2 + 1, y * 2, minX + h, minY, h, cx, cy, cz);
                Select(level + 1, x * 2, y * 2 + 1, minX, minY + h, h, cx, cy, cz);
                Select(level + 1, x * 2 + 1, y * 2 + 1, minX + h, minY + h, h, cx, cy, cz);
                return;
            }
            var c = Get(level, x, y);
            if (c == null) chunks[(level, x, y)] = c = new Chunk { level = level, x = x, y = y, minX = minX, minY = minY, size = size, res = res };
            visible.Add(c);
            MaxLevelSelected = Math.Max(MaxLevelSelected, level);
        }

        /// <summary>
        /// Ask for the tiles a chunk reads (with its one-sample border): the set TS requests for its spacing and every
        /// coarser one, since a height falls back outward. True when all are in, so a chunk never builds on the floor.
        /// </summary>
        bool TilesIn(Chunk c)
        {
            double b = c.res, x0 = c.minX - b, y0 = c.minY - b, x1 = c.minX + c.size + b, y1 = c.minY + c.size + b;
            var sets = Pack.Sets;
            int first = Array.IndexOf(sets, SetFor(c.res));
            bool all = true;
            for (int i = Math.Max(0, first); i < sets.Length; i++) all &= Tiles.Request(sets[i], x0, y0, x1, y1);
            if (c.res <= 8 && Pack.Mask != null) all &= Tiles.Request(Pack.Mask, x0, y0, x1, y1, Path.Combine(Pack.Dir, "mask"));
            return all;
        }

        /// <summary>TS Terrain.update: the 4 and 8 m chunks read the coarse set, 1 and 2 m the fine, up to 64 m the mid, else far</summary>
        HeightSet SetFor(double res)
        {
            if (res <= 8 && Pack.Coarse != null && res >= Pack.Coarse.Meta.Res) return Pack.Coarse;
            if (res <= 8 && Pack.Fine != null) return Pack.Fine;
            if (res <= 64 && Pack.Mid != null) return Pack.Mid;
            return Pack.Far ?? Pack.Sets[Pack.Sets.Length - 1];
        }

        /// <summary>
        /// TS Pack.height(x, y, res, bumps = false) without the tree lines' trench (U-22): the finest set not over 16 times
        /// finer than the chunk, skipping fine where coarse has data for 4 m and coarser chunks, then any set with data.
        /// A candidate for PackReader (follow-up in the PR).
        /// </summary>
        public static double Height(PackReader p, double x, double y, double res)
        {
            var sets = p.Sets;
            for (int i = 0; i < sets.Length; i++)
            {
                var s = sets[i];
                if (!s.Contains(x, y)) continue;
                if (s.Meta.Res * 16 < res && i != sets.Length - 1) continue;
                if (s == p.Fine && p.Coarse != null && res >= p.Coarse.Meta.Res && p.Coarse.Contains(x, y) && !double.IsNaN(p.Coarse.SampleNearest(x, y))) continue;
                double h = s.Sample(x, y);
                if (!double.IsNaN(h)) return h;
            }
            foreach (var s in sets)
            {
                if (!s.Contains(x, y)) continue;
                double h = s.Sample(x, y);
                if (!double.IsNaN(h)) return h;
            }
            return p.Meta.ZMin;
        }

        void Build(Chunk c)
        {
            long t0 = Stopwatch.GetTimestamp();
            const int n = N + 1, b = n + 2;
            double res = c.res;
            var heights = new double[b * b]; // with a one-sample border for the normals
            for (int j = -1; j <= n; j++)
                for (int i = -1; i <= n; i++)
                    heights[(j + 1) * b + i + 1] = Height(Pack, c.minX + i * res, c.minY + j * res, res);
            double H(int i, int j) => heights[(j + 1) * b + i + 1];

            int vc = n * n + 4 * n;
            var pos = new Vector3[vc];
            var nor = new Vector3[vc];
            var col = new Color[vc];
            bool useMask = res <= 8 && Pack.Mask != null;
            float lvl = c.level / (float)MaxLevel;
            int v = 0;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++, v++)
                {
                    double nx = -(H(i + 1, j) - H(i - 1, j)) / (2 * res), ny = -(H(i, j + 1) - H(i, j - 1)) / (2 * res);
                    double len = Math.Sqrt(nx * nx + ny * ny + 1);
                    pos[v] = new Vector3((float)(i * res), (float)H(i, j), (float)(j * res));
                    nor[v] = new Vector3((float)(nx / len), (float)(1 / len), (float)(ny / len));
                    // rock: the mask's rock weight near the rider, else none; the shader adds the steep faces
                    float rock = useMask ? (float)Pack.Mask.SampleBilinear(c.minX + i * res, c.minY + j * res, maskTmp)[0] : 0;
                    col[v] = new Color(rock, lvl, 0, 1);
                }

            // skirt: the edge vertices again, dropped by max(2, 3 * res) m, in perimeter order (S, E, N, W) as TS
            var edge = new List<int>(4 * n);
            for (int i = 0; i < n; i++) edge.Add(i);
            for (int j = 0; j < n; j++) edge.Add(j * n + n - 1);
            for (int i = n - 1; i >= 0; i--) edge.Add((n - 1) * n + i);
            for (int j = n - 1; j >= 0; j--) edge.Add(j * n);
            float skirt = (float)Math.Max(2, res * 3);
            int skirtStart = v;
            foreach (int e in edge)
            {
                pos[v] = pos[e] - new Vector3(0, skirt, 0); nor[v] = nor[e]; col[v] = col[e]; v++;
            }

            // TS winds counter-clockwise seen from above in a right-handed frame; Unity is left-handed (z north), so each
            // triangle's last two indices swap
            var idx = new List<int>(N * N * 6 + edge.Count * 6);
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++)
                {
                    int a = j * n + i, bb = a + 1, cc = a + n, d = cc + 1;
                    idx.Add(a); idx.Add(d); idx.Add(bb);
                    idx.Add(a); idx.Add(cc); idx.Add(d);
                }
            int per = edge.Count;
            for (int k = 0; k < per; k++)
            {
                if (k % n == n - 1) continue; // corner duplicates between sides
                int e0 = edge[k], e1 = edge[(k + 1) % per], s0 = skirtStart + k, s1 = skirtStart + (k + 1) % per;
                idx.Add(e0); idx.Add(e1); idx.Add(s0);
                idx.Add(e1); idx.Add(s1); idx.Add(s0);
            }

            var mesh = new Mesh { name = $"chunk {c.level}/{c.x}/{c.y}", indexFormat = IndexFormat.UInt16 };
            mesh.SetVertices(pos);
            mesh.SetNormals(nor);
            mesh.SetColors(col);
            mesh.SetTriangles(idx, 0);
            mesh.RecalculateBounds();
            var go = new GameObject(mesh.name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3((float)c.minX, 0, (float)c.minY);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            c.go = go;
            buildTicks += Stopwatch.GetTimestamp() - t0;
        }

        static void DestroyChunk(Chunk c)
        {
            if (c.go == null) return;
            var m = c.go.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) { Destroy(m); Destroy(c.go); } else { DestroyImmediate(m); DestroyImmediate(c.go); }
        }

        void OnDestroy() { foreach (var c in chunks.Values) DestroyChunk(c); chunks.Clear(); }
    }
}

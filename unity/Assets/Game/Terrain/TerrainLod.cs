using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>A chunk of the quadtree, for hooks (U-42 to U-54): where it is, its level and its renderer once built.</summary>
    public sealed class TerrainChunk
    {
        public readonly int Level, X, Y;
        /// <summary>pack metres: south-west corner, side, grid spacing</summary>
        public readonly double MinX, MinY, Size, Res;
        public MeshRenderer Renderer { get; internal set; }

        internal enum State { None, Building, Ready, Built }
        internal State state;
        internal int lastUsed, shownFrame = -1, retryAfter;
        internal bool on, failed, stale, rebuilding; // stale: built with an older mogul season or tree wells, rebuilt (rebuilding) while it stays drawn
        internal int season; // the TerrainMoguls.Season its last build started with
        internal bool covered; // the cover levels were in when its last build started (chunks without the mask read them)
        internal double dist;
        internal readonly ChunkMesh.Output built = new ChunkMesh.Output();
        internal Mesh mesh;
        internal GameObject go;
        // the perimeter and skirt vertices as uploaded (stitched); the grid heights in built.Grid are the chunk's own
        internal TerrainVertex[] ring;
        // the perimeter heights at their grid places on the drawn surface (SurfaceHeight; stitched vertices snap on the GPU)
        internal float[] ringH;
        internal uint stitch;

        internal TerrainChunk(int level, int x, int y, double minX, double minY, double size)
        {
            Level = level; X = x; Y = y; MinX = minX; MinY = minY; Size = size; Res = size / ChunkMesh.N;
        }
    }

    /// <summary>
    /// FEAT-430 (U-41): the production terrain. A quadtree of chunks over the pack's far set (262 km on Vail), chosen
    /// each frame as TS Terrain.ts does (split when the focus is nearer than size x 2.6, down to TS finestChunkRes),
    /// fed straight from the pack tiles (D4).
    ///
    /// Off the main thread: tile reads and decodes (PackStream) and every chunk's heights, normals, masks and vertices
    /// (<see cref="ChunkMesh.Build"/>, in batches on the thread pool). On it: choosing chunks, the GPU upload (one
    /// vertex and one index buffer write per chunk) and edge stitching. New tiles go into the sets
    /// (<see cref="PackStream.Apply"/>) only between batches, so the workers read sets nobody writes.
    ///
    /// No seams: what is drawn is always a cut of the tree (a chunk, or all four of its children, never both); a chunk
    /// waiting for its build shows its built parent, or its built children. Every chunk reads the same sets for its
    /// spacing whatever else is loaded (<see cref="ChunkMesh.SetsFor"/>), so equal neighbours agree on shared vertices.
    /// Where a neighbour is coarser, the edge vertices move onto the coarser chunk's edge line (stitching: the
    /// perimeter is rewritten on the main thread when the levels around the chunk change). Skirts stay under every edge
    /// for what floats cannot hold.
    ///
    /// Moguls (U-43, <see cref="TerrainMoguls"/>): the trench and bumps in the 1 and 2 m chunks' heights, the field's
    /// inputs for the shader on chunks up to 16 m. Tree wells (U-48, <see cref="TerrainWells"/>): in the heights of every
    /// chunk over the wells' window, after <see cref="SetTrees"/>. Old tracks (<see cref="TerrainTracks"/>): where riders go,
    /// on the chunks of 4 m and finer.
    /// </summary>
    public sealed class TerrainLod : MonoBehaviour
    {
        public const int MaxLevel = 14, DefaultMaxBuilds = 24;
        const double SplitK = 2.6;
        const int EvictFrames = 600;
        const int N = ChunkMesh.N, Ring = ChunkMesh.Ring;

        public Material material;
        [Tooltip("The packs folder; empty: SBA_PACKS, else packs/ beside the checkout")]
        public string packsDir = "";
        public string slug = "vail";
        [Tooltip("Chunks per worker batch; a new batch starts once the last one is in")]
        public int maxBuilds = DefaultMaxBuilds;
        [Tooltip("Chunk uploads per frame")]
        public int maxUploads = 24;
        [Tooltip("The transform whose position picks the LOD; empty: the main camera")]
        public Transform focus;
        public bool castShadows;

        /// <summary>main thread, after a chunk's mesh is uploaded (U-42 property blocks, U-43 mogul detail, U-49 deformation)</summary>
        public event Action<TerrainChunk> ChunkBuilt;

        public PackStream Tiles { get; private set; }
        public PackReader Pack => Tiles?.Reader;
        /// <summary>the mogul fields as drawn (U-43); Moguls.Ground is the ground a sim riding this terrain should read</summary>
        public TerrainMoguls Moguls { get; private set; }
        /// <summary>where riders go, for the old tracks on the chunks of 4 m and finer</summary>
        public TerrainTracks Tracks { get; private set; }
        /// <summary>the scoured-ridge and talus-apron rock the chunks carry</summary>
        public TerrainExposure Exposure { get; private set; }
        /// <summary>the tree wells (U-48) once <see cref="SetTrees"/> gave the trees, else null; Wells.Follow the rider each frame</summary>
        public TerrainWells Wells { get; private set; }
        /// <summary>the chunks drawn this frame: a cut of the quadtree, no overlaps</summary>
        public IReadOnlyList<TerrainChunk> Shown => shown;

        readonly Dictionary<long, TerrainChunk> chunks = new Dictionary<long, TerrainChunk>();
        readonly List<TerrainChunk> wanted = new List<TerrainChunk>();
        /// <summary>the wanted chunks the last Tick had not built (TS notGround), which <see cref="GroundReady"/> tests</summary>
        readonly List<TerrainChunk> notGround = new List<TerrainChunk>();
        List<TerrainChunk> shown = new List<TerrainChunk>(), shownBefore = new List<TerrainChunk>();
        readonly HashSet<long> shownKeys = new HashSet<long>();
        readonly HashSet<long> aboveShown = new HashSet<long>(); // every ancestor of a drawn chunk
        readonly List<TerrainChunk> batch = new List<TerrainChunk>();
        readonly Queue<TerrainChunk> ready = new Queue<TerrainChunk>();
        readonly Stack<GameObject> pool = new Stack<GameObject>();
        readonly List<long> evict = new List<long>();
        static readonly Comparison<TerrainChunk> Nearest = (a, b) => a.dist.CompareTo(b.dist);
        int inFlight; // chunks of the batch still on the workers
        double rootMinX, rootMinY, rootSize, eps;
        readonly double[] sizeAt = new double[MaxLevel + 1];
        HeightSet[][] setsAt;
        long cutHash;
        int frame;
        bool restitch; // a built chunk was rebuilt: its edges are its own until stitched again
        long buildTicks, uploadTicks, stitchTicks;

        public int Unbuilt { get; private set; }
        public int Built { get; private set; }
        public int Triangles => Built * ChunkMesh.IndexCount / 3;
        public int MaxLevelShown { get; private set; }
        public int UploadsLastFrame { get; private set; }
        public int StitchesLastFrame { get; private set; }
        /// <summary>main thread time of the last Tick, ms</summary>
        public double LastTickMs { get; private set; }
        /// <summary>worker time building chunks, summed over threads, ms</summary>
        public double BuildMs => buildTicks * 1000.0 / Stopwatch.Frequency;
        /// <summary>main thread time uploading chunks and stitching edges, ms</summary>
        public double UploadMs => uploadTicks * 1000.0 / Stopwatch.Frequency;
        public double StitchMs => stitchTicks * 1000.0 / Stopwatch.Frequency;
        public bool Busy => Volatile.Read(ref inFlight) > 0 || batch.Count > 0;
        /// <summary>every wanted chunk built, uploaded and stitched, no tile on its way</summary>
        public bool Settled => Pack != null && !Busy && ready.Count == 0 && Unbuilt == 0 && Tiles.Pending == 0 && Look.Ready;

        /// <summary>FEAT-431 (U-42): the per-pixel pack data the terrain shader reads (cover levels, ao)</summary>
        public TerrainLook Look { get; private set; }

        /// <summary>
        /// stream the given pack, else open packsDir / slug; <paramref name="treeLines"/> off (-notreelines): no worn lines
        /// in the ground
        /// </summary>
        public void Init(PackStream stream = null, bool treeLines = true)
        {
            Tiles = stream ?? PackStream.Open(slug, packsDir);
            var far = Pack.Far ?? Pack.Mid ?? Pack.Fine;
            rootMinX = far.Meta.MinX; rootMinY = far.Meta.MinY; // TS gridOrigin
            rootSize = Math.Max(far.Meta.MaxX - far.Meta.MinX, far.Meta.MaxY - far.Meta.MinY);
            setsAt = new HeightSet[MaxLevel + 1][];
            for (int l = 0; l <= MaxLevel; l++)
            {
                sizeAt[l] = rootSize / (1L << l);
                setsAt[l] = ChunkMesh.SetsFor(Pack, sizeAt[l] / N);
            }
            eps = Pack.Sets[0].Meta.Res / 4;
            Look = TerrainLook.Begin(Pack);
            Moguls = new TerrainMoguls(Pack, treeLines);
            Tracks = new TerrainTracks(Pack);
            Exposure = new TerrainExposure(Pack);
            SetMoguls(Moguls.Scale, Moguls.Creep);
            if (material == null) material = new Material(Shader.Find("SnowboardAnywhere/Terrain"));
        }

        void Start() { if (Pack == null) Init(); }

        void Update()
        {
            var f = focus != null ? focus : Camera.main != null ? Camera.main.transform : null;
            if (f != null) Tick(f.position);
        }

        /// <summary>One frame: take finished builds, upload some, take new tiles when no build runs, pick chunks, stitch, start a batch.</summary>
        public void Tick(Vector3 focusUnity)
        {
            long tick0 = Stopwatch.GetTimestamp();
            frame++;
            if (batch.Count > 0 && Volatile.Read(ref inFlight) == 0)
            {
                foreach (var c in batch) { if (!c.rebuilding) c.state = TerrainChunk.State.Ready; ready.Enqueue(c); }
                batch.Clear();
            }
            if (!Busy) { Tiles.Apply(); TakeWells(); }

            long t0 = Stopwatch.GetTimestamp();
            int uploads = 0;
            while (ready.Count > 0 && uploads < maxUploads) { Upload(ready.Dequeue()); uploads++; }
            UploadsLastFrame = uploads;
            uploadTicks += Stopwatch.GetTimestamp() - t0;

            var (fx, fy, fz) = WorldFrame.ToPack(focusUnity);
            wanted.Clear();
            (shownBefore, shown) = (shown, shownBefore);
            shown.Clear();
            MaxLevelShown = 0;
            Select(0, 0, 0, rootMinX, rootMinY, fx, fy, fz);

            long hash = shown.Count;
            shownKeys.Clear();
            foreach (var c in shown)
            {
                long k = Key(c.Level, c.X, c.Y);
                shownKeys.Add(k);
                hash = hash * 1000003 ^ k;
                c.shownFrame = frame;
                MaxLevelShown = Math.Max(MaxLevelShown, c.Level);
            }
            StitchesLastFrame = 0;
            if (hash != cutHash || restitch)
            {
                cutHash = hash;
                restitch = false;
                aboveShown.Clear();
                foreach (var c in shown)
                    for (int l = c.Level - 1, x = c.X >> 1, y = c.Y >> 1; l >= 0 && aboveShown.Add(Key(l, x, y)); l--, x >>= 1, y >>= 1) { }
                long s0 = Stopwatch.GetTimestamp();
                foreach (var c in shown) Stitch(c);
                stitchTicks += Stopwatch.GetTimestamp() - s0;
            }
            foreach (var c in shownBefore) if (c.shownFrame != frame && c.on) { c.on = false; if (c.go != null) c.go.SetActive(false); }
            foreach (var c in shown) if (!c.on) { c.on = true; c.go.SetActive(true); }
            Built = shown.Count;

            int unbuilt = 0;
            notGround.Clear();
            foreach (var c in wanted)
            {
                if (c.state != TerrainChunk.State.Built || c.stale) unbuilt++;
                if (c.state != TerrainChunk.State.Built) notGround.Add(c); // a hole, or a parent or children drawn in its place
            }
            Unbuilt = unbuilt;
            if (!Busy) StartBatch();
            if (frame % 30 == 0) Evict();
            if (!Look.Ready && Look.Poll()) // the cover is in: the chunks without the mask built before it take their lift
                foreach (var c in chunks.Values)
                    if (c.state == TerrainChunk.State.Built && !c.covered && !UsesMask(c)) c.stale = true;
            Shader.SetGlobalVector(PackOriginId, new Vector4((float)WorldFrame.Origin.x, (float)WorldFrame.Origin.y, (float)WorldFrame.Origin.z, 0));
            LastTickMs = (Stopwatch.GetTimestamp() - tick0) * 1000.0 / Stopwatch.Frequency;
        }

        /// <summary>
        /// Port of TS Terrain.groundReady: whether the ground drawn over a rect (pack metres) is the real
        /// terrain: every chunk the last <see cref="Tick"/> wanted over it is built. A chunk is built only once its tiles
        /// are in, so a built one is never a stand-in. Props placed at their real heights (buildings, lifts, rocks,
        /// people, tree cells) wait for it, so they never hang over a ground still to come. False before the first Tick.
        /// </summary>
        public bool GroundReady(double minX, double minY, double maxX, double maxY)
        {
            if (frame == 0) return false;
            foreach (var c in notGround)
                if (c.MinX < maxX && c.MinX + c.Size > minX && c.MinY < maxY && c.MinY + c.Size > minY) return false;
            return true;
        }

        // per frame, not in Init: WorldFrame.SetOrigin may move the origin at runtime
        static readonly int PackOriginId = Shader.PropertyToID("_TerrainPackOrigin");

        static long Key(int level, int x, int y) => ((long)level << 56) | ((long)x << 28) | (long)y;

        TerrainChunk Get(int level, int x, int y) => chunks.TryGetValue(Key(level, x, y), out var c) ? c : null;

        /// <summary>TS finestChunkRes: 1 m inside the fine set, half the mid set's spacing inside it, else half the far set's</summary>
        double MinRes(double x, double y)
        {
            if (Pack.Fine != null && Pack.Fine.Contains(x, y)) return Pack.Fine.Meta.Res;
            if (Pack.Mid != null && Pack.Mid.Contains(x, y)) return Pack.Mid.Meta.Res / 2;
            return (Pack.Far?.Meta.Res ?? 128) / 2;
        }

        /// <summary>
        /// Choose chunks under one node (TS Terrain.update) and add what to draw to <see cref="shown"/>; true when the
        /// node's square is covered. A wanted chunk that is not built yet draws its built children, else its parent draws
        /// in place of all four children, else what is built of them draws (a hole only before anything is built there).
        /// </summary>
        bool Select(int level, int x, int y, double minX, double minY, double cx, double cy, double cz)
        {
            double size = sizeAt[level];
            double dx = Math.Max(Math.Max(minX - cx, 0), cx - (minX + size));
            double dy = Math.Max(Math.Max(minY - cy, 0), cy - (minY + size));
            double zmid = (Pack.Meta.ZMin + Pack.Meta.ZMax) / 2;
            double dz = Math.Max(0, Math.Abs(cz - zmid) - (Pack.Meta.ZMax - Pack.Meta.ZMin) / 2);
            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (size / N > MinRes(minX + size / 2, minY + size / 2) && level < MaxLevel && dist < size * SplitK)
            {
                int mark = shown.Count;
                double h = size / 2;
                bool all = Select(level + 1, x * 2, y * 2, minX, minY, cx, cy, cz);
                all &= Select(level + 1, x * 2 + 1, y * 2, minX + h, minY, cx, cy, cz);
                all &= Select(level + 1, x * 2, y * 2 + 1, minX, minY + h, cx, cy, cz);
                all &= Select(level + 1, x * 2 + 1, y * 2 + 1, minX + h, minY + h, cx, cy, cz);
                if (all) return true;
                var p = Get(level, x, y);
                if (p == null || p.state != TerrainChunk.State.Built) return false;
                shown.RemoveRange(mark, shown.Count - mark);
                p.lastUsed = frame;
                shown.Add(p);
                return true;
            }
            long key = Key(level, x, y);
            if (!chunks.TryGetValue(key, out var c)) chunks[key] = c = new TerrainChunk(level, x, y, minX, minY, size);
            c.lastUsed = frame;
            c.dist = dist;
            wanted.Add(c);
            if (c.state == TerrainChunk.State.Built) { shown.Add(c); return true; }
            return ShowChildren(c);
        }

        /// <summary>draw a chunk's built descendants in its place, if they cover it</summary>
        bool ShowChildren(TerrainChunk c)
        {
            if (c.Level == MaxLevel) return false;
            int mark = shown.Count;
            for (int q = 0; q < 4; q++)
            {
                var k = Get(c.Level + 1, c.X * 2 + (q & 1), c.Y * 2 + (q >> 1));
                if (k != null && k.state == TerrainChunk.State.Built) { k.lastUsed = frame; shown.Add(k); continue; }
                if (k != null && ShowChildren(k)) continue;
                shown.RemoveRange(mark, shown.Count - mark);
                return false;
            }
            return true;
        }

        /// <summary>
        /// Ask for the tiles a chunk reads: every set of <see cref="ChunkMesh.SetsFor"/> under the chunk plus a border of
        /// one sample of the chunk or the set (bilinear reads and normals reach that far), and the mask for 8 m and finer.
        /// True when all are in.
        /// </summary>
        bool TilesIn(TerrainChunk c)
        {
            bool all = true;
            // bump chunks read the DEM a fall line's 30 m out (DemGround.fallAt): ask for it, so the sim reads the same
            double fall = c.Res <= DemGround.MOGUL_MAX_RES && Moguls.Any ? Sim.Moguls.MOGUL_FALL_D : 0;
            // and the ridge and talus tests a few metres out (their sets are among the chunk's own)
            double reach = Math.Max(fall, TerrainExposure.Reach(c.Res));
            foreach (var s in setsAt[c.Level])
            {
                double b = Math.Max(c.Res, s.Meta.Res) * 2 + reach;
                all &= Tiles.Request(s, c.MinX - b, c.MinY - b, c.MinX + c.Size + b, c.MinY + c.Size + b);
            }
            if (UsesMask(c))
            {
                double b = Math.Max(c.Res, Pack.Mask.Meta.Res) * 2;
                all &= Tiles.Request(Pack.Mask, c.MinX - b, c.MinY - b, c.MinX + c.Size + b, c.MinY + c.Size + b, Path.Combine(Pack.Dir, "mask"));
            }
            if (c.Res <= TerrainMoguls.ShadeMaxRes && Pack.Moguls != null)
            {
                double b = Math.Max(c.Res, Pack.Moguls.Meta.Res) * 2 + fall;
                all &= Tiles.Request(Pack.Moguls, c.MinX - b, c.MinY - b, c.MinX + c.Size + b, c.MinY + c.Size + b, Pack.Moguls.Dir);
            }
            if (c.Res <= TerrainTracks.MaxRes) all &= Tracks.TilesIn(Tiles, c.MinX, c.MinY, c.Size);
            // a mogul chunk without the mask takes the forest gating its rock from the cover levels: wait for them
            if (!UsesMask(c) && c.Res <= TerrainMoguls.ShadeMaxRes && Moguls.Any) all &= Look.Ready;
            return all;
        }

        bool UsesMask(TerrainChunk c) => c.Res <= 8 && Pack.Mask != null;

        void StartBatch()
        {
            wanted.Sort(Nearest);
            foreach (var c in wanted)
            {
                if (batch.Count >= maxBuilds) break;
                // not while rebuilding: it may still wait in ready, and a second build would write the vertices it uploads
                bool rebuild = c.stale && c.state == TerrainChunk.State.Built && !c.rebuilding;
                if ((c.state != TerrainChunk.State.None && !rebuild) || frame < c.retryAfter || !TilesIn(c)) continue;
                if (rebuild) c.rebuilding = true; else c.state = TerrainChunk.State.Building;
                c.season = Moguls.Season;
                c.covered = Look.Ready || Pack.Cover == null;
                batch.Add(c);
            }
            if (batch.Count == 0) return;
            inFlight = batch.Count;
            foreach (var c in batch) Workers.Run(() => BuildOn(c));
        }

        /// <summary>a worker thread: one chunk's mesh (a failed build is logged and tried again after RetryFrames)</summary>
        void BuildOn(TerrainChunk c)
        {
            long t0 = Stopwatch.GetTimestamp();
            try
            {
                ChunkMesh.Build(c.built, setsAt[c.Level], UsesMask(c) ? Pack.Mask : null, Pack.Meta.ZMin, c.MinX, c.MinY, c.Res, c.Level,
                    Moguls, Wells?.Drawn, Tracks, Exposure, Pack.Cover);
                c.failed = false;
            }
            catch (Exception e) { c.failed = true; Debug.LogException(e); }
            Interlocked.Add(ref buildTicks, Stopwatch.GetTimestamp() - t0);
            Interlocked.Decrement(ref inFlight);
        }

        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;

        const int RetryFrames = 120;

        void Upload(TerrainChunk c)
        {
            if (c.failed) { c.state = TerrainChunk.State.None; c.retryAfter = frame + RetryFrames; return; }
            if (c.go == null)
            {
                c.go = pool.Count > 0 ? pool.Pop() : NewChunkObject();
                c.mesh = c.go.GetComponent<MeshFilter>().sharedMesh;
                c.Renderer = c.go.GetComponent<MeshRenderer>();
                c.go.SetActive(false);
                c.on = false;
            }
            var o = c.built;
            var m = c.mesh;
            if (m.vertexCount != ChunkMesh.VertexCount) // a new mesh; a pooled one keeps its buffers and indices
            {
                m.SetVertexBufferParams(ChunkMesh.VertexCount, ChunkMesh.Layout);
                m.SetIndexBufferParams(ChunkMesh.IndexCount, IndexFormat.UInt16);
                m.SetIndexBufferData(ChunkMesh.Indices, 0, 0, ChunkMesh.IndexCount, Quiet);
            }
            m.SetVertexBufferData(o.Verts, 0, 0, ChunkMesh.VertexCount, 0, Quiet);
            var bounds = Bounds(c, o.MinY, o.MaxY);
            m.SetSubMesh(0, new SubMeshDescriptor(0, ChunkMesh.IndexCount) { bounds = bounds, vertexCount = ChunkMesh.VertexCount }, Quiet);
            m.bounds = bounds;
            c.ring ??= new TerrainVertex[2 * Ring];
            Array.Copy(o.Verts, c.ring, 2 * Ring);
            c.ringH ??= new float[Ring];
            for (int k = 0; k < Ring; k++) c.ringH[k] = c.ring[k].Pos.y;
            ChunkMesh.Return(o.Verts);
            o.Verts = null;
            c.stitch = OwnStitch(c.Level);
            restitch |= c.rebuilding;
            // the season changed mid-build, or the cover came in: build again
            c.stale = c.Res <= DemGround.MOGUL_MAX_RES && c.season != Moguls.Season || !c.covered && Look.Ready && !UsesMask(c);
            c.rebuilding = false;
            c.go.transform.localPosition = WorldFrame.ToUnity(c.MinX, c.MinY, 0);
            c.state = TerrainChunk.State.Built;
            ChunkBuilt?.Invoke(c);
        }

        static Bounds Bounds(TerrainChunk c, float minY, float maxY)
        {
            var b = new Bounds();
            b.SetMinMax(new Vector3(0, minY, 0), new Vector3((float)c.Size, maxY, (float)c.Size));
            return b;
        }

        GameObject NewChunkObject()
        {
            var go = new GameObject("chunk", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = new Mesh { name = "chunk" };
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        // --- stitching ---

        static uint OwnStitch(int level)
        {
            uint k = 0;
            for (int s = 0; s < 8; s++) k |= (uint)level << (4 * s);
            return k;
        }

        /// <summary>the level of the drawn chunk holding (x, y), coarsest first; -1 where nothing is drawn</summary>
        int ShownLevelAt(double x, double y)
        {
            double gx = Math.Floor((x - rootMinX) / sizeAt[MaxLevel]), gy = Math.Floor((y - rootMinY) / sizeAt[MaxLevel]);
            if (gx < 0 || gy < 0 || gx >= 1L << MaxLevel || gy >= 1L << MaxLevel) return -1;
            int ix = (int)gx, iy = (int)gy, lo = 0, hi = MaxLevel;
            while (lo <= hi) // a binary search: above the drawn level the node is an ancestor of it, below it is nothing
            {
                int l = (lo + hi) >> 1;
                long k = Key(l, ix >> (MaxLevel - l), iy >> (MaxLevel - l));
                if (shownKeys.Contains(k)) return l;
                if (aboveShown.Contains(k)) lo = l + 1; else hi = l - 1;
            }
            return -1;
        }

        /// <summary>the coarsest drawn level touching the point (x, y), from the four quadrants around it</summary>
        int CoarsestAt(double x, double y)
        {
            int best = int.MaxValue;
            for (int q = 0; q < 4; q++)
            {
                int l = ShownLevelAt(x + ((q & 1) != 0 ? eps : -eps), y + ((q >> 1) != 0 ? eps : -eps));
                if (l >= 0 && l < best) best = l;
            }
            return best;
        }

        /// <summary>
        /// The height drawn at a point on chunk boundaries: the coarsest drawn chunk touching it decides. At one of its
        /// grid vertices, that chunk's own height; on one of its edges between two, the straight line between their drawn
        /// heights (which may sit on an even coarser chunk's edge).
        /// </summary>
        double DrawnHeight(double x, double y, int level)
        {
            double r = sizeAt[level] / N;
            double gx = (x - rootMinX) / r, gy = (y - rootMinY) / r;
            bool ax = Math.Abs(gx - Math.Round(gx)) < 1e-9, ay = Math.Abs(gy - Math.Round(gy)) < 1e-9;
            if (ax && ay) return LevelHeight(level, x, y);
            if (ay)
            {
                double a = rootMinX + Math.Floor(gx) * r, t = (x - a) / r;
                return Lerp(DrawnAt(a, y), DrawnAt(a + r, y), t);
            }
            if (ax)
            {
                double a = rootMinY + Math.Floor(gy) * r, t = (y - a) / r;
                return Lerp(DrawnAt(x, a), DrawnAt(x, a + r), t);
            }
            return LevelHeight(level, x, y); // not on that chunk's grid lines: not a boundary point
        }

        double DrawnAt(double x, double y)
        {
            int l = CoarsestAt(x, y);
            return DrawnHeight(x, y, l == int.MaxValue ? MaxLevel : l);
        }

        static double Lerp(double a, double b, double t) => a + (b - a) * t;

        /// <summary>a chunk of this level's vertex height at a point: the DEM, and the trench and bumps on 1 and 2 m chunks</summary>
        double LevelHeight(int level, double x, double y) =>
            ChunkMesh.Height(setsAt[level], Pack.Meta.ZMin, x, y) + Moguls.Delta(x, y, sizeAt[level] / N) + (Wells != null ? Wells.Drawn.at(x, y) : 0);

        /// <summary>
        /// Where a boundary point's vertex goes on the GPU: onto the nearest grid vertex of the coarsest drawn chunk
        /// touching it (and on from there if that vertex sits on an even coarser chunk's edge). A finer edge then runs
        /// along exactly the coarser chunk's edge segments, with the same end points, plus zero-area triangles; no
        /// T-junction is left for the rasteriser to leave a pinhole in.
        /// </summary>
        (double x, double y, int level) Snap(double x, double y, int level)
        {
            for (int guard = 0; guard <= MaxLevel; guard++)
            {
                double r = sizeAt[level] / N;
                double gx = (x - rootMinX) / r, gy = (y - rootMinY) / r;
                bool ax = Math.Abs(gx - Math.Round(gx)) < 1e-9, ay = Math.Abs(gy - Math.Round(gy)) < 1e-9;
                if (ax && ay) break;
                if (!ax) x = rootMinX + Math.Floor(gx + 0.5) * r;
                else y = rootMinY + Math.Floor(gy + 0.5) * r;
                int l = CoarsestAt(x, y);
                if (l >= level) break;
                level = l;
            }
            return (x, y, level);
        }

        /// <summary>
        /// Move a chunk's edge vertices onto its coarser neighbours' edges. The key is the coarsest drawn level across each
        /// side (at its middle) and at each corner; when it changes, the perimeter and skirt are written again. On the GPU
        /// a stitched vertex snaps to a coarser vertex (<see cref="Snap"/>); for <see cref="SurfaceHeight"/> it keeps its
        /// grid place at the height of the coarser edge line there.
        /// </summary>
        void Stitch(TerrainChunk c)
        {
            double x0 = c.MinX, y0 = c.MinY, x1 = c.MinX + c.Size, y1 = c.MinY + c.Size, xm = x0 + c.Size / 2, ym = y0 + c.Size / 2;
            int cl = c.Level;
            int s = Own(ShownLevelAt(xm, y0 - eps), cl), e = Own(ShownLevelAt(x1 + eps, ym), cl), n = Own(ShownLevelAt(xm, y1 + eps), cl), w = Own(ShownLevelAt(x0 - eps, ym), cl);
            int sw = Own(CoarsestAt(x0, y0), cl), se = Own(CoarsestAt(x1, y0), cl), ne = Own(CoarsestAt(x1, y1), cl), nw = Own(CoarsestAt(x0, y1), cl);
            uint key = (uint)(s | e << 4 | n << 8 | w << 12 | sw << 16 | se << 20 | ne << 24 | nw << 28);
            if (key == c.stitch) return;
            c.stitch = key;
            StitchesLastFrame++;

            side[0] = s; side[1] = e; side[2] = n; side[3] = w;
            corner[0] = sw; corner[1] = se; corner[2] = ne; corner[3] = nw;
            var g = c.built.Grid;
            for (int k = 0; k < Ring; k++)
            {
                var (i, j) = ChunkMesh.Perimeter(k);
                float h = g[j * ChunkMesh.GridSide + i];
                c.ring[k].Pos = new Vector3((float)(i * c.Res), h, (float)(j * c.Res));
                c.ringH[k] = h;
            }
            for (int q = 0; q < 4; q++) if (corner[q] < c.Level) StitchVertex(c, q * N, corner[q]);
            for (int sd = 0; sd < 4; sd++)
            {
                int lv = side[sd];
                if (lv >= c.Level) continue;
                int ratio = 1 << (c.Level - lv);
                if (ratio > N) { for (int t = 1; t < N; t++) StitchVertex(c, sd * N + t, lv); continue; }
                // the coarser chunk's vertices along this side fall on every ratio-th of ours; its ends are our corners,
                // stitched above. Ours between them sit on the line between two (SurfaceHeight) and snap to the nearer.
                int ends = N / ratio, k0 = sd * N, k1 = (sd + 1) * N % Ring;
                sideH[0] = c.ringH[k0]; sideP[0] = c.ring[k0].Pos;
                sideH[ends] = c.ringH[k1]; sideP[ends] = c.ring[k1].Pos;
                for (int p = 1; p < ends; p++)
                {
                    var (i, j) = ChunkMesh.Perimeter(k0 + p * ratio);
                    sideH[p] = LevelHeight(lv, c.MinX + i * c.Res, c.MinY + j * c.Res);
                    sideP[p] = new Vector3((float)(i * c.Res), (float)sideH[p], (float)(j * c.Res));
                }
                for (int t = 1; t < N; t++)
                {
                    int a = t / ratio, m = t % ratio;
                    c.ringH[k0 + t] = (float)Lerp(sideH[a], sideH[Math.Min(ends, a + 1)], (double)m / ratio);
                    c.ring[k0 + t].Pos = sideP[2 * m >= ratio ? a + 1 : a];
                }
            }
            float skirt = ChunkMesh.Skirt(c.Res);
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < Ring; k++)
            {
                var p = c.ring[k].Pos;
                c.ring[Ring + k].Pos = new Vector3(p.x, p.y - skirt, p.z);
                lo = Math.Min(lo, p.y); hi = Math.Max(hi, p.y);
            }
            c.mesh.SetVertexBufferData(c.ring, 0, 0, 2 * Ring, 0, Quiet);
            var bb = c.mesh.bounds;
            var b2 = Bounds(c, Math.Min(bb.min.y, lo - skirt), Math.Max(bb.max.y, hi));
            c.mesh.SetSubMesh(0, new SubMeshDescriptor(0, ChunkMesh.IndexCount) { bounds = b2, vertexCount = ChunkMesh.VertexCount }, Quiet);
            c.mesh.bounds = b2;
        }

        // nothing drawn there (-1, int.MaxValue) or a finer chunk: the chunk's own level, so its own heights
        static int Own(int l, int level) => l < 0 || l > level ? level : l;

        readonly int[] side = new int[4], corner = new int[4];
        readonly double[] sideH = new double[N + 1];
        readonly Vector3[] sideP = new Vector3[N + 1];

        /// <summary>one perimeter vertex onto the coarsest drawn chunk at level lv touching it</summary>
        void StitchVertex(TerrainChunk c, int k, int lv)
        {
            var (i, j) = ChunkMesh.Perimeter(k);
            double x = c.MinX + i * c.Res, y = c.MinY + j * c.Res;
            c.ringH[k] = (float)DrawnHeight(x, y, lv);
            var (sx, sy, sl) = Snap(x, y, lv);
            c.ring[k].Pos = new Vector3((float)(sx - c.MinX), (float)LevelHeight(sl, sx, sy), (float)(sy - c.MinY));
        }

        // --- moguls (U-43) ---

        /// <summary>
        /// The season's mogul fields (TS Pack.setMoguls then Terrain.setMoguls): amplitude multiplier 0..1 (0 is TS
        /// `?nomoguls`; new snow softens them) and uphill creep in metres. The shader follows at once; the bump chunks are
        /// rebuilt, still drawn meanwhile, when the change is over 0.05 or 0.3 m.
        /// </summary>
        public void SetMoguls(double scale, double creepM)
        {
            Shader.SetGlobalFloat("_MogulScale", (float)Math.Max(0, Math.Min(1, scale)));
            Shader.SetGlobalFloat("_MogulCreep", (float)creepM);
            var (shape1, shape2) = MogulShapeGlobals(Sim.Moguls.Shape);
            Shader.SetGlobalVector("_MogulShape", shape1);
            Shader.SetGlobalVector("_MogulShape2", shape2);
            if (!Moguls.Set(scale, creepM)) return;
            foreach (var c in chunks.Values)
                if (c.Res <= DemGround.MOGUL_MAX_RES && c.state == TerrainChunk.State.Built) c.stale = true;
        }

        /// <summary>
        /// Moguls.hlsl's `_MogulShape` and `_MogulShape2` for a shape: offsets from <see cref="MogulShape.Default"/>, so both
        /// are zero at the default and a scene that never sets them draws it
        /// </summary>
        public static (Vector4, Vector4) MogulShapeGlobals(MogulShape shape)
        {
            var d = MogulShape.Default;
            return (new Vector4((float)(shape.Height - d.Height), (float)(shape.Variety - d.Variety), (float)(shape.Skew - d.Skew),
                    (float)(shape.Drop - d.Drop)),
                new Vector4((float)(shape.Wander - d.Wander), (float)(shape.Shelf - d.Shelf), (float)(shape.Tight - d.Tight)));
        }

        // --- tree wells (U-48) ---

        /// <summary>
        /// Give the wells their trees (U-45's TreeStream cells through <see cref="TreeCellSource"/>): from now on
        /// <see cref="Moguls"/>.Ground sinks into them and the chunks over them draw them. The season is TreeWells' own
        /// default (TS's February) until Wells.Sim.setSnow.
        /// </summary>
        public void SetTrees(ITreeSource trees)
        {
            Wells = new TerrainWells(Moguls.Ground, trees);
            Moguls.Ground.wells = Wells.Sim;
        }

        /// <summary>
        /// between batches, with every built chunk uploaded (an upload clears stale): draw the wells' latest stamp,
        /// rebuilding the built chunks under the old and new windows
        /// </summary>
        void TakeWells()
        {
            if (Wells == null || ready.Count > 0 || !Wells.Take(out double x0, out double y0, out double x1, out double y1)) return;
            foreach (var c in chunks.Values)
                if (c.state == TerrainChunk.State.Built && c.MinX < x1 && c.MinX + c.Size > x0 && c.MinY < y1 && c.MinY + c.Size > y0) c.stale = true;
        }

        /// <summary>TS `?debug=moguls` (BUG-062): tint the amplitude, green where the bumps are in the geometry, red where
        /// the shader alone draws them, faint magenta on chunks too coarse for either (a global, so every terrain material)</summary>
        public static void SetMogulDebug(bool on) => Shader.SetGlobalFloat("_DebugMoguls", on ? 1 : 0);

        /// <summary>
        /// The ground a sim rides at a point (the DEM, trench, bumps and wells; what the 1 and 2 m chunks draw at their vertices),
        /// loading its tiles on the calling thread: to place a camera before anything has streamed (PackStream.GroundNow
        /// with the moguls). Main thread, while no build runs.
        /// </summary>
        public double GroundNow(double x, double y)
        {
            double g = Tiles.GroundNow(x, y) + (Wells != null ? Wells.Sim.at(x, y) : 0);
            if (!Moguls.Any) return g;
            double d = Sim.Moguls.MOGUL_FALL_D; // the fall line's samples
            Tiles.GroundNow(x + d, y); Tiles.GroundNow(x - d, y); Tiles.GroundNow(x, y + d); Tiles.GroundNow(x, y - d);
            var m = Pack.Moguls;
            if (m != null && m.Contains(x, y) && !m.Has(x, y)) m.LoadTile((int)Math.Floor((x - m.Meta.MinX) / m.Size), (int)Math.Floor((y - m.Meta.MinY) / m.Size));
            return g + Moguls.Delta(x, y, DemGround.MOGUL_MAX_RES);
        }

        // --- queries ---

        /// <summary>
        /// The height of the drawn surface at pack (x, y), on its triangles and stitched edges: for things laid on the
        /// terrain (U-54 roads and piste overlay, U-49 tracks) so they meet what is drawn. NaN where nothing is drawn.
        /// </summary>
        public double SurfaceHeight(double x, double y)
        {
            int l = ShownLevelAt(x, y);
            if (l < 0) return double.NaN;
            double s = sizeAt[l];
            var c = Get(l, (int)Math.Floor((x - rootMinX) / s), (int)Math.Floor((y - rootMinY) / s));
            return c == null ? double.NaN : SurfaceOf(c, x, y);
        }

        /// <summary>the height of one chunk's triangles at (x, y), clamped to the chunk</summary>
        public static double SurfaceOf(TerrainChunk c, double x, double y)
        {
            double fx = Math.Max(0, Math.Min(N, (x - c.MinX) / c.Res)), fy = Math.Max(0, Math.Min(N, (y - c.MinY) / c.Res));
            int i = Math.Min(N - 1, (int)fx), j = Math.Min(N - 1, (int)fy);
            double u = fx - i, v = fy - j;
            double a = VertexHeight(c, i, j), b = VertexHeight(c, i + 1, j), cc = VertexHeight(c, i, j + 1), d = VertexHeight(c, i + 1, j + 1);
            // the quad's diagonal runs from (i, j) to (i + 1, j + 1)
            return u >= v ? a + (b - a) * u + (d - b) * v : a + (cc - a) * v + (d - cc) * u;
        }

        static double VertexHeight(TerrainChunk c, int i, int j)
        {
            int vi = ChunkMesh.Vi(i, j);
            return vi < Ring ? c.ringH[vi] : c.built.Grid[j * ChunkMesh.GridSide + i];
        }

        /// <summary>
        /// CPU seam check over what is drawn now: every drawn chunk's perimeter (vertices and midpoints) against the
        /// drawn chunk across it. The largest height step in metres, and how many points step more than 1 mm.
        /// </summary>
        public (double worst, int over, int points) SeamCheck()
        {
            double worst = 0; int over = 0, points = 0;
            foreach (var c in shown)
                for (int k = 0; k < Ring; k++)
                {
                    var (i, j) = ChunkMesh.Perimeter(k);
                    var (i2, j2) = ChunkMesh.Perimeter((k + 1) % Ring);
                    for (int m = 0; m < 2; m++)
                    {
                        double x = c.MinX + (m == 0 ? i : (i + i2) * 0.5) * c.Res, y = c.MinY + (m == 0 ? j : (j + j2) * 0.5) * c.Res;
                        int sideIdx = k / N;
                        double ox = sideIdx == 1 ? eps : sideIdx == 3 ? -eps : 0, oy = sideIdx == 0 ? -eps : sideIdx == 2 ? eps : 0;
                        int l = ShownLevelAt(x + ox, y + oy);
                        if (l < 0) continue;
                        double s = sizeAt[l];
                        var a = Get(l, (int)Math.Floor((x + ox - rootMinX) / s), (int)Math.Floor((y + oy - rootMinY) / s));
                        if (a == null || a == c) continue;
                        double diff = Math.Abs(SurfaceOf(c, x, y) - SurfaceOf(a, x, y));
                        points++;
                        if (diff > 1e-3) over++;
                        worst = Math.Max(worst, diff);
                    }
                }
            return (worst, over, points);
        }

        /// <summary>wait for the batch on its way (a camera jump, a capture); then the sets may take tiles again</summary>
        public void Finish() { while (Volatile.Read(ref inFlight) > 0) Thread.Sleep(1); }

        void Evict()
        {
            evict.Clear();
            foreach (var kv in chunks)
            {
                var c = kv.Value;
                if (frame - c.lastUsed <= EvictFrames || c.shownFrame == frame) continue;
                if (c.state == TerrainChunk.State.Building || c.state == TerrainChunk.State.Ready || c.rebuilding) continue;
                evict.Add(kv.Key);
            }
            foreach (var k in evict)
            {
                var c = chunks[k];
                if (c.go != null) { c.go.SetActive(false); pool.Push(c.go); }
                chunks.Remove(k);
            }
        }

        void OnDestroy()
        {
            Finish();
            foreach (var c in chunks.Values) if (c.go != null) Free(c.go);
            while (pool.Count > 0) Free(pool.Pop());
            chunks.Clear();
        }

        static void Free(GameObject go)
        {
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) { UnityEngine.Object.Destroy(m); UnityEngine.Object.Destroy(go); }
            else { UnityEngine.Object.DestroyImmediate(m); UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}

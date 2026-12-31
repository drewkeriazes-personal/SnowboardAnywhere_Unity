using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// What only the engine does for <see cref="TerrainQuadtree"/>: the GPU mesh, the draw toggle and the cover textures.
    /// Every call but <see cref="BuildFailed"/> comes from <see cref="TerrainQuadtree.Tick"/>, on its caller's thread.
    /// </summary>
    public interface ITerrainHost
    {
        /// <summary>the cover levels are in (the shader's coarse forest; chunks without the mask read them)</summary>
        bool CoverReady { get; }
        /// <summary>a chunk is built: upload its vertices and bounds and place it (its edge is written again after)</summary>
        void Upload(TerrainChunk c, TerrainVertex[] vertices, float minY, float maxY);
        /// <summary>a chunk's perimeter and skirt vertices (<see cref="TerrainChunk.Edge"/>) changed; their heights span minY..maxY</summary>
        void WriteEdge(TerrainChunk c, float minY, float maxY);
        /// <summary>draw the chunk, or stop drawing it</summary>
        void Show(TerrainChunk c, bool on);
        /// <summary>the chunk is dropped (unused for a while, or the terrain closes): free what it holds</summary>
        void Release(TerrainChunk c);
        /// <summary>a chunk's build threw, on a worker thread; the chunk is tried again later</summary>
        void BuildFailed(Exception e);
    }

    /// <summary>
    /// The terrain's level of detail without the engine: a quadtree of chunks over the pack's far set (262 km on Vail),
    /// chosen each frame as TS Terrain.ts does (split when the focus is nearer than size x 2.6, down to TS finestChunkRes),
    /// fed straight from the pack tiles. <see cref="TerrainLod"/> is its Unity host.
    ///
    /// Off the caller's thread: tile reads and decodes (PackStream) and every chunk's heights, normals, masks and vertices
    /// (<see cref="ChunkMesh.Build"/>, in batches on <see cref="Workers"/>). On it: choosing chunks, the upload and edge
    /// stitching. New tiles go into the sets (<see cref="PackStream.Apply"/>) only between batches, so the workers read
    /// sets nobody writes.
    ///
    /// No seams: what is drawn is always a cut of the tree (a chunk, or all four of its children, never both); a chunk
    /// waiting for its build shows its built parent, or its built children. Every chunk reads the same sets for its
    /// spacing whatever else is loaded (<see cref="ChunkMesh.SetsFor"/>), so equal neighbours agree on shared vertices.
    /// Where a neighbour is coarser, the edge vertices move onto the coarser chunk's edge line (stitching: the perimeter
    /// is rewritten when the levels around the chunk change). Skirts stay under every edge for what floats cannot hold.
    ///
    /// Moguls (<see cref="TerrainMoguls"/>): the trench and bumps in the 1 and 2 m chunks' heights, the field's inputs for
    /// the shader on chunks up to 16 m. Tree wells (<see cref="TerrainWells"/>): in the heights of every chunk over the
    /// wells' window, after <see cref="SetTrees"/>. Old tracks (<see cref="TerrainTracks"/>): where riders go, on the
    /// chunks of 4 m and finer.
    /// </summary>
    public sealed partial class TerrainQuadtree
    {
        public const int MaxLevel = 14, DefaultMaxBuilds = 24, DefaultMaxUploads = 24;
        const double SplitK = 2.6;
        /// <summary>
        /// Past <see cref="SplitK"/> a chunk still splits, once, while its flat cells miss the pack's own heights by more than this
        /// much per metre away (two and a half pixels at 1080p and a 75 degree view): crags and skylines get the points, gentle
        /// ground none. One pixel would draw twice as many chunks as the distance rule alone, and two put Vail over its triangles
        /// </summary>
        const double RoughPerM = 3.6e-3;
        /// <summary>
        /// the finest spacing under a park jump (m): 1 m cells leave teeth where its sides meet the hill, and 25 cm ones cost the
        /// GPU twice as much again for little to see in the stills
        /// </summary>
        const double JumpRes = 0.5;
        const int EvictFrames = 600;
        const int RetryFrames = 120;
        const int N = ChunkMesh.N, Ring = ChunkMesh.Ring;

        readonly ITerrainHost _host;

        /// <summary>chunks per worker batch; a new batch starts once the last one is in</summary>
        public int MaxBuilds { get; set; } = DefaultMaxBuilds;
        /// <summary>chunk uploads per Tick</summary>
        public int MaxUploads { get; set; } = DefaultMaxUploads;

        /// <summary>after a chunk is uploaded and its edge is its own again (property blocks, mogul detail, deformation)</summary>
        public event Action<TerrainChunk> ChunkBuilt;
        /// <summary>
        /// after <see cref="ChunkBuilt"/>, when the chunk stayed drawn through the build (a mogul season, tree wells, the
        /// cover levels): its heights changed in place, with no change to <see cref="Shown"/>
        /// </summary>
        public event Action<TerrainChunk> ChunkRebuilt;

        public PackStream Tiles { get; }
        public PackReader Pack => Tiles.Reader;
        /// <summary>the mogul fields as drawn; Moguls.Ground is the ground a sim riding this terrain should read</summary>
        public TerrainMoguls Moguls { get; }
        /// <summary>where riders go, for the old tracks on the chunks of 4 m and finer</summary>
        public TerrainTracks Tracks { get; }
        /// <summary>the scoured-ridge and talus-apron rock the chunks carry</summary>
        public TerrainExposure Exposure { get; }
        /// <summary>the tree wells once <see cref="SetTrees"/> gave the trees, else null; Wells.Follow the rider each frame</summary>
        public TerrainWells Wells { get; private set; }
        /// <summary>the park's built shapes in the snow as drawn (<see cref="SetEdits"/>), else null</summary>
        public TerrainEdits Edits { get; private set; }
        /// <summary>the chunks drawn this frame: a cut of the quadtree, no overlaps</summary>
        public IReadOnlyList<TerrainChunk> Shown => _shown;

        readonly Dictionary<long, TerrainChunk> _chunks = new Dictionary<long, TerrainChunk>();
        /// <summary>built chunks under each square (keyed as _chunks, absent when none): stand-ins reach under non-chunk squares</summary>
        readonly Dictionary<long, int> _builtBelow = new Dictionary<long, int>();
        readonly List<TerrainChunk> _wanted = new List<TerrainChunk>();
        /// <summary>the wanted chunks the last Tick had not built (TS notGround), which <see cref="GroundReady"/> tests</summary>
        readonly List<TerrainChunk> _notGround = new List<TerrainChunk>();
        List<TerrainChunk> _shown = new List<TerrainChunk>(), _shownBefore = new List<TerrainChunk>();
        readonly HashSet<long> _shownKeys = new HashSet<long>();
        readonly HashSet<long> _aboveShown = new HashSet<long>(); // every ancestor of a drawn chunk
        readonly List<TerrainChunk> _batch = new List<TerrainChunk>();
        readonly Queue<TerrainChunk> _ready = new Queue<TerrainChunk>();
        readonly List<long> _evict = new List<long>();
        static readonly Comparison<TerrainChunk> Nearest = (a, b) => a.dist.CompareTo(b.dist);
        int _inFlight; // chunks of the batch still on the workers
        readonly double _rootMinX, _rootMinY, _eps;
        readonly double[] _sizeAt = new double[MaxLevel + 1];
        readonly HeightSet[][] _setsAt = new HeightSet[MaxLevel + 1][];
        long _cutHash;
        int _frame;
        bool _restitch; // a built chunk was rebuilt: its edges are its own until stitched again
        long _buildTicks, _uploadTicks, _stitchTicks;

        public int Unbuilt { get; private set; }
        public int Built { get; private set; }
        public int Triangles => Built * ChunkMesh.IndexCount / 3;
        public int MaxLevelShown { get; private set; }
        public int UploadsLastFrame { get; private set; }
        public int StitchesLastFrame { get; private set; }
        /// <summary>worker time building chunks, summed over threads, ms</summary>
        public double BuildMs => _buildTicks * 1000.0 / Stopwatch.Frequency;
        /// <summary>caller's thread time uploading chunks and stitching edges, ms</summary>
        public double UploadMs => _uploadTicks * 1000.0 / Stopwatch.Frequency;
        public double StitchMs => _stitchTicks * 1000.0 / Stopwatch.Frequency;
        public bool Busy => Volatile.Read(ref _inFlight) > 0 || _batch.Count > 0;
        /// <summary>every wanted chunk built, uploaded and stitched, no tile on its way (the host may wait for more)</summary>
        public bool Settled => !Busy && _ready.Count == 0 && Unbuilt == 0 && Tiles.Pending == 0;

        /// <summary>
        /// stream <paramref name="tiles"/>; <paramref name="treeLines"/> off (-notreelines): no worn lines in the ground;
        /// <paramref name="mogulShape"/> the field's knobs (-mogulShape; null: the default)
        /// </summary>
        public TerrainQuadtree(PackStream tiles, ITerrainHost host, bool treeLines = true, MogulShape mogulShape = null)
        {
            Tiles = tiles ?? throw new ArgumentNullException(nameof(tiles));
            _host = host ?? throw new ArgumentNullException(nameof(host));
            var far = Pack.Far ?? Pack.Mid ?? Pack.Fine;
            _rootMinX = far.Meta.MinX; _rootMinY = far.Meta.MinY; // TS gridOrigin
            double rootSize = Math.Max(far.Meta.MaxX - far.Meta.MinX, far.Meta.MaxY - far.Meta.MinY);
            for (int l = 0; l <= MaxLevel; l++)
            {
                _sizeAt[l] = rootSize / (1L << l);
                _setsAt[l] = ChunkMesh.SetsFor(Pack, _sizeAt[l] / N);
            }
            _eps = Pack.Sets[0].Meta.Res / 4;
            Moguls = new TerrainMoguls(Pack, treeLines, mogulShape);
            Tracks = new TerrainTracks(Pack);
            Exposure = new TerrainExposure(Pack);
        }

        /// <summary>
        /// One frame, the focus in pack metres: take finished builds, upload some, take new tiles when no build runs, pick
        /// chunks, stitch, start a batch.
        /// </summary>
        public void Tick(double fx, double fy, double fz)
        {
            _frame++;
            if (_batch.Count > 0 && Volatile.Read(ref _inFlight) == 0)
            {
                foreach (var c in _batch) { if (!c.rebuilding) c.state = TerrainChunk.State.Ready; _ready.Enqueue(c); }
                _batch.Clear();
            }
            if (!Busy) { Tiles.Apply(); TakeWells(); }

            long t0 = Stopwatch.GetTimestamp();
            int uploads = 0;
            while (_ready.Count > 0 && uploads < MaxUploads) { Upload(_ready.Dequeue()); uploads++; }
            UploadsLastFrame = uploads;
            _uploadTicks += Stopwatch.GetTimestamp() - t0;

            _wanted.Clear();
            (_shownBefore, _shown) = (_shown, _shownBefore);
            _shown.Clear();
            MaxLevelShown = 0;
            Select(0, 0, 0, _rootMinX, _rootMinY, fx, fy, fz);

            long hash = _shown.Count;
            _shownKeys.Clear();
            foreach (var c in _shown)
            {
                long k = Key(c.Level, c.X, c.Y);
                _shownKeys.Add(k);
                hash = hash * 1000003 ^ k;
                c.shownFrame = _frame;
                MaxLevelShown = Math.Max(MaxLevelShown, c.Level);
            }
            StitchesLastFrame = 0;
            if (hash != _cutHash || _restitch)
            {
                _cutHash = hash;
                _restitch = false;
                _aboveShown.Clear();
                foreach (var c in _shown)
                    for (int l = c.Level - 1, x = c.X >> 1, y = c.Y >> 1; l >= 0 && _aboveShown.Add(Key(l, x, y)); l--, x >>= 1, y >>= 1) { }
                long s0 = Stopwatch.GetTimestamp();
                foreach (var c in _shown) Stitch(c);
                _stitchTicks += Stopwatch.GetTimestamp() - s0;
            }
            foreach (var c in _shownBefore) if (c.shownFrame != _frame && c.on) { c.on = false; _host.Show(c, false); }
            foreach (var c in _shown) if (!c.on) { c.on = true; _host.Show(c, true); }
            Built = _shown.Count;

            int unbuilt = 0;
            _notGround.Clear();
            foreach (var c in _wanted)
            {
                if (c.state != TerrainChunk.State.Built || c.stale) unbuilt++;
                if (c.state != TerrainChunk.State.Built) _notGround.Add(c); // a hole, or a parent or children drawn in its place
            }
            Unbuilt = unbuilt;
            if (!Busy) StartBatch();
            if (_frame % 30 == 0) Evict();
        }

        /// <summary>the cover levels came in: the chunks without the mask built before them take their lift</summary>
        public void CoverArrived()
        {
            foreach (var c in _chunks.Values)
                if (c.state == TerrainChunk.State.Built && !c.covered && !UsesMask(c)) c.stale = true;
        }

        /// <summary>
        /// Port of TS Terrain.groundReady: whether the ground drawn over a rect (pack metres) is the real terrain: every
        /// chunk the last <see cref="Tick"/> wanted over it is built. A chunk is built only once its tiles are in, so a
        /// built one is never a stand-in. Props placed at their real heights (buildings, lifts, rocks, people, tree cells)
        /// wait for it, so they never hang over a ground still to come. False before the first Tick.
        /// </summary>
        public bool GroundReady(double minX, double minY, double maxX, double maxY)
        {
            if (_frame == 0) return false;
            foreach (var c in _notGround)
                if (c.MinX < maxX && c.MinX + c.Size > minX && c.MinY < maxY && c.MinY + c.Size > minY) return false;
            return true;
        }

        static long Key(int level, int x, int y) => ((long)level << 56) | ((long)x << 28) | (long)y;

        TerrainChunk Get(int level, int x, int y) => _chunks.TryGetValue(Key(level, x, y), out var c) ? c : null;

        /// <summary>TS finestChunkRes: 1 m inside the fine set, half the mid set's spacing inside it, else half the far set's</summary>
        double MinRes(double x, double y)
        {
            if (Pack.Fine != null && Pack.Fine.Contains(x, y)) return Pack.Fine.Meta.Res;
            if (Pack.Mid != null && Pack.Mid.Contains(x, y)) return Pack.Mid.Meta.Res / 2;
            return (Pack.Far?.Meta.Res ?? 128) / 2;
        }

        /// <summary>a node still coarser than <see cref="JumpRes"/> over a jump</summary>
        bool UnderJump(double size, double minX, double minY) =>
            Edits != null && size / N > JumpRes && Edits.Shaded(minX, minY, minX + size, minY + size);

        /// <summary>
        /// A node past the distance rule that stays too coarse for its ground (<see cref="RoughPerM"/>). Only its own build tells,
        /// so that chunk stays wanted under its children: it is rebuilt as they are, and stands in for them.
        /// </summary>
        bool TooRough(int level, int x, int y, double dist)
        {
            if (_sizeAt[level] / N < ChunkMesh.MissedFrom || dist > 2 * SplitK * _sizeAt[level]) return false;
            var c = Get(level, x, y);
            if (c == null || !c.IsBuilt || c.missed <= RoughPerM * dist) return false;
            c.lastUsed = _frame;
            c.dist = dist;
            _wanted.Add(c);
            return true;
        }

        /// <summary>
        /// Choose chunks under one node (TS Terrain.update) and add what to draw to <see cref="Shown"/>; true when the
        /// node's square is covered. A wanted chunk that is not built yet draws its built children, else its parent draws
        /// in place of all four children, else what is built of them draws (a hole only before anything is built there).
        /// </summary>
        bool Select(int level, int x, int y, double minX, double minY, double cx, double cy, double cz)
        {
            double size = _sizeAt[level];
            double dx = Math.Max(Math.Max(minX - cx, 0), cx - (minX + size));
            double dy = Math.Max(Math.Max(minY - cy, 0), cy - (minY + size));
            double zmid = (Pack.Meta.ZMin + Pack.Meta.ZMax) / 2;
            double dz = Math.Max(0, Math.Abs(cz - zmid) - (Pack.Meta.ZMax - Pack.Meta.ZMin) / 2);
            double dist = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            bool fine = size / N <= MinRes(minX + size / 2, minY + size / 2);
            if (level < MaxLevel && (!fine || UnderJump(size, minX, minY)) && (dist < size * SplitK || TooRough(level, x, y, dist)))
            {
                int mark = _shown.Count;
                double h = size / 2;
                bool all = Select(level + 1, x * 2, y * 2, minX, minY, cx, cy, cz);
                all &= Select(level + 1, x * 2 + 1, y * 2, minX + h, minY, cx, cy, cz);
                all &= Select(level + 1, x * 2, y * 2 + 1, minX, minY + h, cx, cy, cz);
                all &= Select(level + 1, x * 2 + 1, y * 2 + 1, minX + h, minY + h, cx, cy, cz);
                if (all) return true;
                var p = Get(level, x, y);
                if (p == null || p.state != TerrainChunk.State.Built) return false;
                _shown.RemoveRange(mark, _shown.Count - mark);
                p.lastUsed = _frame;
                _shown.Add(p);
                return true;
            }
            long key = Key(level, x, y);
            if (!_chunks.TryGetValue(key, out var c)) _chunks[key] = c = new TerrainChunk(level, x, y, minX, minY, size);
            c.lastUsed = _frame;
            c.dist = dist;
            _wanted.Add(c);
            if (c.state == TerrainChunk.State.Built) { _shown.Add(c); return true; }
            return ShowChildren(level, x, y);
        }

        /// <summary>
        /// Draw a square's built descendants in its place, if they cover it. The levels between may never have been chunks
        /// (Select makes chunks only where it stops splitting, so after a long jump a new coarse chunk can sit several
        /// levels over the old fine ones): the walk goes by square, into those with something built under them.
        /// </summary>
        bool ShowChildren(int level, int x, int y)
        {
            if (level == MaxLevel) return false;
            int mark = _shown.Count;
            for (int q = 0; q < 4; q++)
            {
                int kx = x * 2 + (q & 1), ky = y * 2 + (q >> 1);
                var k = Get(level + 1, kx, ky);
                if (k != null && k.state == TerrainChunk.State.Built) { k.lastUsed = _frame; _shown.Add(k); continue; }
                if (_builtBelow.ContainsKey(Key(level + 1, kx, ky)) && ShowChildren(level + 1, kx, ky)) continue;
                _shown.RemoveRange(mark, _shown.Count - mark);
                return false;
            }
            return true;
        }

        /// <summary>the one place a chunk enters or leaves Built: keeps _builtBelow in step, moving it only on a change</summary>
        void SetBuilt(TerrainChunk c, bool built)
        {
            if (c.IsBuilt == built) return;
            c.state = built ? TerrainChunk.State.Built : TerrainChunk.State.None;
            for (int l = c.Level - 1, x = c.X >> 1, y = c.Y >> 1; l >= 0; l--, x >>= 1, y >>= 1)
            {
                long k = Key(l, x, y);
                int n = (_builtBelow.TryGetValue(k, out int had) ? had : 0) + (built ? 1 : -1);
                if (n == 0) _builtBelow.Remove(k); else _builtBelow[k] = n;
            }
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
            foreach (var s in _setsAt[c.Level])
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
            if (c.Res <= DemGround.MOGUL_MAX_RES && Pack.AfternoonBumps is MaskSet soft)
            {
                double b = soft.Meta.Res * 2;
                all &= Tiles.Request(soft, c.MinX - b, c.MinY - b, c.MinX + c.Size + b, c.MinY + c.Size + b, soft.Dir);
            }
            if (c.Res <= TerrainTracks.MaxRes) all &= Tracks.TilesIn(Tiles, c.MinX, c.MinY, c.Size);
            // a mogul chunk without the mask takes the forest gating its rock from the cover levels: wait for them
            if (!UsesMask(c) && c.Res <= TerrainMoguls.ShadeMaxRes && Moguls.Any) all &= _host.CoverReady;
            return all;
        }

        bool UsesMask(TerrainChunk c) => c.Res <= 8 && Pack.Mask != null;

        void StartBatch()
        {
            _wanted.Sort(Nearest);
            foreach (var c in _wanted)
            {
                if (_batch.Count >= MaxBuilds) break;
                // not while rebuilding: it may still wait in ready, and a second build would write the vertices it uploads
                bool rebuild = c.stale && c.state == TerrainChunk.State.Built && !c.rebuilding;
                if ((c.state != TerrainChunk.State.None && !rebuild) || _frame < c.retryAfter || !TilesIn(c)) continue;
                if (rebuild) c.rebuilding = true; else c.state = TerrainChunk.State.Building;
                c.season = Moguls.Season;
                c.covered = _host.CoverReady || Pack.Cover == null;
                _batch.Add(c);
            }
            if (_batch.Count == 0) return;
            _inFlight = _batch.Count;
            foreach (var c in _batch) Workers.Run(() => BuildOn(c));
        }

        /// <summary>a worker thread: one chunk's mesh (a failed build is reported and tried again after RetryFrames)</summary>
        void BuildOn(TerrainChunk c)
        {
            long t0 = Stopwatch.GetTimestamp();
            try
            {
                ChunkMesh.Build(c.built, _setsAt[c.Level], UsesMask(c) ? Pack.Mask : null, Pack.Meta.ZMin, c.MinX, c.MinY, c.Res, c.Level,
                    Moguls, Wells?.Drawn, Tracks, Exposure, Pack.Cover, Edits);
                c.failed = false;
            }
            catch (Exception e) { c.failed = true; _host.BuildFailed(e); }
            Interlocked.Add(ref _buildTicks, Stopwatch.GetTimestamp() - t0);
            Interlocked.Decrement(ref _inFlight);
        }

        void Upload(TerrainChunk c)
        {
            if (c.failed)
            {
                SetBuilt(c, false);
                c.state = TerrainChunk.State.None;
                c.rebuilding = false; // else Evict would keep it forever, and its retry would upload as a rebuild
                c.retryAfter = _frame + RetryFrames;
                return;
            }
            bool inPlace = c.IsBuilt;
            var o = c.built;
            _host.Upload(c, o.Verts, o.MinY, o.MaxY);
            c.ring ??= new TerrainVertex[2 * Ring];
            Array.Copy(o.Verts, c.ring, 2 * Ring);
            (c.gridH, o.Grid) = (o.Grid, null); // the next build makes its own: this one is drawn until then
            c.ringH ??= new float[Ring];
            for (int k = 0; k < Ring; k++) c.ringH[k] = c.ring[k].Pos.Y;
            ChunkMesh.Return(o.Verts);
            o.Verts = null;
            c.stitch = OwnStitch(c.Level);
            _restitch |= c.rebuilding;
            // the season changed mid-build, or the cover came in: build again
            c.stale = c.Res <= DemGround.MOGUL_MAX_RES && c.season != Moguls.Season || !c.covered && _host.CoverReady && !UsesMask(c);
            c.rebuilding = false;
            SetBuilt(c, true);
            c.missed = o.Missed;
            ChunkBuilt?.Invoke(c);
            if (inPlace) ChunkRebuilt?.Invoke(c);
        }

        // --- moguls and wells ---

        /// <summary>
        /// The season's mogul fields (TS Pack.setMoguls then Terrain.setMoguls): amplitude multiplier 0..1 (0 is TS
        /// `?nomoguls`; new snow softens them) and uphill creep in metres. The bump chunks are rebuilt, still drawn
        /// meanwhile, when the change is over 0.05 or 0.3 m.
        /// </summary>
        public void SetMoguls(double scale, double creepM)
        {
            if (!Moguls.Set(scale, creepM)) return;
            foreach (var c in _chunks.Values)
                if (c.Res <= DemGround.MOGUL_MAX_RES && c.state == TerrainChunk.State.Built) c.stale = true;
        }

        /// <summary>
        /// How far the busy groomers' bumps have grown today, 0..1 (<see cref="TerrainMoguls.SetAfternoon"/>): cheap to call every
        /// frame. The chunks that show them are rebuilt, still drawn meanwhile, when it moves a step.
        /// </summary>
        public void SetAfternoon(double grown)
        {
            if (!Moguls.SetAfternoon(grown)) return;
            foreach (var c in _chunks.Values)
                if (c.state == TerrainChunk.State.Built && Moguls.Grows(c.MinX, c.MinY, c.Size, c.Res)) c.stale = true;
        }

        /// <summary>
        /// Give the wells their trees: from now on <see cref="Moguls"/>.Ground sinks into them and the chunks over them
        /// draw them. The season is TreeWells' own default (TS's February) until Wells.Sim.setSnow.
        /// </summary>
        public void SetTrees(ITreeSource trees)
        {
            Wells = new TerrainWells(Moguls.Ground, trees);
            Moguls.Ground.wells = Wells.Sim;
        }

        /// <summary>
        /// Build <paramref name="edits"/> into the snow (null: none): <see cref="Moguls"/>.Ground rides them from now on, and the
        /// built chunks under them are rebuilt, still drawn meanwhile, as the wells' are. Only between batches with every chunk
        /// uploaded: a chunk built across the change could hold either set and never be marked. <paramref name="drawn"/>: what the
        /// chunks draw instead, for a shape with a mesh of its own over them (a pipe).
        /// </summary>
        public void SetEdits(TerrainEdits edits, TerrainEdits drawn = null)
        {
            if (Busy || _ready.Count > 0) throw new InvalidOperationException("SetEdits while chunks are building or waiting to upload");
            var old = Edits;
            Edits = drawn ?? edits;
            Moguls.Ground.edits = edits;
            foreach (var e in new[] { old, Edits })
            {
                if (e == null) continue;
                if (e.All.Count > 0) MarkStale(e.MinX, e.MinY, e.MaxX, e.MaxY);
                if (e.Lanes is LaneSnow l) MarkStale(l.MinX, l.MinY, l.MaxX, l.MaxY); // they reach past the shapes
            }
        }

        /// <summary>
        /// between batches, with every built chunk uploaded (an upload clears stale): draw the wells' latest stamp,
        /// rebuilding the built chunks under the old and new windows
        /// </summary>
        void TakeWells()
        {
            if (Wells == null || _ready.Count > 0 || !Wells.Take(out double x0, out double y0, out double x1, out double y1)) return;
            MarkStale(x0, y0, x1, y1);
        }

        /// <summary>every built chunk over the box rebuilds, drawn as it was until then</summary>
        void MarkStale(double x0, double y0, double x1, double y1)
        {
            foreach (var c in _chunks.Values)
                if (c.state == TerrainChunk.State.Built && c.MinX < x1 && c.MinX + c.Size > x0 && c.MinY < y1 && c.MinY + c.Size > y0)
                    c.stale = true;
        }

        /// <summary>
        /// The ground a sim rides at a point (the DEM, trench, bumps and wells; what the 1 and 2 m chunks draw at their vertices),
        /// loading its tiles on the calling thread: to place a camera before anything has streamed (PackStream.GroundNow
        /// with the moguls). While no build runs.
        /// </summary>
        public double GroundNow(double x, double y)
        {
            double g = Tiles.GroundNow(x, y) + (Wells != null ? Wells.Sim.at(x, y) : 0);
            if (Edits != null) g += Edits.At(x, y) + Edits.Lift(x, y);
            if (!Moguls.Any) return g;
            double d = Sim.Moguls.MOGUL_FALL_D; // the fall line's samples
            Tiles.GroundNow(x + d, y); Tiles.GroundNow(x - d, y); Tiles.GroundNow(x, y + d); Tiles.GroundNow(x, y - d);
            foreach (var m in new[] { Pack.Moguls, Pack.AfternoonBumps })
                if (m != null && m.Contains(x, y) && !m.Has(x, y))
                    m.LoadTile((int)Math.Floor((x - m.Meta.MinX) / m.Size), (int)Math.Floor((y - m.Meta.MinY) / m.Size));
            return g + Moguls.Delta(x, y, DemGround.MOGUL_MAX_RES);
        }

        /// <summary>wait for the batch on its way (a camera jump, a capture); then the sets may take tiles again</summary>
        public void Finish() { while (Volatile.Read(ref _inFlight) > 0) Thread.Sleep(1); }

        void Evict()
        {
            _evict.Clear();
            foreach (var kv in _chunks)
            {
                var c = kv.Value;
                if (_frame - c.lastUsed <= EvictFrames || c.shownFrame == _frame) continue;
                if (c.state == TerrainChunk.State.Building || c.state == TerrainChunk.State.Ready || c.rebuilding) continue;
                _evict.Add(kv.Key);
            }
            foreach (var k in _evict)
            {
                var c = _chunks[k];
                SetBuilt(c, false);
                _host.Release(c);
                _chunks.Remove(k);
            }
        }

        /// <summary>wait for the workers, then release every chunk (the terrain closes)</summary>
        public void Close()
        {
            Finish();
            foreach (var c in _chunks.Values) _host.Release(c);
            _chunks.Clear();
            _builtBelow.Clear();
        }
    }
}

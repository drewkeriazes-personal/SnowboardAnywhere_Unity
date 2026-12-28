using System;
using System.Collections.Generic;
using System.Diagnostics;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// FEAT-430 (U-41): the production terrain in the scene. <see cref="TerrainQuadtree"/> chooses, builds and stitches
    /// the chunks without the engine; this is its host: one GameObject and mesh per drawn chunk (pooled), one vertex and
    /// one index buffer write per chunk upload, the edge rewrite after a stitch, the shader globals, and
    /// <see cref="TerrainLook"/>'s cover textures. The focus is the main camera unless <see cref="focus"/> names another.
    /// </summary>
    public sealed class TerrainLod : MonoBehaviour, ITerrainHost
    {
        public const int DefaultMaxBuilds = TerrainQuadtree.DefaultMaxBuilds;

        public Material material;
        [Tooltip("The packs folder; empty: SBA_PACKS, else packs/ beside the checkout")]
        public string packsDir = "";
        public string slug = "vail";
        [Tooltip("Chunks per worker batch; a new batch starts once the last one is in")]
        public int maxBuilds = DefaultMaxBuilds;
        [Tooltip("Chunk uploads per frame")]
        public int maxUploads = TerrainQuadtree.DefaultMaxUploads;
        [Tooltip("The transform whose position picks the LOD; empty: the main camera")]
        public Transform focus;
        public bool castShadows;

        /// <summary>main thread, after a chunk's mesh is uploaded (property blocks, mogul detail, deformation)</summary>
        public event Action<TerrainChunk> ChunkBuilt;
        /// <summary><see cref="TerrainQuadtree.ChunkRebuilt"/>: a drawn chunk's heights changed in place</summary>
        public event Action<TerrainChunk> ChunkRebuilt;

        /// <summary>the engine-free terrain this draws; null before <see cref="Init"/></summary>
        public TerrainQuadtree Tree { get; private set; }
        public PackStream Tiles => Tree?.Tiles;
        public PackReader Pack => Tiles?.Reader;
        /// <summary>the mogul fields as drawn; Moguls.Ground is the ground a sim riding this terrain should read</summary>
        public TerrainMoguls Moguls => Tree?.Moguls;
        /// <summary>where riders go, for the old tracks on the chunks of 4 m and finer</summary>
        public TerrainTracks Tracks => Tree?.Tracks;
        /// <summary>the scoured-ridge and talus-apron rock the chunks carry</summary>
        public TerrainExposure Exposure => Tree?.Exposure;
        /// <summary>the tree wells once <see cref="SetTrees"/> gave the trees, else null; Wells.Follow the rider each frame</summary>
        public TerrainWells Wells => Tree?.Wells;
        /// <summary>the chunks drawn this frame: a cut of the quadtree, no overlaps</summary>
        public IReadOnlyList<TerrainChunk> Shown => Tree?.Shown ?? Array.Empty<TerrainChunk>();

        readonly Stack<GameObject> pool = new Stack<GameObject>();

        public int Unbuilt => Tree?.Unbuilt ?? 0;
        public int Built => Tree?.Built ?? 0;
        public int Triangles => Tree?.Triangles ?? 0;
        public int MaxLevelShown => Tree?.MaxLevelShown ?? 0;
        public int UploadsLastFrame => Tree?.UploadsLastFrame ?? 0;
        public int StitchesLastFrame => Tree?.StitchesLastFrame ?? 0;
        /// <summary>main thread time of the last Tick, ms</summary>
        public double LastTickMs { get; private set; }
        /// <summary>worker time building chunks, summed over threads, ms</summary>
        public double BuildMs => Tree?.BuildMs ?? 0;
        /// <summary>main thread time uploading chunks and stitching edges, ms</summary>
        public double UploadMs => Tree?.UploadMs ?? 0;
        public double StitchMs => Tree?.StitchMs ?? 0;
        public bool Busy => Tree != null && Tree.Busy;
        /// <summary>every wanted chunk built, uploaded and stitched, no tile on its way, the cover levels and the far relief in</summary>
        public bool Settled => Tree != null && Tree.Settled && Look.Ready && Relief.Ready;
        /// <summary>and the ski lines, some seconds behind: a still or a measured run waits for them, a player does not</summary>
        public bool SettledWithLines => Settled && Lines.Ready;

        /// <summary>FEAT-431 (U-42): the per-pixel pack data the terrain shader reads (cover levels, ao)</summary>
        public TerrainLook Look { get; private set; }

        /// <summary>the finer slopes and rock of the mountains past the resort</summary>
        public TerrainRelief Relief { get; private set; }

        /// <summary>the day's ski lines down the open faces</summary>
        public SkiLineMap Lines { get; private set; }

        /// <summary>
        /// stream the given pack, else open packsDir / slug; <paramref name="treeLines"/> off (-notreelines): no worn lines
        /// in the ground; <paramref name="mogulShape"/> the mogul field's knobs (-mogulShape; null: the default)
        /// </summary>
        public void Init(PackStream stream = null, bool treeLines = true, MogulShape mogulShape = null)
        {
            var tiles = stream ?? PackStream.Open(slug, packsDir);
            Look = TerrainLook.Begin(tiles.Reader);
            Relief = new TerrainRelief(tiles.Reader);
            Lines = new SkiLineMap(tiles.Reader);
            Tree = new TerrainQuadtree(tiles, this, treeLines, mogulShape);
            Tree.ChunkBuilt += c => ChunkBuilt?.Invoke(c);
            SetMoguls(Moguls.Scale, Moguls.Creep);
            Tree.ChunkRebuilt += c => ChunkRebuilt?.Invoke(c);
            if (material == null) material = new Material(Shader.Find("SnowboardAnywhere/Terrain"));
        }

        void Start() { if (Pack == null) Init(); }

        void Update()
        {
            using var mark = FrameMarks.Of("terrain");
            var f = focus != null ? focus : Camera.main != null ? Camera.main.transform : null;
            if (f != null) Tick(f.position);
        }

        /// <summary>One frame of <see cref="TerrainQuadtree.Tick"/> round a Unity point, then the cover levels and the globals.</summary>
        public void Tick(Vector3 focusUnity)
        {
            long tick0 = Stopwatch.GetTimestamp();
            Tree.MaxBuilds = maxBuilds;
            Tree.MaxUploads = maxUploads;
            var (fx, fy, fz) = WorldFrame.ToPack(focusUnity);
            Tree.Tick(fx, fy, fz);
            PackPark(fx, fy);
            if (!Look.Ready && Look.Poll()) Tree.CoverArrived();
            Relief.Frame(); // after the first chunks are asked for, so they come first
            if (Lines.Ready || Settled) Lines.Frame(Time.deltaTime); // and these last of all
            Shader.SetGlobalVector(PackOriginId, new Vector4((float)WorldFrame.Origin.x, (float)WorldFrame.Origin.y, (float)WorldFrame.Origin.z, 0));
            LastTickMs = (Stopwatch.GetTimestamp() - tick0) * 1000.0 / Stopwatch.Frequency;
        }

        /// <summary><see cref="TerrainQuadtree.GroundReady"/>; false before Init</summary>
        public bool GroundReady(double minX, double minY, double maxX, double maxY) =>
            Tree != null && Tree.GroundReady(minX, minY, maxX, maxY);

        static readonly int PackOriginId = Shader.PropertyToID("_TerrainPackOrigin");

        // --- ITerrainHost ---

        bool ITerrainHost.CoverReady => Look.Ready;

        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;

        void ITerrainHost.Upload(TerrainChunk c, TerrainVertex[] vertices, float minY, float maxY)
        {
            if (c.go == null)
            {
                c.go = pool.Count > 0 ? pool.Pop() : NewChunkObject();
                c.mesh = c.go.GetComponent<MeshFilter>().sharedMesh;
                c.Renderer = c.go.GetComponent<MeshRenderer>();
                c.go.SetActive(false);
            }
            var m = c.mesh;
            if (m.vertexCount != ChunkMesh.VertexCount) // a new mesh; a pooled one keeps its buffers and indices
            {
                m.SetVertexBufferParams(ChunkMesh.VertexCount, ChunkMesh.Layout);
                m.SetIndexBufferParams(ChunkMesh.IndexCount, IndexFormat.UInt16);
                m.SetIndexBufferData(ChunkMesh.Indices, 0, 0, ChunkMesh.IndexCount, Quiet);
            }
            m.SetVertexBufferData(vertices, 0, 0, ChunkMesh.VertexCount, 0, Quiet);
            SetBounds(c, minY, maxY);
            c.go.transform.localPosition = WorldFrame.ToUnity(c.MinX, c.MinY, 0);
        }

        void ITerrainHost.WriteEdge(TerrainChunk c, float minY, float maxY)
        {
            c.mesh.SetVertexBufferData(c.ring, 0, 0, 2 * ChunkMesh.Ring, 0, Quiet);
            var bb = c.mesh.bounds;
            SetBounds(c, Math.Min(bb.min.y, minY), Math.Max(bb.max.y, maxY));
        }

        void ITerrainHost.Show(TerrainChunk c, bool on) { if (c.go != null) c.go.SetActive(on); }

        void ITerrainHost.Release(TerrainChunk c)
        {
            if (c.go == null) return;
            c.go.SetActive(false);
            pool.Push(c.go);
        }

        void ITerrainHost.BuildFailed(Exception e) => Debug.LogException(e);

        static void SetBounds(TerrainChunk c, float minY, float maxY)
        {
            var b = new Bounds();
            b.SetMinMax(new Vector3(0, minY, 0), new Vector3((float)c.Size, maxY, (float)c.Size));
            c.mesh.SetSubMesh(0, new SubMeshDescriptor(0, ChunkMesh.IndexCount) { bounds = b, vertexCount = ChunkMesh.VertexCount }, Quiet);
            c.mesh.bounds = b;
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

        // --- moguls and wells ---

        /// <summary>
        /// The season's mogul fields (<see cref="TerrainQuadtree.SetMoguls"/>): the shader follows at once; the bump chunks
        /// are rebuilt, still drawn meanwhile, past the thresholds.
        /// </summary>
        public void SetMoguls(double scale, double creepM)
        {
            Shader.SetGlobalFloat("_MogulScale", (float)Math.Max(0, Math.Min(1, scale)));
            Shader.SetGlobalFloat("_MogulCreep", (float)creepM);
            var (shape1, shape2) = MogulShapeGlobals(Moguls.Shape);
            Shader.SetGlobalVector("_MogulShape", shape1);
            Shader.SetGlobalVector("_MogulShape2", shape2);
            Tree.SetMoguls(scale, creepM);
        }

        /// <summary><see cref="TerrainQuadtree.SetAfternoon"/></summary>
        public void SetAfternoon(double grown) => Tree.SetAfternoon(grown);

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

        /// <summary>
        /// Give the wells their trees (U-45's TreeStream cells through <see cref="TreeCellSource"/>):
        /// <see cref="TerrainQuadtree.SetTrees"/>
        /// </summary>
        public void SetTrees(ITreeSource trees) => Tree.SetTrees(trees);

        /// <summary><see cref="TerrainQuadtree.SetEdits"/>; the shader's park table follows on the next Tick</summary>
        public void SetEdits(TerrainEdits edits, TerrainEdits drawn = null)
        {
            Tree.SetEdits(edits, drawn);
            _parkAt = (double.NaN, double.NaN);
        }

        /// <summary>the most jumps the terrain shader shapes and paints at once (TerrainPark.hlsl's PARK_MAX)</summary>
        const int ParkMax = 32;
        /// <summary>how far the focus moves before the nearest jumps are picked again (m)</summary>
        const double ParkRepick = 100;
        static readonly int ParkJumpsId = Shader.PropertyToID("_ParkJumps"), ParkCountId = Shader.PropertyToID("_ParkJumpCount");
        readonly double[] _parkPacked = new double[ParkMax * JumpShape.PackedLength];
        readonly Vector4[] _parkRows = new Vector4[ParkMax * JumpShape.PackedLength / 4];
        (double x, double y) _parkAt = (double.NaN, double.NaN);

        /// <summary>
        /// the jumps nearest the focus into the terrain shader's table (TerrainPark.hlsl), when the edits changed or the focus
        /// moved <see cref="ParkRepick"/> m; positions as float, which holds a centimetre out to 100 km
        /// </summary>
        void PackPark(double x, double y)
        {
            if (!double.IsNaN(_parkAt.x) && Geom2D.Length(x - _parkAt.x, y - _parkAt.y) < ParkRepick) return;
            _parkAt = (x, y);
            int n = Tree.Edits != null ? JumpShape.PackNearest(Tree.Edits.All, x, y, _parkPacked, ParkMax) : 0;
            for (int r = 0; r < n * JumpShape.PackedLength / 4; r++)
                _parkRows[r] = new Vector4((float)_parkPacked[4 * r], (float)_parkPacked[4 * r + 1], (float)_parkPacked[4 * r + 2],
                    (float)_parkPacked[4 * r + 3]);
            Shader.SetGlobalVectorArray(ParkJumpsId, _parkRows);
            Shader.SetGlobalFloat(ParkCountId, n);
        }

        /// <summary>TS `?debug=moguls` (BUG-062): tint the amplitude, green where the bumps are in the geometry, red where
        /// the shader alone draws them, faint magenta on chunks too coarse for either (a global, so every terrain material)</summary>
        public static void SetMogulDebug(bool on) => Shader.SetGlobalFloat("_DebugMoguls", on ? 1 : 0);

        /// <summary><see cref="TerrainQuadtree.GroundNow"/>: main thread, while no build runs</summary>
        public double GroundNow(double x, double y) => Tree.GroundNow(x, y);

        /// <summary><see cref="TerrainQuadtree.SurfaceHeight"/>; NaN before Init</summary>
        public double SurfaceHeight(double x, double y) => Tree?.SurfaceHeight(x, y) ?? double.NaN;

        /// <summary><see cref="TerrainQuadtree.SeamCheck"/></summary>
        public (double worst, int over, int points) SeamCheck() => Tree.SeamCheck();

        /// <summary>wait for the batch on its way (a camera jump, a capture); then the sets may take tiles again</summary>
        public void Finish() => Tree?.Finish();

        void OnDestroy()
        {
            Tree?.Close();
            Relief?.Dispose();
            Lines?.Dispose();
            while (pool.Count > 0) Free(pool.Pop());
        }

        static void Free(GameObject go)
        {
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            if (Application.isPlaying) { UnityEngine.Object.Destroy(m); UnityEngine.Object.Destroy(go); }
            else { UnityEngine.Object.DestroyImmediate(m); UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-45 (D5): the production forest. Streams cells round the camera with <see cref="TreeStream"/> (built on the thread
    /// pool, staged to <see cref="TreeGpu"/> there too), uploads them into one GPU buffer in 1024-tree pages a budget per frame,
    /// and each camera's frame culls every page in view in one TreeCull dispatch into buckets drawn by
    /// Graphics.RenderMeshIndirect: LOD0 cards (one quad a card past the mid edge) and LOD1 cones per species x variant,
    /// LOD2 crossed quads and the impostors,
    /// with the TS bands and dither crossfades (TS trees/index.ts setBands, Vegetation edges) for the Trees setting.
    /// The cull also drops the trees the camera's last frame hid (<see cref="TreeOcclusion"/>).
    /// Nothing waits on the main thread: the kit (atlas and meshes) and the generator (tree lines) build on the pool too.
    /// The kits that are not trees ride the same buffer, cull and draws: the rocks' cells and the gathered shrubs come in
    /// through <see cref="Put"/> and are drawn by a main and a shadow draw per kit after the trees' 202.
    /// </summary>
    public sealed class TreeRenderer : MonoBehaviour
    {
        public ComputeShader cull;
        public Shader nearShader, farShader, bakeShader, clumpShader, clumpBakeShader;
        [Tooltip("the rocks' shader (null: no rocks drawn) and the terrain material whose rock textures it shares")]
        public Shader rockShader;
        public Material terrainMaterial;
        [Tooltip("draw for this camera only; null: every game and scene camera")]
        public Camera targetCamera;
        [Tooltip("the TS Trees setting, 0.25..1 (1 High: LOD0 to 800 m, impostors thinning from 4500 m to 9700 m)")]
        [Range(0.25f, 1)] public float density = 1;
        [Tooltip("the Forest setting: the share of the stand density drawn as stems")]
        [Range(0, 1)] public float forest = 1;
        [Tooltip("off: no LOD0 cards, LOD1 cones from the camera out (the Low preset on -lowgfx, for weak GPUs)")]
        public bool lod0 = true;
        [Tooltip("m: past this LOD0 draws each bent branch card as one quad (its shadow keeps the full cards); at or past "
            + "LOD0's reach, never")]
        public float midCards = 300;
        [Tooltip("LOD0 and LOD1 cast into the main light's shadow map, within its shadow distance")]
        public bool castShadows = true;
        [Tooltip("trees uploaded per frame (28 B each); 0 uploads everything at once")]
        public int uploadBudget = 131072;
        [Header("FEAT-157 snow on the trees (TS treeSnowState)")]
        [Range(0, 1)] public float snowLoad = 0.35f;
        [Range(0, 1)] public float snowMelt = 0, snowGhost = 1;
        [Tooltip("LOD0 sway (0 off); the stills keep it still")]
        public float wind = 1;
        [Tooltip("off: queue no draws (a measure's trees-off pass)")]
        public bool drawTrees = true;
        [Tooltip("skip the trees the camera's last frame drew something in front of (a ridge, nearer trees)")]
        public bool occlusion = true;

        public const int Page = 1024, TreeDraws = 202, NearKits = 40, ShadowDraws = 82, MidDraws = 162;
        /// <summary>the kits that are not trees (TreeKit.hlsl): the rock variants, then the shrub meshes</summary>
        public const int RockKits = RockShape.Variants, ExtraKits = RockKits + ShrubKit.MeshCount;
        /// <summary>the trees' draws, then a main and a shadow draw per extra kit</summary>
        public const int Draws = TreeDraws + 2 * ExtraKits;
        /// <summary>bucket capacity per LOD (0..3), and per shadow caster draw</summary>
        static readonly int[] Caps = { 32768, 32768, 262144, 1048576 };
        const int ShadowCap = 8192;
        /// <summary>bucket capacity per rock variant (Vail has 27,105 rocks in all) and per shrub mesh (about 1,500 in reach)</summary>
        const int RockCap = 16384, ShrubCap = 2048;
        /// <summary>the layer of a slot's key: a tree cell, a rock cell, the gathered shrubs</summary>
        public const int TreeLayer = 0, RockLayer = 1, ShrubLayer = 2;

        public TreeStream Stream { get; private set; }
        public TreeKitGpu Kit { get; private set; }
        public PackReader Pack { get; private set; }
        /// <summary>U-46: the crown cover the impostors and clumps read, and the far forest's clumps (null unless the setting draws them)</summary>
        public TreeCover Cover { get; private set; }
        public ClumpCanopy Clumps { get; private set; }
        /// <summary>FEAT-330: the canopy score over the camera, eased; the sky dims its light by it (U-56 SkyLight.SetCanopy)</summary>
        public float Canopy => (float)canopy.Value;
        readonly CanopyFollow canopy = new CanopyFollow();
        bool clumpsOn;
        /// <summary>ms the kit and the generator took on the pool (logged once ready)</summary>
        public double KitMs { get; private set; }
        public double GeneratorMs { get; private set; }

        Task<TreeKitGpu.Cpu> kitTask;
        Task<TreeGenerator> genTask;
        // lod0 (its shadow casters), lod1, lod2, impostor, rocks (null without their shader), shrubs, young conifers, then lod0's
        // main draws: its full cards and its one-quad cards
        Material[] mats;
        const int RockMat = 4, ShrubMat = 5, YoungMat = 6, NearMat = 7, MidMat = 8;
        static readonly int[] Lod0Mats = { 0, NearMat, MidMat };
        Mesh[] rockMeshes;
        MaterialPropertyBlock[] props;
        Mesh[] meshes;
        GraphicsBuffer trees, visible, buckets, args, pages;
        TreeOcclusion occluder;
        uint[] argsInit;
        int capPages;
        readonly Stack<int> free = new Stack<int>();
        readonly Dictionary<(int, int, int), Slot> live = new Dictionary<(int, int, int), Slot>();
        readonly Dictionary<(int, int, int), Task<Slot>> staging = new Dictionary<(int, int, int), Task<Slot>>();
        readonly List<Slot> queue = new List<Slot>();
        readonly List<Vector2Int> pageList = new List<Vector2Int>();
        readonly Plane[] planes = new Plane[6];
        readonly Vector4[] planeVecs = new Vector4[6];
        readonly float[] edges = new float[4];
        bool subscribed;
        int ticks;

        sealed class Slot
        {
            public (int, int, int) Key;
            public TreeGpu[] Data;
            public int[] Pages;
            public int Uploaded, Count;
            public Bounds Bounds;
        }

        static int Id(string n) => Shader.PropertyToID(n);

        /// <summary>start the kit and the generator on the thread pool; the stream starts once both are in</summary>
        public void Init(PackReader pack)
        {
            Release();
            Pack = pack;
            Cover = TreeCover.Begin(pack);
            var t0 = DateTime.UtcNow;
            var contract = ShippedContract.Value; // main thread: the workers below can't ask Unity for the path
            kitTask = Task.Run(() =>
            {
                var k = TreeKitGpu.Cpu.Build(contract.Species); KitMs = (DateTime.UtcNow - t0).TotalMilliseconds; return k;
            });
            genTask = Task.Run(() =>
            {
                var g = new TreeGenerator(pack, contract); GeneratorMs = (DateTime.UtcNow - t0).TotalMilliseconds; return g;
            });
            if (!subscribed) { RenderPipelineManager.beginCameraRendering += OnCamera; subscribed = true; }
        }

        /// <summary>kit baked, stream started, every cell in reach built, staged and uploaded</summary>
        public bool Settled => Kit != null && Stream != null && ticks > 1 && Stream.Building == 0 && staging.Count == 0 && queue.Count == 0
            && Cover.Ready && (!clumpsOn || Clumps.Busy == 0);

        void Update()
        {
            var cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam != null && Pack != null) Tick(cam.transform.position);
        }

        /// <summary>per frame with the camera (Unity): stream, stage, upload</summary>
        public void Tick(Vector3 cam)
        {
            Cover.Poll();
            var (px, py, _) = WorldFrame.ToPack(cam);
            canopy.Update(Pack.CanopyAt(px, py), Time.deltaTime, px, py);
            if (Kit == null && kitTask != null && kitTask.IsCompleted)
            {
                if (kitTask.Status == TaskStatus.RanToCompletion) MakeGpu(kitTask.Result);
                else { Debug.LogException(kitTask.Exception); kitTask = null; }
            }
            if (Stream == null && genTask != null && genTask.IsCompleted)
            {
                if (genTask.Status != TaskStatus.RanToCompletion) { Debug.LogException(genTask.Exception); genTask = null; return; }
                Stream = new TreeStream(genTask.Result);
                Stream.CellReady += OnReady;
                Stream.CellDropped += OnDropped;
                Debug.Log($"[trees] kit {KitMs:F0} ms, generator (tree lines) {GeneratorMs:F0} ms on the pool");
            }
            if (Stream == null || Kit == null) return;
            SetBands();
            Stream.Forest = forest;
            Stream.StemReach = nearRadius + 1000;
            Stream.Reach = edges[3] + 250;
            Stream.Update(px, py);
            if (clumpsOn)
            {
                Clumps ??= new ClumpCanopy(Pack, Kit, clumpBakeShader, clumpShader);
                Clumps.Update(cam, clumpBand.x, clumpBand.y, clumpBand.z, Cover.Ready);
            }
            else Clumps?.Off();
            ticks++;
            var done = new List<(int, int, int)>();
            foreach (var kv in staging) if (kv.Value.IsCompleted) done.Add(kv.Key);
            foreach (var key in done)
            {
                var t = staging[key];
                staging.Remove(key);
                if (t.Status != TaskStatus.RanToCompletion) { Debug.LogException(t.Exception); continue; }
                Enqueue(t.Result);
            }
            Upload();
        }

        void OnReady(TreeCell c)
        {
            var key = (TreeLayer, c.Cx, c.Cy);
            staging[key] = Task.Run(() =>
            {
                var a = WorldFrame.ToUnity(c.MinX, c.MinY, c.ZMin - 1);
                var b = WorldFrame.ToUnity(c.MinX + c.Size, c.MinY + c.Size, c.ZMax);
                var bounds = new Bounds((a + b) / 2, b - a);
                return new Slot { Key = key, Data = TreeGpu.Stage(c), Count = c.Count, Bounds = bounds };
            });
            Unqueue(key);
        }

        /// <summary>a staged slot takes its pages and waits for the upload budget</summary>
        void Enqueue(Slot s)
        {
            s.Pages = new int[(s.Count + Page - 1) / Page];
            for (int i = 0; i < s.Pages.Length; i++) s.Pages[i] = Alloc();
            queue.Add(s);
        }

        /// <summary>a cell waiting for upload under key gives its pages back</summary>
        void Unqueue((int, int, int) key) => queue.RemoveAll(s => { if (!s.Key.Equals(key)) return false; FreePages(s); return true; });

        void OnDropped(TreeCell c)
        {
            var key = (TreeLayer, c.Cx, c.Cy);
            staging.Remove(key);
            Remove(key);
        }

        /// <summary>the GPU side is up: <see cref="Put"/> can take instances</summary>
        public bool Ready => Kit != null;

        /// <summary>
        /// Instances that are not trees (<see cref="TreeGpu.Extra"/>: a rock cell, the gathered shrubs) go up like a tree
        /// cell's, drawn once uploaded; a later Put under the same key replaces them then. Needs <see cref="Ready"/>.
        /// </summary>
        public void Put((int layer, int cx, int cy) key, TreeGpu[] instances, Bounds bounds)
        {
            Unqueue(key);
            if (instances.Length == 0) { Remove(key); return; }
            Enqueue(new Slot { Key = key, Data = instances, Count = instances.Length, Bounds = bounds });
        }

        /// <summary>take out what is drawn or waiting under key</summary>
        public void Remove((int layer, int cx, int cy) key)
        {
            Unqueue(key);
            if (live.TryGetValue(key, out var old)) { FreePages(old); live.Remove(key); }
        }

        void FreePages(Slot s) { if (s.Pages != null) foreach (int p in s.Pages) free.Push(p); s.Pages = null; }

        int Alloc()
        {
            if (free.Count == 0) Grow(Math.Max(1024, capPages + capPages / 2));
            return free.Pop();
        }

        /// <summary>a bigger instance buffer, the trees already up copied across on the GPU</summary>
        void Grow(int pagesNew)
        {
            var nb = new GraphicsBuffer(GraphicsBuffer.Target.Structured, pagesNew * Page, TreeGpu.Stride) { name = "trees" };
            if (trees != null)
            {
                int k = cull.FindKernel("Copy");
                cull.SetBuffer(k, Id("_From"), trees); cull.SetBuffer(k, Id("_To"), nb);
                cull.SetInt(Id("_CopyCount"), capPages * Page);
                cull.Dispatch(k, (capPages * Page + 255) / 256, 1, 1);
                trees.Release();
            }
            for (int p = pagesNew - 1; p >= capPages; p--) free.Push(p);
            capPages = pagesNew;
            trees = nb;
            foreach (var pr in props) pr.SetBuffer(Id("_Trees"), trees);
        }

        void Upload()
        {
            int budget = uploadBudget > 0 ? uploadBudget : int.MaxValue;
            while (queue.Count > 0 && budget > 0)
            {
                var s = queue[0];
                while (s.Uploaded < s.Pages.Length && budget > 0)
                {
                    int i = s.Uploaded++, n = Math.Min(Page, s.Count - i * Page);
                    trees.SetData(s.Data, i * Page, s.Pages[i] * Page, n);
                    budget -= n;
                }
                if (s.Uploaded < s.Pages.Length) break;
                queue.RemoveAt(0);
                if (live.TryGetValue(s.Key, out var old)) FreePages(old);
                s.Data = null;
                live[s.Key] = s;
            }
        }

        void MakeGpu(TreeKitGpu.Cpu cpu)
        {
            Kit = TreeKitGpu.Create(cpu, bakeShader);
            mats = new[]
            {
                new Material(nearShader), new Material(nearShader), new Material(farShader), new Material(farShader),
                rockShader != null ? Rocks.Material(rockShader, terrainMaterial) : null,
                new Material(nearShader), new Material(nearShader), new Material(nearShader), new Material(nearShader),
            };
            for (int l = 0; l < mats.Length; l++)
                if (mats[l] != null)
                {
                    mats[l].hideFlags = HideFlags.DontSave;
                    mats[l].SetFloat("_Lod", l < RockMat ? l : l == NearMat ? NearBand : l == MidMat ? MidBand : ShrubBand);
                }
            foreach (var m in new[] { mats[0], mats[1], mats[ShrubMat], mats[YoungMat], mats[NearMat], mats[MidMat] })
                m.SetTexture("_TreeAtlas", Kit.Atlas);
            mats[1].SetFloat("_WindK", 0); mats[1].SetFloat("_SnowK", 0.6f); // FEAT-157 LOD1_SNOW: a cone's whole top stands in for some boughs
            // the shrub program, still in the wind; the young conifers are LOD1 cones, with their snow share and no alpha to coverage
            foreach (var m in new[] { mats[ShrubMat], mats[YoungMat] }) { m.EnableKeyword("_SHRUB"); m.SetFloat("_WindK", 0); }
            mats[YoungMat].SetFloat("_SnowK", 0.6f); mats[YoungMat].SetFloat("_A2C", 0);
            mats[ShrubMat].name = "shrubs"; mats[YoungMat].name = "shrubs young conifers";
            rockMeshes = mats[RockMat] != null ? Rocks.Meshes() : null;
            meshes = new Mesh[Draws];
            Array.Copy(Kit.Lod0, 0, meshes, 0, NearKits); Array.Copy(Kit.Lod1, 0, meshes, NearKits, NearKits);
            Array.Copy(Kit.Lod0, 0, meshes, ShadowDraws, NearKits); Array.Copy(Kit.Lod1, 0, meshes, ShadowDraws + NearKits, NearKits);
            Array.Copy(Kit.Lod0Mid, 0, meshes, MidDraws, NearKits);
            meshes[80] = Kit.Crossed; meshes[81] = Kit.Billboard;
            for (int k = 0; k < ExtraKits; k++)
                meshes[TreeDraws + k] = meshes[TreeDraws + ExtraKits + k] = k < RockKits ? rockMeshes?[k] : Kit.Shrubs[k - RockKits];
            var bucketData = new uint[Draws * 2];
            argsInit = new uint[Draws * 5];
            uint slot = 0;
            for (int d = 0; d < Draws; d++)
            {
                uint cap = (uint)DrawCap(d);
                bucketData[d * 2] = slot; bucketData[d * 2 + 1] = cap;
                slot += cap;
                argsInit[d * 5] = meshes[d] != null ? meshes[d].GetIndexCount(0) : 0;
            }
            buckets = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Draws, 8);
            buckets.SetData(bucketData);
            visible = new GraphicsBuffer(GraphicsBuffer.Target.Structured, (int)slot, 4) { name = "trees visible" };
            args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.Raw, Draws, GraphicsBuffer.IndirectDrawIndexedArgs.size);
            props = new MaterialPropertyBlock[Draws];
            for (int d = 0; d < Draws; d++)
            {
                props[d] = new MaterialPropertyBlock();
                props[d].SetBuffer(Id("_Visible"), visible);
                props[d].SetInt(Id("_Base"), (int)bucketData[d * 2]);
            }
            Grow(1024);
            Shader.SetGlobalTexture(Id("_TreeImpAlbedo"), Kit.ImpAlbedo);
            Shader.SetGlobalTexture(Id("_TreeImpNormal"), Kit.ImpNormal);
            Shader.SetGlobalTexture(Id("_TreeImpSnow"), Kit.ImpSnow);
            var hw = new float[10];
            Array.Copy(Kit.HalfW, hw, Math.Min(10, Kit.HalfW.Length));
            Shader.SetGlobalFloatArray(Id("_TreeHalfW"), hw);
        }

        /// <summary>
        /// the LOD of tree draw d: 0..39 LOD0, 40..79 LOD1, 80 LOD2, 81 impostors, then the shadow casters: 82..121 LOD0,
        /// 122..161 LOD1, then 162..201 LOD0 past the mid edge
        /// </summary>
        static int DrawLod(int d) =>
            d >= MidDraws ? 0 : d >= ShadowDraws ? (d - ShadowDraws) / NearKits
            : d < NearKits ? 0 : d < 2 * NearKits ? 1 : d - 2 * NearKits + 2;

        /// <summary>TreeKit.hlsl's bands 4: the shrubs' own; 5 and 6: LOD0's full cards and its one-quad cards past the mid edge</summary>
        const int ShrubBand = 4, NearBand = 5, MidBand = 6;

        /// <summary>the extra kit of draw d (202..222 main, 223..243 shadow), or -1 for a tree draw</summary>
        static int ExtraKit(int d) => d < TreeDraws ? -1 : (d - TreeDraws) % ExtraKits;
        static bool IsShadow(int d) => d < TreeDraws ? d >= ShadowDraws && d < MidDraws : d >= TreeDraws + ExtraKits;

        static int DrawCap(int d)
        {
            int kit = ExtraKit(d);
            if (kit < 0) return IsShadow(d) ? ShadowCap : Caps[DrawLod(d)];
            return (kit < RockKits ? RockCap : ShrubCap) / (IsShadow(d) ? 4 : 1);
        }

        /// <summary>the material of draw d; null when its kit has none (rocks without their shader)</summary>
        Material DrawMaterial(int d)
        {
            int kit = ExtraKit(d);
            if (kit < 0) return d < NearKits ? mats[NearMat] : d >= MidDraws ? mats[MidMat] : mats[DrawLod(d)];
            if (kit < RockKits) return mats[RockMat];
            return mats[ShrubKit.YoungMesh(kit - RockKits) >= 0 ? YoungMat : ShrubMat];
        }

        /// <summary>TS NEAR_RADIUS for the setting: the stems reach 1000 m past it</summary>
        float nearRadius;
        /// <summary>TS NEAR_RADIUS for the Trees setting (1500 m at High); the shrubs' reach scales with it</summary>
        public float NearRadius => nearRadius;
        /// <summary>U-46: the clump band (near, fade, far m) when <see cref="clumpsOn"/></summary>
        Vector3 clumpBand;

        static float FadeWidth(float e) => Mathf.Max(10, e * 0.05f);
        static float FarFadeWidth(float e) => Mathf.Max(60, e * 0.2f);

        /// <summary>
        /// LOD0's and LOD1's bands (from, to, each a crossfade: start in, full in, start out, gone) for their edges b0 and b1 (m
        /// from the camera, TS TreeKit.setBands). b0 = 0 drops LOD0: its band lies past any tree and LOD1 runs from the camera.
        /// </summary>
        public static (Vector4 lod0, Vector4 lod1) NearBands(float b0, float b1)
        {
            float f0 = FadeWidth(b0) / 2, f1 = FadeWidth(b1) / 2;
            if (b0 <= 0) return (new Vector4(1e8f, 1e8f + 1, 1e8f + 2, 1e8f + 3), new Vector4(-2, -1, b1 - f1, b1 + f1));
            return (new Vector4(-2, -1, b0 - f0, b0 + f0), new Vector4(b0 - f0, b0 + f0, b1 - f1, b1 + f1));
        }

        /// <summary>
        /// LOD0's band split at <paramref name="mid"/> m into the full cards' and the one-quad cards', crossfaded there as at
        /// any band edge; no split (the mid band past any tree) when LOD0 is off or ends before its crossfade would.
        /// </summary>
        public static (Vector4 near, Vector4 mid) MidBands(Vector4 lod0, float b0, float mid)
        {
            float f = FadeWidth(mid) / 2;
            if (b0 <= 0 || mid + f >= lod0.z) return (lod0, new Vector4(1e8f, 1e8f + 1, 1e8f + 2, 1e8f + 3));
            return (new Vector4(lod0.x, lod0.y, mid - f, mid + f), new Vector4(mid - f, mid + f, lod0.z, lod0.w));
        }

        /// <summary>TS setVegetationDensity, Vegetation edges and TreeKit.setBands: the band edges and the far terms</summary>
        void SetBands()
        {
            float k = Mathf.Clamp(density, 0.25f, 1), near = 1500 * k, thin = 4500 * k, far = thin * 2, lodK = 0.6f + 0.4f * k;
            float lod0Reach = k >= 0.6f ? 400 + (k - 0.6f) / 0.4f * 400 : 200 + Mathf.Max(0, k - 0.3f) / 0.3f * 200;
            float b2 = near, b0 = lod0 ? Mathf.Min(lod0Reach, b2 * 0.8f) : 0;
            float b1 = Mathf.Min(Mathf.Max(400 * lodK, b0), b2 * 0.8f), b3 = far + 700;
            edges[0] = b0; edges[1] = b1; edges[2] = b2; edges[3] = b3;
            nearRadius = near;
            float f1 = FadeWidth(b1) / 2, f2 = FadeWidth(b2) / 2, f3 = FarFadeWidth(b3);
            var (band0, band1) = NearBands(b0, b1);
            Shader.SetGlobalVector(Id("_TreeBand0"), band0);
            var (bandNear, bandMid) = MidBands(band0, b0, midCards);
            Shader.SetGlobalVector(Id("_TreeBandNear"), bandNear);
            Shader.SetGlobalVector(Id("_TreeBandMid"), bandMid);
            Shader.SetGlobalVector(Id("_TreeBand1"), band1);
            Shader.SetGlobalVector(Id("_TreeBand2"), new Vector4(b1 - f1, b1 + f1, b2 - f2, b2 + f2));
            Shader.SetGlobalVector(Id("_TreeBand3"), new Vector4(b2 - f2, b2 + f2, 1e8f, 1e8f + 1));
            Shader.SetGlobalFloat(Id("_TreeThin"), thin);
            Shader.SetGlobalVector(Id("_TreeFarEdge"), new Vector2(b3 - f3, b3));
            Shader.SetGlobalVector(Id("_TreeLeanFar"), new Vector2(0.6f * (b1 - f1), b1 - f1));
            float stemReach = Pack.Meta.Stands != null && forest > 0 ? near + 1000 : 1e8f;
            Shader.SetGlobalVector(Id("_TreeStemGrow"), new Vector2(stemReach, forest));
            // U-46: past where these trees end, the clumps (Medium and below) or the terrain's own timber carry the forest
            clumpsOn = Trees.Clumps.Band(density, out double cn, out double cf, out double cr) && Pack.Cover != null;
            clumpBand = clumpsOn ? new Vector3((float)cn, (float)cf, (float)cr) : Vector3.zero;
            // for U-42's terrain shader (TS Terrain.update): uLiftNear, uStemReach, uClump and uTreeEnd
            Shader.SetGlobalFloat(Id("_TerrainTreeReach"), clumpsOn ? clumpBand.z : far);
            Shader.SetGlobalFloat(Id("_TerrainStemReach"), stemReach);
            Shader.SetGlobalVector(Id("_TerrainClump"), clumpsOn ? new Vector4(clumpBand.x, clumpBand.y, (float)Trees.Clumps.Rho, 1) : Vector4.zero);
            Shader.SetGlobalVector(Id("_TerrainTreeEnd"), clumpsOn ? new Vector2(clumpBand.x - clumpBand.y, clumpBand.x + clumpBand.y) : new Vector2(b3 - f3, b3));
            Shader.SetGlobalFloat(Id("_TreeKitCore"), Stream.Generator.Widths != null ? 1 : 0);
            Shader.SetGlobalFloat(Id("_TreeTrimK"), 1);
            Shader.SetGlobalFloat(Id("_TreeWindTime"), Application.isPlaying ? Time.time : 0);
            foreach (int l in Lod0Mats) mats[l].SetFloat("_WindK", wind);
            Shader.SetGlobalVector(Id("_TreeSnow"), new Vector3(snowLoad, snowMelt, snowGhost));
            var (lo, hi) = GhostBand;
            float oz = (float)WorldFrame.Origin.z;
            Shader.SetGlobalVector(Id("_TreeGhostZ"), new Vector2((float)(lo - oz), (float)(hi - oz)));
        }

        /// <summary>DATA-021: the snow-ghost band (pack z, m) at the pack's treeline; above any ground for a pack that measured none</summary>
        public (double lo, double hi) GhostBand
        {
            get
            {
                var tl = ShippedContract.Value.TreelineOf(Pack.Meta);
                return tl is double t ? (t - 30, t + 80) : (1e5, 1e5 + 110);
            }
        }

        void OnCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            if (targetCamera != null && cam != targetCamera && cam.cameraType == CameraType.Game) return;
            Draw(cam);
        }

        /// <summary>
        /// whether <paramref name="cam"/> draws into a multisampled buffer, so LOD0 and LOD1 can use alpha to coverage: URP 17's rule
        /// (UniversalRenderPipeline.InitializeStackedCameraData), where a target texture's own sample count replaces the
        /// asset's. URP's camera data does not exist yet at beginCameraRendering, so the rule is repeated here.
        /// </summary>
        public static bool Multisampled(Camera cam, UniversalRenderPipelineAsset urp) =>
            urp != null && urp.msaaSampleCount > 1 && cam.allowMSAA && (cam.targetTexture == null || cam.targetTexture.antiAliasing > 1);

        /// <summary>cull every page in view for <paramref name="cam"/> on the GPU and queue its indirect draws</summary>
        public void Draw(Camera cam)
        {
            if (!drawTrees || Kit == null) return;
            var pos = cam.transform.position;
            Shader.SetGlobalVector(Id("_TreeLodCam"), pos);
            if (clumpsOn) Clumps?.Draw(cam);
            if (live.Count == 0) return;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float a2c = Multisampled(cam, urp) ? 1 : 0;
            // the shrubs follow LOD0 and LOD1; the young conifers stay on alpha test (TS Shrubs.ts alphaToCoverage false)
            foreach (int l in Lod0Mats) mats[l].SetFloat("_A2C", a2c);
            mats[1].SetFloat("_A2C", a2c); mats[ShrubMat].SetFloat("_A2C", a2c);
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            for (int p = 0; p < 6; p++) planeVecs[p] = new Vector4(planes[p].normal.x, planes[p].normal.y, planes[p].normal.z, planes[p].distance);
            pageList.Clear();
            float far = edges[3];
            // the near trees cast within the main light's shadow distance (and a crown's reach past it), in view or not
            float shadowDist = castShadows && urp != null && urp.supportsMainLightShadows ? urp.shadowDistance + 20 : -1;
            foreach (var s in live.Values)
            {
                var b = s.Bounds;
                float dx = Mathf.Max(0, Mathf.Abs(pos.x - b.center.x) - b.extents.x), dz = Mathf.Max(0, Mathf.Abs(pos.z - b.center.z) - b.extents.z);
                // the far edge is the trees': the rocks' cells are drawn wherever they are loaded
                if (s.Key.Item1 == TreeLayer && dx * dx + dz * dz > far * far) continue;
                // far crowns grow, thin and widen: pad by what the farthest impostor can reach past its cell
                float d = Mathf.Sqrt(dx * dx + dz * dz), pad = 30 + d * 0.02f;
                b.Expand(new Vector3(pad * 2, pad * 6, pad * 2));
                if (d > shadowDist && !GeometryUtility.TestPlanesAABB(planes, b)) continue;
                for (int i = 0; i < s.Pages.Length; i++) pageList.Add(new Vector2Int(s.Pages[i] * Page, Math.Min(Page, s.Count - i * Page)));
            }
            if (pageList.Count == 0) return;
            if (pages == null || pages.count < pageList.Count) { pages?.Release(); pages = new GraphicsBuffer(GraphicsBuffer.Target.Structured, pageList.Count * 2, 8); }
            pages.SetData(pageList);
            args.SetData(argsInit);
            int k = cull.FindKernel("Cull");
            cull.SetBuffer(k, Id("_Trees"), trees); cull.SetBuffer(k, Id("_Pages"), pages); cull.SetBuffer(k, Id("_Buckets"), buckets);
            cull.SetBuffer(k, Id("_Visible"), visible); cull.SetBuffer(k, Id("_Args"), args);
            cull.SetVectorArray(Id("_Planes"), planeVecs);
            cull.SetFloat(Id("_HalfWMax"), Kit.HalfWMax);
            cull.SetFloat(Id("_TreeShadowDist"), shadowDist);
            occluder ??= new TreeOcclusion(cull);
            occluder.Begin(cam, k, occlusion);
            cull.Dispatch(k, pageList.Count * 4, 1, 1);
            int c = cull.FindKernel("Clamp");
            cull.SetBuffer(c, Id("_Buckets"), buckets); cull.SetBuffer(c, Id("_Args"), args); cull.SetInt(Id("_Draws"), Draws);
            cull.Dispatch(c, (Draws + 63) / 64, 1, 1);
            var bounds = new Bounds(pos, Vector3.one * far * 2.5f);
            for (int d = 0; d < Draws; d++)
            {
                bool shadow = IsShadow(d);
                var mat = DrawMaterial(d);
                if (mat == null || shadow && shadowDist <= 0) continue;
                var rp = new RenderParams(mat)
                {
                    // the shrubs take no shadows, as in TS
                    worldBounds = bounds, matProps = props[d], camera = cam,
                    receiveShadows = mat != mats[ShrubMat] && mat != mats[YoungMat],
                    shadowCastingMode = shadow ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.Off,
                };
                Graphics.RenderMeshIndirect(rp, meshes[d], args, 1, d);
            }
        }

        /// <summary>
        /// instances per LOD after the last Draw (a GPU readback; stats only): LOD0 (its one-quad cards too), LOD1, LOD2, impostors
        /// </summary>
        public long[] DrawnPerLod()
        {
            var a = ReadArgs();
            var n = new long[4];
            for (int d = 0; d < TreeDraws; d++) if (!IsShadow(d)) n[DrawLod(d)] += a[d * 5 + 1];
            return n;
        }

        /// <summary>LOD0 trees drawn as one-quad cards past the mid edge after the last Draw (a GPU readback; stats only)</summary>
        public long DrawnMid()
        {
            var a = ReadArgs();
            long n = 0;
            for (int d = MidDraws; d < TreeDraws; d++) n += a[d * 5 + 1];
            return n;
        }

        /// <summary>rocks and shrubs drawn after the last Draw, main and shadow caster draws (a GPU readback; stats only)</summary>
        public (long main, long shadow) DrawnExtras()
        {
            var a = ReadArgs();
            long main = 0, shadow = 0;
            for (int d = TreeDraws; d < Draws; d++) { if (IsShadow(d)) shadow += a[d * 5 + 1]; else main += a[d * 5 + 1]; }
            return (main, shadow);
        }

        /// <summary>every draw's IndirectDrawIndexedArgs, 5 uints a draw: the instance count at d * 5 + 1</summary>
        uint[] ReadArgs()
        {
            var a = new uint[Draws * 5];
            args.GetData(a);
            return a;
        }

        public long LiveTrees => LiveIn(TreeLayer).count;
        public int LiveCells => LiveIn(TreeLayer).slots;

        /// <summary>the instances drawn from a layer, and the slots (cells) they came in</summary>
        public (long count, int slots) LiveIn(int layer)
        {
            long n = 0; int slots = 0;
            foreach (var s in live.Values) if (s.Key.Item1 == layer) { n += s.Count; slots++; }
            return (n, slots);
        }
        /// <summary>bytes of the instance, visible-index, bucket and argument buffers</summary>
        public long BufferBytes => trees == null ? 0 : (long)trees.count * trees.stride + (long)visible.count * visible.stride + args.count * args.stride + buckets.count * buckets.stride;

        void OnDestroy() => Release();

        void Release()
        {
            if (subscribed) { RenderPipelineManager.beginCameraRendering -= OnCamera; subscribed = false; }
            foreach (var b in new[] { trees, visible, buckets, args, pages }) b?.Release();
            trees = visible = buckets = args = pages = null;
            capPages = 0; free.Clear(); live.Clear(); staging.Clear(); queue.Clear(); ticks = 0;
            if (mats != null) foreach (var m in mats) DestroyImmediate(m);
            mats = null;
            if (rockMeshes != null) foreach (var m in rockMeshes) DestroyImmediate(m);
            rockMeshes = null;
            Kit?.Dispose(); Kit = null;
            occluder?.Dispose(); occluder = null;
            Cover?.Dispose(); Cover = null; Clumps?.Dispose(); Clumps = null; Stream = null; kitTask = null; genTask = null;
        }
    }
}

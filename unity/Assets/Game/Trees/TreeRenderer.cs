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
using static SnowboardAnywhere.Game.Trees.TreeDrawMap;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-45 (D5): the production forest. Streams cells round the ride's stream points, or the camera without a ride, with
    /// <see cref="TreeStream"/> (built on the thread
    /// pool, staged to <see cref="TreeGpu"/> there too), uploads them into one GPU buffer in 1024-tree pages a budget per frame,
    /// and each camera's frame culls every page in view in one TreeCull dispatch into buckets drawn by
    /// Graphics.RenderMeshIndirect: LOD0 cards (one quad a card past the mid edge) and LOD1 cones per species x variant,
    /// LOD2 crossed quads and the impostors,
    /// with the TS bands and dither crossfades (TS trees/index.ts setBands, Vegetation edges) for the Trees setting.
    /// The cull also drops the trees the camera's last frame hid (<see cref="TreeOcclusion"/>).
    /// The kit (atlases and meshes) is baked in the Editor and loaded (<see cref="TreeKitAssets"/>); the generator (tree
    /// lines) builds on the pool, so nothing waits on the main thread.
    /// The kits that are not trees ride the same buffer, cull and draws: the rocks' cells and the gathered shrubs come in
    /// through <see cref="Put"/> and are drawn by a main and a shadow draw per kit after the trees' 202.
    /// </summary>
    public sealed partial class TreeRenderer : MonoBehaviour, ITreeInstanceBuffer<TreeGpu>, IInstanceSink
    {
        public ComputeShader cull;
        public Shader nearShader, farShader, clumpShader, clumpBakeShader;
        [Tooltip("the baked tree kit; null: Resources/TreeKit (Game > Trees > Bake tree kit)")]
        public TreeKitAssets kit;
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
        /// <summary>the command line's forest switches; set before Init</summary>
        public ForestKnobs knobs = new ForestKnobs();
        /// <summary>the snowpack the trees sink into (<see cref="TreeGenerator.Burial"/>; null: on the bare ground)</summary>
        public Sim.TreeBurial burial;
        [Tooltip("m: past this LOD0 draws each bent branch card as one quad (its shadow keeps the full cards); at or past "
            + "LOD0's reach, never")]
        public float midCards = 300;
        [Tooltip("m: a tree draw whose band starts this far out stays out of the SSAO prepass, whose AO ends at its Falloff "
            + "(PrepassReach); 1e8 keeps every tree in it")]
        public float ssaoReach = TreeBands.PrepassReach;
        [Tooltip("m of eye depth: a tree drawn wholly deeper stays out of the SSAO prepass (SsaoDepth); 1e8 keeps every tree in it")]
        public float ssaoDepth = TreeBands.SsaoDepth;
        [Tooltip("LOD0 and LOD1 cast into the main light's shadow map, within its shadow distance")]
        public bool castShadows = true;
        /// <summary>trees uploaded per frame in the game (3.5 MB of instances)</summary>
        public const int DefaultUploadBudget = 131072;
        [Tooltip("trees uploaded per frame (28 B each); 0 uploads everything at once")]
        public int uploadBudget = DefaultUploadBudget;
        [Header("FEAT-157 snow on the trees (TS treeSnowState)")]
        [Range(0, 1)] public float snowLoad = 0.35f;
        [Range(0, 1)] public float snowMelt = 0, snowGhost = 1;
        [Tooltip("the storm's part of snowLoad, and the share of it still on the trees (TreeSnowDay.Storm, Keep)")]
        [Range(0, 1)] public float snowStorm = 0, snowKeep = 1;
        [Tooltip("LOD0 sway (0 off); the stills keep it still")]
        public float wind = 1;
        [Tooltip("off: queue no draws (a measure's trees-off pass)")]
        public bool drawTrees = true;
        [Tooltip("skip the trees the camera's last frame drew something in front of (a ridge, nearer trees)")]
        public bool occlusion = true;
        [Tooltip("cast only where the shadow can reach the view (off: every LOD0 and LOD1 tree in the shadow distance casts)")]
        public bool shadowReach = true;
        [Tooltip("levels finer of the occlusion pyramid a tree in LOD0's band is tested at (0: the level every other tree gets)")]
        [Range(0, 3)] public int occlusionDetail = 2;
        [Tooltip("draw the near cards, the one-quad cards, LOD1, LOD2 and the impostors in that order (off: the shader's queue)")]
        public bool nearFirst = true;
        [Tooltip("LOD2 and the impostors take alpha to coverage in a multisampled frame, as the near LODs (off: alpha test)")]
        public bool farAlphaToCoverage = true;

        const int Page = TreePages<TreeGpu, Bounds>.Page;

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
        /// <summary>ms the generator took on the pool (logged once ready)</summary>
        public double GeneratorMs { get; private set; }

        Task<TreeGenerator> genTask;
        // lod0 (its shadow casters), lod1, lod2, impostor, rocks (null without their shader), shrubs, young conifers, then lod0's
        // main draws: its full cards and its one-quad cards
        Material[] mats;
        const int RockMat = 4, ShrubMat = 5, YoungMat = 6, NearMat = 7, MidMat = 8;
        static readonly int[] Lod0Mats = { 0, NearMat, MidMat };
        static readonly int[] A2cMats = { 0, NearMat, MidMat, 1, 2, 3, ShrubMat };
        static readonly int[] NearToFar = { NearMat, MidMat, 1, 2, 3 };
        Mesh[] rockMeshes;
        MaterialPropertyBlock[] props;
        Mesh[] meshes;
        GraphicsBuffer trees, visible, buckets, args, pages;
        TreeOcclusion occluder;
        uint[] argsInit;
        TreePages<TreeGpu, Bounds> slots;
        /// <summary>made on first use: edit mode tests add the component without Awake</summary>
        TreePages<TreeGpu, Bounds> Slots => slots ??= new TreePages<TreeGpu, Bounds>(this);
        readonly Dictionary<(int, int, int), Task<Staged>> staging = new Dictionary<(int, int, int), Task<Staged>>();
        readonly List<Vector2Int> pageList = new List<Vector2Int>();
        readonly Plane[] planes = new Plane[6];
        readonly Vector4[] planeVecs = new Vector4[6];
        readonly float[] edges = new float[4];
        bool subscribed;
        int ticks;
        /// <summary>the ride's streaming focus and look-ahead point (pack m); NaN streams round the camera alone</summary>
        double streamX = double.NaN, streamY, aheadX, aheadY;

        /// <summary>a tree cell staged on the pool, the pack rect whose ground it waits for, and its shade map trees (or null)</summary>
        readonly struct Staged
        {
            public readonly TreeGpu[] Data;
            public readonly Bounds Bounds;
            public readonly double[] Ground;
            public readonly float[] Shade;
            public Staged(TreeGpu[] data, Bounds bounds, double[] ground, float[] shade)
            {
                Data = data; Bounds = bounds; Ground = ground; Shade = shade;
            }
        }

        static int Id(string n) => Shader.PropertyToID(n);

        /// <summary>
        /// put the baked kit on the GPU and start the generator on the thread pool; the stream starts once it is in.
        /// Throws when the kit is missing (never baked, or its import failed); logs an error when it was baked for other
        /// species crown ratios than the shipped contract's (synced without a re-bake).
        /// </summary>
        public void Init(PackReader pack)
        {
            Release();
            var contract = ShippedContract.Value; // main thread: the worker below can't ask Unity for the path
            MakeGpu(kit != null ? kit : TreeKitAssets.Load()); // before Pack: a missing kit leaves nothing for Update to tick
            Pack = pack;
            if (!Kit.Assets.BuiltFor(contract.Species))
                Debug.LogError("[trees] the baked tree kit was built for other species crown ratios than the pack contract's: "
                    + "bake it again (Game > Trees > Bake tree kit)");
            Cover = TreeCover.Begin(pack);
            InitShade();
            var t0 = DateTime.UtcNow;
            genTask = Task.Run(() =>
            {
                var g = new TreeGenerator(pack, contract, knobs.TreeLines, knobs.StemClumps); GeneratorMs = (DateTime.UtcNow - t0).TotalMilliseconds; return g;
            });
            if (!subscribed) { RenderPipelineManager.beginCameraRendering += OnCamera; subscribed = true; }
        }

        /// <summary>the day's snow on the boughs (<see cref="TreeSnowDay.OfDay"/>), drawn from the next frame</summary>
        public void SetSnow(in TreeSnowState s) =>
            (snowLoad, snowStorm, snowKeep, snowMelt, snowGhost) =
                ((float)s.Load, (float)s.Storm, (float)s.Keep, (float)s.Melt, (float)s.Ghost);

        /// <summary>where the cells stream round from the next tick: the ride's focus and its look-ahead point (pack m)</summary>
        public void SetStreamPoints(double x, double y, double aheadX, double aheadY) =>
            (streamX, streamY, this.aheadX, this.aheadY) = (x, y, aheadX, aheadY);

        /// <summary>kit baked, stream started, every cell in reach built, staged and uploaded, and the shade map drawn round the
        /// camera (it redraws one layer a tick, so a still taken before then shows it half drawn)</summary>
        public bool Settled => Kit != null && Stream != null && ticks > 1 && Stream.Building == 0 && staging.Count == 0 && Slots.Queued == 0
            && Slots.Held == 0
            && Cover.Ready && (!clumpsOn || Clumps.Busy == 0) && ShadeSettled;

        void Update()
        {
            using var mark = FrameMarks.Of("trees");
            var cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam != null && Pack != null) Tick(cam.transform.position);
        }

        /// <summary>per frame with the camera (Unity): stream, stage, upload</summary>
        public void Tick(Vector3 cam)
        {
            Cover.Poll();
            var (px, py, _) = WorldFrame.ToPack(cam);
            canopy.Update(Pack.CanopyAt(px, py), Time.deltaTime, px, py);
            if (Stream == null && genTask != null && genTask.IsCompleted)
            {
                if (genTask.Status != TaskStatus.RanToCompletion) { Debug.LogException(genTask.Exception); genTask = null; return; }
                Stream = new TreeStream(genTask.Result);
                Stream.CellReady += OnReady;
                Stream.CellDropped += OnDropped;
                Debug.Log($"[trees] generator (tree lines) {GeneratorMs:F0} ms on the pool");
            }
            if (Stream == null || Kit == null) return;
            SetBands();
            Stream.Generator.Burial = burial;
            Stream.Forest = forest;
            Stream.StemReach = TreeBands.StemReach(nearRadius);
            Stream.Reach = handover.StreamReach;
            if (double.IsNaN(streamX)) Stream.Update(px, py, px, py);
            else Stream.Update(streamX, streamY, aheadX, aheadY);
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
                var r = t.Result;
                Slots.Enqueue(key, r.Data, r.Bounds, r.Ground);
                // the shade map takes a cell when it is staged, not when its ground is in: TS adds it as the cell loads
                if (r.Shade != null)
                    Shade?.Add((key.Item2, key.Item3), r.Ground[0], r.Ground[1], r.Ground[2] - r.Ground[0], r.Shade);
            }
            Slots.RetryHeld(); // held again if its ground is still not ready
            Slots.Upload(uploadBudget);
            TickShade(px, py);
        }

        void OnReady(TreeCell c)
        {
            var key = (InstanceLayer.Tree, c.Cx, c.Cy);
            Func<double, double, double> height = Shade != null ? Pack.DemHeight : null;
            staging[key] = Task.Run(() =>
            {
                var a = WorldFrame.ToUnity(c.MinX, c.MinY, c.ZMin - 1);
                var b = WorldFrame.ToUnity(c.MinX + c.Size, c.MinY + c.Size, c.ZMax);
                var bounds = new Bounds((a + b) / 2, b - a);
                var ground = new[] { c.MinX, c.MinY, c.MinX + c.Size, c.MinY + c.Size };
                return new Staged(TreeGpu.Stage(c), bounds, ground, height != null ? TreeShadeLayers.Instances(c, height) : null);
            });
            Slots.Unqueue(key);
        }

        /// <summary>
        /// is the ground real over (minX, minY, maxX, maxY) pack metres (TerrainLod.GroundReady)? A tree or rock
        /// cell is not uploaded until it is, and once it was its key stays grounded until the cell drops; null: no wait.
        /// </summary>
        public Func<double, double, double, double, bool> GroundReady
        {
            get => Slots.GroundReady;
            set => Slots.GroundReady = value;
        }

        void OnDropped(TreeCell c)
        {
            var key = (InstanceLayer.Tree, c.Cx, c.Cy);
            staging.Remove(key);
            Remove(key);
            Shade?.Remove((c.Cx, c.Cy));
        }

        /// <summary>the GPU side is up: <see cref="Put"/> can take instances</summary>
        public bool Ready => Kit != null;

        /// <summary>
        /// Instances that are not trees (<see cref="TreeGpu.Extra"/>: a rock cell, the gathered shrubs) go up like a tree
        /// cell's, drawn once uploaded; a later Put under the same key replaces them then. Needs <see cref="Ready"/>.
        /// With <paramref name="ground"/> (a pack rect: min x, min y, max x, max y) they wait for <see cref="GroundReady"/> there.
        /// </summary>
        public void Put((int layer, int cx, int cy) key, TreeGpu[] instances, InstanceBounds bounds, double[] ground = null)
        {
            var b = new Bounds();
            b.SetMinMax(bounds.Min.ToVector3(), bounds.Max.ToVector3());
            Slots.Put(key, instances, b, ground);
        }

        /// <summary>take out what is drawn or waiting under key; the cell left, so its ground is asked about again</summary>
        public void Remove((int layer, int cx, int cy) key) => Slots.Remove(key);

        /// <summary>tree and rock cells waiting for the ground under them</summary>
        public int Held => Slots.Held;

        /// <summary>a bigger instance buffer, the trees already up copied across on the GPU</summary>
        void ITreeInstanceBuffer<TreeGpu>.Grow(int oldPages, int newPages)
        {
            var nb = new GraphicsBuffer(GraphicsBuffer.Target.Structured, newPages * Page, TreeGpu.Stride) { name = "trees" };
            if (trees != null)
            {
                int k = cull.FindKernel("Copy");
                cull.SetBuffer(k, Id("_From"), trees); cull.SetBuffer(k, Id("_To"), nb);
                cull.SetInt(Id("_CopyCount"), oldPages * Page);
                cull.Dispatch(k, (oldPages * Page + 255) / 256, 1, 1);
                trees.Release();
            }
            trees = nb;
            foreach (var pr in props) pr.SetBuffer(Id("_Trees"), trees);
        }

        void ITreeInstanceBuffer<TreeGpu>.Write(TreeGpu[] data, int from, int to, int count) => trees.SetData(data, from, to, count);

        void MakeGpu(TreeKitAssets assets)
        {
            Kit = new TreeKitGpu(assets);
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
            {
                m.SetTexture("_TreeAtlas", Kit.Atlas);
                m.SetTexture("_TreeDetail", Kit.Detail);
                m.SetFloat("_ThroughK", Kit.Assets.MeanThrough > 0 ? 1 / Kit.Assets.MeanThrough : 1);
            }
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
            argsInit = new uint[Draws * ArgsPerDraw];
            uint slot = 0;
            for (int d = 0; d < Draws; d++)
            {
                uint cap = (uint)DrawCap(d);
                bucketData[d * 2] = slot; bucketData[d * 2 + 1] = cap;
                slot += cap;
                argsInit[d * ArgsPerDraw] = meshes[d] != null ? meshes[d].GetIndexCount(0) : 0;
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
            Slots.Grow(1024);
            Shader.SetGlobalTexture(Id("_TreeImpAlbedo"), Kit.ImpAlbedo);
            Shader.SetGlobalTexture(Id("_TreeImpNormal"), Kit.ImpNormal);
            Shader.SetGlobalTexture(Id("_TreeImpSnow"), Kit.ImpSnow);
            var hw = new float[10];
            Array.Copy(Kit.HalfW, hw, Math.Min(10, Kit.HalfW.Length));
            Shader.SetGlobalFloatArray(Id("_TreeHalfW"), hw);
            Shader.SetGlobalFloat(Id("_TreeHalfWMax"), Kit.HalfWMax);
        }

        /// <summary>TreeKit.hlsl's bands 4: the shrubs' own; 5 and 6: LOD0's full cards and its one-quad cards past the mid edge</summary>
        const int ShrubBand = 4, NearBand = 5, MidBand = 6;

        /// <summary>the material of draw d; null when its kit has none (rocks without their shader)</summary>
        public Material DrawMaterial(int d)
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
        /// <summary>where the trees hand the far forest on, from the last <see cref="SetBands"/></summary>
        ForestHandover handover;

        static Vector4 V(TreeBand b) => new Vector4(b.FadeInStart, b.FadeInEnd, b.FadeOutStart, b.FadeOutEnd);

        void Prepass(int mat, TreeBand band) =>
            mats[mat].SetShaderPassEnabled("DepthNormals", TreeBands.InSsaoPrepass(band, ssaoReach));

        /// <summary>TS setVegetationDensity, Vegetation edges and TreeKit.setBands: the band edges and the far terms</summary>
        void SetBands()
        {
            var e = TreeBands.Edges(density, lod0, knobs.Lod0Reach);
            float b0 = e.B0, b1 = e.B1, b2 = e.B2, b3 = e.B3, near = e.NearRadius, thin = e.Thin;
            edges[0] = b0; edges[1] = b1; edges[2] = b2; edges[3] = b3;
            nearRadius = near;
            float f1 = TreeBands.FadeWidth(b1) / 2, f3 = TreeBands.FarFadeWidth(b3);
            var (band0, band1) = TreeBands.Near(b0, b1);
            Shader.SetGlobalVector(Id("_TreeBand0"), V(band0));
            var (bandNear, bandMid) = TreeBands.Mid(band0, b0, midCards);
            Shader.SetGlobalVector(Id("_TreeBandNear"), V(bandNear));
            Shader.SetGlobalVector(Id("_TreeBandMid"), V(bandMid));
            Shader.SetGlobalVector(Id("_TreeBand1"), V(band1));
            var (band2, band3) = TreeBands.Far(b1, b2, b3, knobs.Impostors);
            Shader.SetGlobalVector(Id("_TreeBand2"), V(band2));
            Shader.SetGlobalVector(Id("_TreeBand3"), V(band3));
            // the far draws' second vertex stage, SSAO's prepass, buys no pixel (TreeBands.InSsaoPrepass); band 0 draws only shadows
            Shader.SetGlobalFloat(Id("_TreeSsaoDepth"), ssaoDepth);
            Prepass(NearMat, bandNear); Prepass(MidMat, bandMid); Prepass(1, band1); Prepass(2, band2); Prepass(3, band3);
            Shader.SetGlobalFloat(Id("_TreeThin"), thin);
            Shader.SetGlobalVector(Id("_TreeFarEdge"), new Vector2(b3 - f3, b3));
            Shader.SetGlobalVector(Id("_TreeLeanFar"), new Vector2(0.6f * (b1 - f1), b1 - f1));
            float stemReach = Pack.Meta.Stands != null && forest > 0 ? TreeBands.StemReach(near) : 1e8f;
            var (stemFrom, stemTo) = TreeBands.StemFade(stemReach);
            Shader.SetGlobalVector(Id("_TreeStemFade"), new Vector3(stemFrom, stemTo, forest));
            // U-46: past where these trees end, the clumps (Medium and below) or the terrain's own timber carry the forest
            handover = TreeBands.Handover(e, density, knobs.Clumps, knobs.ClumpFar, Pack.Cover != null);
            clumpsOn = handover.Clumps;
            clumpBand = new Vector3(handover.ClumpNear, handover.ClumpFade, handover.ClumpFar);
            // for U-42's terrain shader (TS Terrain.update): uLiftNear, uStemReach, uClump and uTreeEnd
            Shader.SetGlobalFloat(Id("_TerrainTreeReach"), handover.TerrainTreeReach);
            Shader.SetGlobalFloat(Id("_TerrainStemReach"), stemReach);
            Shader.SetGlobalFloat(Id("_TerrainStemFrom"), stemFrom);
            Shader.SetGlobalVector(Id("_TerrainClump"), clumpsOn ? new Vector4(clumpBand.x, clumpBand.y, (float)Trees.Clumps.Rho, 1) : Vector4.zero);
            Shader.SetGlobalVector(Id("_TerrainTreeEnd"), new Vector2(handover.TerrainTreeEndFrom, handover.TerrainTreeEndTo));
            Shader.SetGlobalFloat(Id("_TreeKitCore"), Stream.Generator.Widths != null ? 1 : 0);
            Shader.SetGlobalFloat(Id("_TreeTrimK"), knobs.Trim ? 1 : 0);
            Shader.SetGlobalFloat(Id("_TreeWindTime"), Application.isPlaying ? Time.time : 0);
            foreach (int l in Lod0Mats) mats[l].SetFloat("_WindK", wind);
            Shader.SetGlobalVector(Id("_TreeSnow"), new Vector3(snowLoad, snowMelt, snowGhost));
            Shader.SetGlobalVector(Id("_TreeStorm"), new Vector2(snowStorm, snowKeep));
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
            using var mark = FrameMarks.Of("trees: draw");
            // destroyed in edit mode (a closed scene, a test's NewScene), where OnDestroy does not run on a component without
            // ExecuteAlways: let go here, or the dead forest goes on drawing into every later camera
            if (this == null) { Release(); return; }
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            if (targetCamera != null && cam != targetCamera && cam.cameraType == CameraType.Game) return;
            Draw(cam);
        }

        /// <summary>
        /// whether <paramref name="cam"/> draws into a multisampled buffer, so the trees can use alpha to coverage: URP 17's rule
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
            if (Slots.Live.Count == 0) return;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            float a2c = Multisampled(cam, urp) ? 1 : 0;
            // LOD1, the far LODs and the shrubs follow LOD0; the young conifers stay on alpha test (TS Shrubs.ts
            // alphaToCoverage false)
            foreach (int l in A2cMats) mats[l].SetFloat("_A2C", a2c);
            if (!farAlphaToCoverage) { mats[2].SetFloat("_A2C", 0); mats[3].SetFloat("_A2C", 0); }
            // near first, so the depth test skips the hidden fragments behind: the draws share one bounds round the camera, so
            // URP's front-to-back sort leaves them in material order
            for (int o = 0; o < NearToFar.Length; o++) mats[NearToFar[o]].renderQueue = nearFirst ? (int)RenderQueue.AlphaTest + o : -1;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            for (int p = 0; p < 6; p++) planeVecs[p] = new Vector4(planes[p].normal.x, planes[p].normal.y, planes[p].normal.z, planes[p].distance);
            pageList.Clear();
            float far = edges[3];
            // the near trees cast within the main light's shadow distance (and a crown's reach past it) where their shadow can
            // reach the view, in view or not
            float shadowDist = CasterReach(urp);
            var reach = shadowReach ? ShadowReach.Of(RenderSettings.sun, cam, urp) : ShadowReach.KeepAll;
            foreach (var s in Slots.Live)
            {
                var b = s.Bounds;
                float dx = Mathf.Max(0, Mathf.Abs(pos.x - b.center.x) - b.extents.x), dz = Mathf.Max(0, Mathf.Abs(pos.z - b.center.z) - b.extents.z);
                // the far edge is the trees': the rocks' cells are drawn wherever they are loaded
                if (s.Key.Item1 == InstanceLayer.Tree && dx * dx + dz * dz > far * far) continue;
                // far crowns grow, thin and widen: pad by what the farthest impostor can reach past its cell
                float d = Mathf.Sqrt(dx * dx + dz * dz), pad = 30 + d * 0.02f;
                b.Expand(new Vector3(pad * 2, pad * 6, pad * 2));
                if (!GeometryUtility.TestPlanesAABB(planes, b) && (d > shadowDist || !ShadowReach.Reaches(planes, b, reach))) continue;
                for (int i = 0; i < s.Pages.Length; i++)
                {
                    var (start, count) = s.Span(i);
                    pageList.Add(new Vector2Int(start, count));
                }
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
            cull.SetVector(Id("_ShadowReach"), reach);
            cull.SetInt(Id("_HizFineLod0"), occlusionDetail);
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
                    // trees and shrubs take no shadows, as in TS (TreeNear reads no shadow map)
                    worldBounds = bounds, matProps = props[d], camera = cam, receiveShadows = false,
                    shadowCastingMode = shadow ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.Off,
                };
                Graphics.RenderMeshIndirect(rp, meshes[d], args, 1, d);
            }
        }

        /// <summary>
        /// instances per LOD after the last Draw (a GPU readback; stats only): LOD0 (its one-quad cards too), LOD1, LOD2, impostors
        /// </summary>
        public long[] DrawnPerLod() => TreeDrawMap.DrawnPerLod(ReadArgs());

        /// <summary>LOD0 trees drawn as one-quad cards past the mid edge after the last Draw (a GPU readback; stats only)</summary>
        public long DrawnMid() => TreeDrawMap.DrawnMid(ReadArgs());

        /// <summary>LOD0 and LOD1 trees queued as shadow casters after the last Draw (a GPU readback; stats only)</summary>
        public long DrawnCasters() => TreeDrawMap.DrawnCasters(ReadArgs());

        /// <summary>rocks and shrubs drawn after the last Draw, main and shadow caster draws (a GPU readback; stats only)</summary>
        public (long main, long shadow) DrawnExtras() => TreeDrawMap.DrawnExtras(ReadArgs());

        uint[] ReadArgs()
        {
            var a = new uint[Draws * ArgsPerDraw];
            args.GetData(a);
            return a;
        }

        public long LiveTrees => LiveIn(InstanceLayer.Tree).count;
        public int LiveCells => LiveIn(InstanceLayer.Tree).slots;
        /// <summary>the instances drawn from a layer, and the slots (cells) they came in</summary>
        public (long count, int slots) LiveIn(int layer) => Slots.LiveIn(layer);
        /// <summary>bytes of the instance, visible-index, bucket and argument buffers</summary>
        public long BufferBytes => trees == null ? 0
            : (long)trees.count * trees.stride + (long)visible.count * visible.stride
                + args.count * args.stride + buckets.count * buckets.stride;

        void OnDestroy() => Release();

        void Release()
        {
            if (subscribed) { RenderPipelineManager.beginCameraRendering -= OnCamera; subscribed = false; }
            foreach (var b in new[] { trees, visible, buckets, args, pages }) b?.Release();
            trees = visible = buckets = args = pages = null;
            slots?.Clear(); staging.Clear(); ticks = 0;
            if (mats != null) foreach (var m in mats) DestroyImmediate(m);
            mats = null;
            if (rockMeshes != null) foreach (var m in rockMeshes) DestroyImmediate(m);
            rockMeshes = null;
            Kit?.Dispose(); Kit = null;
            occluder?.Dispose(); occluder = null;
            Cover?.Dispose(); Cover = null; Clumps?.Dispose(); Clumps = null; Stream = null; genTask = null;
            ReleaseShade();
        }
    }
}

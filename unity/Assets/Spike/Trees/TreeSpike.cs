using System;
using System.IO;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Spike.Trees
{
    /// <summary>
    /// U-12 spike (D5): every tree of a pack in one GPU buffer bucketed per 1 km cell, culled per frame by TreeCull.compute
    /// (frustum, distance, BUG-081 thinning) and drawn with Graphics.RenderMeshIndirect: a stand-in mesh per species out to
    /// NearDist, then one camera-facing impostor from an atlas baked at load. Play mode draws for Camera.main and reloads the
    /// generated stems when the camera has moved StemReload m; SpikeTreesCapture drives it from batchmode.
    /// </summary>
    public sealed class TreeSpike : MonoBehaviour
    {
        [Tooltip("packs folder; empty: the SBA_PACKS environment variable, else the repo's packs/")]
        public string packsDir = "";
        public string slug = "vail";
        [Tooltip("pack metres where the stems and the fine ground are built at load (mid-vail-wildwood by default)")]
        public Vector2 start = new Vector2(-1568.4f, 1608f);
        public ComputeShader cull;
        public Shader treeShader, impostorShader, groundShader;
        [Tooltip("Build the coarse stand-in ground; off when another terrain draws the ground (SpikeAll, U-14)")]
        public bool placeholderGround = true;
        [Tooltip("Near trees cast into the main light's shadow map (U-14's shadows pass)")]
        public bool castShadows;

        [Header("Bands (m), as the TS High preset")]
        public float nearDist = 1000, thinStart = 4500, stemReach = 2500, farEnd = 9700, farFade = 1500, groundReach = 11000, stemReload = 500;

        public const int NearCap = 131072, ImpostorCap = 1572864, AtlasCell = 128;

        public PackReader Pack { get; private set; }
        public TreeGenerator Generator { get; private set; }
        public Forest Forest { get; private set; }
        public int Draws => meshes.Length;
        /// <summary>a stem rebuild for a new camera spot is still running</summary>
        public bool Reloading => reloading != null;

        Mesh[] meshes;
        Material treeMat, impostorMat, groundMat;
        GraphicsBuffer trees, visible, buckets, args;
        uint[] argsInit;
        MaterialPropertyBlock[] props;
        RenderTexture atlas;
        Vector2 stemsAt;
        Task<Forest> reloading;
        GameObject groundRoot;
        readonly Plane[] planes = new Plane[6];
        readonly Vector4[] planeVecs = new Vector4[6];

        static int Id(string n) => Shader.PropertyToID(n);

        public string PacksDir => !string.IsNullOrEmpty(packsDir) ? packsDir
            : Environment.GetEnvironmentVariable("SBA_PACKS") is string e && e.Length > 0 ? e
            : Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "packs"));

        void OnEnable() { if (Application.isPlaying) Load(); }

        void OnDisable() => Release();

        /// <summary>Read the pack, build the ground, the meshes, the instance buffer and the impostor atlas</summary>
        public void Load()
        {
            Release();
            Pack = PackReader.Load(Path.Combine(PacksDir, slug));
            stemsAt = start;
            Generator = new TreeGenerator(Pack, ShippedContract.Value);
            Forest = Forest.Load(Generator, start.x, start.y, stemReach);
            Debug.Log($"[trees] {slug}: {Forest.Crowns} crowns + {Forest.StemCount} stems in {Forest.Cells.Length} cells");

            treeMat = new Material(treeShader) { hideFlags = HideFlags.DontSave };
            impostorMat = new Material(impostorShader) { hideFlags = HideFlags.DontSave };
            groundMat = new Material(groundShader) { hideFlags = HideFlags.DontSave };
            if (placeholderGround) BuildGround();

            meshes = new Mesh[TreeKit.Count + 1];
            for (int s = 0; s < TreeKit.Count; s++) meshes[s] = TreeMeshes.Build(s);
            meshes[TreeKit.Count] = TreeMeshes.Quad();

            var bucketData = new uint[Draws * 2];
            argsInit = new uint[Draws * 5];
            uint slot = 0;
            for (int b = 0; b < Draws; b++)
            {
                uint cap = (uint)(b < TreeKit.Count ? NearCap : ImpostorCap);
                bucketData[b * 2] = slot; bucketData[b * 2 + 1] = cap;
                slot += cap;
                argsInit[b * 5] = meshes[b].GetIndexCount(0);
            }
            buckets = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Draws, 8);
            buckets.SetData(bucketData);
            visible = new GraphicsBuffer(GraphicsBuffer.Target.Structured, (int)slot, 4);
            args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments | GraphicsBuffer.Target.Raw, Draws, GraphicsBuffer.IndirectDrawIndexedArgs.size);
            UploadTrees(Forest);

            props = new MaterialPropertyBlock[Draws];
            for (int b = 0; b < Draws; b++)
            {
                props[b] = new MaterialPropertyBlock();
                props[b].SetBuffer(Id("_Trees"), trees);
                props[b].SetBuffer(Id("_Visible"), visible);
                props[b].SetInt(Id("_Base"), (int)bucketData[b * 2]);
            }
            SetGlobals();
            BakeAtlas();
            impostorMat.SetTexture(Id("_TreeAtlas"), atlas);
            impostorMat.SetFloat(Id("_AtlasCells"), TreeKit.Count);
        }

        void UploadTrees(Forest f)
        {
            trees?.Release();
            trees = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Math.Max(1, f.Trees.Length), TreeGpu.Stride);
            trees.SetData(f.Trees);
            Forest = f;
            if (props != null) foreach (var p in props) p.SetBuffer(Id("_Trees"), trees);
        }

        void BuildGround()
        {
            groundRoot = new GameObject("Ground (spike)") { hideFlags = HideFlags.DontSave };
            groundRoot.transform.SetParent(transform, false);
            foreach (var m in Ground.Build(Pack, start.x, start.y, groundReach))
            {
                var go = new GameObject("chunk") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(groundRoot.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = groundMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        /// <summary>the sun from meta.sun, dimmed for the overcast the compare spot asks for</summary>
        void SetGlobals()
        {
            var sun = PackJson.Get(Pack.Meta.Raw, "sun") as System.Collections.Generic.Dictionary<string, object>;
            float az = (float)PackJson.Num(sun, "azimuth", 160) * Mathf.Deg2Rad, el = (float)PackJson.Num(sun, "elevation", 30) * Mathf.Deg2Rad;
            Shader.SetGlobalVector(Id("_TreeLightDir"), new Vector3(Mathf.Sin(az) * Mathf.Cos(el), Mathf.Sin(el), Mathf.Cos(az) * Mathf.Cos(el)));
            Shader.SetGlobalVector(Id("_TreeSun"), new Vector3(0.22f, 0.22f, 0.22f));
            Shader.SetGlobalVector(Id("_TreeAmbient"), new Vector3(0.6f, 0.62f, 0.66f));
            Shader.SetGlobalVector(Id("_TreeBands"), new Vector4(thinStart, stemReach, farEnd - farFade, farEnd));
        }

        /// <summary>each species' mesh drawn side on into its cell of the atlas (h 20 m, its natural radius)</summary>
        void BakeAtlas()
        {
            int n = TreeKit.Count;
            const float h = 20;
            var one = new TreeGpu[n];
            var ids = new uint[n];
            var a = new uint[n * 5];
            for (int s = 0; s < n; s++)
            {
                one[s] = new TreeGpu { Bits = TreeGpu.Pack(h, TreeKit.All[s].Radius * h, s, 0, 0) };
                ids[s] = (uint)s;
                a[s * 5] = meshes[s].GetIndexCount(0); a[s * 5 + 1] = 1;
            }
            using var tb = new GraphicsBuffer(GraphicsBuffer.Target.Structured, n, TreeGpu.Stride);
            using var vb = new GraphicsBuffer(GraphicsBuffer.Target.Structured, n, 4);
            using var ab = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, n, GraphicsBuffer.IndirectDrawIndexedArgs.size);
            tb.SetData(one); vb.SetData(ids); ab.SetData(a);

            atlas = new RenderTexture(AtlasCell * n, AtlasCell * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            { useMipMap = true, autoGenerateMips = true, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave, name = "tree atlas" };
            atlas.Create();
            using var cmd = new CommandBuffer { name = "tree atlas" };
            cmd.SetRenderTarget(atlas);
            cmd.ClearRenderTarget(true, true, Color.clear);
            // seen from -z, lit from above and the viewer's side, so a billboard reads lit from any side
            cmd.SetGlobalVector(Id("_TreeLightDir"), new Vector3(0.35f, 0.75f, -0.56f));
            var view = Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.Translate(new Vector3(0, 0, 100));
            for (int s = 0; s < n; s++)
            {
                float r = TreeGpu.RStep * Mathf.Round(TreeKit.All[s].Radius * h / TreeGpu.RStep);
                cmd.SetViewport(new Rect(s * AtlasCell, 0, AtlasCell, AtlasCell * 2));
                cmd.SetViewProjectionMatrices(view, Matrix4x4.Ortho(-r, r, 0, h, 0.1f, 300));
                var p = new MaterialPropertyBlock();
                p.SetBuffer(Id("_Trees"), tb); p.SetBuffer(Id("_Visible"), vb);
                p.SetInt(Id("_Base"), s); p.SetFloat(Id("_Atlas"), 1);
                cmd.DrawMeshInstancedIndirect(meshes[s], 0, treeMat, 0, ab, s * GraphicsBuffer.IndirectDrawIndexedArgs.size, p);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            SetGlobals();
        }

        void Update()
        {
            if (!Application.isPlaying || trees == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            // the stems follow the camera: rebuild off the main thread, swap in when done (a hitch on upload)
            var at = new Vector2(cam.transform.position.x, cam.transform.position.z);
            if (reloading == null && Vector2.Distance(at, stemsAt) > stemReload)
            {
                stemsAt = at;
                reloading = Task.Run(() => Forest.Load(Generator, at.x, at.y, stemReach));
            }
            if (reloading != null && reloading.IsCompleted)
            {
                if (reloading.Status == TaskStatus.RanToCompletion) UploadTrees(reloading.Result);
                else Debug.LogException(reloading.Exception);
                reloading = null;
            }
            Draw(cam);
        }

        /// <summary>Cull every cell in view on the GPU and queue the indirect draws for <paramref name="cam"/></summary>
        public void Draw(Camera cam)
        {
            args.SetData(argsInit);
            var pos = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            for (int p = 0; p < 6; p++) planeVecs[p] = new Vector4(planes[p].normal.x, planes[p].normal.y, planes[p].normal.z, planes[p].distance);

            int k = cull.FindKernel("Cull");
            cull.SetBuffer(k, Id("_Trees"), trees);
            cull.SetBuffer(k, Id("_Buckets"), buckets);
            cull.SetBuffer(k, Id("_Visible"), visible);
            cull.SetBuffer(k, Id("_Args"), args);
            cull.SetVector(Id("_CamPos"), pos);
            cull.SetVectorArray(Id("_Planes"), planeVecs);
            cull.SetFloat(Id("_NearDist"), nearDist);
            cull.SetInt(Id("_ImpostorDraw"), TreeKit.Count);
            cull.SetInt(Id("_Draws"), Draws);
            const float pad = 60; // crowns reach past their cell, and far ones widen
            foreach (var c in Forest.Cells)
            {
                float dx = Mathf.Max(0, Mathf.Max(c.MinX - pos.x, pos.x - c.MinX - c.Size)), dz = Mathf.Max(0, Mathf.Max(c.MinY - pos.z, pos.z - c.MinY - c.Size));
                if (dx * dx + dz * dz > farEnd * farEnd) continue;
                var b = new Bounds(new Vector3(c.MinX + c.Size / 2, (c.ZMin + c.ZMax) / 2, c.MinY + c.Size / 2),
                    new Vector3(c.Size + 2 * pad, c.ZMax - c.ZMin + 2 * pad, c.Size + 2 * pad));
                if (!GeometryUtility.TestPlanesAABB(planes, b)) continue;
                cull.SetInt(Id("_Offset"), c.Offset);
                cull.SetInt(Id("_Count"), c.Count);
                cull.Dispatch(k, (c.Count + 255) / 256, 1, 1);
            }
            int clamp = cull.FindKernel("Clamp");
            cull.SetBuffer(clamp, Id("_Buckets"), buckets);
            cull.SetBuffer(clamp, Id("_Args"), args);
            cull.Dispatch(clamp, 1, 1, 1);

            var bounds = new Bounds(pos, Vector3.one * farEnd * 2.5f);
            for (int d = 0; d < Draws; d++)
            {
                var rp = new RenderParams(d < TreeKit.Count ? treeMat : impostorMat)
                {
                    worldBounds = bounds, matProps = props[d], camera = cam,
                    shadowCastingMode = castShadows && d < TreeKit.Count ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = false,
                };
                Graphics.RenderMeshIndirect(rp, meshes[d], args, 1, d);
            }
        }

        /// <summary>the instances each draw holds after the last Draw (a GPU readback; stats only)</summary>
        public uint[] DrawnCounts()
        {
            var a = new uint[Draws * 5];
            args.GetData(a);
            var n = new uint[Draws];
            for (int d = 0; d < Draws; d++) n[d] = a[d * 5 + 1];
            return n;
        }

        /// <summary>bytes of the tree, visible-index and argument buffers</summary>
        public long BufferBytes => (long)trees.count * trees.stride + (long)visible.count * visible.stride + args.count * args.stride + buckets.count * buckets.stride;

        public RenderTexture Atlas => atlas;

        void Release()
        {
            reloading = null; // a stem reload still running is from the old buffers: ignore it when it finishes
            foreach (var b in new[] { trees, visible, buckets, args }) b?.Release();
            trees = visible = buckets = args = null;
            if (atlas != null) { atlas.Release(); DestroyImmediate(atlas); atlas = null; }
            if (groundRoot != null)
            {
                foreach (var mf in groundRoot.GetComponentsInChildren<MeshFilter>()) DestroyImmediate(mf.sharedMesh);
                DestroyImmediate(groundRoot);
                groundRoot = null;
            }
            foreach (var m in new[] { treeMat, impostorMat, groundMat }) if (m != null) DestroyImmediate(m);
            if (meshes != null) foreach (var m in meshes) if (m != null) DestroyImmediate(m);
            meshes = null;
        }
    }
}

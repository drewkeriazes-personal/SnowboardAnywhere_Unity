using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// Hides the trees that the last frame's depth already covered. After each camera's frame a pass reduces its depth
    /// buffer to a pyramid of farthest eye depths (TreeCull's HizReduce and HizDown); the next frame's cull drops a tree
    /// whose box, seen from where that depth was drawn, lay wholly behind it. A tree that comes out from behind a ridge
    /// or another tree is therefore drawn one frame late, so a camera that jumped keeps every tree for a frame.
    /// </summary>
    public sealed class TreeOcclusion
    {
        public const int Width = 1024, Height = 512, Mips = 11;
        /// <summary>a camera that moved further than this since its depth was drawn (m) tests nothing: a cut, not a ride</summary>
        const float MaxMove = 5;

        static readonly int DepthId = Shader.PropertyToID("_HizDepth"), DepthMsId = Shader.PropertyToID("_HizDepthMS"),
            SrcId = Shader.PropertyToID("_HizSrc"), DstId = Shader.PropertyToID("_HizDst"), FromId = Shader.PropertyToID("_HizFrom"),
            HizId = Shader.PropertyToID("_Hiz"), VpId = Shader.PropertyToID("_HizVP"), OnId = Shader.PropertyToID("_HizOn");

        readonly ComputeShader cull;
        readonly int reduce, reduceMs, down;
        readonly Dictionary<Camera, View> views = new Dictionary<Camera, View>();
        readonly List<Camera> gone = new List<Camera>();

        sealed class View
        {
            public RenderTexture Hiz;
            public Pass Pass;
            /// <summary>the camera the pyramid's depth was drawn from; Built: the pass ran for that frame</summary>
            public Matrix4x4 ViewProj;
            public Vector3 Position;
            public int Frame;
            public bool Built;
        }

        public TreeOcclusion(ComputeShader cull)
        {
            this.cull = cull;
            reduce = cull.FindKernel("HizReduce");
            reduceMs = cull.FindKernel("HizReduceMS");
            down = cull.FindKernel("HizDown");
        }

        /// <summary>
        /// Before <paramref name="cam"/>'s cull: binds its pyramid from the frame before, when there is one this camera
        /// can trust (else the cull tests no occlusion), and queues the pass that builds this frame's.
        /// </summary>
        public void Begin(Camera cam, int kernel, bool enabled)
        {
            if (!views.TryGetValue(cam, out var v)) views[cam] = v = NewView();
            var pos = cam.transform.position;
            bool on = enabled && v.Built && !cam.orthographic && Time.frameCount - v.Frame <= 1
                && (pos - v.Position).sqrMagnitude <= MaxMove * MaxMove;
            cull.SetTexture(kernel, HizId, v.Hiz);
            cull.SetMatrix(VpId, v.ViewProj);
            cull.SetFloat(OnId, on ? 1 : 0);
            v.Built = false;
            if (!enabled || cam.orthographic) return;
            // clip.w is the eye depth and x, y / w run -1..1 left to right and bottom to top on every platform
            v.ViewProj = cam.projectionMatrix * cam.worldToCameraMatrix;
            v.Position = pos;
            v.Frame = Time.frameCount;
            // eye depth = near * far / (near + d * (far - near)) for a reversed depth buffer; a standard one uses the same
            // formula with near and far swapped
            bool reversed = SystemInfo.usesReversedZBuffer;
            v.Pass.Near = reversed ? cam.nearClipPlane : cam.farClipPlane;
            v.Pass.Far = reversed ? cam.farClipPlane : cam.nearClipPlane;
            cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(v.Pass);
        }

        View NewView()
        {
            foreach (var kv in views) if (kv.Key == null) gone.Add(kv.Key);
            foreach (var c in gone) { Free(views[c]); views.Remove(c); }
            gone.Clear();
            var v = new View
            {
                Hiz = new RenderTexture(Width, Height, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear)
                {
                    name = "tree occlusion depth", enableRandomWrite = true, useMipMap = true, autoGenerateMips = false,
                    filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
                },
            };
            v.Hiz.Create();
            v.Pass = new Pass(this, v);
            return v;
        }

        static void Free(View v) { v.Hiz.Release(); Object.DestroyImmediate(v.Hiz); }

        public void Dispose()
        {
            foreach (var v in views.Values) Free(v);
            views.Clear();
        }

        /// <summary>after the frame's opaques and transparents: the camera's depth into its view's pyramid</summary>
        sealed class Pass : ScriptableRenderPass
        {
            public float Near, Far;
            readonly TreeOcclusion owner;
            readonly View view;

            class PassData
            {
                public TextureHandle Depth;
                public Vector4 From;
                public ComputeShader Cull;
                public int Reduce, Down, DepthId;
                public RenderTexture Hiz;
            }

            public Pass(TreeOcclusion owner, View view)
            {
                this.owner = owner;
                this.view = view;
                renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>();
                if (res.isActiveTargetBackBuffer || !res.activeDepthTexture.IsValid()) return;
                var depth = res.activeDepthTexture;
                // a multisampled depth is read sample by sample where URP binds its samples (D3D, macOS); elsewhere (Vulkan,
                // iOS Metal resolve in hardware) through URP's resolved copy, which is the SSAO prepass's depth and so misses
                // the trees TreeRenderer keeps out of it: fewer trees hidden there, the same picture
                var attached = graph.GetTextureDesc(depth);
                bool multi = attached.msaaSamples != MSAASamples.None, samples = multi && attached.bindTextureMS;
                if (multi && !samples) depth = res.cameraDepthTexture;
                if (!depth.IsValid()) return;
                var desc = graph.GetTextureDesc(depth);
                using var b = graph.AddUnsafePass<PassData>("Tree occlusion depth", out var data);
                data.Depth = depth;
                // near and far for the eye depth, then the depth's size
                data.From = new Vector4(Near, Far, desc.width, desc.height);
                data.Cull = owner.cull;
                data.Reduce = samples ? owner.reduceMs : owner.reduce;
                data.DepthId = samples ? DepthMsId : DepthId;
                data.Down = owner.down;
                data.Hiz = view.Hiz;
                b.UseTexture(depth);
                b.AllowPassCulling(false);
                b.SetRenderFunc((PassData d, UnsafeGraphContext ctx) => Build(ctx.cmd, d));
                view.Built = true;
            }

            static void Build(UnsafeCommandBuffer cmd, PassData d)
            {
                cmd.SetComputeVectorParam(d.Cull, FromId, d.From);
                cmd.SetComputeTextureParam(d.Cull, d.Reduce, d.DepthId, d.Depth, 0, RenderTextureSubElement.Depth);
                cmd.SetComputeTextureParam(d.Cull, d.Reduce, DstId, d.Hiz, 0);
                cmd.DispatchCompute(d.Cull, d.Reduce, Width / 8, Height / 8, 1);
                for (int m = 1; m < Mips; m++)
                {
                    cmd.SetComputeTextureParam(d.Cull, d.Down, SrcId, d.Hiz, m - 1);
                    cmd.SetComputeTextureParam(d.Cull, d.Down, DstId, d.Hiz, m);
                    cmd.DispatchCompute(d.Cull, d.Down, Mathf.Max(1, (Width >> m) + 7 >> 3), Mathf.Max(1, (Height >> m) + 7 >> 3), 1);
                }
            }
        }
    }
}

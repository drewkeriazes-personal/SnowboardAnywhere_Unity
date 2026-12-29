using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// Makes a UI panel blend in sRGB, as a browser composites its page. The project renders in linear space, where UI
    /// Toolkit blends a translucent fill in linear light: TS's <c>--panel-strong</c>, rgba(10, 16, 30, 0.86), over sRGB 200
    /// snow comes out at sRGB 81 instead of the browser's 37, and over the yellow RIDE button lets it show through at about
    /// 20 % instead of 14 %. The panel draws into a UNorm texture the size of <see cref="Camera"/> with
    /// <see cref="PanelSettings.forceGammaRendering"/>, so its layers blend in sRGB there, and <see cref="SrgbPanelPass"/>
    /// lays that texture over the camera's colour in sRGB. Input needs no mapping: UI Toolkit flips the pointer by the
    /// screen height and sizes a texture panel by its texture, which is the camera's (full screen) size.
    /// A picture of the view (the camera rendered into another texture between frames) has no UI in it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SrgbPanel : MonoBehaviour
    {
        /// <summary>the camera the UI is composited onto: the one that shows the game</summary>
        public Camera Camera
        {
            get => _camera;
            set
            {
                _camera = value;
                SeeScreen();
            }
        }
        /// <summary>the panel's texture: sRGB values, premultiplied alpha</summary>
        public RenderTexture Target { get; private set; }

        PanelSettings _panel;
        SrgbPanelPass _pass;
        Camera _camera;
        /// <summary>what the camera draws the screen into: null in the game, a texture in a test</summary>
        RenderTexture _screen;

        public static SrgbPanel Attach(GameObject host, PanelSettings panel, Camera camera)
        {
            var c = host.AddComponent<SrgbPanel>();
            c._panel = panel;
            c.Camera = camera;
            panel.forceGammaRendering = true;
            panel.clearColor = true;
            panel.colorClearValue = Color.clear;
            panel.clearDepthStencil = true; // rounded corners and overflow: hidden mask with the stencil
            c._pass = new SrgbPanelPass();
            c.Fit(camera.pixelWidth, camera.pixelHeight);
            RenderPipelineManager.beginCameraRendering += c.Enqueue;
            return c;
        }

        // before UI Toolkit lays out and repaints, so a resized window never shows a blank frame
        void Update()
        {
            using var mark = FrameMarks.Of("UI panel");
            SeeScreen();
            if (_camera != null) Fit(_camera.pixelWidth, _camera.pixelHeight);
        }

        void SeeScreen() => _screen = _camera != null ? _camera.targetTexture : null;

        /// <summary>Sizes the panel's texture (and so its layout) to w x h; a zero size, a minimised window, keeps the old one.</summary>
        public void Fit(int w, int h)
        {
            if (w <= 0 || h <= 0 || (Target != null && Target.width == w && Target.height == h)) return;
            var old = Target;
            Target = new RenderTexture(new RenderTextureDescriptor(w, h, GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormat.D24_UNorm_S8_UInt))
            {
                name = "SA UI", filterMode = FilterMode.Point,
            };
            Target.Create();
            _panel.targetTexture = Target;
            Free(old);
        }

        void Enqueue(ScriptableRenderContext ctx, Camera c)
        {
            if (c != _camera || Target == null) return;
            if (c.targetTexture != _screen) return; // a render request puts its own target on the camera while it draws
            _pass.Ui = Target;
            c.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(_pass);
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            if (_panel != null) _panel.targetTexture = null;
            Free(Target);
            Target = null;
            if (_pass != null) CoreUtils.Destroy(_pass.Material);
        }

        static void Free(RenderTexture rt)
        {
            if (rt == null) return;
            rt.Release();
            Destroy(rt);
        }
    }

    /// <summary>
    /// <see cref="SrgbPanel"/>'s composite (Resources/SnowboardAnywhere/SrgbPanel.shader), after the camera's own passes
    /// and before URP's final blit. It writes a new camera colour at the UI's size, so Settings > Graphics > Resolution (URP
    /// render scale) never softens the UI, as a browser keeps its page sharp at any canvas pixel ratio; the scene is
    /// sampled bilinearly, as URP's final blit upscaled it (the ride camera has no post-processing, so no other filter ran).
    /// </summary>
    public sealed class SrgbPanelPass : ScriptableRenderPass
    {
        static readonly ProfilingSampler Sampler = new ProfilingSampler("SA UI composite");
        static readonly int UiId = Shader.PropertyToID("_SA_Ui");
        public readonly Material Material = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>("SnowboardAnywhere/SrgbPanel"));
        public RenderTexture Ui;
        bool _warned;

        class PassData
        {
            public TextureHandle Scene;
            public Material Material;
        }

        public SrgbPanelPass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var res = frame.Get<UniversalResourceData>();
            if (res.isActiveTargetBackBuffer)
            {
                // requiresIntermediateTexture should prevent it; the back buffer can't be sampled
                if (!_warned) Debug.LogError("SrgbPanelPass: URP gave the back buffer, so the UI is not drawn this frame.");
                _warned = true;
                return;
            }
            var src = res.activeColorTexture;
            var desc = graph.GetTextureDesc(src);
            desc.sizeMode = TextureSizeMode.Explicit;
            desc.width = Ui.width;
            desc.height = Ui.height;
            desc.msaaSamples = MSAASamples.None;
            desc.filterMode = FilterMode.Bilinear;
            desc.clearBuffer = false;
            desc.name = "_SA_UiComposite";
            var dst = graph.CreateTexture(desc);
            Material.SetTexture(UiId, Ui);
            using (var b = graph.AddRasterRenderPass<PassData>(Sampler.name, out var data, Sampler))
            {
                data.Scene = src;
                data.Material = Material;
                b.UseTexture(src);
                b.SetRenderAttachment(dst, 0);
                b.SetRenderFunc((PassData d, RasterGraphContext ctx) =>
                    Blitter.BlitTexture(ctx.cmd, d.Scene, new Vector4(1, 1, 0, 0), d.Material, 0));
            }
            res.cameraColor = dst;
        }
    }
}

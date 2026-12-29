using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Lens
{
    /// <summary>
    /// U-58: the goggle lens on a camera (TS FEAT-130, world/Lens.ts and RideFrame's lens lines). Put it on the camera that
    /// can look through the goggles; it enqueues <see cref="LensPass"/> for that camera only, and only while
    /// <see cref="ThroughGoggles"/> is set and the lens worn is not off or clear. ThroughGoggles is set by the ride camera in
    /// first person (fp mode only, not helmet: the helmet cam is a GoPro, untinted, as in TS); that wiring lands with #91.
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(Camera))]
    public sealed class GoggleLens : MonoBehaviour
    {
        /// <summary>the setting: a lens id or "auto" (<see cref="Lenses.Settings"/>; TS Settings.goggleLens, default rose)</summary>
        public string Setting = "rose";
        /// <summary>0..1, blends the tint and contrast toward no lens (TS Settings.lensStrength)</summary>
        [Range(0, 1)] public float Strength = 1;
        /// <summary>the cloud cover Auto reads (TS sky.weather; TS's default is scattered)</summary>
        public string Weather = "scattered";
        /// <summary>the view is through the goggles: first person (fp) only, false for third person and the helmet cam (the ride camera sets it once #91 lands)</summary>
        public bool ThroughGoggles = true;
        /// <summary>the sun's glare in the lens while the sun is in view (<see cref="LensGlare"/>)</summary>
        public bool Glare = true;

        /// <summary>the lens the setting resolves to this frame (for the rider's goggles and the frame tint)</summary>
        public string Worn { get; private set; }

        Camera cam;
        LensPass pass;

        /// <summary>the sine of the sun's elevation, set by the ride from the sky (at night the main light is the moon); NaN
        /// reads it from the main light, as the lens tools do</summary>
        public float SunHeight = float.NaN;

        /// <summary>the sine of the sun's elevation: <see cref="SunHeight"/>, else the main light's (SkyRig sets
        /// RenderSettings.sun), 1 without one</summary>
        float SunY => !float.IsNaN(SunHeight) ? SunHeight : RenderSettings.sun != null ? -RenderSettings.sun.transform.forward.y : 1;

        void OnEnable()
        {
            cam = GetComponent<Camera>();
            pass ??= new LensPass();
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Enqueue;

        void OnDestroy()
        {
            if (pass != null) CoreUtils.Destroy(pass.Material);
        }

        void Enqueue(ScriptableRenderContext ctx, Camera c)
        {
            if (c != cam) return;
            Worn = Lenses.Resolve(Setting, Weather, SunY);
            if (!ThroughGoggles || !Lenses.Active(Worn, Strength)) return;
            pass.Set(Worn, Strength);
            pass.Glare = Glare;
            c.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }
    }
}

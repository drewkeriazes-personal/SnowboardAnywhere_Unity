using System;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// U-50: the snow effects on the scene: the board's <see cref="Spray"/> (wisps, clouds, the landing burst and the puff
    /// emitter other modules share), the Outrun <see cref="Puffs"/>, the <see cref="FallingSnow"/> the weather asks for, and their light. Each frame the
    /// rider's owner calls <see cref="Ride"/> with what the sim says (<see cref="BoardSnow"/>); <see cref="Follow"/> does
    /// that for a <see cref="RideDriver"/>. In play mode Update advances the falling snow; a still calls
    /// <see cref="Advance"/> itself. <see cref="SnowVfxPass"/> draws both, per camera.
    /// </summary>
    [ExecuteAlways]
    public sealed class SnowVfx : MonoBehaviour
    {
        /// <summary>the sky the light and the weather come from (U-56, U-57); without one the particles are lit flat white</summary>
        public SkyRig Sky;
        /// <summary>terrain height in pack metres (NaN where nothing is loaded), for the ridge shade on the spray</summary>
        public Func<double, double, double> Ground;
        /// <summary>falling snow flakes at full (TS Quality: FallingSnow.High, Medium, Low)</summary>
        public int Flakes = FallingSnow.High;

        public Spray Spray { get; private set; }
        /// <summary>the Outrun bursts (TS Puffs): the monsters' snow, the eat's confetti, the yeti's exit cloud</summary>
        public Puffs Puffs { get; private set; }
        public FallingSnow Snow { get; private set; }
        public Material Material { get; private set; }
        /// <summary>the particles' light (rgb linear, TS units) and the exposure (w), as the pass reads them</summary>
        public Vector4 SprayColor { get; private set; } = new Vector4(1, 1, 1, 1);
        public Vector4 SnowColor { get; private set; } = new Vector4(0.95f, 0.96f, 1, 1);
        readonly ParticleLight light = new ParticleLight();

        SnowVfxPass pass;
        RideDriver followed;

        /// <summary>build the effects; <paramref name="seed"/> non-zero makes them repeat (stills)</summary>
        public static SnowVfx Create(SkyRig sky, Func<double, double, double> ground, int seed = 0)
        {
            var go = new GameObject("Snow VFX");
            go.SetActive(false); // OnEnable after the seed is in
            var v = go.AddComponent<SnowVfx>();
            v.Sky = sky; v.Ground = ground;
            v.Init(seed);
            go.SetActive(true);
            return v;
        }

        void Init(int seed)
        {
            if (Spray != null) return;
            Spray = new Spray(seed);
            Puffs = new Puffs(seed);
            Snow = new FallingSnow(seed);
            Material = new Material(Resources.Load<Shader>("SnowParticles")) { hideFlags = HideFlags.DontSave };
            pass = new SnowVfxPass(this);
        }

        /// <summary>spray from this driver's rider after every frame it runs</summary>
        public void Follow(RideDriver driver)
        {
            if (followed != null) followed.Posed -= OnPosed;
            followed = driver;
            if (driver != null) driver.Posed += OnPosed;
        }

        void OnPosed(RidePose pose) => Ride(followed.Session.Rider, pose.Position, Time.deltaTime);

        /// <summary>one frame of the board's spray from rider `r` (the sim pose) drawn at `drawn` (its render pose, Unity): in the air the spray starts from the snow under it</summary>
        public void Ride(Sim.Rider r, Vector3 drawn, float dt, bool seated = false)
        {
            var surface = drawn;
            if (!r.OnGround && Ground != null)
            {
                double g = Ground(r.X, r.Y);
                if (!double.IsNaN(g)) surface.y = WorldFrame.ToUnity(r.X, r.Y, g).y;
            }
            Ride(BoardSnow.FromRider(r, surface, seated), dt);
        }

        /// <summary>one frame of the board's spray, and its light at the rider</summary>
        public void Ride(in BoardSnow b, float dt)
        {
            Spray.Wind = Snow.Wind * 0.3f; // TS RideFrame: the clouds drift on a third of the snowfall's wind
            Spray.Update(b, dt);
            if (Sky == null) return;
            var (x, y, z) = WorldFrame.ToPack(b.Surface);
            var c = light.Update(dt, Sky.Light, Ground ?? ((_, __) => double.NaN), x, y, z);
            SprayColor = new Vector4((float)c[0], (float)c[1], (float)c[2], (float)Sky.Light.Exposure);
        }

        /// <summary>the falling snow's clock, count and light (the weather's share of <see cref="Flakes"/>)</summary>
        public void Advance(float dt)
        {
            if (Sky == null) return;
            Snow.Set(Weather.FallingSnow(Sky.Drawn), Flakes);
            Snow.Update(dt);
            float k = 0.45f + 0.6f * (float)Sky.Light.HemiIntensity / 1.4f; // TS RideFrame snow.update brightness
            SnowColor = new Vector4(0.95f * k, 0.96f * k, k, (float)Sky.Light.Exposure);
        }

        /// <summary>
        /// the puffs hold still under the pause menu: TS moves them in RideFrame.syncView, which the map runs and
        /// PausedState does not
        /// </summary>
        public bool PuffsHeld;

        void Update()
        {
            using var mark = FrameMarks.Of("snow effects");
            if (!Application.isPlaying) return;
            Advance(Time.deltaTime);
            if (!PuffsHeld) Puffs.Ring.Advance(Time.deltaTime);
        }

        void OnEnable()
        {
            Init(0);
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        void OnDisable() => RenderPipelineManager.beginCameraRendering -= Enqueue;

        void Enqueue(ScriptableRenderContext ctx, Camera cam)
        {
            using var mark = FrameMarks.Of("snow effects: draw");
            if (cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if ((cam.cullingMask & (1 << gameObject.layer)) == 0) return; // a camera indoors
            Puffs.Upload(); // the bursts emitted anywhere this frame draw this frame
            cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        void OnDestroy()
        {
            Follow(null);
            Spray?.Dispose();
            Puffs?.Dispose();
            Snow?.Dispose();
            if (Material != null) DestroyImmediate(Material);
        }
    }
}

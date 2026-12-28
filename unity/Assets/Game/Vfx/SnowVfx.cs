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
        /// <summary>the same light's halves for the spray, which shades itself: the sun square on, and the sky</summary>
        public Vector4 SpraySun { get; private set; } = new Vector4(0.7f, 0.7f, 0.7f, 0);
        public Vector4 SpraySky { get; private set; } = new Vector4(0.3f, 0.3f, 0.3f, 0);
        /// <summary>the sun out of any ridge's shade</summary>
        public Vector4 OpenSun { get; private set; }
        /// <summary>toward the sun, or the moon at night</summary>
        public Vector3 SunDir { get; private set; } = Vector3.up;
        /// <summary>the way the rider goes (level, unit; zero at rest)</summary>
        public Vector3 Travel { get; private set; }
        /// <summary>a point on the line ahead of the rider that the spray stays thin in front of; w 0 when there is none</summary>
        public Vector4 LineAhead { get; private set; }
        /// <summary>the rider's chest, which the spray stays thin in front of too</summary>
        public Vector3 Chest { get; private set; }
        /// <summary>Settings > Reduce motion: nothing in the air smears with speed</summary>
        public bool ReduceMotion;
        public readonly CameraMotion Motion = new CameraMotion();
        /// <summary>the line ahead starts to matter at this speed (m/s), and reaches this many seconds and metres on</summary>
        const float LineFrom = 3, LineSeconds = 0.8f, LineLeast = 6;
        /// <summary>snow blown off the ridges round the camera, and the trees over a place (pack x, y; 0 open to 1 closed)</summary>
        public Ridges Ridges { get; private set; }
        public Func<double, double, double> Stand;
        /// <summary>how much of the ground at pack x, y is rock (0..1): no gust drags snow along it</summary>
        public Func<double, double, double> Rock;
        /// <summary>how loose and dry the snow on the ground is (0..1)</summary>
        public double Dry = 1;
        /// <summary>how far the wind on the open ridges has blown</summary>
        public WindRun Blown { get; } = new WindRun();
        /// <summary>the share of the sun the snow at pack x, y is drawn with past the mountains; null while no shade is drawn</summary>
        public Func<double, double, double?> MountainSun;
        /// <summary>seconds, for what runs whether or not he rides or snow falls</summary>
        public float Clock { get; private set; }
        readonly ParticleLight light = new ParticleLight(), flakeLight = new ParticleLight();
        /// <summary>the sun on the falling flakes round the camera (rgb), and 1 in w while the weather lights them</summary>
        public Vector4 FlakeSun { get; private set; }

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

        /// <summary>the rock the rider grips and the terrain draws; a sampler of its own, as the rider's keeps the cell he is on</summary>
        public static Func<double, double, double> RockOf(Sim.DemGround ground)
        {
            var exposure = new Sim.ExposureSampler(ground);
            var weights = new double[2];
            return (x, y) => exposure.at(x, y, weights)[0];
        }

        void Init(int seed)
        {
            if (Spray != null) return;
            Spray = new Spray(seed);
            Puffs = new Puffs(seed);
            Snow = new FallingSnow(seed);
            Ridges = new Ridges((x, y) => Ground?.Invoke(x, y) ?? double.NaN, (x, y) => Stand?.Invoke(x, y) ?? 0,
                (x, y) => Rock?.Invoke(x, y) ?? 0);
            Material = new Material(Resources.Load<Shader>("SnowParticles")) { hideFlags = HideFlags.DontSave };
            Material.SetTexture("_SA_PuffsA", Resources.Load<Texture2D>("SnowPuffsA"));
            Material.SetTexture("_SA_PuffsB", Resources.Load<Texture2D>("SnowPuffsB"));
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
            LookAhead(b);
            if (Sky == null) return;
            var (x, y, z) = WorldFrame.ToPack(b.Surface);
            var c = light.Update(dt, Sky.Light, Ground ?? ((_, __) => double.NaN), x, y, z,
                MountainSun?.Invoke(x, y), Sky.CloudSun(x, y, z));
            SprayColor = new Vector4((float)c[0], (float)c[1], (float)c[2], (float)Sky.Light.Exposure);
            SpraySun = Rgb(Sky.Light.SunColor, Sky.Light.SunIntensity * light.Sunlit);
        }

        void LookAhead(in BoardSnow b)
        {
            var v = new Vector3(b.Velocity.X, 0, b.Velocity.Z);
            float speed = v.magnitude;
            Travel = speed > 0.5f ? v / speed : Vector3.zero;
            // down the slope with him, not level off it
            var along = b.Velocity.ToVector3() * Mathf.Max(LineSeconds, LineLeast / Mathf.Max(speed, LineFrom));
            Chest = b.Surface.ToVector3() + Vector3.up * 0.9f;
            var ahead = b.Surface.ToVector3() + Vector3.up * 0.5f + along;
            LineAhead = new Vector4(ahead.x, ahead.y, ahead.z, b.Emitting && speed > LineFrom ? 1 : 0);
        }

        /// <summary>the falling snow's clock, count and light (the weather's share of <see cref="Flakes"/>)</summary>
        public void Advance(float dt)
        {
            if (Sky == null) return;
            Snow.Set(Sky.Drawn, Flakes);
            Snow.Update(dt);
            Clock = Mathf.Repeat(Clock + dt, 3600); // a float's step stays under a millisecond
            var blows = Snow.Wind.normalized * (float)RidgeWind();
            Blown.Step(dt, blows.x, blows.y);
            var L = Sky.Light;
            OpenSun = Rgb(L.SunColor, L.SunIntensity);
            SpraySky = Rgb(L.HemiColor, L.HemiIntensity);
            SunDir = WorldFrame.Dir(L.LightDirPack);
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
            LookAtRidges(cam);
            LightFlakes(cam.transform.position);
            Puffs.Upload(); // the bursts emitted anywhere this frame draw this frame
            cam.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
        }

        /// <summary>the flakes fall in a ridge's shade, or a cloud's, with the camera; w 0 leaves them their one grey</summary>
        public void LightFlakes(Vector3 eye)
        {
            FlakeSun = Vector4.zero;
            if (Sky == null || Snow.Count == 0 || !Snow.Look.Sunlit) return;
            var (x, y, z) = WorldFrame.ToPack(eye);
            flakeLight.Update(Application.isPlaying ? Time.deltaTime : 0, Sky.Light, Ground ?? ((_, __) => double.NaN), x, y, z,
                cloudSun: Sky.CloudSun(x, y, z));
            FlakeSun = Rgb(Sky.Light.SunColor, Sky.Light.SunIntensity * flakeLight.Sunlit) + new Vector4(0, 0, 0, 1);
        }

        /// <summary>the ridges' snow for this camera; <paramref name="all"/>: every crest in reach now, for a still</summary>
        public void LookAtRidges(Camera cam, bool all = false)
        {
            if (Sky == null) return;
            Ridges.Look(cam.transform.position, Snow.Wind, RidgeWind(), RidgeWind(Ridges.Ahead), Dry, Sky.Light, all);
        }

        /// <summary>m/s on an open ridge now, or that many seconds on; with no clock the day's mean, with none of its gusts</summary>
        double RidgeWind(double ahead = 0) =>
            Snow.Clock?.RidgeSpeed(Sky.Drawn, ahead) ?? WindClock.RidgeShare * WindClock.MeanSpeed(Sky.Drawn);

        /// <summary>a light over pi, as URP's lights are</summary>
        static Vector4 Rgb(double[] color, double intensity) => new Vector4((float)(color[0] * intensity / Math.PI),
            (float)(color[1] * intensity / Math.PI), (float)(color[2] * intensity / Math.PI), 0);

        void OnDestroy()
        {
            Follow(null);
            Spray?.Dispose();
            Puffs?.Dispose();
            Snow?.Dispose();
            Ridges?.Dispose();
            if (Material != null) DestroyImmediate(Material);
        }
    }
}

using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// U-56: the sky, sun and ambient in URP (TS world/Sky.ts Environment and SunClock). <see cref="Clock"/> picks the sun
    /// from the resort and the time (TS ?time= and the Time of day setting), <see cref="Light"/> (the plain C# port) turns
    /// it into light and atmosphere numbers, and this puts them on the scene: the main directional light (one 4096 shadow
    /// map, PC_RPAsset), the ambient probe (TS's hemisphere fill), and <see cref="AtmospherePass"/>, the full-screen pass
    /// that draws the scattering sky, the aerial perspective and TS's tone mapping. Three.js light units are pi times URP's
    /// (three's Lambert divides by pi), so intensities are divided by pi here.
    /// The sun follows the clock every frame it has moved (<see cref="Follow"/>): the light at once, the sky-view table
    /// from a worker. Below -6 deg of sun the main light is the moon (SkyLight.Night.cs) and the sky gets its stars.
    /// U-57: <see cref="SetWeather"/> picks a preset (TS Session applySettings): the light's weather flags, the sky's deck,
    /// cirrus or storm grey, the cumulus march (<see cref="CloudTime"/> moves it with the wind) and the storm's far plane.
    /// The shade those cumulus throw is in SkyRig.Shade.cs.
    /// </summary>
    [ExecuteAlways]
    public sealed partial class SkyRig : MonoBehaviour
    {
        public SkyClock Clock { get; private set; }
        public SkyLight Light { get; private set; }
        public UnityEngine.Light Sun { get; private set; }
        /// <summary>the weather set, and the valley fog toggle (TS Settings clouds and valleyFog)</summary>
        public Cover Cover { get; private set; } = Cover.Scattered;
        public bool ValleyFog { get; private set; }
        /// <summary>the map's mountain view is on: a storm or flurries is drawn as overcast (<see cref="Weather.Drawn"/>)</summary>
        public bool Overview
        {
            get => overview;
            set { if (overview == value) return; overview = value; SetWeather(Cover, ValleyFog); }
        }
        /// <summary>the weather drawn: the light, the far plane, the cumulus and the falling snow read it</summary>
        public Cover Drawn => Weather.Drawn(Cover, overview);
        /// <summary>seconds of wind: where the cumulus are (TS Clouds.time; advances in play mode, 0 for a still)</summary>
        public double CloudTime;
        double CloudWind => CloudTime + Weather.CloudsFrom(Drawn);
        /// <summary>the faint glow round bright snow (<see cref="SnowGlarePass"/>), off on Low</summary>
        public bool Glare = true;
        /// <summary>cumulus march steps (TS Quality: high 64, medium 44, low 28)</summary>
        public int CloudSteps = 44;

        /// <summary>the sun direction in Unity world (toward the sun)</summary>
        public Vector3 SunDir => WorldFrame.Dir(Light.SunDirPack);

        /// <summary>whether the atmosphere pass read every depth sample on its last frame (see AtmospherePass)</summary>
        public bool ReadsDepthSamples => pass.ReadsDepthSamples;

        /// <summary>the sun's true elevation (deg), below TS's -5 floor at night: the goggles' Auto lens reads it</summary>
        public double TrueSunElevation { get; private set; }

        /// <summary>the sun is re-set when it has moved this far (deg): well under a shadow-map texel for a long shadow</summary>
        public const double FollowStep = 0.005;

        bool overview;
        /// <summary>the worker fault last logged, so each light's first failed build is logged once</summary>
        Exception loggedFault;
        /// <summary>the camera on a ride (null for a still), and the light's way the last time it was turned</summary>
        Vector3? eye;
        Vector3 lightAhead;
        Texture2D skyView;
        int skyViewVersion = -1;
        AtmospherePass pass;
        SnowGlarePass glare;
        Material clouds;
        static Texture3D cloudBase, cloudDetail;
        static readonly int DeckId = Shader.PropertyToID("_SA_Deck"), WeatherId = Shader.PropertyToID("_SA_Weather"),
            CloudBaseId = Shader.PropertyToID("_SA_CloudBase"), CloudDetailId = Shader.PropertyToID("_SA_CloudDetail"),
            CloudParamsId = Shader.PropertyToID("_SA_CloudParams"), CloudSunDirId = Shader.PropertyToID("_SA_CloudSunDir"),
            CloudSunId = Shader.PropertyToID("_SA_CloudSun"), CloudSkyId = Shader.PropertyToID("_SA_CloudSky"),
            CloudGroundId = Shader.PropertyToID("_SA_CloudGround"), CloudHazeId = Shader.PropertyToID("_SA_CloudHaze");
        static readonly int AtmoId = Shader.PropertyToID("_SA_Atmo"), SkyViewId = Shader.PropertyToID("_SA_SkyView"),
            MirrorSunId = Shader.PropertyToID("_SA_MirrorSun"), FlatLightId = Shader.PropertyToID("_TerrainFlat"),
            SunDiscId = Shader.PropertyToID("_SA_SunDisc"), NightId = Shader.PropertyToID("_SA_Night"),
            NightZenithId = Shader.PropertyToID("_SA_NightZenith"), NightHorizonId = Shader.PropertyToID("_SA_NightHorizon"),
            MoonId = Shader.PropertyToID("_SA_Moon"), GlowId = Shader.PropertyToID("_SA_Glow"),
            GlowShapeId = Shader.PropertyToID("_SA_GlowShape");
        readonly Vector4[] atmo = new Vector4[10];

        /// <summary>
        /// Build the sky for a pack: the sun from -time (TS ?time=: <paramref name="timeNow"/> the live clock, else
        /// <paramref name="hour"/> such as 16.5, else the pack's own sun) in <paramref name="month"/> (1..12, TS Settings.month,
        /// default 2).
        /// </summary>
        public static SkyRig Create(PackMeta meta, bool timeNow = false, double? hour = null, int month = 2)
        {
            var rig = new GameObject("Sky").AddComponent<SkyRig>();
            rig.Clock = new SkyClock(meta.LonLat[0], meta.LonLat[1], meta.SunAzimuth, meta.SunElevation) { Month = month };
            rig.Clock.SetTime(timeNow, hour);
            rig.Light = new SkyLight(meta.ZMin, (meta.ZMin + meta.ZMax) / 2);
            Weather.Set(rig.Light, rig.Cover, false);
            rig.Sun = new GameObject("Sun", typeof(UnityEngine.Light)).GetComponent<UnityEngine.Light>();
            rig.Sun.transform.SetParent(rig.transform, false);
            rig.Sun.type = LightType.Directional;
            rig.Sun.shadows = LightShadows.Soft;
            RenderSettings.sun = rig.Sun;
            var shader = Resources.Load<Shader>("SkyAtmosphere");
            if (shader == null) throw new InvalidOperationException("SkyRig: Resources/SkyAtmosphere.shader not found");
            rig.pass = new AtmospherePass(new Material(shader));
            var glare = Resources.Load<Shader>("SnowGlare");
            if (glare == null) throw new InvalidOperationException("SkyRig: Resources/SnowGlare.shader not found");
            rig.glare = new SnowGlarePass(new Material(glare));
            rig.ApplyClock();
            return rig;
        }

        /// <summary>put the sun where the clock says now (TS SunClock.apply), the sky-view table built at once</summary>
        public void ApplyClock() => SetSun(Clock.TrueSunAt(DateTime.UtcNow), false);

        /// <summary>
        /// Once a frame: the sun put where the clock says when it has moved <see cref="FollowStep"/> (a running day, the
        /// live clock), with the sky-view table from the worker; a finished table is taken either way. The one writer of
        /// the sun while the game runs. <paramref name="eye"/> is the camera (null: where it was), where the shadows are held still
        /// (<see cref="SunShadowGrid"/>).
        /// </summary>
        public void Follow(Vector3? eye = null)
        {
            if (Clock == null || Light == null) return;
            this.eye = eye ?? this.eye;
            var (az, el) = Clock.TrueSunAt(DateTime.UtcNow);
            bool moved = Math.Abs(Math.IEEERemainder(az - Light.Azimuth, 360)) >= FollowStep
                || Math.Abs(el - TrueSunElevation) >= FollowStep;
            if (moved) SetSun((az, el), true);
            else if (Light.PumpSkyView()) Apply();
            if (Light.SkyViewFault != null && Light.SkyViewFault != loggedFault)
            {
                loggedFault = Light.SkyViewFault;
                Debug.LogException(loggedFault);
            }
        }

        void SetSun((double azimuth, double elevation) sun, bool defer)
        {
            var (az, el) = sun;
            TrueSunElevation = el;
            Light.DeferSkyView = defer;
            Light.Set(az, Clock.OnPackSun ? el : Math.Max(SkyClock.SunFloor, el), el);
            Apply();
        }

        /// <summary>TS Session applySettings: draw a weather preset (and the valley fog toggle)</summary>
        public void SetWeather(Cover cover, bool valleyFog)
        {
            Cover = cover; ValleyFog = valleyFog;
            Weather.Set(Light, Drawn, valleyFog);
            ApplyClock(); // TS env.setStorm etc. re-run setSun
        }

        /// <summary>
        /// Push <see cref="Light"/> to the scene. Call after changing its weather flags (U-57) or its canopy (FEAT-330:
        /// <c>Light.SetCanopy</c> with Pack canopy under the viewer).
        /// </summary>
        public void Apply()
        {
            var L = Light;
            var ahead = -WorldFrame.Dir(L.LightDirPack); // the moon at night
            if (ahead != lightAhead)
            {
                var to = Quaternion.LookRotation(ahead);
                Sun.transform.rotation = eye is Vector3 at ? SunShadowGrid.Turn(Sun.transform.rotation, to, at) : to;
                lightAhead = ahead;
            }
            Sun.color = Lin(L.SunColor).gamma;
            Sun.intensity = (float)(L.SunIntensity / Math.PI);
            Sun.shadowStrength = (float)L.Shadow;
            Shader.SetGlobalFloat(FlatLightId, (float)Weather.FlatLight(Drawn)); // every snow shader reads it

            // TS HemisphereLight: irradiance mix(ground, sky, 0.5 + 0.5 n.y) = mean + half n.y, a constant plus the y band
            var sky = Lin(L.HemiColor) * (float)(L.HemiIntensity / Math.PI);
            var ground = Lin(SkyLight.HemiGround) * (float)(L.HemiIntensity / Math.PI);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky.gamma;
            RenderSettings.ambientEquatorColor = ((sky + ground) * 0.5f).gamma;
            RenderSettings.ambientGroundColor = ground.gamma;
            RenderSettings.ambientProbe = Hemisphere(sky, ground);

            if (skyViewVersion != L.SkyViewVersion)
            {
                if (skyView == null)
                    skyView = new Texture2D(Scattering.SkyW, Scattering.SkyH, TextureFormat.RGBAFloat, false, true)
                    { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Sky view" };
                skyView.SetPixelData(L.SkyView, 0);
                skyView.Apply(false);
                skyViewVersion = L.SkyViewVersion;
            }
            var a = L.Atmo;
            for (int i = 0; i < 10; i++) atmo[i] = new Vector4(a[i * 4], a[i * 4 + 1], a[i * 4 + 2], a[i * 4 + 3]);
            atmo[1] = SunDir; // Unity world, not three's
            var m = pass.Material;
            m.SetVectorArray(AtmoId, atmo);
            m.SetTexture(SkyViewId, skyView);
            // built metal and glass mirror this table (World/Shaders/Surface.hlsl), but not where the sky drawn is not it
            Shader.SetGlobalTexture(SkyViewId, skyView);
            Shader.SetGlobalVector(MirrorSunId, new Vector4(atmo[1].x, atmo[1].y, atmo[1].z, L.Storm || L.Deck[3] > 0.5 ? 0 : 1 - (float)L.Night));
            m.SetVector(SunDiscId, new Vector4((float)L.SunDisc[0], (float)L.SunDisc[1], (float)L.SunDisc[2], (float)L.Exposure));
            m.SetVector(GlowId, V(L.Glow, L.GlowMost));
            m.SetVector(GlowShapeId, new Vector4((float)SkyLight.GlowRise, (float)SkyLight.GlowForward, (float)L.HazeFrom, 0));
            m.SetVector(DeckId, new Vector4((float)L.Deck[0], (float)L.Deck[1], (float)L.Deck[2], (float)L.Deck[3]));
            pass.Clouds = Weather.Coverage(Drawn) > 0 ? CloudMaterial() : null;
            m.SetVector(WeatherId, new Vector4((float)L.CirrusOn, L.Storm ? 1 : 0, pass.Clouds != null ? 1 : 0, 0));
            m.SetVector(NightId, new Vector4((float)L.Night, (float)L.Stars, 0, 0));
            m.SetVector(NightZenithId, V(SkyLight.NightZenith));
            m.SetVector(NightHorizonId, V(SkyLight.NightHorizon));
            Vector3 moon = WorldFrame.Dir(new[] { L.MoonDirThree[0], -L.MoonDirThree[2], L.MoonDirThree[1] });
            m.SetVector(MoonId, new Vector4(moon.x, moon.y, moon.z, (float)L.Night));
            if (pass.Clouds == null) return;
            var (sun, skyCol, groundCol) = Weather.CloudLight(L);
            clouds.SetVector(CloudSunDirId, new Vector4((float)L.LightDirThree[0], (float)L.LightDirThree[1], (float)L.LightDirThree[2], 0));
            clouds.SetVector(CloudSunId, V(sun));
            clouds.SetVector(CloudSkyId, V(skyCol));
            clouds.SetVector(CloudGroundId, V(groundCol));
            clouds.SetVector(CloudHazeId, V(L.HazeLinear));
        }

        /// <summary>the march material, with TS's noise textures (built once per run: CloudNoise, byte for byte TS's)</summary>
        Material CloudMaterial()
        {
            if (cloudBase == null)
            {
                var (b, d) = CloudNoise.Make();
                cloudBase = Noise3D(CloudNoise.BaseN, TextureFormat.RG16, b, "Cloud base noise");
                cloudShade = new CloudShade(b);
                cloudDetail = Noise3D(CloudNoise.DetailN, TextureFormat.R8, d, "Cloud detail noise");
            }
            if (clouds == null)
            {
                var shader = Resources.Load<Shader>("SkyClouds");
                if (shader == null) { Debug.LogError("SkyRig: SkyClouds.shader missing, drawing no cumulus"); return null; }
                clouds = new Material(shader);
                clouds.SetTexture(CloudBaseId, cloudBase);
                clouds.SetTexture(CloudDetailId, cloudDetail);
            }
            return clouds;
        }

        static Texture3D Noise3D(int n, TextureFormat f, byte[] data, string name)
        {
            var t = new Texture3D(n, n, n, f, false)
            { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = name, hideFlags = HideFlags.DontSave };
            t.SetPixelData(data, 0);
            t.Apply(false, true);
            return t;
        }

        static Vector4 V(double[] c, double w = 0) => new Vector4((float)c[0], (float)c[1], (float)c[2], (float)w);

        /// <summary>an ambient probe equal to a hemisphere light of sky and ground irradiance (URP units)</summary>
        static SphericalHarmonicsL2 Hemisphere(Color sky, Color ground)
        {
            var sh = new SphericalHarmonicsL2();
            sh.AddAmbientLight((sky + ground) * 0.5f);
            // the y band (coefficient 1) evaluated straight up, to scale it to half the sky-ground difference
            var unit = new SphericalHarmonicsL2();
            for (int c = 0; c < 3; c++) unit[c, 1] = 1;
            var up = new Color[1];
            unit.Evaluate(new[] { Vector3.up }, up);
            var half = (sky - ground) * 0.5f;
            sh[0, 1] = half.r / up[0].r; sh[1, 1] = half.g / up[0].g; sh[2, 1] = half.b / up[0].b;
            return sh;
        }

        static void Free(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        static Color Lin(double[] c) => new Color((float)c[0], (float)c[1], (float)c[2]);

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += Enqueue;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Enqueue;
            NoSun();
        }

        void Enqueue(ScriptableRenderContext ctx, Camera cam)
        {
            using var mark = FrameMarks.Of("sky: draw");
            CloudShadePass.Off(); // this camera's own is set below, and a camera indoors has none
            NoSun();
            if (pass == null || cam.cameraType == CameraType.Preview || cam.cameraType == CameraType.Reflection) return;
            if ((cam.cullingMask & (1 << gameObject.layer)) == 0) return; // a camera indoors
            if (cam.CompareTag("MainCamera")) // the eye camera only: TS's storm draws nothing past its fog
            {
                float far = Drawn == Cover.Storm ? (float)Weather.StormFar : EyeCamera.Far;
                if (cam.farClipPlane != far) cam.farClipPlane = far;
            }
            if (pass.Clouds != null)
                pass.Clouds.SetVector(CloudParamsId, new Vector4((float)CloudWind, (float)Weather.Coverage(Drawn), CloudSteps, 0));
            var renderer = cam.GetUniversalAdditionalCameraData().scriptableRenderer;
            ShadeFor(cam);
            SunFor(cam);
            renderer.EnqueuePass(pass);
            if (Glare) renderer.EnqueuePass(glare); // the same event: after the pass queued before it
        }

        /// <summary>in play mode the wind moves the cumulus; the sun follows the clock (TS SunClock.update moved it once a
        /// minute because its sky table was built on the frame; here a worker builds it)</summary>
        void Update()
        {
            using var mark = FrameMarks.Of("sky");
            if (Application.isPlaying) CloudTime += Time.deltaTime;
            Follow();
        }

        void OnDestroy()
        {
            Free(skyView);
            if (pass != null) Free(pass.Material);
            if (glare != null) Free(glare.Material);
            Free(clouds);
            shadePass?.Dispose();
        }
    }
}

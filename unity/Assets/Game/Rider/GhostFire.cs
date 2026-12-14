using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The Fire ghost's fire: flames licking up off the body (yellow at the base to orange and red at the tips), embers
    /// thrown up out of them, a flickering warm point light, and the glow it casts on the snow round it. The point light
    /// lights the riders and the props on URP's Lit shaders; the terrain's own shader takes only the sun, so the light on
    /// the snow is a soft disc laid on the ground under the ghost, flickering with the light.
    /// </summary>
    public sealed class GhostFire
    {
        /// <summary>particle budgets: about 70 flames and 30 embers live at once</summary>
        public const int MaxFlames = 160, MaxEmbers = 48;
        /// <summary>the light: its reach (m), brightness, colour and its height over the board (m)</summary>
        const float LightRange = 7, LightIntensity = 2.2f, LightOver = 1.0f;
        static readonly Color Warm = new Color(1f, 0.55f, 0.22f);
        /// <summary>the glow on the snow: its radius (m), the grid across it, its height over the snow (m) and its strength</summary>
        const float GlowRadius = 3.5f, GlowLift = 0.03f, GlowAlpha = 0.55f;
        const int GlowGrid = 9;

        readonly IGround _ground;
        readonly ParticleSystem _flames, _embers, _wake;
        readonly Light _light;
        readonly Transform _glow;
        readonly Mesh _glowMesh;
        readonly Vector3[] _glowVerts = new Vector3[GlowGrid * GlowGrid];
        bool _on;

        public Material FlameMaterial { get; }
        public Material GlowMaterial { get; }
        public Light Light => _light;
        public ParticleSystem Flames => _flames;
        public ParticleSystem Embers => _embers;
        /// <summary>the glow on the snow is drawn</summary>
        public bool Glowing => _glow.gameObject.activeSelf;

        /// <summary>the fire on <paramref name="body"/> (the ghost's root); the glow on the snow under <paramref name="parent"/></summary>
        public GhostFire(Transform body, Transform parent, IGround ground, Shader glow)
        {
            _ground = ground;
            FlameMaterial = new Material(glow) { name = "ghost flames" };
            FlameMaterial.SetFloat("_Shape", 1);
            GhostMaterials.Blend(FlameMaterial, true);
            _flames = NewFlames(body, FlameMaterial);
            _embers = NewEmbers(body, FlameMaterial);
            _wake = NewWake(body, FlameMaterial);
            var lightGo = new GameObject("ghost fire light");
            lightGo.transform.SetParent(body, false);
            lightGo.transform.localPosition = new Vector3(0, LightOver, 0);
            _light = lightGo.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.range = LightRange;
            _light.color = Warm;
            _light.shadows = LightShadows.None;
            _light.enabled = false;

            GlowMaterial = new Material(glow) { name = "ghost fire glow" };
            GlowMaterial.SetFloat("_OnSnow", 1);
            GhostMaterials.Blend(GlowMaterial, true);
            _glowMesh = GlowDisc();
            var g = new GameObject("ghost fire glow", typeof(MeshFilter), typeof(MeshRenderer));
            g.transform.SetParent(parent, false);
            g.GetComponent<MeshFilter>().sharedMesh = _glowMesh;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = GlowMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            _glow = g.transform;
            g.SetActive(false);
        }

        /// <summary>burning at pack (<paramref name="x"/>, <paramref name="y"/>) at run time <paramref name="time"/> (s)</summary>
        public void Show(double x, double y, double time)
        {
            if (!_on)
            {
                _on = true;
                _flames.Play(true);
                _embers.Play(true);
                _wake.Play(true);
                _light.enabled = true;
                _glow.gameObject.SetActive(true);
            }
            float flicker = Flicker((float)time);
            _light.intensity = LightIntensity * flicker;
            var c = Warm;
            c.a = GlowAlpha * flicker;
            GlowMaterial.SetColor("_Color", c);
            Drape(x, y);
        }

        /// <summary>out: every flame and ember gone, the light and the glow off</summary>
        public void Hide()
        {
            if (!_on) return;
            _on = false;
            _flames.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _embers.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _wake.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _light.enabled = false;
            _glow.gameObject.SetActive(false);
        }

        /// <summary>0.7 to 1.15: two incommensurate wobbles and a fast crackle, so it never visibly repeats</summary>
        public static float Flicker(float t) =>
            0.9f + 0.12f * Mathf.Sin(t * 13.1f) + 0.08f * Mathf.Sin(t * 7.3f + 1.7f) + 0.05f * (Mathf.PerlinNoise(t * 9, 0.5f) * 2 - 1);

        static ParticleSystem NewFlames(Transform body, Material m)
        {
            var ps = NewSystem(body, "ghost flames", 0.45f, MaxFlames, m, ParticleSystemShapeType.Sphere, 0.3f);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.75f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 2.8f);
            var emission = ps.emission;
            emission.rateOverTime = 110;
            var shape = ps.shape;
            shape.rotation = new Vector3(-90, 0, 0); // emit upward
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12;
            HeatOverLife(ps, new[] { ("#fff4b0", 0f, 0.95f), ("#ffc23a", 0.25f, 0.9f), ("#ff6a14", 0.55f, 0.7f), ("#9e1405", 1f, 0f) });
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, 0.25f));
            Noise(ps, 0.7f, 2.2f);
            return ps;
        }

        /// <summary>
        /// the fire left on the ground: low flames dropped off the tail of the board, in the world, so they stand where they
        /// fell and burn about a second along the path before they die down
        /// </summary>
        static ParticleSystem NewWake(Transform body, Material m)
        {
            var ps = NewSystem(body, "ghost fire wake", 0.12f, 260, m, ParticleSystemShapeType.Box, 0.3f);
            ps.transform.localPosition = new Vector3(0, 0.12f, -0.6f);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
            var emission = ps.emission;
            emission.rateOverTime = 170;
            var shape = ps.shape;
            shape.rotation = new Vector3(-90, 0, 0); // emit upward
            shape.scale = new Vector3(0.9f, 1.2f, 0.05f);
            HeatOverLife(ps, new[] { ("#fff0a0", 0f, 0.9f), ("#ffb02e", 0.3f, 0.85f), ("#ff5a10", 0.65f, 0.6f), ("#5a0c03", 1f, 0f) });
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 0.6f, 1, 0.15f));
            Noise(ps, 0.5f, 2.6f);
            return ps;
        }

        static ParticleSystem NewEmbers(Transform body, Material m)
        {
            var ps = NewSystem(body, "ghost embers", 0.6f, MaxEmbers, m, ParticleSystemShapeType.Sphere, 0.35f);
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
            main.gravityModifier = -0.15f;
            var emission = ps.emission;
            emission.rateOverTime = 18;
            HeatOverLife(ps, new[] { ("#ffe08a", 0f, 1f), ("#ff7a1e", 0.5f, 0.9f), ("#c2200c", 1f, 0f) });
            Noise(ps, 1.2f, 1.4f);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.04f;
            r.lengthScale = 1.5f;
            return ps;
        }

        static ParticleSystem NewSystem(Transform body, string name, float over, int max, Material m, ParticleSystemShapeType shapeType, float radius)
        {
            var go = new GameObject(name);
            go.transform.SetParent(body, false);
            go.transform.localPosition = new Vector3(0, over, 0);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.playOnAwake = false;
            var shape = ps.shape;
            shape.shapeType = shapeType;
            shape.radius = radius;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        /// <summary>the colour over each particle's life: the heat colours, hottest when it leaves the body</summary>
        static void HeatOverLife(ParticleSystem ps, (string hex, float at, float alpha)[] keys)
        {
            var cs = new GradientColorKey[keys.Length];
            var al = new GradientAlphaKey[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                ColorUtility.TryParseHtmlString(keys[i].hex, out var c);
                cs[i] = new GradientColorKey(c, keys[i].at);
                al[i] = new GradientAlphaKey(keys[i].alpha, keys[i].at);
            }
            var g = new Gradient();
            g.SetKeys(cs, al);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = new ParticleSystem.MinMaxGradient(g);
        }

        static void Noise(ParticleSystem ps, float strength, float frequency)
        {
            var n = ps.noise;
            n.enabled = true;
            n.strength = strength;
            n.frequency = frequency;
            n.scrollSpeed = 1.5f;
            n.quality = ParticleSystemNoiseQuality.Low;
        }

        /// <summary>a flat grid of GlowGrid x GlowGrid points across the disc, its UV the soft disc of the glow shader</summary>
        static Mesh GlowDisc()
        {
            var uv = new Vector2[GlowGrid * GlowGrid];
            var tri = new int[(GlowGrid - 1) * (GlowGrid - 1) * 6];
            int t = 0;
            for (int j = 0; j < GlowGrid; j++)
                for (int i = 0; i < GlowGrid; i++)
                {
                    uv[j * GlowGrid + i] = new Vector2((float)i / (GlowGrid - 1), (float)j / (GlowGrid - 1));
                    if (i == GlowGrid - 1 || j == GlowGrid - 1) continue;
                    int k = j * GlowGrid + i;
                    tri[t++] = k; tri[t++] = k + GlowGrid; tri[t++] = k + 1;
                    tri[t++] = k + 1; tri[t++] = k + GlowGrid; tri[t++] = k + GlowGrid + 1;
                }
            var colours = new Color[uv.Length];
            for (int i = 0; i < colours.Length; i++) colours[i] = Color.white;
            var m = new Mesh { name = "ghost fire glow", vertices = new Vector3[uv.Length], uv = uv, colors = colours, triangles = tri };
            m.MarkDynamic();
            return m;
        }

        /// <summary>the disc laid on the snow round pack (x, y): each grid point at the ground's height there</summary>
        void Drape(double x, double y)
        {
            var parent = _glow.parent;
            for (int j = 0; j < GlowGrid; j++)
                for (int i = 0; i < GlowGrid; i++)
                {
                    double px = x + (2.0 * i / (GlowGrid - 1) - 1) * GlowRadius, py = y + (2.0 * j / (GlowGrid - 1) - 1) * GlowRadius;
                    double h = _ground.groundHeight(px, py);
                    if (double.IsNaN(h)) h = _ground.groundHeight(x, y);
                    _glowVerts[j * GlowGrid + i] = parent.InverseTransformPoint(WorldFrame.ToUnity(px, py, h + GlowLift));
                }
            _glowMesh.vertices = _glowVerts;
            _glowMesh.RecalculateBounds();
        }

        public void Destroy()
        {
            RiderRig.Gone(_glowMesh);
            RiderRig.Gone(FlameMaterial);
            RiderRig.Gone(GlowMaterial);
            RiderRig.Gone(_glow.gameObject);
        }
    }
}

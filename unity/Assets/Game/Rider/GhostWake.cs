using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// What a ghost style leaves round it beyond its body's aura (<see cref="GhostLook"/>): a wake of particles that stay
    /// where they were dropped (Heavenly's sparkles, Ice's snow spray, Shadow's bank of dark smoke), a
    /// pillar of light standing on it (Heavenly) and a pool of darkness on the snow under it (Shadow).
    /// </summary>
    public sealed class GhostWake
    {
        const int MaxWake = 600;
        /// <summary>the pillar: its width and height (m)</summary>
        const float PillarWidth = 1.6f, PillarHeight = 16f;
        /// <summary>the pool: its radius (m) and the grid draped over the snow</summary>
        const float PoolRadius = 4.5f, PoolLift = 0.04f;
        const int PoolGrid = 11;

        readonly IGround _ground;
        readonly ParticleSystem _wake, _pillar;
        readonly Transform _pool;
        readonly Mesh _poolMesh;
        readonly Vector3[] _poolVerts = new Vector3[PoolGrid * PoolGrid];
        bool _wakeOn, _pillarOn, _poolOn;

        public Material WakeMaterial { get; }
        public Material PillarMaterial { get; }
        public Material PoolMaterial { get; }

        public GhostWake(Transform body, Transform parent, IGround ground, Shader glow)
        {
            _ground = ground;
            WakeMaterial = new Material(glow) { name = "ghost wake" };
            _wake = NewSystem(body, "ghost wake", 0.4f, MaxWake, WakeMaterial);
            var shape = _wake.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;

            PillarMaterial = new Material(glow) { name = "ghost pillar" };
            GhostMaterials.Blend(PillarMaterial, true);
            _pillar = NewSystem(body, "ghost pillar", PillarHeight / 2 - 0.5f, 8, PillarMaterial);
            var pm = _pillar.main;
            pm.startLifetime = 0.9f;
            pm.startSpeed = 0;
            pm.startSize3D = true;
            pm.startSizeX = PillarWidth; pm.startSizeY = PillarHeight; pm.startSizeZ = 1;
            pm.simulationSpace = ParticleSystemSimulationSpace.Local;
            var pe = _pillar.emission;
            pe.rateOverTime = 5;
            var ps = _pillar.shape;
            ps.enabled = false;
            var pr = _pillar.GetComponent<ParticleSystemRenderer>();
            pr.renderMode = ParticleSystemRenderMode.VerticalBillboard;
            var fade = _pillar.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, 0.4f), new GradientAlphaKey(0, 1) });
            fade.color = new ParticleSystem.MinMaxGradient(g);

            PoolMaterial = new Material(glow) { name = "ghost pool" };
            GhostMaterials.Blend(PoolMaterial, false);
            PoolMaterial.SetFloat("_OnSnow", 1);
            PoolMaterial.SetFloat("_FadeNear", -2); // never faded near the camera: the rider stands in it
            PoolMaterial.SetFloat("_FadeFar", -1);
            _poolMesh = Disc();
            var go = new GameObject("ghost pool", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = _poolMesh;
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = PoolMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            _pool = go.transform;
            go.SetActive(false);
        }

        /// <summary>the style's wake, pillar and pool</summary>
        public void Apply(GhostLook look)
        {
            Hide();
            var main = _wake.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(look.WakeLife * 0.75f, look.WakeLife);
            main.startSize = new ParticleSystem.MinMaxCurve(look.WakeSize.x, look.WakeSize.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(look.WakeRise * 0.5f, look.WakeRise);
            main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var emission = _wake.emission;
            emission.rateOverTime = look.WakeRate;
            var col = _wake.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(look.WakeStart, 0), new GradientColorKey(look.WakeEnd, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(look.WakeStart.a, 0.12f), new GradientAlphaKey(look.WakeEnd.a, 1) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            var size = _wake.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, look.WakeGrowth));
            var noise = _wake.noise;
            noise.enabled = true;
            noise.strength = 0.4f;
            noise.frequency = 0.6f;
            // big puffs start high enough that they never cut into the snow (a hard edge where a quad meets the ground)
            _wake.transform.localPosition = new Vector3(0, Mathf.Max(0.4f, look.WakeSize.y * 0.55f), 0);
            GhostMaterials.Blend(WakeMaterial, look.WakeAdditive);
            _wakeOn = look.WakeRate > 0;
            PillarMaterial.SetColor("_Color", look.Pillar);
            _pillarOn = look.Pillar.a > 0;
            PoolMaterial.SetColor("_Color", look.Pool);
            _poolOn = look.Pool.a > 0;
        }

        /// <summary>the ghost at pack (<paramref name="x"/>, <paramref name="y"/>) at run time <paramref name="time"/></summary>
        public void Show(double x, double y, double time)
        {
            if (_wakeOn && !_wake.isEmitting) _wake.Play(true);
            if (_pillarOn && !_pillar.isEmitting) _pillar.Play(true);
            if (_poolOn)
            {
                if (!_pool.gameObject.activeSelf) _pool.gameObject.SetActive(true);
                Drape(x, y);
            }
        }

        public void Hide()
        {
            _wake.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _pillar.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_pool.gameObject.activeSelf) _pool.gameObject.SetActive(false);
        }

        static ParticleSystem NewSystem(Transform body, string name, float over, int max, Material m)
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
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        /// <summary>a grid over the unit square; its uv makes the soft round edge in the glow shader</summary>
        static Mesh Disc()
        {
            var uv = new Vector2[PoolGrid * PoolGrid];
            var tri = new int[(PoolGrid - 1) * (PoolGrid - 1) * 6];
            int t = 0;
            for (int j = 0; j < PoolGrid; j++)
                for (int i = 0; i < PoolGrid; i++)
                {
                    uv[j * PoolGrid + i] = new Vector2((float)i / (PoolGrid - 1), (float)j / (PoolGrid - 1));
                    if (i == PoolGrid - 1 || j == PoolGrid - 1) continue;
                    int k = j * PoolGrid + i;
                    tri[t++] = k; tri[t++] = k + PoolGrid; tri[t++] = k + 1;
                    tri[t++] = k + 1; tri[t++] = k + PoolGrid; tri[t++] = k + PoolGrid + 1;
                }
            var colours = new Color[uv.Length];
            for (int i = 0; i < colours.Length; i++) colours[i] = Color.white;
            var m = new Mesh { name = "ghost pool" };
            m.vertices = new Vector3[uv.Length];
            m.uv = uv;
            m.colors = colours;
            m.triangles = tri;
            m.MarkDynamic();
            return m;
        }

        void Drape(double x, double y)
        {
            var parent = _pool.parent;
            double centre = _ground.groundHeight(x, y);
            for (int j = 0; j < PoolGrid; j++)
                for (int i = 0; i < PoolGrid; i++)
                {
                    double px = x + (2.0 * i / (PoolGrid - 1) - 1) * PoolRadius, py = y + (2.0 * j / (PoolGrid - 1) - 1) * PoolRadius;
                    double h = _ground.groundHeight(px, py);
                    if (double.IsNaN(h)) h = centre;
                    _poolVerts[j * PoolGrid + i] = parent.InverseTransformPoint(WorldFrame.ToUnity(px, py, h + PoolLift));
                }
            _poolMesh.vertices = _poolVerts;
            _poolMesh.RecalculateBounds();
        }

        public void Destroy()
        {
            RiderRig.Gone(_poolMesh);
            RiderRig.Gone(WakeMaterial);
            RiderRig.Gone(PillarMaterial);
            RiderRig.Gone(PoolMaterial);
            RiderRig.Gone(_pool.gameObject);
        }
    }
}

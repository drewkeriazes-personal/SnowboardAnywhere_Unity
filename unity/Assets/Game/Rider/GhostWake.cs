using SnowboardAnywhere.Sim;
using UnityEngine;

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

        readonly ParticleSystem _wake, _pillar;
        readonly GroundDisc _pool;
        bool _wakeOn, _pillarOn, _poolOn;

        public Material WakeMaterial { get; }
        public Material PillarMaterial { get; }
        public Material PoolMaterial { get; }

        public GhostWake(Transform body, Transform parent, IGround ground, Shader glow)
        {
            WakeMaterial = new Material(glow) { name = "ghost wake" };
            _wake = GhostFire.NewSystem(body, "ghost wake", 0.4f, MaxWake, WakeMaterial, ParticleSystemShapeType.Sphere, 0.45f);

            PillarMaterial = new Material(glow) { name = "ghost pillar" };
            GhostMaterials.Blend(PillarMaterial, true);
            _pillar = GhostFire.NewSystem(body, "ghost pillar", PillarHeight / 2 - 0.5f, 8, PillarMaterial,
                ParticleSystemShapeType.Sphere, 0);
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
            _pool = new GroundDisc("ghost pool", parent, ground, PoolMaterial, PoolGrid, PoolRadius, PoolLift);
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
                new[]
                {
                    new GradientAlphaKey(0, 0), new GradientAlphaKey(look.WakeStart.a, 0.12f), new GradientAlphaKey(look.WakeEnd.a, 1),
                });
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
            if (_poolOn) _pool.Show(x, y);
        }

        public void Hide()
        {
            _wake.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _pillar.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _pool.Hide();
        }

        public void Destroy()
        {
            RiderRig.Gone(WakeMaterial);
            RiderRig.Gone(PillarMaterial);
            RiderRig.Gone(PoolMaterial);
            _pool.Destroy();
        }
    }
}

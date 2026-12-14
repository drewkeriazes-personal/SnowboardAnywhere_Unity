using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The particles off the time trial ghost and Heavenly's halo, in its style's palette. The particles live in the
    /// world, so those already out stay where they were let go and trail behind as the ghost's wake.
    /// </summary>
    public sealed class GhostAura
    {
        const int MaxParticles = 240;
        /// <summary>the emitter round the body: its centre over the board (m) and the sphere's radius (m)</summary>
        const float BodyHeight = 0.9f, BodyRadius = 0.35f;
        /// <summary>the halo's ring (m) and its height over the head bone (m)</summary>
        const float HaloInner = 0.12f, HaloOuter = 0.17f, HaloOver = 0.3f;

        readonly ParticleSystem _particles;
        readonly ParticleSystemRenderer _renderer;
        readonly GameObject _halo;
        bool _haloOn;

        public Material ParticleMaterial { get; }
        public Material HaloMaterial { get; }

        /// <summary>the emitter on <paramref name="body"/>; the halo under <paramref name="parent"/>, placed each frame</summary>
        public GhostAura(Transform body, Transform parent, Shader glow)
        {
            var go = new GameObject("ghost particles");
            go.transform.SetParent(body, false);
            go.transform.localPosition = new Vector3(0, BodyHeight, 0);
            _particles = go.AddComponent<ParticleSystem>();
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _particles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = MaxParticles;
            main.startSpeed = 0.15f;
            main.playOnAwake = false;
            var shape = _particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = BodyRadius;
            var velocity = _particles.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            var colour = _particles.colorOverLifetime;
            colour.enabled = true;
            _renderer = go.GetComponent<ParticleSystemRenderer>();
            ParticleMaterial = new Material(glow) { name = "ghost particles" };
            _renderer.sharedMaterial = ParticleMaterial;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;

            _halo = new GameObject("ghost halo", typeof(MeshFilter), typeof(MeshRenderer));
            _halo.transform.SetParent(parent, false);
            _halo.GetComponent<MeshFilter>().sharedMesh = Ring();
            HaloMaterial = new Material(glow) { name = "ghost halo" };
            var hr = _halo.GetComponent<MeshRenderer>();
            hr.sharedMaterial = HaloMaterial;
            hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _halo.SetActive(false);
        }

        public ParticleSystem Particles => _particles;
        public bool HaloShown => _halo.activeSelf;

        /// <summary>the style's palette and particles; the particles already out keep theirs</summary>
        public void Apply(GhostLook look)
        {
            var main = _particles.main;
            main.startLifetime = look.ParticleLife;
            main.startSize = new ParticleSystem.MinMaxCurve(look.ParticleSize.x, look.ParticleSize.y);
            main.startColor = Color.white;
            var emission = _particles.emission;
            emission.rateOverTime = look.ParticleRate;
            var velocity = _particles.velocityOverLifetime;
            velocity.x = new ParticleSystem.MinMaxCurve(0);
            velocity.y = new ParticleSystem.MinMaxCurve(look.ParticleRise * 0.6f, look.ParticleRise * 1.2f);
            velocity.z = new ParticleSystem.MinMaxCurve(0);
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(look.ParticleStart, 0), new GradientColorKey(look.ParticleEnd, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(look.ParticleStart.a, 0.15f),
                    new GradientAlphaKey(look.ParticleEnd.a, 1) });
            var colour = _particles.colorOverLifetime;
            colour.color = new ParticleSystem.MinMaxGradient(gradient);
            var size = _particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, look.ParticleGrowth));
            _renderer.renderMode = look.Stretched ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            _renderer.lengthScale = 4;
            _renderer.velocityScale = 0.15f;
            GhostMaterials.Blend(ParticleMaterial, look.Additive);
            GhostMaterials.Blend(HaloMaterial, true);
            HaloMaterial.SetColor("_Color", look.Marker);
            _halo.SetActive(look.Halo && _halo.activeSelf);
            _haloOn = look.Halo;
        }

        /// <summary>shown over <paramref name="head"/> (the head bone), or every particle and the halo gone with null</summary>
        public void Show(Transform head)
        {
            if (head == null)
            {
                if (_particles.isPlaying || _particles.particleCount > 0)
                    _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (_halo.activeSelf) _halo.SetActive(false);
                return;
            }
            if (!_particles.isPlaying) _particles.Play(true);
            if (_halo.activeSelf != _haloOn) _halo.SetActive(_haloOn);
            if (_haloOn) _halo.transform.position = head.position + Vector3.up * HaloOver;
        }

        /// <summary>a flat ring of quads, its UV v 0.5 so the glow is soft across the band</summary>
        static Mesh Ring()
        {
            const int n = 32;
            var v = new Vector3[n * 2];
            var uv = new Vector2[n * 2];
            var tri = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2 / n;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v[i * 2] = d * HaloInner; v[i * 2 + 1] = d * HaloOuter;
                uv[i * 2] = new Vector2(0, 0.5f); uv[i * 2 + 1] = new Vector2(1, 0.5f);
                int j = (i + 1) % n;
                int[] q = { i * 2, j * 2, i * 2 + 1, i * 2 + 1, j * 2, j * 2 + 1 };
                q.CopyTo(tri, i * 6);
            }
            var m = new Mesh { name = "ghost halo", vertices = v, uv = uv, triangles = tri };
            var white = new Color[v.Length];
            for (int i = 0; i < white.Length; i++) white[i] = Color.white;
            m.colors = white;
            m.RecalculateBounds();
            return m;
        }

        public void Destroy()
        {
            RiderRig.Gone(_halo.GetComponent<MeshFilter>().sharedMesh);
            RiderRig.Gone(_halo);
            RiderRig.Gone(ParticleMaterial);
            RiderRig.Gone(HaloMaterial);
        }
    }
}

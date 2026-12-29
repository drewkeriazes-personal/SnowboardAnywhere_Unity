using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The lamp poles beside a pack's lit runs (<see cref="LightsBlock"/>): a steel pole with a floodlight on it, solid near the
    /// rider, and their light after dusk, which every shader reads from one picture (<see cref="LampField"/>). A resort with no
    /// lit run has no poles, no picture and no draw call.
    /// </summary>
    public sealed class ParkLamps
    {
        const double Near = 500, PostNear = 200;
        /// <summary>the pole's radius, how deep it goes in, its sides, and the lamp's housing across, high and deep (m)</summary>
        const float PoleR = 0.11f, Sink = 1.5f, HeadW = 0.7f, HeadH = 0.5f, HeadD = 0.22f;
        const int Sides = 8;
        /// <summary>poles a mesh, neighbours along the run, so a mesh far behind the rider is not drawn</summary>
        const int Batch = 12;
        /// <summary>how bright a lamp's own face is (linear): white after tone mapping, and it glares</summary>
        const float FaceGlow = 9;
        static readonly Rect Whole = new Rect(0, 0, 1, 1);
        static readonly int MapId = Shader.PropertyToID("_SA_LampMap"), AtId = Shader.PropertyToID("_SA_LampAt"),
            OnId = Shader.PropertyToID("_SA_LampOn"), GlowId = Shader.PropertyToID("_EmissionColor");
        static readonly Color Warm = new Color(1, 0.95f, 0.86f);
        /// <summary>the picture the shaders read: the last pack's, freed for the next</summary>
        static Texture2D _map;

        sealed class Pole
        {
            public LampPole At;
            public Batched In;
            public double Z = double.NaN, Res = double.PositiveInfinity;
            public float[] Post;
        }

        sealed class Batched
        {
            public readonly List<Pole> Poles = new List<Pole>();
            public MeshFilter Steel, Faces;
            public bool Dirty = true;
        }

        public readonly GameObject root = new GameObject("lamps");
        readonly List<Pole> _poles = new List<Pole>();
        readonly List<Batched> _batches = new List<Batched>();
        readonly IPropGround _ground;
        readonly ColliderFeed _feed;
        readonly Material _face;
        double _on = -1;

        public int Count => _poles.Count;
        /// <summary>how far the lamps are on: 0 by day or without any, 1 at night</summary>
        public double On => Math.Max(0, _on);

        public ParkLamps(LightsBlock lights, IPropGround ground, ColliderFeed feed)
        {
            _ground = ground; _feed = feed;
            Shader.SetGlobalFloat(OnId, 0);
            if (_map != null) PropMaterial.Destroy(_map);
            _map = null;
            var poles = lights == null ? new List<LampPole>() : lights.Poles.Where(LampField.Whole).ToList();
            if (poles.Count == 0) return;
            var steel = PropMaterial.Lit("lamp poles", "#6d7378", 0.5f, 0.6f);
            _face = PropMaterial.Lit("lamp faces", "#e8e8e4", 0.4f, emissive: "#000000");
            _face.SetFloat(PropMaterial.Indoors, 1); // its glow is its own, not the day's
            foreach (var p in poles)
            {
                if (_poles.Count % Batch == 0)
                    _batches.Add(new Batched
                    {
                        Steel = PropMaterial.Part(root.transform, "lamp poles", null, true, steel).GetComponent<MeshFilter>(),
                        Faces = PropMaterial.Part(root.transform, "lamp faces", null, false, _face).GetComponent<MeshFilter>(),
                    });
                var pole = new Pole { At = p, In = _batches[_batches.Count - 1] };
                pole.In.Poles.Add(pole);
                _poles.Add(pole);
                Seat(pole);
            }
            foreach (var b in _batches) Rebuild(b);
            Upload(new LampField(poles, ground.Height));
        }

        static void Upload(LampField field)
        {
            // half floats: not every Metal GPU blends between full ones
            var half = new ushort[field.Texels.Length];
            for (int i = 0; i < half.Length; i++) half[i] = Mathf.FloatToHalf(field.Texels[i]);
            _map = new Texture2D(field.W, field.H, TextureFormat.RGBAHalf, false, true)
            { name = "lamp light", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
            _map.SetPixelData(half, 0);
            _map.Apply(false, true);
            Shader.SetGlobalTexture(MapId, _map);
            // a cell's value is at its texel's middle
            var corner = WorldFrame.ToUnity(field.X0, field.Y0, 0);
            float u = (float)(1 / (field.Size * field.W)), v = (float)(1 / (field.Size * field.H));
            Shader.SetGlobalVector(AtId, new Vector4(u, v, 0.5f / field.W - corner.x * u, 0.5f / field.H - corner.z * v));
        }

        /// <summary>each frame: the lamps as bright as the hour asks (<see cref="LampField.On"/>)</summary>
        public void SetSun(double trueSunElevation)
        {
            if (_poles.Count == 0) return;
            double on = LampField.On(trueSunElevation);
            if (on == _on) return;
            _on = on;
            Shader.SetGlobalFloat(OnId, (float)on);
            _face.SetColor(GlowId, Warm * (float)(FaceGlow * on));
        }

        /// <summary>stand a pole on the finest terrain loaded under it; true when it moved</summary>
        bool Seat(Pole p)
        {
            double z = _ground.Height(p.At.X, p.At.Y);
            if (double.IsNaN(z) || double.IsInfinity(z)) return false;
            p.Res = _ground.FinestRes(p.At.X, p.At.Y);
            if (Math.Abs(z - p.Z) < 0.01) return false;
            p.Z = z;
            if (p.Post != null) { p.Post[3] = (float)(z - 1); p.Post[4] = (float)(z + p.At.Height); }
            return true;
        }

        /// <summary>each frame: seat the poles near the streaming focus (fx, fy), solid near the rider (pack metres)</summary>
        public void Maintain(double fx, double fy, double rx, double ry)
        {
            foreach (var p in _poles)
            {
                if (Sim.Geom2D.Length(fx - p.At.X, fy - p.At.Y) > Near) continue;
                if (p.Res > 1 && Seat(p)) p.In.Dirty = true;
                if (_feed != null && p.Post == null && !double.IsNaN(p.Z) && Sim.Geom2D.Length(rx - p.At.X, ry - p.At.Y) < PostNear)
                    p.Post = _feed.Cylinder(p, p.At.X, p.At.Y, PoleR, p.Z - 1, p.Z + p.At.Height);
            }
            foreach (var b in _batches)
                if (b.Dirty) Rebuild(b);
        }

        static void Rebuild(Batched b)
        {
            b.Dirty = false;
            SolidMesh steel = new SolidMesh(), faces = new SolidMesh();
            foreach (var p in b.Poles)
            {
                if (double.IsNaN(p.Z)) continue;
                Vector3 foot = WorldFrame.ToUnity(p.At.X, p.At.Y, p.Z), top = foot + Vector3.up * (float)p.At.Height;
                Vector3 aim = WorldFrame.ToUnity(p.At.Aim[0], p.At.Aim[1], p.Z) - top;
                Vector3 deep = -aim.normalized, right = Vector3.Cross(Vector3.up, deep).normalized, up = Vector3.Cross(deep, right);
                steel.Rod(foot - Vector3.up * Sink, top, PoleR, Sides, Vector2.zero, true);
                var head = top - deep * (PoleR + HeadD / 2);
                steel.Box(head, right * HeadW, up * HeadH, deep * HeadD, Whole, Whole);
                // the lamp's face, a hair in front of the housing
                var corner = head - deep * (HeadD / 2 + 0.01f) - right * (HeadW * 0.45f) - up * (HeadH * 0.44f);
                faces.Sheet(corner, right * (HeadW * 0.9f), up * (HeadH * 0.88f), Whole);
            }
            Swap(b.Steel, steel.ToMesh("lamp poles"));
            Swap(b.Faces, faces.ToMesh("lamp faces"));
        }

        static void Swap(MeshFilter to, Mesh mesh)
        {
            if (to.sharedMesh != null) PropMaterial.Destroy(to.sharedMesh);
            to.sharedMesh = mesh;
        }
    }
}

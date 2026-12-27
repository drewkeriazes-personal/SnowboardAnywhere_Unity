using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The mountains' shade on everything drawn out of doors: keeps the <see cref="HorizonMap"/> for the light, and hands it
    /// to the shaders (Shaders/TerrainHorizon.hlsl) as one 16-bit texture.
    /// </summary>
    public sealed class MountainShade : IDisposable
    {
        /// <summary>s: the first map's shade comes in over this, so it does not pop</summary>
        const float ComeIn = 1;
        static readonly int MapId = Shader.PropertyToID("_MountainHorizon"), AtId = Shader.PropertyToID("_MountainHorizonAt"),
            LightId = Shader.PropertyToID("_MountainLight");

        readonly HorizonMap _map;
        Texture2D _texture;
        double _elevation;
        float _in, _strength;

        /// <summary>Settings > Shadows: off shades nothing and bakes nothing, and keeps the map for when it is on again</summary>
        public bool On { get; set; } = true;
        /// <summary>there is a map to shade from</summary>
        public bool Ready => _map.Horizon != null;

        public MountainShade(PackReader pack) : this(new HorizonMap(() => HorizonGrid.Read(pack), Workers.Run)) { }

        public MountainShade(HorizonMap map)
        {
            _map = map;
            Shader.SetGlobalVector(LightId, Vector4.zero);
            Shader.SetGlobalTexture(MapId, Texture2D.blackTexture); // a compute shader does not run with a texture unset
        }

        /// <summary>
        /// Once a frame: <paramref name="light"/> points toward the sun or the moon (pack axes, unit),
        /// <paramref name="strength"/> is how much of it a mountain takes away, 0 to 1.
        /// </summary>
        public void Frame(double[] light, double strength, float dt)
        {
            using var mark = FrameMarks.Of("mountain shade");
            if (On && _map.Update(light[0], light[1])) Upload(_map.Horizon);
            _elevation = Math.Asin(Math.Max(-1, Math.Min(1, light[2])));
            if (Ready) _in = Mathf.MoveTowards(_in, 1, dt / ComeIn);
            _strength = On && Ready ? _in * (float)strength : 0;
            Shader.SetGlobalVector(LightId, new Vector4((float)_elevation, (float)HorizonMap.LightRadius, _strength));
        }

        /// <summary>what is drawn is this light's shade: no bake is running or due (a still waits for it)</summary>
        public bool Settled(double[] light) => !On || _map.Settled(light[0], light[1]);

        /// <summary>the share of the sun the snow at (x, y) is drawn with, 0 to 1; null with no map to say</summary>
        public double? Sun(double x, double y) =>
            On && Ready ? 1 - _strength * (1 - _map.Lit(x, y, _elevation)) : (double?)null;

        void Upload(HorizonGrid g)
        {
            if (g == null) return;
            if (_texture == null)
                _texture = new Texture2D(g.Width, g.Height, TextureFormat.R16, false, true)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "Mountain horizon", hideFlags = HideFlags.DontSave };
            _texture.SetPixelData(g.Texels, 0);
            _texture.Apply(false);
            Shader.SetGlobalTexture(MapId, _texture);
            Vector3 corner = WorldFrame.ToUnity(g.MinX, g.MinY, 0);
            float across = (float)(1 / (g.Width * g.Res)), along = (float)(1 / (g.Height * g.Res));
            Shader.SetGlobalVector(AtId, new Vector4(across, along, -corner.x * across, -corner.z * along));
        }

        public void Dispose()
        {
            _map.Close();
            Shader.SetGlobalVector(LightId, Vector4.zero);
            if (_texture == null) return;
            if (Shader.GetGlobalTexture(MapId) == _texture) Shader.SetGlobalTexture(MapId, Texture2D.blackTexture); // not the next resort's
            if (Application.isPlaying) UnityEngine.Object.Destroy(_texture); else UnityEngine.Object.DestroyImmediate(_texture);
        }
    }
}

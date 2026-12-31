using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// Hands the snow's shaders what hides the sky from it (Terrain/Shaders/SkyShade.hlsl): the rider's limbs and board each
    /// frame, and the picture of what is built when a new one is drawn. The trees' share is in their shade map (Trees/TreeShade.cs).
    /// </summary>
    public sealed class SkyShadeGlobals : IDisposable
    {
        static readonly int RiderId = Shader.PropertyToID("_SkyShadeRider"), LimbId = Shader.PropertyToID("_SkyShadeLimb"),
            PlateId = Shader.PropertyToID("_SkyShadePlate"), PlatesId = Shader.PropertyToID("_SkyShadePlates"),
            BuiltId = Shader.PropertyToID("_SkyShadeBuilt"), BuiltAtId = Shader.PropertyToID("_SkyShadeBuiltAt"),
            TreesId = Shader.PropertyToID("_SkyShadeTrees"), StrengthId = Shader.PropertyToID("_SkyShadeStrength");

        readonly Vector4[] _limb = new Vector4[RiderShade.Limbs * 2], _plate = new Vector4[RiderShade.Plates * 3];
        Texture2D _built;

        public SkyShadeGlobals()
        {
            Shader.SetGlobalTexture(BuiltId, Texture2D.blackTexture);
            Rider(null);
            Built(null);
            Trees(false);
            Strength(null);
        }

        /// <summary>-skyShade: how many times life a faint shade is drawn under a grey sky; null: <see cref="SkyShade.Strength"/></summary>
        public static void Strength(double? times) => Shader.SetGlobalFloat(StrengthId, (float)(times ?? SkyShade.Strength));

        public static void Trees(bool on) => Shader.SetGlobalFloat(TreesId, on ? 1 : 0);

        /// <summary>the rider as he is drawn this frame; null: none to see</summary>
        public void Rider(RiderShade r)
        {
            if (r == null)
            {
                Shader.SetGlobalVector(RiderId, Vector4.zero);
                return;
            }
            var middle = new Vector4(r.Middle.X, r.Middle.Y, r.Middle.Z, 0);
            for (int i = 0; i < _limb.Length; i++) _limb[i] = Of(r.Limb[i]) - middle;
            // a plate's first row is a place, the other two are lengths
            for (int i = 0; i < _plate.Length; i++) _plate[i] = i % 3 == 0 ? Of(r.Plate[i]) - middle : Of(r.Plate[i]);
            Shader.SetGlobalVectorArray(LimbId, _limb);
            Shader.SetGlobalVectorArray(PlateId, _plate);
            Shader.SetGlobalFloat(PlatesId, r.PlateCount);
            middle.w = 1;
            Shader.SetGlobalVector(RiderId, middle);
        }

        static Vector4 Of(System.Numerics.Vector4 v) => new Vector4(v.X, v.Y, v.Z, v.W);

        /// <summary>the picture of what is built; null: none</summary>
        public void Built(BuiltShadeMap.Picture p)
        {
            if (p == null)
            {
                Shader.SetGlobalVector(BuiltAtId, Vector4.zero);
                return;
            }
            if (_built == null)
                _built = new Texture2D(BuiltShadeMap.Size, BuiltShadeMap.Size, TextureFormat.R8, false, true)
                {
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                    name = "Built sky shade", hideFlags = HideFlags.DontSave,
                };
            _built.SetPixelData(p.Texels, 0);
            _built.Apply(false);
            Shader.SetGlobalTexture(BuiltId, _built);
            Shader.SetGlobalVector(BuiltAtId, new Vector4((float)p.X0, (float)p.Y0, (float)(1 / BuiltShadeMap.Width), 1));
        }

        public void Dispose()
        {
            Rider(null);
            Built(null);
            Trees(false);
            if (_built == null) return;
            // not the next resort's
            if (Shader.GetGlobalTexture(BuiltId) == _built) Shader.SetGlobalTexture(BuiltId, Texture2D.blackTexture);
            if (Application.isPlaying) UnityEngine.Object.Destroy(_built); else UnityEngine.Object.DestroyImmediate(_built);
            _built = null;
        }
    }
}

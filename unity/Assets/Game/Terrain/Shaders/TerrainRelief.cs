using System;
using System.Threading;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The pack's <see cref="ReliefMap"/>s for the terrain shader (TerrainRelief.hlsl), baked on <see cref="Workers"/> once a
    /// resort and uploaded on the main thread. A pack without mid and far heights, or a bake that fails, draws the mountains
    /// from the chunks alone.
    /// </summary>
    public sealed class TerrainRelief : IDisposable
    {
        static readonly int MidId = Shader.PropertyToID("_TerrainReliefMid"), FarId = Shader.PropertyToID("_TerrainReliefFar"),
            MidAtId = Shader.PropertyToID("_TerrainReliefMidAt"), FarAtId = Shader.PropertyToID("_TerrainReliefFarAt"),
            OnId = Shader.PropertyToID("_TerrainReliefOn"), WinterId = Shader.PropertyToID("_TerrainWinterRock"),
            WinterMixId = Shader.PropertyToID("_TerrainWinterMix");
        /// <summary>whose maps the shader has: the next resort's terrain may be up before the last one's is gone</summary>
        static TerrainRelief _bound;
        /// <summary>where a winter rock layer's far rock comes from</summary>
        public static FarRock RockFrom { get; private set; } = FarRock.Both;

        /// <summary>a baked map and its cells as the texture holds them</summary>
        sealed class Baked
        {
            public ReliefMap Map;
            public ushort[] Texels;
        }

        readonly PackReader _pack;
        Baked _mid, _far;
        byte[] _winter;
        Texture2D _midTexture, _farTexture, _winterTexture;
        bool _begun;
        int _baking;
        volatile bool _closed;

        /// <summary>the maps are drawn, or there are none to wait for</summary>
        public bool Ready { get; private set; }

        public TerrainRelief(PackReader pack)
        {
            _pack = pack;
            _bound = this;
            Shader.SetGlobalFloat(OnId, 0);
            MixWinter();
            Ready = pack.Mid == null && pack.Far == null;
        }

        /// <summary>-farRock, live; nothing changes in a pack without the layer</summary>
        public static void SetFarRock(FarRock from)
        {
            RockFrom = from;
            MixWinter();
        }

        static void MixWinter()
        {
            var (rock, known, steep, inside) = WinterRockMap.Weights(_bound?._winterTexture != null ? RockFrom : FarRock.Steepness);
            Shader.SetGlobalVector(WinterMixId, new Vector4(rock, known, steep, inside));
        }

        /// <summary>main thread, once a frame: the first asks for the bake, one after it is done uploads it</summary>
        public void Frame()
        {
            if (Ready) return;
            if (!_begun)
            {
                _begun = true;
                _baking = 2;
                Workers.Run(() => Bake(BakeMid));
                Workers.Run(() => Bake(() => _far = Texels(ReliefMap.Far(ReliefMap.Whole(_pack.Far)))));
                return;
            }
            if (Volatile.Read(ref _baking) > 0) return;
            Ready = true;
            _midTexture = Upload(_mid, MidId, MidAtId);
            _farTexture = Upload(_far, FarId, FarAtId);
            _winterTexture = UploadWinter();
            MixWinter();
            Shader.SetGlobalFloat(OnId, _mid != null || _far != null ? 1 : 0);
            _mid = _far = null;
            _winter = null;
        }

        /// <summary>a worker: the mid map, then the winter rock laid on its cells</summary>
        void BakeMid()
        {
            var map = ReliefMap.Mid(ReliefMap.Whole(_pack.Mid));
            _mid = Texels(map);
            var winter = WinterRockMap.Load(_pack.Dir, _pack.Meta.WinterRock, map, Debug.LogWarning);
            if (winter != null) _winter = Array.ConvertAll(winter.Cells, share => (byte)(share * 255 + 0.5f));
        }

        /// <summary>a worker: a map that fails is logged and left out, the log first so it never trails the count</summary>
        void Bake(Action make)
        {
            try { if (!_closed) make(); }
            catch (Exception e) { Debug.LogException(e); }
            finally { Interlocked.Decrement(ref _baking); }
        }

        static Baked Texels(ReliefMap map)
        {
            if (map == null) return null;
            var half = new ushort[map.Cells.Length];
            for (int i = 0; i < half.Length; i++) half[i] = Mathf.FloatToHalf(map.Cells[i]);
            return new Baked { Map = map, Texels = half };
        }

        static Texture2D Upload(Baked baked, int texture, int at)
        {
            if (baked == null)
            {
                Shader.SetGlobalTexture(texture, Texture2D.blackTexture);
                Shader.SetGlobalVector(at, Vector4.zero);
                return null;
            }
            var map = baked.Map;
            var t = NewTexture(map.Width, map.Height, TextureFormat.RGBAHalf, baked.Texels);
            Shader.SetGlobalTexture(texture, t);
            Shader.SetGlobalVector(at, new Vector4((float)map.MinX, (float)map.MinY, (float)(1 / (map.Width * map.Res)),
                (float)(1 / (map.Height * map.Res))));
            return t;
        }

        /// <summary>the winter rock over the mid map's cells, so it shares that map's frame; null without a layer</summary>
        Texture2D UploadWinter()
        {
            if (_winter == null) return null;
            var t = NewTexture(_midTexture.width, _midTexture.height, TextureFormat.RGBA32, _winter);
            Shader.SetGlobalTexture(WinterId, t);
            return t;
        }

        static Texture2D NewTexture<T>(int width, int height, TextureFormat format, T[] texels)
        {
            var t = new Texture2D(width, height, format, true, true)
            {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "Far relief",
                hideFlags = HideFlags.DontSave,
            };
            t.SetPixelData(texels, 0);
            t.Apply(true, true);
            return t;
        }

        /// <summary>the resort is closed: a bake still running is dropped, and the shader lets go of the maps</summary>
        public void Dispose()
        {
            _closed = true;
            Ready = true;
            if (_bound == this)
            {
                _bound = null;
                Shader.SetGlobalFloat(OnId, 0);
                Shader.SetGlobalTexture(MidId, Texture2D.blackTexture);
                Shader.SetGlobalTexture(FarId, Texture2D.blackTexture);
                Shader.SetGlobalTexture(WinterId, Texture2D.blackTexture);
                MixWinter();
            }
            Free(_midTexture);
            Free(_farTexture);
            Free(_winterTexture);
        }

        static void Free(Texture2D t)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(t); else UnityEngine.Object.DestroyImmediate(t);
        }
    }
}

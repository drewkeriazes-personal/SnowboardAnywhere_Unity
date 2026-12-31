using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Trees;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// FEAT-431 (U-42): the pack data the terrain shader reads per pixel, as global textures (TS TerrainMaterial's uCov0..2
    /// and the per-vertex ao, which U-41's chunks do not carry):
    ///   _TerrainCov0..2, _TerrainCovRect[3]  the cover levels coarsest first (rect minX, minY, maxX, maxY pack m; row 0 north):
    ///                                        R forest seen from far, G from near (the stands image, BUG-069), B rock
    ///   _TerrainAo, _TerrainAoRect           the pack's baked sky visibility at 4 m (2 x 2 of the 2 m set; row 0 south), 1 outside
    ///   _SnowStand, _SnowStandRect           the pack's canopy grid (row 0 north), 0 outside: where the trees shelter the snow
    /// Decoding runs on <see cref="Workers"/>; <see cref="Poll"/> uploads on the main thread once it is done (TerrainLod.Tick
    /// polls). Until then the shader sees no cover and no AO, as the TS terrain does while those stream in.
    /// It also sets the drawn trees' globals as the TS game has them on High (Terrain.ts uTreeRect, Vegetation FAR_RADIUS):
    /// _TerrainTreeRect the pack's tree instance grid plus its far ring, _TerrainTreeReach 9000 m, _TerrainStemReach 1e8 (no
    /// generated stems). Inside those the ground stays snow and the trees carry the forest (so until U-45 draws them the
    /// forest there reads as open snow); past them the ground darkens. With no trees at all the ground's own forest would
    /// darken even sparse glades at the rider's feet to a black mass at grazing angles, so this is the default; the trees'
    /// owner overrides it. The weather's globals (_TerrainFlat, _TerrainSnowCover, _TerrainSkied, _TerrainSpring) default to 0,
    /// TS's clear day; the sky sets the flat light with its weather, the ride scene the new snow and the skied groomers through
    /// <see cref="SetSnowCover"/> and <see cref="SetSkied"/>. The season's snowpack (_TerrainSnowpack, the plants far off
    /// show through a thin one) starts at TS's mid February until the ride scene sets the day's through <see cref="SetSnowpack"/>.
    /// _ForestBare is how leafless the pack's far forest reads (<see cref="Clumps.BareStand"/>, 0 evergreen .. 1 a winter hardwood
    /// forest) and _ForestNeedle its evergreens' needle colour (<see cref="Clumps.NeedleTone"/>), set once per pack.
    /// </summary>
    public sealed class TerrainLook
    {
        static readonly int[] CovIds = { Shader.PropertyToID("_TerrainCov0"), Shader.PropertyToID("_TerrainCov1"), Shader.PropertyToID("_TerrainCov2") };
        /// <summary>TS EMPTY_RECT: weight 0 everywhere with a finite uv</summary>
        static readonly Vector4 Empty = new Vector4(-1e7f, -1e7f, -1e7f + 1000, -1e7f + 1000);

        readonly CoverSet cover;
        readonly CoverLevel[] levels;
        readonly CanopyGrid canopy;
        byte[] ao;
        int aoW, aoH;
        Vector4 aoRect = Empty;
        int pending;
        public bool Ready { get; private set; }

        TerrainLook(PackReader p)
        {
            cover = p.Cover;
            cover?.HoldPixels();
            levels = cover != null ? cover.Levels : new CoverLevel[0];
            canopy = p.Canopy;
            BindStand(Texture2D.blackTexture, Empty);
            Shader.SetGlobalFloat("_ForestBare", (float)Clumps.BareStand(p.Meta, ShippedContract.Value.Species));
            double[] needle = Clumps.NeedleTone(p.Meta, ShippedContract.Value.Species);
            Shader.SetGlobalVector("_ForestNeedle", new Vector4((float)needle[0], (float)needle[1], (float)needle[2]));
            Bind(null, new Vector4[3] { Empty, Empty, Empty }, Texture2D.whiteTexture, Empty);
            var ins = p.Meta.Instances;
            float ring = ins != null && ins.FarTreeCells != null && ins.FarTreeCells.Length > 0 ? (float)(ins.TreeRing * ins.CellSize) : 0;
            Shader.SetGlobalVector("_TerrainTreeRect", ins == null ? Empty : new Vector4((float)ins.MinX - ring, (float)ins.MinY - ring,
                (float)(ins.MinX + ins.CellsX * ins.CellSize) + ring, (float)(ins.MinY + ins.CellsY * ins.CellSize) + ring));
            Shader.SetGlobalFloat("_TerrainTreeReach", 9000);
            Shader.SetGlobalFloat("_TerrainStemReach", 1e8f);
            // TS's tree shade gate with no shadow map, until the trees set theirs
            Shader.SetGlobalVector("_TerrainShadeNear", new Vector4(200, 320));
            SetSnowpack(Snowpack.snowpackState(2, SnowDay.mid, 0));
            pending = 3;
            BindDetail();
            Workers.Run(() =>
            {
                try { cover?.LoadAll(); }
                finally { Interlocked.Decrement(ref pending); } // a bad tile leaves no look, never a stuck Settled
            });
            Workers.Run(() => { try { LoadAo(p.Ao); } finally { Interlocked.Decrement(ref pending); } });
            Workers.Run(() =>
            {
                try { if (canopy != null && !canopy.Loaded) canopy.Load(); }
                finally { Interlocked.Decrement(ref pending); }
            });
        }

        static readonly int SnowCoverId = Shader.PropertyToID("_TerrainSnowCover"), SnowLeeId = Shader.PropertyToID("_TerrainSnowLee"),
            SkiedId = Shader.PropertyToID("_TerrainSkied"), SpringId = Shader.PropertyToID("_TerrainSpring"),
            SnowpackId = Shader.PropertyToID("_TerrainSnowpack");
        static Vector2 lee = new Vector2(1, 0);
        static readonly int DetailId = Shader.PropertyToID("_SnowDetail"), IceGroundId = Shader.PropertyToID("_SnowIceGround"),
            IceDayId = Shader.PropertyToID("_SnowIceDay");
        /// <summary>the snow's relief maps (<see cref="SnowDetail"/>), the same for every pack: made once a run</summary>
        static Texture2DArray detail;
        static Task<byte[][]> detailTexels;

        /// <summary>
        /// New snow on the rock (0 today's look .. 1 a powder day; it buries the rock from its edges) and the wind it falls on
        /// (pack east, north; m/s). The shader leans the drifts to its lee in its own frame, z south; a still wind keeps the
        /// last lee.
        /// </summary>
        public static void SetSnowCover(double cover, double windEast, double windNorth)
        {
            double l = Math.Sqrt(windEast * windEast + windNorth * windNorth);
            if (l > 1e-6) lee = new Vector2((float)(windEast / l), (float)(-windNorth / l));
            Shader.SetGlobalFloat(SnowCoverId, Mathf.Clamp01((float)cover));
            Shader.SetGlobalVector(SnowLeeId, lee);
        }

        /// <summary>
        /// 0 fresh corduroy .. 1 skied out (skiing wipes the corduroy and lays the old tracks), and spring snow 0..1 (wet:
        /// warmer, softer corduroy, wider tracks, less chop and fewer glints)
        /// </summary>
        public static void SetSkied(double skied, double spring = 0)
        {
            Shader.SetGlobalFloat(SkiedId, Mathf.Clamp01((float)skied));
            Shader.SetGlobalFloat(SpringId, Mathf.Clamp01((float)spring));
        }

        /// <summary>the day's part of where the snow is ice, from the snow the rider is on</summary>
        public static void SetIce(SnowWorld world)
        {
            var i = new SnowIce(world);
            Shader.SetGlobalVector(IceGroundId, new Vector4((float)i.Low, (float)i.PerHeight, (float)i.Refreeze, (float)i.Fresh));
            Shader.SetGlobalVector(IceDayId, new Vector4((float)i.Warm, (float)i.Sun,
                (float)SnowConditions.CanopySun, (float)SnowConditions.StandRefreeze));
        }

        /// <summary>the relief maps bound, or flat ones while a worker makes them</summary>
        static void BindDetail()
        {
            if (detail == null)
            {
                detail = DetailMaps(1);
                for (int k = 0; k < SnowDetail.Layers; k++) detail.SetPixelData(new byte[] { 128, 128, 128, 255 }, 0, k);
                detail.Apply(false, false);
                detailTexels = Task.Run(() => Enumerable.Range(0, SnowDetail.Layers)
                    .Select(k => SnowDetail.Make((SnowDetail.Layer)k)).ToArray());
            }
            Shader.SetGlobalTexture(DetailId, detail);
        }

        /// <summary>main thread: upload the relief maps once they are made; true when bound</summary>
        static bool DetailReady()
        {
            if (detailTexels == null) return true;
            if (!detailTexels.IsCompleted) return false;
            var texels = detailTexels.Result;
            detailTexels = null;
            UnityEngine.Object.DestroyImmediate(detail);
            detail = DetailMaps(SnowDetail.Size);
            for (int k = 0; k < SnowDetail.Layers; k++) detail.SetPixelData(texels[k], 0, k);
            detail.Apply(true, true);
            Shader.SetGlobalTexture(DetailId, detail);
            return true;
        }

        static Texture2DArray DetailMaps(int size) =>
            new Texture2DArray(size, size, SnowDetail.Layers, TextureFormat.RGBA32, size > 1, true)
        {
            wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8, name = "Snow detail",
            hideFlags = HideFlags.DontSave,
        };

        /// <summary>the season's snowpack, as the shader reads it: (base, fresh, sun, the override or -1)</summary>
        public static void SetSnowpack(SnowpackState st) =>
            Shader.SetGlobalVector(SnowpackId, new Vector4((float)st.@base, (float)st.fresh, (float)st.sun,
                st.@override.HasValue ? (float)Math.Max(0, st.@override.Value) : -1));

        /// <summary>start decoding the pack's cover levels and ao</summary>
        public static TerrainLook Begin(PackReader p) => new TerrainLook(p);

        /// <summary>main thread: upload once decoded; true when bound</summary>
        public bool Poll()
        {
            if (Ready || Volatile.Read(ref pending) > 0 || !DetailReady()) return Ready;
            var tex = new Texture[3];
            var rects = new Vector4[3] { Empty, Empty, Empty };
            for (int i = 0; i < 3; i++) // the finest three levels, coarsest first as the slots
            {
                int k = levels.Length - 3 + i;
                if (k < 0 || levels[k].Pixels == null) continue;
                var l = levels[k];
                tex[i] = CoverTexture(l);
                rects[i] = Corners(l.Rect);
            }
            cover?.ReleasePixels();
            Texture aoTex = Texture2D.whiteTexture;
            if (ao != null)
            {
                var t = new Texture2D(aoW, aoH, TextureFormat.R8, true, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4, name = "TerrainAo" };
                t.SetPixelData(ao, 0);
                t.Apply(true, true);
                aoTex = t;
                ao = null;
            }
            Bind(tex, rects, aoTex, aoRect);
            if (canopy != null && canopy.Loaded) BindStand(StandTexture(canopy), Corners(canopy.Rect));
            Ready = true;
            return true;
        }

        static void Bind(Texture[] cov, Vector4[] rects, Texture aoTex, Vector4 aoR)
        {
            for (int i = 0; i < 3; i++) Shader.SetGlobalTexture(CovIds[i], cov?[i] != null ? cov[i] : Texture2D.blackTexture);
            Shader.SetGlobalVectorArray("_TerrainCovRect", rects);
            Shader.SetGlobalTexture("_TerrainAo", aoTex);
            Shader.SetGlobalVector("_TerrainAoRect", aoR);
        }

        static Vector4 Corners(double[] r) => new Vector4((float)r[0], (float)r[1], (float)r[2], (float)r[3]);

        static void BindStand(Texture stand, Vector4 rect)
        {
            Shader.SetGlobalTexture("_SnowStand", stand);
            Shader.SetGlobalVector("_SnowStandRect", rect);
        }

        /// <summary>the canopy score a cell; no mips, since the shader reads it only near the camera</summary>
        static Texture2D StandTexture(CanopyGrid grid)
        {
            var t = new Texture2D(grid.Meta.W, grid.Meta.H, TextureFormat.R8, false, true)
            {
                wrapMode = TextureWrapMode.Clamp, name = "Snow stand",
            };
            t.SetPixelData(grid.Pixels, 0);
            t.Apply(false, true);
            return t;
        }

        /// <summary>RGBA: R far forest, G near forest (stands, else R), B rock; TS CoverLevel.load</summary>
        static Texture2D CoverTexture(CoverLevel l)
        {
            int w = l.Meta.W, h = l.Meta.H;
            byte[] px = l.Pixels, near = l.StandsPixels, o = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                int k = i * 4;
                o[k] = px[k]; o[k + 1] = near != null ? near[k] : px[k]; o[k + 2] = px[k + 2]; o[k + 3] = 255;
            }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8, name = "TerrainCover " + l.Meta.Name };
            t.SetPixelData(o, 0);
            t.Apply(true, true);
            return t;
        }

        /// <summary>the 2 m ao set averaged to 4 m, row 0 south, in one buffer over the set's tiles</summary>
        void LoadAo(MaskSet set)
        {
            if (set == null) return;
            var m = set.Meta;
            int n = m.TileSize, half = n / 2;
            int w = m.TilesX * half, h = m.TilesY * half;
            var o = new byte[w * h];
            for (int i = 0; i < o.Length; i++) o[i] = 255;
            for (int ty = 0; ty < m.TilesY; ty++)
                for (int tx = 0; tx < m.TilesX; tx++)
                {
                    string f = Path.Combine(set.Dir, $"{tx}_{ty}.png");
                    if (!File.Exists(f)) continue;
                    byte[] t = MaskSet.Decode(File.ReadAllBytes(f), n, true);
                    for (int r = 0; r < half; r++) // r: row from the tile's south edge, at 4 m
                    {
                        int a = (n - 1 - 2 * r) * n, b = a - n; // the two 2 m rows from the south (tile row 0 is north)
                        int dst = (ty * half + r) * w + tx * half;
                        for (int c = 0; c < half; c++)
                            o[dst + c] = (byte)((t[a + 2 * c] + t[a + 2 * c + 1] + t[b + 2 * c] + t[b + 2 * c + 1] + 2) >> 2);
                    }
                }
            double size = m.Res * 2;
            aoRect = new Vector4((float)m.MinX, (float)m.MinY, (float)(m.MinX + w * size), (float)(m.MinY + h * size));
            aoW = w; aoH = h; ao = o;
        }
    }
}

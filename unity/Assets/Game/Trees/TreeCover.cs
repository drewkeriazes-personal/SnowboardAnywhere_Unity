using System;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// U-46: the crown cover on the GPU for the far forest (TS coverShare.ts syncCover and CoverLevel's texture): the finest
    /// three cover levels, coarsest first, as _TreeCov0..2 with _TreeCovRect (Unity x, z), _TreeCovLod, _TreeCovB and
    /// _TreeCovBlend (Shaders/CoverShare.hlsl). R the level's forest share, G the near forest (its stands image, else R), and
    /// on a level with crowns B the drawn trees (the stands image's G). The levels and the canopy grid (FEAT-330) decode on
    /// the thread pool; <see cref="Poll"/> uploads them on the main thread. Until then the shaders read no cover data.
    /// The coarsest of those with crowns is also the terrain's 4 m map of where trees stand, for their shadows past the shade
    /// map (TS Terrain.applyCover's uTreeMap): _TerrainTreeMap, _TerrainTreeMapRect (pack m), _TerrainTreeMapSize (px) and the
    /// contract's _TerrainTreeShadowH.
    /// </summary>
    public sealed class TreeCover : IDisposable
    {
        static readonly int[] TexIds = { Shader.PropertyToID("_TreeCov0"), Shader.PropertyToID("_TreeCov1"), Shader.PropertyToID("_TreeCov2") };
        static readonly Vector4 Off = new Vector4(-1e7f, -1e7f, -1e7f + 1000, -1e7f + 1000);
        static readonly int TreeMapId = Shader.PropertyToID("_TerrainTreeMap"),
            TreeMapRectId = Shader.PropertyToID("_TerrainTreeMapRect"), TreeMapSizeId = Shader.PropertyToID("_TerrainTreeMapSize");

        readonly PackReader pack;
        readonly Task load;
        readonly Texture2D[] tex = new Texture2D[3];
        /// <summary>the cover the globals are bound for: disposing any other (a closed scene's, released late) leaves them be</summary>
        static TreeCover bound;
        /// <summary>the cover levels' pixels are kept for this</summary>
        bool holds;
        public bool Ready { get; private set; }

        TreeCover(PackReader p)
        {
            pack = p;
            bound = this;
            Bind(new Vector4[] { Off, Off, Off }, Vector3.zero, Vector3.zero, 500);
            BindTreeMap(null, Off);
            // the tree height a step toward the sun stands for, as MapPacker's cover build took it
            Shader.SetGlobalFloat("_TerrainTreeShadowH", (float)ShippedContract.Value.ShadowHeight);
            holds = p.Cover != null;
            if (holds) p.Cover.HoldPixels();
            load = Task.Run(() =>
            {
                p.Cover?.LoadAll();
                if (p.Canopy != null && !p.Canopy.Loaded) p.Canopy.Load();
            });
        }

        public static TreeCover Begin(PackReader p) => new TreeCover(p);

        /// <summary>main thread: bind once decoded; true when bound</summary>
        public bool Poll()
        {
            if (Ready || !load.IsCompleted) return Ready;
            Ready = true;
            if (load.IsFaulted) { LetGo(); Debug.LogException(load.Exception); return true; }
            var cover = pack.Cover;
            if (cover == null) return true;
            var rects = new Vector4[] { Off, Off, Off };
            Vector3 lod = Vector3.zero, hasB = Vector3.zero;
            int treeMap = -1;
            var treeMapRect = Off;
            var o = WorldFrame.Origin;
            int n = Math.Min(3, cover.Levels.Length);
            for (int i = 0; i < n; i++)
            {
                var l = cover.Levels[cover.Levels.Length - n + i];
                bool trees = l.HasTrees;
                tex[i] = Texture(l, trees);
                var r = l.Rect;
                rects[i] = new Vector4((float)(r[0] - o.x), (float)(r[1] - o.y), (float)(r[2] - o.x), (float)(r[3] - o.y));
                lod[i] = Mathf.Max(0, Mathf.Log(12 / (float)l.Meta.Res, 2)); // read the share over about 12 m round the crown
                hasB[i] = trees ? 1 : 0;
                if (trees && treeMap < 0)
                {
                    treeMap = i;
                    treeMapRect = new Vector4((float)r[0], (float)r[1], (float)r[2], (float)r[3]);
                }
            }
            LetGo();
            BindTreeMap(treeMap >= 0 ? tex[treeMap] : null, treeMapRect);
            for (int i = 0; i < 3; i++) Shader.SetGlobalTexture(TexIds[i], tex[i] != null ? tex[i] : Texture2D.blackTexture);
            bound = this;
            Bind(rects, lod, hasB, (float)cover.Meta.Blend);
            return true;
        }

        void LetGo()
        {
            if (holds) pack.Cover.ReleasePixels();
            holds = false;
        }

        static void Bind(Vector4[] rects, Vector3 lod, Vector3 hasB, float blend)
        {
            Shader.SetGlobalVectorArray("_TreeCovRect", rects);
            Shader.SetGlobalVector("_TreeCovLod", lod);
            Shader.SetGlobalVector("_TreeCovB", hasB);
            Shader.SetGlobalFloat("_TreeCovBlend", blend);
        }

        /// <summary>none: the empty rect, which the terrain treats as off, so no stale shadows after a pack switch</summary>
        static void BindTreeMap(Texture2D map, Vector4 rect)
        {
            Shader.SetGlobalTexture(TreeMapId, map != null ? map : Texture2D.blackTexture);
            Shader.SetGlobalVector(TreeMapRectId, rect);
            Shader.SetGlobalFloat(TreeMapSizeId, map != null ? map.width : 0);
        }

        /// <summary>RG (R far, G near forest), or RGBA with B the drawn trees on a level with crowns (TS CoverLevel.load)</summary>
        static Texture2D Texture(CoverLevel l, bool trees)
        {
            int w = l.Meta.W, h = l.Meta.H, k = trees ? 4 : 2;
            byte[] px = l.Pixels, near = l.StandsPixels, o = new byte[w * h * k];
            for (int i = 0; i < w * h; i++)
            {
                o[i * k] = px[i * 4]; o[i * k + 1] = near != null ? near[i * 4] : px[i * 4];
                if (trees) { o[i * k + 2] = near[i * 4 + 1]; o[i * k + 3] = 255; }
            }
            var t = new Texture2D(w, h, trees ? TextureFormat.RGBA32 : TextureFormat.RG16, true, true)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8, name = "tree cover " + l.Meta.Name, hideFlags = HideFlags.DontSave };
            t.SetPixelData(o, 0);
            t.Apply(true, true);
            return t;
        }

        /// <summary>frees the textures and, when the globals are this cover's, sets them back to no cover data</summary>
        public void Dispose()
        {
            LetGo();
            if (bound == this)
            {
                bound = null;
                Bind(new Vector4[] { Off, Off, Off }, Vector3.zero, Vector3.zero, 500);
                BindTreeMap(null, Off);
                foreach (int id in TexIds) Shader.SetGlobalTexture(id, Texture2D.blackTexture);
            }
            for (int i = 0; i < 3; i++) { if (tex[i] != null) { UnityEngine.Object.DestroyImmediate(tex[i]); tex[i] = null; } }
        }
    }
}

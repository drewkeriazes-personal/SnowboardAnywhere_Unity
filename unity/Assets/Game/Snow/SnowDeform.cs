using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// FEAT-438 (U-49): TS game/src/world/Deform.ts (FEAT-044). A square window of <see cref="size"/> metres that follows
    /// the rider, leading a little along the travel direction, is rendered straight down into a small render target: the
    /// track lanes (and later the boot prints, U-51) are drawn with a stamp shader that writes r = depression below the
    /// snow, g = snow pushed up (both m / 0.5), b = how packed, a = how worked over, Max blended. The texture holds no state: the lanes are the
    /// persistence and the fill-in. Its mipmap at about 1 m a texel is the soft sag the terrain and the ribbon add at
    /// their vertices (SnowDeform.hlsl); the sharp trench is the ribbon itself. An unchanged window over unchanged stamps
    /// is not re-rendered.
    /// Globals: _SnowDeform, _SnowDeformWin (pack metres), _SnowDeformWorldWin (Unity metres), _SnowDeformPx, and the
    /// global keyword _SNOW_DEFORM while it is on, and FEAT-152's hold (<see cref="SetHold"/>: the snow wall kept ahead
    /// of a board set down in deep powder, _SnowDeformHold and _SnowDeformHoldK).
    /// </summary>
    public sealed class SnowDeform : IDisposable
    {
        public const int DefaultSize = 64, DefaultRes = 512;
        /// <summary>the sag reads the mip whose texel is about this many metres (the terrain's near vertex spacing)</summary>
        const double SagTexel = 1;
        public const string Keyword = "_SNOW_DEFORM";
        static readonly int TexId = Shader.PropertyToID("_SnowDeform"), WinId = Shader.PropertyToID("_SnowDeformWin"),
            WorldWinId = Shader.PropertyToID("_SnowDeformWorldWin"), PxId = Shader.PropertyToID("_SnowDeformPx"), StampWinId = Shader.PropertyToID("_SnowStampWin");
        static readonly int HoldId = Shader.PropertyToID("_SnowDeformHold"), HoldKId = Shader.PropertyToID("_SnowDeformHoldK");

        static int stampVersion;
        /// <summary>a stamp source changed its geometry (an added section, a fill-in tick, a clear)</summary>
        public static void MarkDirty() => stampVersion++;

        /// <summary>
        /// What draws into the window (the track lanes; U-51's boot prints). `window` is the Unity world rect (x east, y
        /// north) being captured, for culling; draw with a shader that uses SnowDeform.hlsl's SnowStampClip and SnowStampColor.
        /// </summary>
        public interface ISource { void Stamp(CommandBuffer cmd, Rect window); }
        public readonly List<ISource> sources = new List<ISource>();

        public RenderTexture Texture { get; private set; }
        public int Resolution { get; private set; }
        /// <summary>window size (m)</summary>
        public double size = DefaultSize;
        /// <summary>the window's south-west corner in pack metres</summary>
        public double originX, originY;
        public bool enabled = true;
        double lastX = double.NaN, lastY = double.NaN;
        int lastVersion = -1;
        readonly CommandBuffer cmd = new CommandBuffer { name = "SnowDeform" };

        public SnowDeform(int res = DefaultRes, double size = DefaultSize) => Configure(res, size);

        /// <summary>texture size (px) and window size (m): TS High 512 / 64, Medium 256 / 48</summary>
        public void Configure(int res, double size)
        {
            this.size = size;
            lastVersion = -1;
            if (Texture != null && Resolution == res) return;
            Drop();
            Resolution = res;
            Texture = new RenderTexture(res, res, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
            {
                name = "snow deformation", useMipMap = true, autoGenerateMips = false,
                filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp,
            };
            Texture.Create();
        }

        /// <summary>
        /// Place the window round the rider (pack x, y and velocity) and render the stamps into it. The centre leads the
        /// rider by up to a third of the window along the travel direction; the corner snaps to whole texels so the texture
        /// does not swim.
        /// </summary>
        public void Update(double x, double y, double vx, double vy)
        {
            if (!enabled) { SetWindow(0); Shader.DisableKeyword(Keyword); lastVersion = -1; return; }
            Shader.EnableKeyword(Keyword);
            double h = size / 2, texel = size / Resolution, sp = Math.Sqrt(vx * vx + vy * vy);
            double lead = size / 3 * Math.Min(1, sp / 10);
            double cx = x + (sp > 0.1 ? vx / sp * lead : 0), cy = y + (sp > 0.1 ? vy / sp * lead : 0);
            originX = Math.Floor((cx - h) / texel) * texel; originY = Math.Floor((cy - h) / texel) * texel;
            SetWindow(1);
            if (originX == lastX && originY == lastY && stampVersion == lastVersion) return;
            lastX = originX; lastY = originY; lastVersion = stampVersion;
            Capture();
        }

        /// <summary>render the stamps into the window as it stands (Update calls it when something changed)</summary>
        public void Capture()
        {
            cmd.Clear();
            Record(cmd);
            Graphics.ExecuteCommandBuffer(cmd);
        }

        /// <summary>append one capture to `c` (checks record many into one buffer to time the GPU work)</summary>
        public void Record(CommandBuffer c)
        {
            var o = WorldFrame.Origin;
            var win = new Rect((float)(originX - o.x), (float)(originY - o.y), (float)size, (float)size);
            c.BeginSample("SnowDeform");
            c.SetRenderTarget(Texture);
            c.ClearRenderTarget(false, true, Color.clear);
            c.SetGlobalVector(StampWinId, new Vector4(win.x, win.y, (float)(1 / size), 0));
            foreach (var s in sources) s.Stamp(c, win);
            c.GenerateMips(Texture);
            c.EndSample("SnowDeform");
        }

        /// <summary>the globals the terrain and the ribbon read (SnowDeform.hlsl)</summary>
        void SetWindow(float strength)
        {
            var o = WorldFrame.Origin;
            float inv = (float)(1 / size);
            Shader.SetGlobalTexture(TexId, Texture);
            Shader.SetGlobalVector(PxId, new Vector4(1f / Resolution, (float)(size / Resolution), (float)Math.Max(0, Math.Log(Resolution / size * SagTexel, 2)), 0));
            Shader.SetGlobalVector(WinId, new Vector4((float)originX, (float)originY, inv, strength));
            Shader.SetGlobalVector(WorldWinId, new Vector4((float)(originX - o.x), (float)(originY - o.y), inv, strength));
        }

        /// <summary>
        /// FEAT-152 (TS setDeformHold): hold back the sag ahead of and beside the board set down in deep powder by `k` (0..1,
        /// 0 off). `x, y` the board's centre and `fx, fy` its travel direction (pack, unit).
        /// </summary>
        public static void SetHold(double x, double y, double fx, double fy, double k)
        {
            var o = WorldFrame.Origin;
            Shader.SetGlobalVector(HoldId, new Vector4((float)(x - o.x), (float)(y - o.y), (float)fx, (float)fy));
            Shader.SetGlobalFloat(HoldKId, (float)k);
        }

        public void Dispose()
        {
            Shader.SetGlobalFloat(HoldKId, 0);
            Shader.SetGlobalVector(WinId, Vector4.zero);
            Shader.SetGlobalVector(WorldWinId, Vector4.zero);
            Shader.DisableKeyword(Keyword);
            Drop();
            cmd.Release();
        }

        void Drop()
        {
            if (Texture == null) return;
            Texture.Release();
            if (Application.isPlaying) UnityEngine.Object.Destroy(Texture); else UnityEngine.Object.DestroyImmediate(Texture);
            Texture = null;
        }
    }
}

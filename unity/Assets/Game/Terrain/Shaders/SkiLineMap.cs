using System;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.Terrain
{
    /// <summary>
    /// The pack's ski lines for the terrain shader (TerrainSkiLines.hlsl), ridden on <see cref="Workers"/> once a resort and
    /// uploaded on the main thread. A pack without mid heights or a surface mask, or a bake that fails, has none.
    /// </summary>
    public sealed class SkiLineMap : IDisposable
    {
        /// <summary>s: the lines come in over this, so they do not pop</summary>
        const float ComeIn = 1;
        /// <summary>m: a groove's depth on old snow, and what a powder day adds</summary>
        const double OldDepth = 0.1, PowderDepth = 0.25;
        static readonly int CellsId = Shader.PropertyToID("_SkiLineCells"), PointsId = Shader.PropertyToID("_SkiLinePoints"),
            AtId = Shader.PropertyToID("_SkiLineAt"), DayId = Shader.PropertyToID("_SkiLineDay");
        /// <summary>whose lines the shader has: the next resort's terrain may be up before the last one's is gone</summary>
        static SkiLineMap _bound;
        /// <summary>the ranks that show and the depth, and how much of that is in yet</summary>
        static Vector4 _day;
        static float _in;

        readonly PackReader _pack;
        Texture2D _cells, _points;
        /// <summary>the baked lines, until they are uploaded</summary>
        SkiLineGrid _grid;
        bool _begun, _drawn;
        volatile bool _baked, _closed;

        /// <summary>the lines are drawn, or there are none to wait for</summary>
        public bool Ready { get; private set; }

        public SkiLineMap(PackReader pack)
        {
            _pack = pack;
            _bound = this;
            _in = 0;
            Clear();
            Ready = pack.Mid == null || pack.Mask == null;
        }

        /// <summary>The lines ridden between two shares of the day, 0 to 1, and the new snow they are cut in, 0 to 1.</summary>
        public static void SetDay(double from, double to, double newSnow)
        {
            _day = new Vector4((float)from, (float)to, (float)(OldDepth + PowderDepth * newSnow));
            PushDay();
        }

        static void PushDay() => Shader.SetGlobalVector(DayId, new Vector4(_day.x, _day.y, _day.z * _in));

        /// <summary>
        /// main thread, once a frame after the ground and the cover levels are in: the first asks for the bake, one after it
        /// is done uploads it
        /// </summary>
        public void Frame(float dt)
        {
            if (_bound == this && _drawn && _in < 1)
            {
                _in = Application.isPlaying ? Mathf.MoveTowards(_in, 1, dt / ComeIn) : 1; // a still waits for nothing
                PushDay();
            }
            if (Ready) return;
            if (!_begun)
            {
                _begun = true;
                Workers.Run(Bake);
            }
            if (!_baked) return;
            Ready = true;
            var grid = _grid;
            _grid = null;
            if (grid == null || _bound != this) return;
            _points = Upload(SkiLineGrid.PointsWide, grid.Points, "Ski line points");
            _cells = Upload(grid.Width, grid.Cells, "Ski line cells");
            Shader.SetGlobalTexture(PointsId, _points);
            Shader.SetGlobalTexture(CellsId, _cells);
            Shader.SetGlobalVector(AtId, new Vector4((float)grid.MinX, (float)grid.MinY, grid.Width, grid.Height));
            _drawn = true;
            if (!Application.isPlaying) Frame(0);
        }

        /// <summary>a worker: lines that fail are logged and left out, and the terrain goes on without them</summary>
        void Bake()
        {
            try
            {
                var ground = _closed ? null : SkiLineGround.Read(_pack);
                if (ground != null && !_closed) _grid = SkiLineGrid.Of(SkiLineRider.Day(ground));
            }
            catch (Exception e) { Debug.LogException(e); }
            finally { _baked = true; }
        }

        static Texture2D Upload(int width, float[] texels, string name)
        {
            var t = new Texture2D(width, texels.Length / 4 / width, TextureFormat.RGBAFloat, false, true)
            { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, name = name, hideFlags = HideFlags.DontSave };
            t.SetPixelData(texels, 0);
            t.Apply(false, true);
            return t;
        }

        static void Clear()
        {
            Shader.SetGlobalVector(AtId, Vector4.zero);
            Shader.SetGlobalTexture(CellsId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(PointsId, Texture2D.blackTexture);
        }

        /// <summary>the resort is closed: a bake still running is dropped, and the shader lets go of the lines</summary>
        public void Dispose()
        {
            _closed = true;
            Ready = true;
            if (_bound == this)
            {
                _bound = null;
                Clear();
            }
            Free(_cells);
            Free(_points);
        }

        static void Free(Texture2D t)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(t); else UnityEngine.Object.DestroyImmediate(t);
        }
    }
}

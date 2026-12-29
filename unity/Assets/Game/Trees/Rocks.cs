using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// Port of game/src/world/Rocks.ts: the pack's rocks streamed a cell at a time. Each rock is one of four noise-pushed
    /// low-poly variants, sunk into the ground and tilted halfway between the slope and upright, so on a steep face it is
    /// buried uphill and stands out downhill like a step in the outcrop. Its collider is fit to what is drawn above the
    /// snow (<see cref="RockShape"/>). The cells go to an <see cref="IInstanceSink"/> (TreeRenderer) as an extra kit per
    /// variant and are drawn with the terrain's rock surface (Shaders/Rocks.shader).
    /// Engine-free; Rocks.Unity.cs gives it the Unity log, the snow cap's shader global, and the rocks' meshes and material.
    /// </summary>
    public sealed partial class Rocks
    {
        /// <summary>cells are kept in the box this far (m) round the two points</summary>
        const double Radius = 2500;

        readonly PackStream _stream;
        readonly DemGround _ground;
        readonly IInstanceSink _sink;
        readonly ColliderFeed _feed;
        readonly RecordCells _cells;
        readonly HashSet<RecordCell> _placed = new HashSet<RecordCell>();
        /// <summary>placed in another season's snow: each keeps its rocks until its turn to be placed again</summary>
        readonly HashSet<RecordCell> _stale = new HashSet<RecordCell>();
        SnowpackState _snow;

        /// <summary>cells in range still being read, waiting for the ground under them, or not placed yet</summary>
        public int Pending { get; private set; }
        public int PlacedCells => _placed.Count;
        /// <summary>the snow caps' growth, 0 to 1 (NaN passes through, as Unity's Clamp01 lets it)</summary>
        public double SnowCap { get; private set; }
        /// <summary>the lee the caps favour, a unit vector in the shader's three.js frame: x east, z south</summary>
        public double LeeX { get; private set; } = 1;
        public double LeeZ { get; private set; }

        /// <param name="sink">draws the rocks; null draws none (colliders only)</param>
        /// <param name="feed">takes the colliders; null fits none (a still, the menu)</param>
        /// <param name="logError">where a rock cell that fails to read is reported, on a worker thread</param>
        public Rocks(PackStream stream, DemGround ground, IInstanceSink sink, ColliderFeed feed, Action<string> logError)
        {
            _stream = stream; _ground = ground; _sink = sink; _feed = feed;
            _cells = new RecordCells(stream.Reader, "rocks", stream.Reader.Meta.Instances?.RockCells, logError);
            SetSnow(0, 0, 0);
        }

        /// <summary>
        /// Grow the snow caps (0 the day's caps, 1 a storm's) toward the lee of the wind (pack east, north); a still wind
        /// keeps the last lee.
        /// </summary>
        public void SetSnow(double amount, double windEast, double windNorth)
        {
            double l = Math.Sqrt(windEast * windEast + windNorth * windNorth);
            // the shader works in the three.js frame: z is south
            if (l > 1e-6) { LeeX = windEast / l; LeeZ = -windNorth / l; }
            SnowCap = Math.Max(0, Math.Min(1, amount));
            ShowSnow();
        }

        /// <summary>
        /// The day's snowpack, whose settled part the rocks stand in (none until this is called): most are under a mid-winter's.
        /// A change places the cells again, one a frame; new snow is left to the caps.
        /// </summary>
        public void SetSnowpack(SnowpackState day)
        {
            if (_snow != null && Snowpack.SameSettled(_snow, day)) return;
            _snow = Snowpack.Settled(day);
            _stale.UnionWith(_placed);
        }

        /// <summary>hands <see cref="SnowCap"/> and the lee to the rocks' shader</summary>
        partial void ShowSnow();

        /// <summary>
        /// Per frame: keep the cells in the box round (x, y) and (ax, ay) (pack m), drop the rest with their colliders, and
        /// place one cell whose records and ground are in.
        /// </summary>
        public void Update(double x, double y, double ax, double ay)
        {
            if (_cells.Grid == null) return;
            var (cx0, cy0, cx1, cy1) = _cells.Range(
                Math.Min(x, ax) - Radius, Math.Min(y, ay) - Radius, Math.Max(x, ax) + Radius, Math.Max(y, ay) + Radius);
            _cells.Drop(c => c.Cx < cx0 || c.Cx > cx1 || c.Cy < cy0 || c.Cy > cy1, Dropped);
            int pending = 0;
            bool placedOne = false;
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    var c = _cells.Want(cx, cy);
                    var records = c.Records;
                    if (records != null && (records.Length == 0 || (_placed.Contains(c) && !_stale.Contains(c)))) continue;
                    // the height tiles are asked for even while another cell takes this frame's placing
                    bool ready = records != null && GroundIn(c) && (_sink == null || _sink.Ready);
                    if (ready && !placedOne) { Place(c, records); placedOne = true; }
                    else pending++;
                }
            Pending = pending;
        }

        /// <summary>
        /// Whether the two coarsest height sets have their tiles under the cell, asking for them if not: a rock is never
        /// placed on the floor of the pack's range with a flat normal. The fine tiles are not waited for: far rocks sit on
        /// the coarser ground, as in TS. The colliders go in once these are; the drawing also waits for the terrain drawn under
        /// the cell (the sink's ground rect, TreeRenderer.GroundReady), as TS shows a loaded cell only then.
        /// </summary>
        bool GroundIn(RecordCell c)
        {
            var sets = _stream.Reader.Sets;
            double cs = _cells.Grid.CellSize;
            bool all = true;
            for (int i = Math.Max(0, sets.Length - 2); i < sets.Length; i++)
                all &= _stream.Request(sets[i], c.MinX, c.MinY, c.MinX + cs, c.MinY + cs);
            return all;
        }

        void Place(RecordCell c, float[] records)
        {
            var rocks = Array.FindAll(RockPlacer.Place(records, _ground, _feed != null, _snow), r => !r.Buried);
            if (_stale.Remove(c)) _feed?.Drop(c);
            // the cell is the colliders' owner: a later visit is a new cell, so nothing is ever added twice
            foreach (var r in rocks)
                if (r.Solid) _feed.Cylinder(c, r.Fit.X, r.Fit.Y, r.Fit.Radius, r.Fit.Base, r.Fit.Top, r.Fit.Wall ? 0 : 1, r.Fit.Ground);
            _placed.Add(c);
            if (_sink == null) return;
            var data = new TreeGpu[rocks.Length];
            var bounds = new InstanceBounds();
            for (int i = 0; i < rocks.Length; i++)
            {
                data[i] = Stage(rocks[i]);
                float r = (float)(rocks[i].Size * MeshReach);
                var p = data[i].Pos;
                var reach = new InstanceBounds(new Float3(p.X - r, p.Y - r, p.Z - r), new Float3(p.X + r, p.Y + r, p.Z + r));
                if (i == 0) bounds = reach; else bounds.Encapsulate(reach);
            }
            double cs = _cells.Grid.CellSize;
            _sink.Put((InstanceLayer.Rock, c.Cx, c.Cy), data, bounds, new[] { c.MinX, c.MinY, c.MinX + cs, c.MinY + cs });
        }

        void Dropped(RecordCell c)
        {
            if (!_placed.Remove(c)) return;
            _stale.Remove(c);
            _feed?.Drop(c);
            _sink?.Remove((InstanceLayer.Rock, c.Cx, c.Cy));
        }

        // ---------------------------------------------------------------- the GPU side

        /// <summary>a rock's reach from its centre, in sizes: the unit mesh's 0.61 times the widest scale, 2</summary>
        const double MeshReach = 1.25;
        /// <summary>the tint's range in the instance: a byte from this, this wide (Rocks.shader)</summary>
        const double TintLow = 0.8, TintSpan = 0.45;

        /// <summary>
        /// A rock as an extra kit's instance (Rocks.shader RockPosition): its sunk centre, its size as the height, its type in
        /// the variant bits, its yaw (three.js, unlike a tree's), its mesh variant as the kit, and the half tilt's x and z
        /// as two signed 16-bit shares.
        /// </summary>
        static TreeGpu Stage(in PlacedRock r)
        {
            uint type = r.Type == 0 ? 0u : r.Type == 1 ? 1u : 2u;
            static uint Tone(double c) => TreeGpu.Quantize(c - TintLow, TintSpan);
            uint tint = Tone(r.TintR) | Tone(r.TintG) << 8 | Tone(r.TintB) << 16;
            uint tilt = Snorm16(r.TiltX) | Snorm16(r.TiltZ) << 16;
            var centre = WorldFrame.Point(r.X, r.Y, r.Z - r.Sink - r.Size * RockShape.SinkOf(r.Type));
            return TreeGpu.Extra(centre, r.Size, 0, r.Yaw / (2 * Math.PI), type, r.Variant, tint, tilt);
        }

        static uint Snorm16(double v) => (uint)(ushort)(short)Math.Round(Math.Max(-1, Math.Min(1, v)) * 32767);
    }
}

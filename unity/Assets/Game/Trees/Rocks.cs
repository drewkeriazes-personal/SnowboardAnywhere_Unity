using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// Port of game/src/world/Rocks.ts: the pack's rocks streamed a cell at a time. Each rock is one of four noise-pushed
    /// low-poly variants, sunk into the ground and tilted halfway between the slope and upright, so on a steep face it is
    /// buried uphill and stands out downhill like a step in the outcrop. Its collider is fit to what is drawn above the
    /// snow (<see cref="RockShape"/>). The cells go to <see cref="TreeRenderer"/> as an extra kit per variant and are
    /// drawn with the terrain's rock surface (Shaders/Rocks.shader).
    /// </summary>
    public sealed class Rocks
    {
        /// <summary>cells are kept in the box this far (m) round the two points</summary>
        const double Radius = 2500;
        static readonly int SnowId = Shader.PropertyToID("_RockSnow");

        readonly PackStream _stream;
        readonly DemGround _ground;
        readonly TreeRenderer _trees;
        readonly ColliderFeed _feed;
        readonly RecordCells _cells;
        readonly HashSet<RecordCell> _placed = new HashSet<RecordCell>();
        Vector2 _lee = new Vector2(1, 0);

        /// <summary>cells in range still being read, waiting for the ground under them, or not placed yet</summary>
        public int Pending { get; private set; }
        public int PlacedCells => _placed.Count;

        /// <param name="trees">draws the rocks; null draws none (colliders only)</param>
        /// <param name="feed">takes the colliders; null fits none (a still, the menu)</param>
        public Rocks(PackStream stream, DemGround ground, TreeRenderer trees, ColliderFeed feed)
        {
            _stream = stream; _ground = ground; _trees = trees; _feed = feed;
            _cells = new RecordCells(stream.Reader, "rocks", stream.Reader.Meta.Instances?.RockCells);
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
            if (l > 1e-6) _lee = new Vector2((float)(windEast / l), (float)(-windNorth / l));
            Shader.SetGlobalVector(SnowId, new Vector3(Mathf.Clamp01((float)amount), _lee.x, _lee.y));
        }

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
                    if (records != null && (records.Length == 0 || _placed.Contains(c))) continue;
                    // the height tiles are asked for even while another cell takes this frame's placing
                    bool ready = records != null && GroundIn(c) && (_trees == null || _trees.Ready);
                    if (ready && !placedOne) { Place(c, records); placedOne = true; }
                    else pending++;
                }
            Pending = pending;
        }

        /// <summary>
        /// Whether the two coarsest height sets have their tiles under the cell, asking for them if not: a rock is never
        /// placed on the floor of the pack's range with a flat normal. The fine tiles are not waited for: far rocks sit on
        /// the coarser ground, as in TS. The colliders go in once these are; the drawing also waits for the terrain drawn under
        /// the cell (TreeRenderer.GroundReady), as TS shows a loaded cell only then.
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
            var rocks = RockPlacer.Place(records, _ground, _feed != null);
            // the cell is the colliders' owner: a later visit is a new cell, so nothing is ever added twice
            foreach (var r in rocks)
                if (r.Solid) _feed.Cylinder(c, r.Fit.X, r.Fit.Y, r.Fit.Radius, r.Fit.Base, r.Fit.Top, r.Fit.Wall ? 0 : 1, r.Fit.Ground);
            _placed.Add(c);
            if (_trees == null) return;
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
            _trees.Put((InstanceLayer.Rock, c.Cx, c.Cy), data, bounds, new[] { c.MinX, c.MinY, c.MinX + cs, c.MinY + cs });
        }

        void Dropped(RecordCell c)
        {
            if (!_placed.Remove(c)) return;
            _feed?.Drop(c);
            _trees?.Remove((InstanceLayer.Rock, c.Cx, c.Cy));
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
            var centre = WorldFrame.Point(r.X, r.Y, r.Z - r.Size * RockShape.SinkOf(r.Type));
            return TreeGpu.Extra(centre, r.Size, 0, r.Yaw / (2 * Math.PI), type, r.Variant, tint, tilt);
        }

        static uint Snorm16(double v) => (uint)(ushort)(short)Math.Round(Math.Max(-1, Math.Min(1, v)) * 32767);

        /// <summary>the rock material: the terrain's rock photo textures on the rocks' shader</summary>
        public static Material Material(Shader shader, Material terrain)
        {
            var m = new Material(shader);
            if (terrain != null)
                foreach (string tex in new[] { "_RockAlb", "_RockNrm" }) m.SetTexture(tex, terrain.GetTexture(tex));
            return m;
        }

        /// <summary>
        /// The four variants as meshes, kept in the three.js frame (the shader flips z after placing), so each face's
        /// winding is turned for Unity; the colour is the baked shade.
        /// </summary>
        public static Mesh[] Meshes()
        {
            var o = new Mesh[RockShape.Variants];
            for (int v = 0; v < o.Length; v++)
            {
                var src = RockShape.Variant(v);
                int n = src.Shade.Length;
                var pos = new Vector3[n]; var col = new Color[n]; var idx = new int[n];
                for (int i = 0; i < n; i++)
                {
                    pos[i] = new Vector3(src.Positions[i * 3], src.Positions[i * 3 + 1], src.Positions[i * 3 + 2]);
                    col[i] = new Color(src.Shade[i], src.Shade[i], src.Shade[i], 1);
                    idx[i] = i % 3 == 0 ? i : i % 3 == 1 ? i + 1 : i - 1;
                }
                var m = new Mesh { name = $"rock {v}", hideFlags = HideFlags.DontSave };
                m.SetVertices(pos); m.SetColors(col);
                m.SetIndices(idx, MeshTopology.Triangles, 0);
                m.UploadMeshData(true);
                o[v] = m;
            }
            return o;
        }
    }
}

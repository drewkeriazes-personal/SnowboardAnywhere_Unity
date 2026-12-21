using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Trees.Kit;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// Port of game/src/world/Shrubs.ts: the shrubs and understory (willow, juniper, sagebrush, young conifers, Gambel
    /// oak) within about 300 m of the camera, buried by the snowpack. The terrain is the snow surface, so each shrub is
    /// sunk by the snowpack depth at its spot (the season, its height and aspect, the new snow, +-10 % a shrub for
    /// drifting) and only what stands above it is drawn (<see cref="ShrubKit.Bury"/>). The shrubs in reach are gathered
    /// again every 25 m of movement or when the snowpack changes, and go to an <see cref="IInstanceSink"/> (TreeRenderer)
    /// as extra kits; the shrub band (<see cref="Band"/>) dithers them out over the last few metres.
    /// Physics: a young conifer standing 1.5 m or more above the snow is a trunk like a tree's; the rest is brush, ridden
    /// through and over, a little slower. Both follow the burial.
    /// Engine-free; Shrubs.Unity.cs gives it the shipped species rule, the Unity log and the band's shader global.
    /// </summary>
    public sealed partial class Shrubs
    {
        /// <summary>the reach at full tree density (m), and the trees' near radius it scales with</summary>
        const double FullReach = 300, FullNearRadius = 1500;
        /// <summary>gather again after the camera has moved this far (m)</summary>
        const double Margin = 25;
        /// <summary>gather again this many updates (about 0.5 s) after a gather left shrubs waiting for their fine tile</summary>
        const int RetryFrames = 30;
        const int NoRetry = int.MaxValue;
        /// <summary>cells are read within the reach plus this (m), and dropped past twice it</summary>
        const double LoadPad = 200;
        /// <summary>a shrub is drawn only when this much of it (m) shows above the snow</summary>
        public const double MinShow = 0.04;
        /// <summary>a young conifer standing this tall above the snow (m) is a trunk to hit, not brush</summary>
        const double TrunkHeight = 1.5;
        /// <summary>brush this low above the snow (m) is not felt</summary>
        const double BrushMin = 0.1;
        /// <summary>the aspect is taken from a difference this wide (m): the slope the snow lies on, not the 1 m bumps</summary>
        const double AspectStep = 4;
        /// <summary>a collider entry's top (and a trunk's base) while the shrub is under the snow</summary>
        const float Off = -1e9f;
        /// <summary>the drift height's range in the instance (TreeNear.shader SHRUB_DRIFT_MAX)</summary>
        const double DriftMax = 0.255;
        static readonly (int, int, int) Slot = (InstanceLayer.Shrub, 0, 0);

        /// <summary>what a loaded cell's shrubs draw as, the ground resolved under each, and the colliders made so far</summary>
        sealed class Cell
        {
            public ShrubLook[] Look;
            /// <summary>the snow surface under each (m, NaN until its fine tile is in), its aspect weights and the stand over it</summary>
            public double[] Ground, South, North, Stand;
            /// <summary>collider entries, made the first time a shrub stood out of the snow at a gather (null: none yet)</summary>
            public float[][] Trunk, Brush;
        }

        readonly PackReader _pack;
        readonly SpeciesRule _species;
        readonly DemGround _ground;
        readonly IInstanceSink _sink;
        readonly ColliderFeed _feed;
        readonly RecordCells _cells;
        readonly Dictionary<RecordCell, Cell> _loaded = new Dictionary<RecordCell, Cell>();
        readonly List<TreeGpu> _staged = new List<TreeGpu>();
        readonly double[] _aspect = new double[2];
        double _reach = FullReach, _atX = double.NaN, _atY = double.NaN;
        bool _dirty = true;
        int _retry = NoRetry;

        /// <summary>the trees' near radius (m; 1500 at full density): the reach scales with it</summary>
        public double NearRadius = FullNearRadius;
        /// <summary>cells in range still being read</summary>
        public int Pending { get; private set; }
        public int LoadedCells => _loaded.Count;
        /// <summary>after the last gather: shrubs staged for drawing, shrubs in reach but under the snow, and gathers so far</summary>
        public int Drawn { get; private set; }
        public int Buried { get; private set; }
        /// <summary>after the last gather: shrubs in reach still waiting for their fine tile (on the pack's z, no colliders)</summary>
        public int Unresolved { get; private set; }
        public int Gathers { get; private set; }
        public SnowpackState Snowpack { get; private set; } = Sim.Snowpack.snowpackState(2, SnowDay.mid, 0);
        /// <summary>the shrub band's edges (Unity m from the camera): drawn fully to Near, dithered out by Far</summary>
        public (float Near, float Far) Band { get; private set; }

        /// <param name="sink">draws the shrubs; null draws none (colliders only)</param>
        /// <param name="feed">takes the colliders; null makes none (a still, the menu)</param>
        /// <param name="species">the shipped contract's species rule, which a record's look is read with</param>
        /// <param name="logError">where a shrub cell file that fails to read is reported, on a worker thread</param>
        public Shrubs(PackReader pack, DemGround ground, IInstanceSink sink, ColliderFeed feed, SpeciesRule species, Action<string> logError)
        {
            _pack = pack; _ground = ground; _sink = sink; _feed = feed; _species = species;
            _cells = new RecordCells(pack, "shrubs", pack.Meta.Instances?.ShrubCells, logError);
            SetBand();
        }

        /// <summary>the day's snowpack; the shrubs are buried again when it has changed by a couple of centimetres</summary>
        public void SetSnowpack(SnowpackState st)
        {
            if (!Changed(Snowpack, st)) return;
            Snowpack = st;
            _dirty = true;
        }

        /// <summary>whether two snowpacks would bury the shrubs differently enough to redo them (about 2 cm)</summary>
        static bool Changed(SnowpackState a, SnowpackState b)
        {
            if (a.@override.HasValue != b.@override.HasValue) return true;
            if (a.@override.HasValue) return Math.Abs(a.@override.Value - b.@override.Value) > 0.005;
            return Math.Abs(a.@base - b.@base) > 0.015 || Math.Abs(a.fresh - b.fresh) > 0.02 || a.sun != b.sun;
        }

        static double FadeWidth(double edge) => Math.Max(10, edge * 0.05);

        void SetBand()
        {
            float f = (float)(FadeWidth(_reach) / 2);
            Band = ((float)_reach - f, (float)_reach + f);
            ShowBand();
        }

        /// <summary>hand <see cref="Band"/> to the shaders</summary>
        partial void ShowBand();

        /// <summary>
        /// Per frame: read the cells round the camera and the second point (pack m), drop the ones left behind, and gather
        /// again when something changed, the camera has moved, or shrubs were waiting for their ground.
        /// </summary>
        public void Update(double camX, double camY, double ax, double ay)
        {
            var grid = _cells.Grid;
            if (grid == null || !(grid.ShrubCount > 0)) return;
            double reach = FullReach * Math.Max(0.4, Math.Min(1, NearRadius / FullNearRadius));
            if (Math.Abs(reach - _reach) > 1) { _reach = reach; SetBand(); _dirty = true; }
            double load = _reach + LoadPad, drop = load + LoadPad;
            double Near(int cx, int cy) => Math.Min(_cells.Distance(cx, cy, camX, camY), _cells.Distance(cx, cy, ax, ay));
            var (cx0, cy0, cx1, cy1) = _cells.Range(
                Math.Min(camX, ax) - load, Math.Min(camY, ay) - load, Math.Max(camX, ax) + load, Math.Max(camY, ay) + load);
            int pending = 0;
            for (int cy = cy0; cy <= cy1; cy++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    if (Near(cx, cy) > load) continue;
                    var c = _cells.Want(cx, cy);
                    if (c.Records == null) pending++;
                    else if (!_loaded.ContainsKey(c)) { _loaded.Add(c, Prepare(c.Records, _species)); _dirty = true; }
                }
            // hysteresis: a cell stays until it is the load pad again past where it was read
            _cells.Drop(c => Near(c.Cx, c.Cy) >= drop, Dropped);
            Pending = pending;
            double mx = camX - _atX, my = camY - _atY;
            if (_dirty || !(mx * mx + my * my <= Margin * Margin) || (_retry != NoRetry && --_retry <= 0)) Gather(camX, camY);
        }

        static Cell Prepare(float[] d, SpeciesRule species)
        {
            int n = d.Length / PackReader.RecordFloats;
            var c = new Cell
            {
                Look = new ShrubLook[n], Ground = new double[n], South = new double[n], North = new double[n], Stand = new double[n],
                Trunk = new float[n][], Brush = new float[n][],
            };
            for (int i = 0; i < n; i++)
            {
                int o = i * PackReader.RecordFloats;
                c.Look[i] = ShrubKit.Look(species, d[o], d[o + 1], d[o + 3], d[o + 4], d[o + 5]);
                c.Ground[i] = double.NaN;
            }
            return c;
        }

        void Dropped(RecordCell c)
        {
            if (!_loaded.Remove(c)) return;
            _feed?.Drop(c);
            _dirty = true;
        }

        /// <summary>
        /// The snow surface and its aspect under shrub i: inside the fine set only once its tile is in (it stays NaN until
        /// then), outside it from the coarser sets at once.
        /// </summary>
        void Resolve(Cell c, int i, double x, double y)
        {
            var fine = _pack.Fine;
            if (fine != null && fine.Contains(x, y) && double.IsNaN(fine.Sample(x, y))) return;
            c.Ground[i] = _ground.terrainHeight(x, y);
            const double e = AspectStep;
            double nx = -(_ground.demHeight(x + e, y) - _ground.demHeight(x - e, y)) / (2 * e);
            double ny = -(_ground.demHeight(x, y + e) - _ground.demHeight(x, y - e)) / (2 * e);
            double l = Geom2D.Length(nx, ny, 1);
            Sim.Snowpack.aspectOf(nx / l, ny / l, _aspect);
            c.South[i] = _aspect[0]; c.North[i] = _aspect[1];
            c.Stand[i] = _ground.StandAt(x, y);
        }

        /// <summary>stage the shrubs within reach of (x, y), buried by the snowpack, and set their colliders</summary>
        void Gather(double x, double y)
        {
            _atX = x; _atY = y; _dirty = false;
            Gathers++;
            double r = _reach + FadeWidth(_reach) / 2 + Margin, r2 = r * r;
            _staged.Clear();
            var bounds = new InstanceBounds();
            int buried = 0, unresolved = 0;
            var snow = Snowpack;
            foreach (var kv in _loaded)
            {
                var rc = kv.Key; var c = kv.Value; var d = rc.Records;
                if (_cells.Distance(rc.Cx, rc.Cy, x, y) > r) continue;
                for (int i = 0; i < c.Look.Length; i++)
                {
                    int o = i * PackReader.RecordFloats;
                    double sx = d[o], sy = d[o + 1], ex = sx - x, ey = sy - y;
                    if (ex * ex + ey * ey > r2) continue;
                    if (double.IsNaN(c.Ground[i])) Resolve(c, i, sx, sy);
                    bool resolved = !double.IsNaN(c.Ground[i]);
                    if (!resolved) unresolved++;
                    // unresolved: drawn on the pack's z, without colliders, until its tile is in
                    double gz = resolved ? c.Ground[i] : d[o + 2], h = d[o + 3];
                    var look = c.Look[i];
                    // one depth everywhere is exactly that: no drift jitter
                    double jitter = snow.@override.HasValue ? 1 : look.Jitter;
                    double depth = Sim.Snowpack.snowpackDepth(snow, gz, c.South[i], c.North[i], c.Stand[i]) * jitter;
                    double above = h - depth;
                    var bury = ShrubKit.Bury(look.Kind, h, depth);
                    if (_feed != null && resolved) SetColliders(rc, c, i, sx, sy, gz, h, above);
                    if (bury.Visible < MinShow) { buried++; continue; }
                    var foot = WorldFrame.Point(sx, sy, gz + bury.Visible - h);
                    _staged.Add(Stage(foot, h, look, bury));
                    float half = (float)look.Crown * 1.5f;
                    var reach = new InstanceBounds(new Float3(foot.X - half, foot.Y, foot.Z - half),
                        new Float3(foot.X + half, foot.Y + (float)h, foot.Z + half));
                    if (_staged.Count == 1) bounds = reach; else bounds.Encapsulate(reach);
                }
            }
            Drawn = _staged.Count;
            Buried = buried;
            Unresolved = unresolved;
            _retry = unresolved > 0 ? RetryFrames : NoRetry;
            if (_sink == null) return;
            if (_sink.Ready) _sink.Put(Slot, _staged.ToArray(), bounds);
            else _dirty = true; // the kit is still building: stage again once it can take them
        }

        /// <summary>
        /// Shrub i's colliders for what stands `above` the snow (m): a tall young conifer's trunk, else brush. Each is made
        /// the first time it stands out, then switched off and on in place.
        /// </summary>
        void SetColliders(RecordCell owner, Cell c, int i, double x, double y, double gz, double h, double above)
        {
            var look = c.Look[i];
            bool young = look.Kind == ShrubKit.YoungConifer, trunkUp = young && above >= TrunkHeight;
            if (young)
            {
                if (c.Trunk[i] == null && trunkUp) c.Trunk[i] = _feed.Cylinder(owner, x, y, Math.Max(0.12, h * 0.02), gz - 1, gz + above);
                var t = c.Trunk[i];
                if (t != null) { t[3] = trunkUp ? (float)(gz - 1) : Off; t[4] = trunkUp ? (float)(gz + above) : Off; }
            }
            bool brushUp = !trunkUp && above > BrushMin;
            if (c.Brush[i] == null && brushUp)
                c.Brush[i] = _feed.Brush(owner, x, y, look.Crown * 0.85, gz + above, ShrubKit.Kinds[look.Kind].Brush);
            var b = c.Brush[i];
            if (b != null) b[3] = brushUp ? (float)(gz + above) : Off;
        }

        /// <summary>
        /// A shrub as an extra kit's instance (TreeNear.shader's _SHRUB program): its sunk foot, height and crown, a grey
        /// tint, and in the trim bits the snow line and the mound (bytes of 0..1) and the kind's drift height.
        /// </summary>
        public static TreeGpu Stage(Float3 foot, double h, in ShrubLook look, in ShrubBurial bury)
        {
            uint tint = TreeGpu.Quantize(look.Tint - 0.85, 0.3) * 0x010101u;
            uint drift = TreeGpu.Quantize(ShrubKit.Kinds[look.Kind].Drift, DriftMax);
            uint snowBits = TreeGpu.Quantize(bury.SnowLine, 1) | TreeGpu.Quantize(bury.Mound, 1) << 8 | drift << 16;
            // a kit mesh is flipped to Unity's z, so the three.js yaw flips sign, as for a tree
            return TreeGpu.Extra(foot, h, look.Crown, -look.Yaw / (2 * Math.PI), 0, TreeDrawMap.RockKits + look.Mesh, tint, snowBits);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>What a mountain view mark names; the order is the draw rank (zones first).</summary>
    public enum MarkKind { Zone, Peak, Lift, Lodge, Run }

    /// <summary>A labelled place over the mountain view: pack metres, and where the view last drew it.</summary>
    public sealed class MountainMark
    {
        public string Name { get; set; }
        public MarkKind Kind { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Z { get; set; }
        /// <summary>the drop zone it marks, or null</summary>
        public DropZone Zone { get; set; }
        /// <summary>the panel point (px, y down), NaN when behind the camera or past its far plane</summary>
        public float ScreenX { get; set; } = float.NaN;
        public float ScreenY { get; set; }
        /// <summary>no ridge hides it from the camera</summary>
        public bool Seen { get; set; } = true;
        /// <summary>its marker was drawn this frame (not crowded out)</summary>
        public bool Shown { get; set; }
        /// <summary>the picked or focused zone, drawn first and never crowded out</summary>
        public bool Hot { get; set; }

        internal int Rank, Order;
        internal double Near;

        /// <summary>the panel point a pick aims at: a trial start's flag middle, else the mark</summary>
        public (float x, float y) Anchor => Zone?.kind == DropKind.trial
            ? (ScreenX + MountainMarks.FlagDx, ScreenY - MountainMarks.FlagDy) : (ScreenX, ScreenY);
    }

    /// <summary>
    /// The mountain view's marks: the drop zones, the peaks inside the resort, the mountain lodges, the named runs and the
    /// lifts folded into no zone; which of them draw each frame (ranked, the markers kept apart) and which zone a panel
    /// point picks. Port of game/src/ui/MountainView.ts (its labels).
    /// </summary>
    public sealed class MountainMarks
    {
        public const float PickPx = 18, MarkPx = 18, FlagDx = 5, FlagDy = 12;
        /// <summary>run names show only closer than this, m</summary>
        public const double RunNamesDist = 3500;
        const double LodgeAbove = 100, LodgeNearRun = 120;

        public IReadOnlyList<MountainMark> All => _marks;
        /// <summary>the marks drawn by the last <see cref="Arrange"/>, in draw order</summary>
        public IReadOnlyList<MountainMark> Drawn => _drawn;

        readonly List<MountainMark> _marks = new List<MountainMark>();
        readonly List<MountainMark> _ranked = new List<MountainMark>(), _drawn = new List<MountainMark>();
        readonly List<(float x, float y)> _dots = new List<(float, float)>(), _flags = new List<(float, float)>();

        /// <param name="lifts">the lifts the view shows (no carpets)</param>
        public MountainMarks(Box bounds, Features features, IReadOnlyList<DropZone> zones, IReadOnlyList<MapLift> lifts)
        {
            foreach (var z in zones)
                _marks.Add(new MountainMark { Name = z.name, Kind = MarkKind.Zone, X = z.x, Y = z.y, Z = z.z, Zone = z });
            var b = bounds;
            foreach (var k in features.Peaks)
                if (!string.IsNullOrEmpty(k.Name) && k.X > b.MinX && k.X < b.MaxX && k.Y > b.MinY && k.Y < b.MaxY
                    && !zones.Any(z => z.name == k.Name))
                    _marks.Add(new MountainMark { Name = k.Name, Kind = MarkKind.Peak, X = k.X, Y = k.Y, Z = k.Z });
            AddLodges(features, lifts);
            var runNames = new HashSet<string>();
            foreach (var run in features.Runs)
            {
                if (string.IsNullOrEmpty(run.Name) || run.Area || run.Points == null || run.Points.Length < 2) continue;
                if (!runNames.Add(run.Name)) continue;
                var m = run.Points[run.Points.Length / 2];
                _marks.Add(new MountainMark { Name = run.Name, Kind = MarkKind.Run, X = m[0], Y = m[1], Z = m[2] });
            }
            // a lift's name is on its top's zone; one folded into another zone's is named halfway up its line
            foreach (var l in lifts)
                if (!string.IsNullOrEmpty(l.feature.Name) && !zones.Any(z => z.name == l.feature.Name))
                    _marks.Add(new MountainMark
                    {
                        Name = l.feature.Name, Kind = MarkKind.Lift, X = (l.bottom[0] + l.top[0]) / 2, Y = (l.bottom[1] + l.top[1]) / 2,
                        Z = (l.bottom[2] + l.top[2]) / 2 + 15,
                    });
        }

        /// <summary>the named buildings 100 m over the lowest lift's base and within 120 m of a run</summary>
        void AddLodges(Features features, IReadOnlyList<MapLift> lifts)
        {
            double baseZ = lifts.Count > 0 ? lifts.Min(l => l.bottom[2]) : double.NegativeInfinity;
            foreach (var bld in features.Buildings)
            {
                if (string.IsNullOrEmpty(bld.Name) || bld.ZBase < baseZ + LodgeAbove) continue;
                if (bld.Points == null || bld.Points.Length == 0) continue;
                double cx = bld.Points.Average(q => q[0]), cy = bld.Points.Average(q => q[1]);
                bool nearRun = features.Runs.Any(run =>
                    run.Points != null && run.Points.Any(q => Geom2D.Length(q[0] - cx, q[1] - cy) < LodgeNearRun));
                if (!nearRun) continue;
                _marks.Add(new MountainMark { Name = bld.Name, Kind = MarkKind.Lodge, X = cx, Y = cy, Z = bld.ZBase + bld.Height });
            }
        }

        /// <summary>a mark hidden at this orbit distance whatever the sight line (run names from 3.5 km)</summary>
        public static bool TooFar(MountainMark m, double dist) => m.Kind == MarkKind.Run && dist >= RunNamesDist;

        /// <summary>
        /// After the view has set each mark's panel point and sight: the marks to draw, the hot one first, then by kind,
        /// then nearest the camera (cam x, y); a marker within 18 px of a stronger one of its layer (dots or trial flags)
        /// is left out, unless hot. Names (lifts, runs) are never crowded out here; the label layer places them.
        /// </summary>
        public IReadOnlyList<MountainMark> Arrange(DropZone target, double camX, double camY, double dist)
        {
            _ranked.Clear();
            foreach (var m in _marks)
            {
                m.Shown = false;
                if (float.IsNaN(m.ScreenX) || !m.Seen || TooFar(m, dist)) continue;
                m.Hot = m.Zone != null && m.Zone == target;
                m.Rank = (int)m.Kind * 10 + (m.Zone != null ? (int)m.Zone.kind : 0);
                m.Near = Geom2D.Length(m.X - camX, m.Y - camY);
                m.Order = _ranked.Count;
                _ranked.Add(m);
            }
            _ranked.Sort(ByRank);
            _dots.Clear(); _flags.Clear(); _drawn.Clear();
            foreach (var m in _ranked)
            {
                var at = (m.ScreenX, m.ScreenY);
                if (m.Kind == MarkKind.Zone || m.Kind == MarkKind.Peak || m.Kind == MarkKind.Lodge)
                {
                    var mine = m.Zone?.kind == DropKind.trial ? _flags : _dots;
                    if (!m.Hot && Crowded(mine, at.ScreenX, at.ScreenY)) continue;
                    mine.Add(at); m.Shown = true;
                }
                _drawn.Add(m);
            }
            return _drawn;
        }

        /// <summary>a stable order (ties keep the marks' order, as LINQ OrderBy)</summary>
        static readonly Comparison<MountainMark> ByRank = (a, b) => a.Hot != b.Hot ? (a.Hot ? -1 : 1)
            : a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank)
            : a.Near != b.Near ? a.Near.CompareTo(b.Near) : a.Order.CompareTo(b.Order);

        /// <summary>a point closer than 18 px to one already placed (distances in floats, as Vector2.magnitude)</summary>
        public static bool Crowded(IReadOnlyList<(float x, float y)> placed, float x, float y)
        {
            foreach (var d in placed) if (Distance(d.x - x, d.y - y) < MarkPx) return true;
            return false;
        }

        static float Distance(float dx, float dy) => (float)Math.Sqrt(dx * dx + dy * dy);

        /// <summary>the drop zone whose shown marker is nearest a panel point, strictly within <paramref name="px"/></summary>
        public DropZone Nearest(float x, float y, float px = PickPx)
        {
            float best = px; DropZone o = null;
            foreach (var m in _marks)
            {
                if (m.Zone == null || !m.Shown) continue;
                var c = m.Anchor;
                float d = Distance(c.x - x, c.y - y);
                if (d < best) { best = d; o = m.Zone; }
            }
            return o;
        }

        /// <summary>the panel point a zone's marker is drawn at, or null when it is not shown</summary>
        public (float x, float y)? MarkerAt(DropZone z)
        {
            var m = _marks.Find(k => k.Zone == z);
            if (m == null || !m.Shown) return null;
            return m.Anchor;
        }
    }
}

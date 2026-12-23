using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>A built shape in the snow (a park jump, a pipe): a signed height offset over a box, with its exact gradient.</summary>
    public interface ITerrainEdit
    {
        double MinX { get; }
        double MinY { get; }
        double MaxX { get; }
        double MaxY { get; }

        /// <summary>metres added to the snow at (x, y), 0 off the shape; its slope (dz/dx, dz/dy) into gx, gy</summary>
        double Offset(double x, double y, out double gx, out double gy);
    }

    /// <summary>
    /// An edit the terrain shader shapes per pixel from its packed numbers (a park jump): the chunks keep it in their
    /// heights but leave it out of their vertex normals, which the shader tilts by its exact slope.
    /// </summary>
    public interface IShadedEdit : ITerrainEdit
    {
        /// <summary>whether its built snow lies over the box (pack metres), tighter than its own box: where the chunks go finer</summary>
        bool Meets(double minX, double minY, double maxX, double maxY);

        /// <summary>moves a vertex of a grid of `res` m onto the shape's crease beside it, so the mesh folds there; false: stays</summary>
        bool Snap(double res, ref double x, ref double y);
    }

    /// <summary>
    /// A park feature in a groomed lane (a jump, a rail or box): the lanes of a line join end to end, and each feature has a
    /// record in the terrain shader's park table (TerrainPark.hlsl), which draws the lane's corduroy and a jump's shape.
    /// </summary>
    public interface IParkFeature : ITerrainEdit
    {
        /// <summary>where its lane ends downhill (pack metres): the next feature's lane joins it there</summary>
        void LaneEnd(out double x, out double y);

        /// <summary>groom its lane up to the end of `above`'s, the feature before it in the same line</summary>
        void JoinLane(IParkFeature above);

        /// <summary>its record in the shader's table, into `dst` from `at` (<see cref="JumpShape.PackedLength"/> doubles)</summary>
        void Pack(double[] dst, int at);
    }

    /// <summary>
    /// The shapes built into the snow, added on top of the natural ground by <see cref="DemGround"/> (what the rider,
    /// tracks and prints read) and by the terrain chunks (what is drawn). Normals take the edits' analytic slope, so a lip
    /// or a pipe wall rides at its built angle instead of a 1 m difference across it. Add every edit before handing the set
    /// to a ground or the terrain: reads are safe from any thread, adds are not.
    /// </summary>
    public sealed class TerrainEdits
    {
        /// <summary>a groomed lane's soft edge (m): TerrainPark.hlsl's PARK_LANE_EDGE</summary>
        public const double LaneEdge = 1.5;

        /// <summary>a feature's groomed lane as its record in the shader's park table has it</summary>
        readonly struct Lane
        {
            readonly double _x, _y, _ux, _uy, _half, _from, _to;

            public Lane(double[] record)
            {
                const int row = JumpShape.LaneRow;
                _x = record[0]; _y = record[1]; _ux = record[2]; _uy = record[3];
                _half = record[row + 1]; _from = record[row + 2]; _to = record[row + 3];
            }

            /// <summary>how far a point lies inside its edges (m), negative outside</summary>
            public double Inside(double x, double y)
            {
                double dx = x - _x, dy = y - _y, s = dx * _ux + dy * _uy, t = dx * _uy - dy * _ux;
                return Math.Min(Math.Min(s - _from, _to - s), _half - Math.Abs(t));
            }

            public (double x, double y) Corner(bool end, int side)
            {
                double s = end ? _to : _from, t = side * _half;
                return (_x + _ux * s + _uy * t, _y + _uy * s - _ux * t);
            }
        }

        readonly List<ITerrainEdit> _edits = new List<ITerrainEdit>();
        readonly List<Lane> _lanes = new List<Lane>();
        // the box round every lane: they reach far past the snow
        double _laneMinX = double.PositiveInfinity, _laneMinY = double.PositiveInfinity;
        double _laneMaxX = double.NegativeInfinity, _laneMaxY = double.NegativeInfinity;

        public IReadOnlyList<ITerrainEdit> All => _edits;
        /// <summary>the box round every edit (empty: +inf to -inf)</summary>
        public double MinX { get; private set; } = double.PositiveInfinity;
        public double MinY { get; private set; } = double.PositiveInfinity;
        public double MaxX { get; private set; } = double.NegativeInfinity;
        public double MaxY { get; private set; } = double.NegativeInfinity;

        /// <summary>a park feature with its lane as it is now: join a line's lanes (<see cref="IParkFeature.JoinLane"/>) first</summary>
        public void Add(ITerrainEdit e)
        {
            _edits.Add(e);
            MinX = Math.Min(MinX, e.MinX); MinY = Math.Min(MinY, e.MinY);
            MaxX = Math.Max(MaxX, e.MaxX); MaxY = Math.Max(MaxY, e.MaxY);
            if (e is IParkFeature f) AddLane(f);
        }

        void AddLane(IParkFeature f)
        {
            var record = new double[JumpShape.PackedLength];
            f.Pack(record, 0);
            var lane = new Lane(record);
            _lanes.Add(lane);
            foreach (bool end in new[] { false, true })
                foreach (int side in new[] { -1, 1 })
                {
                    var (x, y) = lane.Corner(end, side);
                    _laneMinX = Math.Min(_laneMinX, x); _laneMinY = Math.Min(_laneMinY, y);
                    _laneMaxX = Math.Max(_laneMaxX, x); _laneMaxY = Math.Max(_laneMaxY, y);
                }
        }

        /// <summary>
        /// how groomed the parks' lanes make the snow here (0..1), as the terrain shader draws them (TerrainPark.hlsl, ParkAt): the
        /// strongest lane, soft over <see cref="LaneEdge"/>; NaN reads as off every lane
        /// </summary>
        public double Groomed(double x, double y)
        {
            if (!(x >= _laneMinX && x <= _laneMaxX && y >= _laneMinY && y <= _laneMaxY)) return 0;
            double inside = 0;
            foreach (var lane in _lanes) inside = Math.Max(inside, lane.Inside(x, y));
            return Geom2D.SmoothStep(inside, 0, LaneEdge);
        }

        /// <summary>the edits' summed offset here (m), its slope into gx, gy; NaN reads as off every edit</summary>
        public double At(double x, double y, out double gx, out double gy)
        {
            gx = 0; gy = 0;
            if (!(x >= MinX && x <= MaxX && y >= MinY && y <= MaxY)) return 0;
            double h = 0;
            foreach (var e in _edits)
            {
                if (!(x >= e.MinX && x <= e.MaxX && y >= e.MinY && y <= e.MaxY)) continue;
                h += e.Offset(x, y, out double ex, out double ey);
                gx += ex; gy += ey;
            }
            return h;
        }

        public double At(double x, double y) => At(x, y, out _, out _);

        /// <summary>
        /// How many times its speed a rider going over a kicker's lip from (px, py) to (x, y) leaves with
        /// (<see cref="JumpSpec.LipBoost"/>); 1 off anything else. The same point twice is a pop there on the face.
        /// </summary>
        public double LipBoost(double px, double py, double x, double y)
        {
            if (!(px >= MinX && px <= MaxX && py >= MinY && py <= MaxY)) return 1;
            foreach (var e in _edits)
                if (e is JumpShape j && px >= j.MinX && px <= j.MaxX && py >= j.MinY && py <= j.MaxY)
                {
                    double b = j.BoostFrom(px, py, x, y);
                    if (b > 1) return b;
                }
            return 1;
        }

        /// <summary>whether an edit the shader shapes lies over the box (pack metres)</summary>
        public bool Shaded(double minX, double minY, double maxX, double maxY)
        {
            if (!(minX < MaxX && maxX > MinX && minY < MaxY && maxY > MinY)) return false;
            foreach (var e in _edits)
                if (e is IShadedEdit s && s.Meets(minX, minY, maxX, maxY)) return true;
            return false;
        }

        /// <summary>the first shaded edit's <see cref="IShadedEdit.Snap"/> that moves the vertex; false: it stays</summary>
        public bool Snap(double res, ref double x, ref double y)
        {
            if (!(x >= MinX - res && x <= MaxX + res && y >= MinY - res && y <= MaxY + res)) return false;
            foreach (var e in _edits)
                if (e is IShadedEdit s && x >= e.MinX - res && x <= e.MaxX + res && y >= e.MinY - res && y <= e.MaxY + res
                    && s.Snap(res, ref x, ref y)) return true;
            return false;
        }

        /// <summary>the summed offset here (m) of the edits the shader does not shape (<see cref="IShadedEdit"/>)</summary>
        public double Unshaded(double x, double y)
        {
            if (!(x >= MinX && x <= MaxX && y >= MinY && y <= MaxY)) return 0;
            double h = 0;
            foreach (var e in _edits)
                if (!(e is IShadedEdit) && x >= e.MinX && x <= e.MaxX && y >= e.MinY && y <= e.MaxY) h += e.Offset(x, y, out _, out _);
            return h;
        }

        /// <summary>tilt the natural ground's unit normal `n` (x east, y north, z up) by the edits' slope here, in place</summary>
        public double[] Tilt(double x, double y, double[] n)
        {
            At(x, y, out double gx, out double gy);
            if (gx == 0 && gy == 0) return n;
            double nx = n[0] / n[2] - gx, ny = n[1] / n[2] - gy, len = Geom2D.Length(nx, ny, 1);
            n[0] = nx / len; n[1] = ny / len; n[2] = 1 / len;
            return n;
        }
    }
}

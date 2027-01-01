using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>
    /// Where the tracks go and what shape, in pack metres: every 0.5 m on the snow a section across the travel, as wide
    /// as the board's footprint across it, deeper in soft snow and on edge, collapsing into a knife cut on a committed
    /// carve. Skis cut two lanes that merge into one band when they overlap; on foot and slipping each boot drags a
    /// groove; no groove on rock the terrain shows. In a halfpipe the same sections lie on its wall. SnowTracks
    /// feeds it the render pose and hands the sections to the lanes' meshes. Port of game/src/world/Tracks.ts. Design: docs/dev/snow.md.
    /// </summary>
    public sealed class TrackLayer
    {
        const double Step = 0.5, AcrossFreeze = 1, HalfGrowPerM = 0.5;
        /// <summary>m: the groomer's groove, and the deepest trench in bottomless powder</summary>
        public const double Depth = 0.05, MaxDepth = 0.25;
        const double RockCut = 0.5, RockFade = 0.3;
        static readonly double DigEdge = 15 * Math.PI / 180, TrackEdgeFull = 55 * Math.PI / 180;
        const double SoftTilt = 0.3;
        /// <summary>a pipe's snow is packed far harder than a groomer's: the share of a groove's depth it takes</summary>
        const double PipePress = 0.5;
        /// <summary>m: a jump further than this (a teleport, a restart) starts a new track instead of a long straight groove</summary>
        const double Jump = 6;

        readonly ITrackGround _ground;
        double[] _offsets;
        Discipline _discipline = Discipline.Board;
        bool _merged, _dirFromHeading;
        double _dirX = double.NaN, _dirY = double.NaN, _dirZ, _lastHalf = double.NaN, _lastX = double.NaN, _lastY = double.NaN, _lastZ;
        double _tiltS, _bootX = double.NaN, _bootY = double.NaN;
        readonly double[] _laneHalf = { double.NaN, double.NaN };
        readonly double[] _normal = new double[3];

        public TrackLayer(ITrackGround ground) => _ground = ground;

        /// <summary>lanes the discipline cuts: 2 for skis, 1 for the board</summary>
        public int LaneCount => _offsets.Length;

        /// <summary>
        /// Switch discipline; true when the lanes must be rebuilt (always on the first call). Only the ski merge and the
        /// step reset: a fresh step re-seeds the direction, tilt and widths on the next section.
        /// </summary>
        public bool SetDiscipline(Discipline d)
        {
            if (_offsets != null && d == _discipline) return false;
            _discipline = d;
            _merged = false;
            _offsets = d == Discipline.Ski ? new[] { -0.12, 0.12 } : new[] { 0.0 };
            _lastX = double.NaN;
            return true;
        }

        /// <summary>the next sections start fresh tracks (both steps reset; widths and tilt re-seed from them)</summary>
        public void Clear()
        {
            _lastX = double.NaN; _bootX = double.NaN;
        }

        /// <summary>lay the board or ski lanes (<see cref="LaneCount"/> of them); `riding` = on a chair or gondola</summary>
        public void Lay(Rider r, bool riding, IReadOnlyList<ITrackLane> lanes)
        {
            if (!r.OnGround || r.Grinding || riding || r.Crashed > 0 || r.Unstrapped) { Gap(lanes); _lastX = double.NaN; return; }
            // up a pipe's wall he hardly moves over the map: there the way he went counts with its climb
            bool pipe = r.InPipe;
            double moved = double.IsNaN(_lastX) ? double.PositiveInfinity : Length(r.X - _lastX, r.Y - _lastY, pipe ? r.Z - _lastZ : 0);
            if (moved < Step) return;
            if (moved > Jump) Gap(lanes);
            _lastX = r.X; _lastY = r.Y; _lastZ = r.Z;
            double sp = Length(r.Vx, r.Vy, pipe ? r.Vz : 0);
            // below AcrossFreeze the velocity direction is noise: keep the last good one (a fresh stroke takes the heading)
            if (sp > AcrossFreeze || moved > Jump || double.IsNaN(_dirX) || (_dirFromHeading && sp > 0.3))
            {
                _dirFromHeading = sp <= 0.3;
                _dirX = sp > 0.3 ? r.Vx / sp : Math.Sin(r.Heading); _dirY = sp > 0.3 ? r.Vy / sp : Math.Cos(r.Heading);
                _dirZ = pipe && sp > 0.3 ? r.Vz / sp : 0;
            }
            double ax = _dirY, ay = -_dirX, az = 0; // right-hand side, pack axes
            if (pipe) Aside(r.Normal, out ax, out ay, out az);
            double skid = Math.Min(1, r.Skid);
            var sn = r.Snow;
            double powder = Clamp01(sn.powder + 0.6 * sn.slush + 0.3 * sn.chop - 0.9 * sn.ice);
            double soft = Clamp01((sn.depth - 0.03) / 0.15); // 0 on a groomer, 1 in powder
            bool ski = _discipline == Discipline.Ski;
            double gs = Math.Abs(Math.Sin(r.Slip)), gc = Math.Abs(Math.Cos(r.Slip));
            double L = ski ? 1.7 : 1.55, W = ski ? 0.1 : 0.26;
            double scrape = Math.Max(skid, gs);
            double phi = r.Edge; // + the right-hand edge
            // the edge flips in a couple of sections: smooth the tilt over a few metres so the line slides across the board
            double raw = Math.Sign(phi) * Math.Min(1, Math.Abs(phi) / TrackEdgeFull) * (1 - scrape);
            _tiltS = moved > Jump ? raw : _tiltS + (raw - _tiltS) * (1 - Math.Exp(-moved / 1.2));
            double tilt = _tiltS * (1 - (1 - SoftTilt) * soft); // soft snow keeps the wedge
            double edge = Math.Abs(tilt), ec = TrackProfile.EdgeCurve((float)edge);
            double dig = Math.Max(r.BrakeAmt, Math.Min(1, Math.Abs(phi) / DigEdge));
            double halfRaw = Math.Max(TrackProfile.MinHalf, 0.5 * (L * gs + W * gc * (1 - 0.95 * ec)) + (ski ? 0.05 : 0.15) * skid * dig);
            // a sudden widening (a stop starting) grows over a few metres instead of a step in the groove
            double half = moved > Jump || double.IsNaN(_lastHalf) ? halfRaw : Math.Min(halfRaw, _lastHalf + HalfGrowPerM * moved);
            _lastHalf = half;
            double pressed = Math.Max(Depth * (1 + 0.3 * powder), 0.7 * sn.depth);
            double depth = Math.Min(MaxDepth, pressed * (1 + 0.3 * edge + 0.4 * r.HardCarve * edge))
                * (1 - 0.6 * scrape) * (r.Surface.Rock + r.Surface.Scree > 0.5 ? 0.3 : 1) * (pipe ? PipePress : 1);
            double shift = 0.5 * W * gc * ec * Math.Sign(tilt); // the cut sits under the engaged edge
            double ridge = 0.07 * r.Scrape * (0.4 + 0.6 * Math.Max(0, 1 - sp / 12)) * (0.6 + 0.6 * powder);
            double dn = Geom2D.Length(r.Normal[0], r.Normal[1]);
            double ridgeSide = !(dn > 0.02) ? 0 : pipe ? -az / dn : (ax * r.Normal[0] + ay * r.Normal[1]) / dn;
            // overlapping ski bands become one band: merge at overlap, split at 80 %
            double spread = _offsets.Length > 1 ? Math.Abs(_offsets[1] - _offsets[0]) * 0.5 * gc : 0;
            bool was = _merged;
            _merged = spread > 0 && (_merged ? half > spread * 0.8 : half > spread);
            if (_merged != was && lanes.Count > 0) lanes[0].Gap();
            for (int i = 0; i < _offsets.Length; i++)
            {
                if (_merged && i > 0) { lanes[i].Gap(); continue; }
                double o = _merged ? shift : _offsets[i] * gc + shift;
                double want = _merged ? half + spread : half, prev = _laneHalf[i];
                double bandHalf = moved > Jump || double.IsNaN(prev) ? want : Math.Min(want, prev + HalfGrowPerM * moved);
                _laneHalf[i] = bandHalf;
                double cx = r.X + ax * o, cy = r.Y + ay * o, g = pipe ? r.Z + az * o : _ground.Height(cx, cy);
                double rock = pipe ? 0 : _ground.Rock(cx, cy, g); // a pipe is snow whatever the hill under it is
                if (rock > RockCut) { lanes[i].Gap(); continue; }
                double fill = rock > RockFade ? 1 - (rock - RockFade) / (RockCut - RockFade) : 1;
                var n = pipe ? r.Normal : _ground.Normal(cx, cy, _normal);
                var cover = _ground.Cover(cx, cy);
                lanes[i].Add(new TrackSection
                {
                    X = cx, Y = cy, Z = g, AcrossX = (float)ax, AcrossY = (float)ay, AcrossZ = (float)az, InPipe = pipe,
                    HalfWidth = (float)bandHalf, Depth = (float)depth,
                    Tilt = (float)tilt, Ridge = (float)ridge, RidgeSide = (float)ridgeSide, Polish = (float)gs, Fill = (float)fill,
                    NormalX = n[0], NormalY = n[1], NormalZ = n[2], Soft = (float)soft, Berm = (float)(gs * dig),
                    Groomed = (float)cover.Groomed, Canopy = (float)cover.Canopy,
                });
            }
        }

        /// <summary>the unit vector to the right of the travel along the snow of normal `n`</summary>
        void Aside(double[] n, out double ax, out double ay, out double az)
        {
            ax = _dirY * n[2] - _dirZ * n[1]; ay = _dirZ * n[0] - _dirX * n[2]; az = _dirX * n[1] - _dirY * n[0];
            double l = Length(ax, ay, az);
            if (l > 0) { ax /= l; ay /= l; az /= l; }
        }

        static double Length(double x, double y, double z) => z == 0 ? Geom2D.Length(x, y) : Math.Sqrt(x * x + y * y + z * z);

        /// <summary>on foot and slipping, each boot (two lanes) drags a narrow, shallow, slightly polished groove</summary>
        public void BootSkid(Rider r, IReadOnlyList<ITrackLane> boots)
        {
            if (!r.Slipping) { Gap(boots); _bootX = double.NaN; return; }
            double moved = double.IsNaN(_bootX) ? double.PositiveInfinity : Geom2D.Length(r.X - _bootX, r.Y - _bootY);
            if (moved < 0.25) return;
            if (moved > Jump) Gap(boots);
            _bootX = r.X; _bootY = r.Y;
            double sp = Geom2D.Length(r.Vx, r.Vy);
            double fx = sp > 0.1 ? r.Vx / sp : -r.Normal[0], fy = sp > 0.1 ? r.Vy / sp : -r.Normal[1], fl = Geom2D.Length(fx, fy);
            if (fl == 0) fl = 1;
            double ax = fy / fl, ay = -fx / fl, rx = Math.Cos(r.Heading), ry = -Math.Sin(r.Heading);
            double depth = Math.Max(0.015, r.Sink * 0.7);
            for (int i = 0; i < 2; i++)
            {
                int side = i == 0 ? -1 : 1;
                double cx = r.X + rx * side * 0.11, cy = r.Y + ry * side * 0.11, g = _ground.Height(cx, cy);
                if (double.IsNaN(g)) continue;
                var n = _ground.Normal(cx, cy, _normal);
                var cover = _ground.Cover(cx, cy);
                boots[i].Add(new TrackSection
                {
                    X = cx, Y = cy, Z = g, AcrossX = (float)ax, AcrossY = (float)ay, HalfWidth = 0.07f, Depth = (float)depth, Tilt = 0,
                    Ridge = 0.01f, RidgeSide = 0, Polish = 0.4f, Fill = 1, NormalX = n[0], NormalY = n[1], NormalZ = n[2],
                    Soft = (float)Math.Min(1, r.Sink / 0.2), Berm = 0.4f,
                    Groomed = (float)cover.Groomed, Canopy = (float)cover.Canopy,
                });
            }
        }

        static void Gap(IReadOnlyList<ITrackLane> lanes)
        {
            for (int i = 0; i < lanes.Count; i++) lanes[i].Gap();
        }

        static double Clamp01(double v) => Math.Max(0, Math.Min(1, v));
    }
}

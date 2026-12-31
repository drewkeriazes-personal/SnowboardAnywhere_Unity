using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Snow
{
    /// <summary>one of the other riders as its tracks see it (pack metres): where it is, its travel, its lean and its kit</summary>
    public struct CrowdTrackWriter
    {
        /// <summary>the rider itself: its strokes are kept against it from frame to frame</summary>
        public object Key;
        public double X, Y, Vx, Vy;
        /// <summary>rad, + leaning to its right</summary>
        public double Lean;
        public bool Skis;
        /// <summary>riding on the snow (a stopped or unseen rider lays nothing and its stroke ends)</summary>
        public bool Riding;
    }

    /// <summary>
    /// The other riders' tracks: a pair of ski lines for a skier, one board trench for a snowboarder, laid into two lanes
    /// all the riders share (the left ski and the board in one, the right ski in the other), so their cost is fixed
    /// whatever the crowd: two ribbon meshes of <see cref="TrackRing.Max"/> sections, written by at most
    /// <see cref="Writers"/> riders within <see cref="Range"/> of the player, a section every <see cref="Step"/>. The
    /// groove is the player's groomer groove (<see cref="TrackLayer.Depth"/>), tilted onto the edge by the lean.
    /// </summary>
    public sealed class CrowdTracks
    {
        /// <summary>the nearest riders that write (others ride on without), within this of the player (m), every Step (m)</summary>
        public const int Writers = 12;
        public const double Range = 120, Step = 1;
        /// <summary>the skis' half spread and a ski's and the board's footprint across (m), as TrackLayer's</summary>
        const double SkiSpread = 0.12, SkiW = 0.1, BoardW = 0.26;
        /// <summary>the lean that shows a full edge in the groove, TrackLayer's TrackEdgeFull</summary>
        static readonly double EdgeFull = 55 * Math.PI / 180;
        /// <summary>a step further than this (a join, a respawn) starts a new stroke (m), as TrackLayer's Jump</summary>
        const double Jump = 6;

        sealed class Stroke
        {
            public double X = double.NaN, Y = double.NaN;
            public long Left = -1, Right = -1;
            public int Seen;
        }

        readonly ITrackGround _ground;
        readonly ISharedTrackLane _left, _right;
        readonly Dictionary<object, Stroke> _strokes = new Dictionary<object, Stroke>();
        readonly List<(double d, int i)> _near = new List<(double, int)>();
        readonly List<object> _gone = new List<object>();
        readonly double[] _normal = new double[3];
        int _frame;

        public CrowdTracks(ITrackGround ground, ISharedTrackLane left, ISharedTrackLane right)
        {
            _ground = ground;
            _left = left;
            _right = right;
        }

        /// <summary>riders with a stroke under way</summary>
        public int Strokes => _strokes.Count;

        /// <summary>one frame: the nearest riding writers within Range of (px, py) lay their sections; the rest end their strokes</summary>
        public void Lay(IReadOnlyList<CrowdTrackWriter> riders, double px, double py)
        {
            _frame++;
            _near.Clear();
            for (int i = 0; i < riders.Count; i++)
            {
                var w = riders[i];
                double d = Geom2D.Length(w.X - px, w.Y - py);
                if (w.Riding && d < Range) _near.Add((d, i));
            }
            if (_near.Count > Writers) _near.Sort((a, b) => a.d.CompareTo(b.d));
            for (int n = 0; n < Math.Min(Writers, _near.Count); n++)
            {
                var w = riders[_near[n].i];
                if (!_strokes.TryGetValue(w.Key, out var st)) _strokes[w.Key] = st = new Stroke();
                st.Seen = _frame;
                LayOne(w, st);
            }
            _gone.Clear();
            foreach (var kv in _strokes) if (kv.Value.Seen != _frame) _gone.Add(kv.Key);
            foreach (var k in _gone) _strokes.Remove(k);
        }

        void LayOne(in CrowdTrackWriter w, Stroke st)
        {
            double moved = double.IsNaN(st.X) ? double.PositiveInfinity : Geom2D.Length(w.X - st.X, w.Y - st.Y);
            if (moved < Step) return;
            if (moved > Jump) st.Left = st.Right = -1;
            double sp = Geom2D.Length(w.Vx, w.Vy);
            if (sp < 0.3) return;
            st.X = w.X;
            st.Y = w.Y;
            double ax = w.Vy / sp, ay = -w.Vx / sp; // right of travel
            double tilt = Math.Sign(w.Lean) * Math.Min(1, Math.Abs(w.Lean) / EdgeFull);
            double ec = TrackProfile.EdgeCurve((float)Math.Abs(tilt));
            double width = w.Skis ? SkiW : BoardW;
            double half = Math.Max(TrackProfile.MinHalf, 0.5 * width * (1 - 0.95 * ec));
            double shift = 0.5 * width * ec * Math.Sign(tilt); // the cut sits under the engaged edge
            if (w.Skis)
            {
                st.Left = Section(_left, w.X + ax * (shift - SkiSpread), w.Y + ay * (shift - SkiSpread), ax, ay, half, tilt, st.Left);
                st.Right = Section(_right, w.X + ax * (shift + SkiSpread), w.Y + ay * (shift + SkiSpread), ax, ay, half, tilt, st.Right);
            }
            else st.Left = Section(_left, w.X + ax * shift, w.Y + ay * shift, ax, ay, half, tilt, st.Left);
        }

        /// <summary>one section into <paramref name="lane"/> after <paramref name="after"/>; -1 (a gap) on rock or off the ground</summary>
        long Section(ISharedTrackLane lane, double x, double y, double ax, double ay, double half, double tilt, long after)
        {
            double z = _ground.Height(x, y);
            if (double.IsNaN(z) || _ground.Rock(x, y, z) > 0.5) return -1;
            var n = _ground.Normal(x, y, _normal);
            var cover = _ground.Cover(x, y);
            return lane.Add(new TrackSection
            {
                X = x, Y = y, Z = z, AcrossX = (float)ax, AcrossY = (float)ay, HalfWidth = (float)half, Depth = (float)TrackLayer.Depth,
                Tilt = (float)tilt, Fill = 1, NormalX = n[0], NormalY = n[1], NormalZ = n[2],
                Groomed = (float)cover.Groomed, Canopy = (float)cover.Canopy,
            }, after);
        }

        /// <summary>every stroke ended (the lanes were cleared)</summary>
        public void Clear() => _strokes.Clear();
    }
}

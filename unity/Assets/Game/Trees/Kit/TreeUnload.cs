using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// Trees near the rider letting go of their snow by themselves, in a gust or in the midday warmth ("snow bombs",
    /// docs/research/canopy-snow.md section 5). In a stand (over <see cref="StandFrom"/>) an event comes at
    /// <see cref="Rate"/> a second, rolled once each <see cref="Tick"/> s of the replay clock from a hash of the tick, so
    /// the same clock gives the same events at any frame rate, in a replay as in the ride. The tree is a loaded needled
    /// one 6 to 35 m from the rider within 60 degrees of the view and not already bare from a shed, or one whose crown is
    /// over the rider (a snow bomb); <see cref="TreeBrush.Unload"/> sheds its upper crown.
    /// </summary>
    public sealed class TreeUnload
    {
        /// <summary>events a second at a full gust on a fully storm-loaded stand (research section 5: a few a minute at the peak)</summary>
        public const double Lambda = 0.25;
        /// <summary>the replay clock's roll step (s), and the clock jump (s) past which it resyncs without rolling</summary>
        public const double Tick = 0.1, Resync = 2;
        /// <summary>the stand at the rider from which trees unload</summary>
        public const double StandFrom = 0.3;
        /// <summary>
        /// the trees in reach (m from the rider), the view's half angle as a cosine (60 degrees), a crown over the rider (m past its
        /// edge)
        /// </summary>
        const double NearM = 6, FarM = 35, ViewCos = 0.5, OverM = 1.5;
        /// <summary>the share of a tree's snow an unload drops: its upper half</summary>
        const double Share = 0.5;
        /// <summary>the hash salt of the roll; the pick hashes the tree's position instead</summary>
        const int RollSalt = 5231;

        /// <summary>one frame as the trigger reads it: pack metres; the view flat and unit (east, north)</summary>
        public struct Frame
        {
            /// <summary>the replay clock (s): the recording's time live, the shown sample's in a replay or rewind</summary>
            public double Clock;
            /// <summary>
            /// the stand at the rider 0..1, the storm's load still on the trees 0..1, the gust term 0..1, the warm term 0..0.3
            /// </summary>
            public double Stand, Storm, Gust, Warmth;
            /// <summary>the -unload multiplier (0 off)</summary>
            public double Rate;
            /// <summary>the wind the cloud drifts on (m/s east, north)</summary>
            public double WindEast, WindNorth;
            public double RiderX, RiderY, RiderZ, CameraX, CameraY, CameraZ, ViewEast, ViewNorth;
        }

        /// <summary>
        /// what let go: the replay clock's tick time (s), the tree's base, its distance from the camera (m), whether it fell on the
        /// rider and how hard (0..1)
        /// </summary>
        public struct Event
        {
            public double Clock, X, Y, Z, Distance, Thump;
            public bool Bomb;
        }

        readonly ICrownSource trees;
        readonly TreeBrush brush;
        readonly CrownHit seen = new CrownHit(), best = new CrownHit();
        readonly Action<CrownHit> consider;
        double lastTick = double.NaN;
        // the walk's frame and its best pick so far
        Frame f;
        double tick, bestHash;
        bool bestBomb;

        public TreeUnload(ICrownSource trees, TreeBrush brush)
        {
            this.trees = trees; this.brush = brush;
            consider = Consider;
        }

        /// <summary>events a second: none outside a stand or with no storm snow on the trees</summary>
        public static double Rate(double stand, double storm, double gust, double warmth, double multiplier) =>
            stand > StandFrom && storm > 0 && multiplier > 0 ? Lambda * multiplier * storm * (gust + warmth) : 0;

        /// <summary>the gust term from the wind over the canopy (m/s): 0 under 3.5, full from 5.5 (research section 5)</summary>
        public static double GustOf(double windSpeed) => TreeBrush.Smooth(3.5, 5.5, windSpeed);

        /// <summary>
        /// One frame, after <see cref="TreeBrush.Update"/>: rolls each tick the clock crossed since the last frame (none when
        /// it ran back or jumped over <see cref="Resync"/> s) and sheds the first hit's tree. True with the event when one let go.
        /// </summary>
        public bool Step(in Frame frame, out Event e)
        {
            e = default;
            if (!(Math.Abs(frame.Clock) < 1e9)) { lastTick = double.NaN; return false; }
            double now = Math.Floor(frame.Clock / Tick);
            double from = lastTick;
            lastTick = now;
            if (!(now > from) || now - from > Resync / Tick) return false;
            double rate = Rate(frame.Stand, frame.Storm, frame.Gust, frame.Warmth, frame.Rate);
            if (!(rate > 0)) return false;
            double p = 1 - Math.Exp(-rate * Tick);
            for (double k = from + 1; k <= now; k++)
                if (Hash.treeLine01(k, RollSalt, 0) < p) return Let(frame, k, out e);
            return false;
        }

        /// <summary>
        /// the tick's tree: the candidate with the lowest hash of its position, so the pick is the same whatever order the cells
        /// stream in
        /// </summary>
        bool Let(in Frame frame, double k, out Event e)
        {
            e = default;
            f = frame; tick = k; bestHash = double.PositiveInfinity;
            trees.TreesNear(frame.RiderX, frame.RiderY, FarM, seen, consider);
            if (double.IsPositiveInfinity(bestHash)) return false;
            uint seed = (uint)(bestHash * 16777216); // the pick's own hash: 24 bits
            Func<double> draws = new Rng(seed).next;
            double thump = brush.Unload(best, Share, f.WindEast, f.WindNorth, draws,
                bestBomb ? (f.CameraX, f.CameraY, f.CameraZ) : ((double, double, double)?)null);
            if (thump <= 0) return false;
            e = new Event
            {
                Clock = k * Tick, X = best.X, Y = best.Y, Z = best.Z, Thump = thump, Bomb = bestBomb,
                Distance = Geom2D.Length(best.X - f.CameraX, best.Y - f.CameraY, best.Z + 0.6 * best.H - f.CameraZ),
            };
            return true;
        }

        void Consider(CrownHit h)
        {
            double dx = h.X - f.RiderX, dy = h.Y - f.RiderY, d = Geom2D.Length(dx, dy);
            bool over = d < h.Cr + OverM && f.RiderZ < h.Z + h.H;
            if (!over)
            {
                if (d < NearM || d > FarM) return;
                double cx = h.X - f.CameraX, cy = h.Y - f.CameraY, cd = Geom2D.Length(cx, cy);
                if (cd <= 0 || (cx * f.ViewEast + cy * f.ViewNorth) / cd < ViewCos) return;
            }
            if (!TreeBrush.Holds(h.Species) || brush.SnowOn(h) <= 0 || brush.Shedding(h.X, h.Y)) return;
            double hash = Hash.treeLine01(tick, Math.Floor(h.X * 4 + 0.5), Math.Floor(h.Y * 4 + 0.5));
            if (hash >= bestHash) return;
            bestHash = hash;
            bestBomb = over;
            best.Set(h.X, h.Y, h.Z, h.H, h.Cr, h.Species, 0, 0, 0);
        }
    }
}

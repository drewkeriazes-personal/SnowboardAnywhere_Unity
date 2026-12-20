using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;
using T = SnowboardAnywhere.Game.Ride.GhostLineTuning;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>One rider of a group: its take's samples and what the report prints.</summary>
    public sealed class GroupRider
    {
        public List<ReplaySample> Samples;
        public string Start, End;
        public double Nearest, InView;
    }

    /// <summary>
    /// A lead's friends: each partner is the lead's take shifted across its way and lagged behind, on alternating sides,
    /// loosened until no two come within MinGapM; the group is cut together just before the first of them comes into
    /// sight. Port of the formation in TS game/tools/ghost_lines/page.mjs ride.
    /// </summary>
    public static class GhostGroup
    {
        const double SampleDt = Replay.SAMPLE_STEPS * Tuning.Step;
        /// <summary>samples either side the way of travel is averaged over</summary>
        const int Span = 30;
        const int Tries = 6;

        /// <param name="lead">the lead's take</param>
        /// <param name="goofy">each rider's stance, the lead first</param>
        /// <param name="side">the side (+1 or -1) the first partner rides</param>
        /// <param name="line">the line's name, which varies the further partners' gaps</param>
        /// <param name="crest">the lead set off at a far crest</param>
        public static List<GroupRider> Form(List<ReplaySample> lead, IReadOnlyList<bool> goofy, int side, string line, bool crest,
            ShotView view)
        {
            int n = goofy.Count, lag = (int)Math.Round(T.LagS / SampleDt, MidpointRounding.AwayFromZero);
            var riders = new List<List<ReplaySample>> { lead };
            double spread = 1;
            for (int tries = 0; n > 1 && tries < Tries; tries++, spread += T.Loosen)
            {
                double outRight = 0, outLeft = 0;
                riders = new List<List<ReplaySample>> { lead };
                for (int i = 1; i < n; i++)
                {
                    double gap = (i == 1 ? T.GapM : T.GapMinM + (i * 7 + line.Length * 3) % (T.GapMaxM - T.GapMinM + 1)) * spread;
                    double phase = i * 1.7;
                    int s = i % 2 == 1 ? side : -side;
                    var bs = Beside(lead, s, (s > 0 ? outRight : outLeft) + gap, phase, lag * i, goofy[i], view);
                    // a partner that would start in view close up swaps sides
                    if (NearStart(bs, view))
                    {
                        var other = Beside(lead, -s, (s > 0 ? outLeft : outRight) + gap, phase, lag * i, goofy[i], view);
                        if (!NearStart(other, view)) { s = -s; bs = other; }
                    }
                    if (s > 0) outRight += gap; else outLeft += gap;
                    riders.Add(bs);
                }
                if (MinGap(riders) >= T.MinGapM) break;
            }
            return Cut(riders, crest, view);
        }

        /// <summary>the lead's take <paramref name="across"/> m to side <paramref name="s"/>, <paramref name="lag"/> samples on</summary>
        static List<ReplaySample> Beside(List<ReplaySample> a, int s, double across, double phase, int lag, bool goofy, ShotView view)
        {
            var o = new List<ReplaySample>(a.Count);
            for (int i = 0; i < a.Count; i++)
            {
                var src = a[Math.Max(0, i - lag)];
                int j0 = Math.Max(0, i - lag - Span), j1 = Math.Min(a.Count - 1, Math.Max(0, i - lag + Span));
                double dx = a[j1].x - a[j0].x, dy = a[j1].y - a[j0].y, l = Geom2D.Length(dx, dy);
                if (l == 0) l = 1;
                dx /= l; dy /= l;
                double off = s * (across + T.DriftM * Math.Sin(a[i].t * 2 * Math.PI / T.DriftPeriodS + phase));
                var q = src.Copy();
                q.t = a[i].t; q.x = src.x + dy * off; q.y = src.y - dx * off;
                // as high over the snow as the lead (where the snow has a height)
                double g = view.Ground(q.x, q.y), g0 = view.Ground(src.x, src.y);
                if (!double.IsNaN(g) && !double.IsNaN(g0)) q.z = g + (src.z - g0);
                q.f = (src.f & ~16) | (goofy ? 16 : 0);
                o.Add(q);
            }
            return o;
        }

        static bool NearStart(List<ReplaySample> bs, ShotView view) =>
            view.Sees(bs[0].x, bs[0].y, bs[0].z) && view.Distance(bs[0].x, bs[0].y, bs[0].z) < T.NearM;

        static double MinGap(List<List<ReplaySample>> riders)
        {
            double min = double.PositiveInfinity;
            for (int j = 0; j < riders[0].Count; j++)
                for (int p = 0; p < riders.Count; p++)
                    for (int q = p + 1; q < riders.Count; q++)
                        min = Math.Min(min, Geom2D.Length(riders[p][j].x - riders[q][j].x, riders[p][j].y - riders[q][j].y));
            return min;
        }

        /// <summary>one cut for the whole group, CutBeforeS before the first of them comes into sight</summary>
        static List<GroupRider> Cut(List<List<ReplaySample>> riders, bool crest, ShotView view)
        {
            double first = double.PositiveInfinity;
            foreach (var rs in riders)
            {
                int k = rs.FindIndex(q => view.Sees(q.x, q.y, q.z));
                if (k >= 0) first = Math.Min(first, k * SampleDt);
            }
            double cut = double.IsPositiveInfinity(first) ? 0 : Math.Max(0, first - T.CutBeforeS);
            int from = (int)Math.Ceiling(cut / SampleDt - 1e-9);
            var group = new List<GroupRider>();
            foreach (var rs in riders)
            {
                var s = rs.GetRange(Math.Min(from, rs.Count - 1), rs.Count - Math.Min(from, rs.Count - 1));
                var s0 = s[0];
                var sl = s[s.Count - 1];
                bool startSeen = view.Sees(s0.x, s0.y, s0.z);
                double startDist = Math.Round(view.Distance(s0.x, s0.y, s0.z));
                double nearest = double.PositiveInfinity, seen = 0;
                foreach (var q in s)
                {
                    nearest = Math.Min(nearest, view.Distance(q.x, q.y, q.z));
                    if (view.Sees(q.x, q.y, q.z)) seen += SampleDt;
                }
                group.Add(new GroupRider
                {
                    Samples = s, Nearest = Math.Round(nearest), InView = seen,
                    Start = !startSeen ? "out of sight"
                        : startDist >= T.NearM ? (crest ? "far crest (fades in)" : "far (fades in)")
                        : $"in view {startDist:0} m (fades in)",
                    End = view.Sees(sl.x, sl.y, sl.z) ? "in view (fades out)" : "out of sight",
                });
            }
            return group;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI.Map
{
    public enum DropKind { lift, peak, run, trial }

    /// <summary>a lift line as TS world/Lifts.ts builds it, with its feature (the drop zones name it)</summary>
    public sealed class MapLift : LiftLine
    {
        public LiftFeature feature;
        /// <summary>the line the mountain view draws: the loading point, the places it bends, the unloading point (pack m)</summary>
        public double[][] line;
    }

    /// <summary>a mountain view drop zone (TS world/DropZones.ts DropZone): pack metres, the names folded into it</summary>
    public sealed class DropZone
    {
        public string name;
        public DropKind kind;
        public double x, y, z;
        public readonly List<string> also = new List<string>();
        /// <summary>a lift top: the lift (the drop steps off it as the chair would)</summary>
        public MapLift lift;
        /// <summary>a trial start: the course (a drop there rides it)</summary>
        public Course course;
        internal double prio;
    }

    /// <summary>
    /// FEAT-453 (U-70): the mountain view's drop zones from the pack's own data (TS world/DropZones.ts, FEAT-054): every lift
    /// top, the named peaks inside the resort, the top of every named run that drops 40 m or more, and the time trial starts.
    /// Places within 250 m of a stronger one fold into it; trial starts are their own layer. <see cref="Spot"/> is where the
    /// rider lands (TS MountainView.spot).
    /// </summary>
    public static class DropZones
    {
        const double CLUSTER_M = 250, RUN_MIN_DROP = 40;

        /// <summary>TS world/Lifts.ts kindOf: the contract's gondola types, then the surface lifts and the carpet</summary>
        static LiftKind KindOf(string type, LiftTowerRule towers)
        {
            if (towers.IsGondola(type)) return LiftKind.gondola;
            switch (type)
            {
                case "platter": case "t-bar": case "j-bar": case "rope_tow": return LiftKind.surface;
                case "magic_carpet": return LiftKind.carpet;
                default: return LiftKind.chair;
            }
        }

        /// <summary>
        /// The lift lines as TS world/Lifts.ts build() makes them before any terrain is in (the session builds its zones then):
        /// the loading and unloading points 8 m in from the stations, at the station heights along the line.
        /// </summary>
        public static List<MapLift> Lifts(Features f, LiftTowerRule towers)
        {
            var o = new List<MapLift>();
            foreach (var l in f.Lifts)
            {
                if (l.Stations == null || l.Stations.Length < 2) continue;
                double[] a = l.Stations[0], b = l.Stations[l.Stations.Length - 1];
                double dirX = b[0] - a[0], dirY = b[1] - a[1], dirLen = Geom2D.Length(dirX, dirY), dl = dirLen > 0 ? dirLen : 1;
                double LineZ(double x, double y) => a[2] + (b[2] - a[2]) * Math.Max(0, Math.Min(1, ((x - a[0]) * dirX + (y - a[1]) * dirY) / (dl * dl)));
                var line = new MapLift { feature = l, kind = KindOf(l.Type, towers) };
                var corners = LiftBends.Corners(l);
                LiftBends.SetEnds(line, corners);
                line.downWider = LiftRuntime.DownWider(line.kind, l);
                foreach (var end in new[] { line.bottom, line.top }) end[2] = LineZ(end[0], end[1]);
                var bends = corners.Skip(1).Take(corners.Length - 2);
                line.line = (line.upFromA ? bends : bends.Reverse()).Prepend(line.bottom).Append(line.top).ToArray();
                o.Add(line);
            }
            return o;
        }

        public static List<DropZone> Build(PackReader pack, IReadOnlyList<MapLift> lifts, IReadOnlyList<Course> courses)
        {
            var cands = new List<DropZone>();
            DropZone Zone(string name, DropKind kind, double x, double y, double z, double prio) => new DropZone { name = name, kind = kind, x = x, y = y, z = z, prio = prio };
            // a lift top outranks a peak, a peak a run top; inside each, the bigger one first
            foreach (var l in lifts)
            {
                if (l.kind == LiftKind.carpet) continue;
                var z = Zone(l.feature.Name ?? "Lift top", DropKind.lift, l.top[0], l.top[1], l.top[2], 3e6 + l.top[2] - l.bottom[2]);
                z.lift = l;
                cands.Add(z);
            }
            var b = pack.Meta.Bounds;
            foreach (var p in pack.Features.Peaks)
                if (!string.IsNullOrEmpty(p.Name) && p.X > b.MinX && p.X < b.MaxX && p.Y > b.MinY && p.Y < b.MaxY) cands.Add(Zone(p.Name, DropKind.peak, p.X, p.Y, p.Z, 2e6 + p.Z));
            // each named run's highest end and its biggest drop, in the order the names first appear (a JS Map)
            var order = new List<string>();
            var runs = new Dictionary<string, (double[] top, double drop)>();
            foreach (var r in pack.Features.Runs)
            {
                if (string.IsNullOrEmpty(r.Name) || r.Area || r.Points == null || r.Points.Length < 2) continue;
                double[] a = r.Points[0], e = r.Points[r.Points.Length - 1];
                var (top, low) = a[2] >= e[2] ? (a, e) : (e, a);
                bool had = runs.TryGetValue(r.Name, out var prev);
                if (!had) order.Add(r.Name);
                runs[r.Name] = (!had || top[2] > prev.top[2] ? top : prev.top, Math.Max(had ? prev.drop : 0, top[2] - low[2]));
            }
            foreach (var name in order)
            {
                var r = runs[name];
                if (r.drop >= RUN_MIN_DROP) cands.Add(Zone(name, DropKind.run, r.top[0], r.top[1], r.top[2], 1e6 + r.drop));
            }
            var places = Cluster(cands.OrderByDescending(c => c.prio)); // stable, as JS sort
            var starts = Cluster(courses.Select(c => { var z = Zone(c.name, DropKind.trial, c.start[0], c.start[1], c.start[2], c.drop); z.course = c; return z; }));
            places.AddRange(starts);
            return places;
        }

        /// <summary>greedy: each place (strongest first) starts a zone, or folds into the first zone within CLUSTER_M</summary>
        static List<DropZone> Cluster(IEnumerable<DropZone> cands)
        {
            var o = new List<DropZone>();
            foreach (var c in cands)
            {
                var near = o.FirstOrDefault(z => Geom2D.Length(z.x - c.x, z.y - c.y) < CLUSTER_M);
                if (near == null) o.Add(c);
                else if (near.name != c.name && !near.also.Contains(c.name)) near.also.Add(c.name);
            }
            return o;
        }

        /// <summary>
        /// Where the rider lands, facing downhill, [x, y, heading] (TS MountainView.spot): 6 m above a course's start on its
        /// line; else clear snow by the zone (a lift top: where its chair puts you off, out of the station). The trees round
        /// the zone must be in <paramref name="ride"/>'s collider first.
        /// </summary>
        public static double[] Spot(DropZone z, LiftRide ride)
        {
            if (z.course != null)
            {
                var c = z.course;
                return new[] { c.start[0] - c.dir[0] * 6, c.start[1] - c.dir[1] * 6, Math.Atan2(c.dir[0], c.dir[1]) };
            }
            return z.lift != null ? ride.unloadSpot(z.lift) : ride.dropSpot(z.x, z.y);
        }
    }
}

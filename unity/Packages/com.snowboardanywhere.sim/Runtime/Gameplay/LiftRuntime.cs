using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Lifts
{
    /// <summary>what stands at a lift's ends (<see cref="LiftRuntime.Station"/>)</summary>
    public enum StationKind { Gondola, Express, SixSeat, Fixed, Surface }

    /// <summary>
    /// FEAT-441 (U-52): one lift's line, the TS world/Lifts.ts `build` without the meshes: the towers (the pack's, else
    /// spaced by the contract's rule, plus a tower wherever a span would run closer than 7 m to loaded ground), the
    /// haul rope with its sag, and where every carrier and the rider's seat are at a time. Pack metres, double, no
    /// UnityEngine. It is the sims' <see cref="LiftLine"/> (kind, speed, riderDrop, length, lateral, upFromA, bottom, top,
    /// towerUp), as TS LiftRuntime extends LiftLine, so the lift ride and Outrun ride these.
    /// </summary>
    public sealed partial class LiftRuntime : LiftLine
    {
        /// <summary>height of the chair seat below the cable (hanger and chair)</summary>
        public const double SEAT_DROP = 2.1;
        /// <summary>the chair's seat top below its grip (m)</summary>
        public const double CHAIR_SEAT_TOP = -SEAT_DROP + 0.04;
        /// <summary>the gondola cabin's floor top below its grip, and its bench's height over the floor (m, TS CABIN)</summary>
        public const double CABIN_FLOOR_Y = -3.7, CABIN_BENCH_H = 0.48;
        /// <summary>the cabin's width and depth (along the line), and its benches' depth out from the end walls (m, TS CABIN)</summary>
        public const double CABIN_W = 2.2, CABIN_D = 2.6, CABIN_BENCH_D = 0.45;
        /// <summary>how far from the cabin's middle, along the line, a rider's hips sit on a bench (m)</summary>
        public const double CABIN_SEAT_Z = CABIN_D / 2 - 0.04 - CABIN_BENCH_D * 0.6;
        /// <summary>how far above the rider origin the seated pose's backside rests (m): the seat top goes there</summary>
        public const double SEAT_TOP = 0.32;
        /// <summary>the rider origin below the cable in a gondola: grip on the cable, rider on the bench </summary>
        public const double GONDOLA_RIDER_DROP = -(CABIN_FLOOR_Y + CABIN_BENCH_H) + SEAT_TOP;
        static double Speed(LiftKind k) => k == LiftKind.chair ? 2.6 : k == LiftKind.gondola ? 5.0 : k == LiftKind.surface ? 2.2 : 0.9;
        static double Spacing(LiftKind k) => k == LiftKind.chair ? 22 : k == LiftKind.gondola ? 60 : k == LiftKind.surface ? 10 : 0;

        public LiftFeature feature;
        /// <summary>how far from the centre line the rope the rider goes up on runs (m)</summary>
        public double lateralOff;
        /// <summary>
        /// between a gondola's two ropes (m): the 6.4 m track of a real ten-seat one (docs/research/real-structures.md), so
        /// cabins pass well clear of each other
        /// </summary>
        public const double GONDOLA_GAUGE = 6.4;
        /// <summary>between a six-seat chair's two ropes (m): the 6.1 m track of real ones (docs/research/real-structures.md)</summary>
        public const double SIX_GAUGE = 6.1;
        /// <summary>between the two ropes (m)</summary>
        public double gauge;
        /// <summary>which rope goes up: +1 the one from station a to b, -1 the one back</summary>
        int UpSide => upFromA ? 1 : -1;
        /// <summary>
        /// how far to the right of the way from station a to b a rope runs (m). The up rope never moves, as boarding and the
        /// rider's seat are on it: a wider gauge moves the other one out
        /// </summary>
        public double RopeAt(int side) => side * (side == UpSide ? lateralOff : gauge - lateralOff);
        /// <summary>how far to that side the middle of the two ropes is, where towers stand (m)</summary>
        public double Middle => (RopeAt(1) + RopeAt(-1)) / 2;
        /// <summary>the cable centre line (pack x, y, z), station a to station b, and the cumulative length along it</summary>
        public double[][] curve;
        public double[] cum;
        /// <summary>which way the line runs at each point of <see cref="curve"/>, station a to station b, unit (pack x, y)</summary>
        public double[][] along;
        /// <summary>the towers: x, y, zGround, height</summary>
        public List<double[]> towers;
        /// <summary>the same where they are drawn (<see cref="Stand"/>), in the same order</summary>
        public List<double[]> standing;
        public int nCarriers, seats;
        public double spacing, offset;
        /// <summary>BUG-058: metres the carriers have moved along the loop to keep the rider's own in its slot (kept over rebuilds)</summary>
        public double shift;

        public static LiftKind KindOf(string type, LiftTowerRule rule)
        {
            if (rule.IsGondola(type)) return LiftKind.gondola;
            if (type == "platter" || type == "t-bar" || type == "j-bar" || type == "rope_tow") return LiftKind.surface;
            if (type == "magic_carpet") return LiftKind.carpet;
            return LiftKind.chair;
        }

        /// <summary>
        /// the lift lets go of the rope at its stations. No pack field says so (OSM's aerialway:detachable is not in it), so it
        /// is read off the name resorts give one, or a capacity (people an hour) that a fixed chair seldom reaches
        /// </summary>
        public static bool Detachable(LiftFeature f) =>
            f.Capacity >= 2400 || new[] { "express", "high speed", "superchair" }.Any(w =>
                (f.Name ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>what stands at the lift's ends</summary>
        public StationKind Station => kind == LiftKind.gondola ? StationKind.Gondola
            : kind == LiftKind.surface ? StationKind.Surface : seats == 6 ? StationKind.SixSeat
            : Detachable(feature) ? StationKind.Express : StationKind.Fixed;

        static double UpRopeOff(LiftKind kind) => kind == LiftKind.surface ? 0.9 : 1.6;

        static int SeatsOf(LiftFeature f)
        {
            double cap = f.Capacity ?? 2400;
            return cap >= 3000 ? 6 : cap >= 1800 ? 4 : 2;
        }

        static double GaugeOf(LiftKind kind, int seats) => kind == LiftKind.gondola ? GONDOLA_GAUGE
            : kind == LiftKind.chair && seats == 6 ? SIX_GAUGE : 2 * UpRopeOff(kind);

        /// <summary><see cref="LiftLine.downWider"/> of a lift of this kind</summary>
        public static double DownWider(LiftKind kind, LiftFeature f) => GaugeOf(kind, SeatsOf(f)) - 2 * UpRopeOff(kind);

        /// <summary>
        /// a station's length along the line and width across it (m). Six-seat chairs pass 0.27 m inside the posts at their
        /// station's edges
        /// </summary>
        public static (double length, double width) StationSize(StationKind k) => k == StationKind.Gondola ? (20, 9)
            : k == StationKind.SixSeat ? (14, 10.4) : (14, 7);

        /// <summary>a chair's bench width for `seats` riders (m)</summary>
        public static double ChairWidth(int seats) => Math.Max(1.6, seats * 0.55 + 0.3);

        /// <summary>the cable's sag at mid span</summary>
        public static double Sag(double span, LiftKind kind) => kind == LiftKind.surface ? Math.Min(1.2, span * 0.012) : Math.Min(6, span * 0.025);

        /// <summary>the loaded terrain's height (finest set first), NaN where no tile has loaded (TS Lifts.realGround)</summary>
        public static double RealGround(PackReader r, double x, double y)
        {
            foreach (var s in r.Sets)
            {
                if (!s.Contains(x, y)) continue;
                double h = s.Sample(x, y);
                if (!double.IsNaN(h)) return h;
            }
            return double.NaN;
        }

        /// <summary>
        /// Build a lift on the ground loaded now. <paramref name="realGround"/> is the height of the loaded terrain at (x, y),
        /// or NaN where no tile has loaded (never a fallback: that put cables underground, BUG-011). Station heights are the
        /// pipeline's (1 m DEM). Needs two or more stations. With <paramref name="into"/>, rebuilds that lift in place (a ride
        /// in progress goes on) and keeps its shift. A line with no pylons gets the contract's <paramref name="rule"/>:
        /// one per spacing m between the end stations at the gondola or chair height, as MapPacker's lift_towers.py places
        /// them, so a pack that has them and one that doesn't look alike.
        /// </summary>
        public static LiftRuntime Build(LiftFeature lift, Func<double, double, double> realGround, LiftTowerRule rule,
            LiftRuntime into = null)
        {
            var a = lift.Stations[0];
            var b = lift.Stations[lift.Stations.Length - 1];
            var kind = KindOf(lift.Type, rule);
            double dirX = b[0] - a[0], dirY = b[1] - a[1];
            double dirLen = Geom2D.Length(dirX, dirY), dl = dirLen > 0 ? dirLen : 1;
            // ground along the line: loaded terrain where there is some, else straight between the station heights
            double LineZ(double x, double y)
            {
                double t = Math.Max(0, Math.Min(1, ((x - a[0]) * dirX + (y - a[1]) * dirY) / (dl * dl)));
                return a[2] + (b[2] - a[2]) * t;
            }
            double Ground(double x, double y) { double h = realGround(x, y); return double.IsNaN(h) ? LineZ(x, y) : h; }
            var corners = LiftBends.Corners(lift);
            var rt = into ?? new LiftRuntime();
            rt.feature = lift; rt.kind = kind; rt.speed = Speed(kind);
            LiftBends.SetEnds(rt, corners);
            foreach (var end in new[] { rt.bottom, rt.top }) end[2] = Ground(end[0], end[1]);
            rt.towerUp = new double[0]; rt.towers = new List<double[]>(); rt.standing = new List<double[]>();
            rt.riderDrop = 0;

            if (kind == LiftKind.carpet)
            {
                int nc = Math.Max(2, (int)Math.Ceiling(dl / 4));
                var belt = new List<double[]>();
                for (int i = 0; i <= nc; i++)
                {
                    double t = (double)i / nc, x = a[0] + dirX * t, y = a[1] + dirY * t;
                    belt.Add(new[] { x, y, Ground(x, y) + 0.05 });
                }
                rt.Run(belt, corners);
                return rt;
            }

            double towerH = kind == LiftKind.surface ? 4.5 : kind == LiftKind.gondola ? rule.GondolaHeight : rule.ChairHeight;
            double termH = kind == LiftKind.surface ? 3.6 : 7.5; // cable height at the terminals
            var towers = rt.towers;
            if (lift.Towers == null || lift.Towers.Length == 0)
            {
                int n = Math.Max(1, (int)Math.Floor(dl / (kind == LiftKind.surface ? 60 : rule.Spacing)));
                for (int i = 1; i < n; i++)
                {
                    double t = (double)i / n, x = a[0] + dirX * t, y = a[1] + dirY * t;
                    towers.Add(new[] { x, y, Ground(x, y), towerH });
                }
            }
            else foreach (var t in lift.Towers) towers.Add(new[] { t[0], t[1], t[2], kind == LiftKind.surface ? towerH : t[3] });
            // terminals sit on the station heights from the 1 m DEM
            var anchors = new List<double[]> { new[] { a[0], a[1], a[2] + termH } };
            foreach (var t in towers) anchors.Add(new[] { t[0], t[1], t[2] + t[3] });
            anchors.Add(new[] { b[0], b[1], b[2] + termH });
            // ground clearance: where a span runs closer than CLEARANCE to loaded terrain, a tower at the worst point;
            // points without loaded terrain are skipped, not guessed
            double clearance = kind == LiftKind.surface ? 2.6 : 7;
            for (int guard = 0; guard < 80; guard++)
            {
                double worst = 0, wx = 0, wy = 0;
                int wi = -1;
                for (int i = 0; i < anchors.Count - 1; i++)
                {
                    var p0 = anchors[i];
                    var p1 = anchors[i + 1];
                    double span = Geom2D.Length(p1[0] - p0[0], p1[1] - p0[1]);
                    if (span < 25) continue;
                    double sag = Sag(span, kind);
                    int n = Math.Min(60, Math.Max(4, (int)Math.Floor(span / 8)));
                    for (int k = 1; k < n; k++)
                    {
                        double t = (double)k / n;
                        double x = p0[0] + (p1[0] - p0[0]) * t, y = p0[1] + (p1[1] - p0[1]) * t;
                        double g = realGround(x, y);
                        if (double.IsNaN(g)) continue;
                        double z = p0[2] + (p1[2] - p0[2]) * t - sag * 4 * t * (1 - t);
                        double v = g + clearance - z;
                        if (v > worst) { worst = v; wi = i; wx = x; wy = y; }
                    }
                }
                if (wi < 0) break;
                double gz = realGround(wx, wy);
                anchors.Insert(wi + 1, new[] { wx, wy, gz + towerH });
                towers.Add(new[] { wx, wy, gz, towerH });
            }
            // the cable with catenary sag between anchors
            var pts = new List<double[]>();
            for (int i = 0; i < anchors.Count - 1; i++)
            {
                var p0 = anchors[i];
                var p1 = anchors[i + 1];
                double span = Geom2D.Length(p1[0] - p0[0], p1[1] - p0[1]);
                double sag = Sag(span, kind);
                int segs = (int)Math.Max(4, Math.Min(12, Math.Floor(span / 20 + 0.5)));
                for (int k = 0; k < segs; k++)
                {
                    double t = (double)k / segs;
                    double z = p0[2] + (p1[2] - p0[2]) * t - sag * 4 * t * (1 - t);
                    pts.Add(new[] { p0[0] + (p1[0] - p0[0]) * t, p0[1] + (p1[1] - p0[1]) * t, z });
                }
            }
            pts.Add((double[])anchors[anchors.Count - 1].Clone());
            rt.Run(pts, corners);
            rt.lateralOff = UpRopeOff(kind);
            rt.seats = SeatsOf(lift);
            rt.gauge = GaugeOf(kind, rt.seats);
            rt.downWider = DownWider(kind, lift);
            rt.spacing = Spacing(kind);
            rt.nCarriers = Math.Max(2, (int)Math.Floor(2 * rt.length / rt.spacing));
            rt.riderDrop = kind == LiftKind.gondola ? GONDOLA_RIDER_DROP : kind == LiftKind.surface ? 0 : SEAT_DROP;
            var up = new double[towers.Count];
            var lo = rt.upFromA ? a : b;
            for (int i = 0; i < up.Length; i++)
                up[i] = corners.Length > 2 ? rt.AlongFromBottom(towers[i]) : Geom2D.Length(towers[i][0] - lo[0], towers[i][1] - lo[1]);
            Array.Sort(up);
            rt.towerUp = up;
            rt.offset = Phase(lift) * rt.spacing;
            rt.standing = towers.ConvertAll(t => { var s = rt.Stand(t); return new[] { s.x, s.y, s.z, t[3] }; });
            return rt;
        }

        /// <summary>cumulative length along the curve (summed in the TS order: x, then height, then y)</summary>
        void Measure()
        {
            cum = new double[curve.Length];
            for (int i = 1; i < curve.Length; i++)
            {
                double dx = curve[i][0] - curve[i - 1][0], dy = curve[i][1] - curve[i - 1][1], dz = curve[i][2] - curve[i - 1][2];
                cum[i] = cum[i - 1] + Math.Sqrt(dx * dx + dz * dz + dy * dy);
            }
            length = cum[cum.Length - 1];
        }

        /// <summary>BUG-078: where the carriers start along their spacing, 0..1, from the name and bottom station, the same on every load</summary>
        static double Phase(LiftFeature lift)
        {
            var st = lift.Stations[0];
            var parts = new string[st.Length];
            // DetMath: JS rounding into the hash, so the carriers start where TS's do
            for (int i = 0; i < st.Length; i++) parts[i] = ((long)DetMath.round(st[i])).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Hash.fnv01($"{lift.Name ?? ""}|{lift.Type}|{string.Join(",", parts)}");
        }

        /// <summary>Rideable length between the loading and unloading points.</summary>
        public double RideLength => rideLength(this);

        /// <summary>
        /// The rider's seat (pack x, y, z) `up` m from the loading point along the line (TS Lifts.seatAt): on the up rope,
        /// riderDrop below the cable; a carpet carries you on the belt.
        /// </summary>
        public double[] SeatAt(double up, double[] o)
        {
            double dd = up + LOAD_OFFSET, d = upFromA ? dd : length - dd;
            OnRope(Math.Max(0, Math.Min(length, d)), UpSide, o); // a carpet's gauge is 0: both its ropes are the belt
            o[2] -= riderDrop;
            return o;
        }

        /// <summary>how far every carrier has moved round the loop from its slot at `time` s (m), unwrapped</summary>
        public double Travel(double time) => time * speed + offset + shift;

        /// <summary>
        /// Carrier i's grip on the rope at `time` s (pack x, y, z, into o), and which rope: +1 the one from station a to b,
        /// -1 the one back (TS Lifts.placeCarriers). The carrier hangs below this point (its mesh's origin is the grip).
        /// </summary>
        public int CarrierAt(int i, double time, double[] o) => CarrierAt(i, time, o, out _);

        /// <summary>
        /// And the heading it travels on (radians clockwise from north). Each faces its own rope's travel, as a detachable
        /// chair turns round the bull wheel
        /// </summary>
        public int CarrierAt(int i, double time, double[] o, out double heading)
        {
            double loop = 2 * length;
            double d = ((i * spacing + time * speed + offset + shift) % loop + loop) % loop;
            int side = 1;
            if (d > length) { d = loop - d; side = -1; }
            var (x, y) = OnRope(d, side, o);
            heading = Math.Atan2(side * x, side * y);
            return side;
        }

        /// <summary>
        /// BUG-058: shift the carriers so the one nearest the rider (`up` m from the loading point) is exactly at the rider.
        /// The ride runs fast-forwarded, so the rider would catch the carrier ahead; instead the line keeps step with them.
        /// </summary>
        public void KeepStep(double time, double up)
        {
            if (nCarriers == 0 || spacing <= 0) return;
            double loop = 2 * length;
            double u = upFromA ? up + LOAD_OFFSET : 2 * length - (length - up - LOAD_OFFSET);
            double best = double.PositiveInfinity;
            for (int i = 0; i < nCarriers; i++)
            {
                double d = i * spacing + time * speed + offset + shift;
                double e = (((u - d) % loop) + loop * 1.5) % loop - loop / 2;
                if (Math.Abs(e) < Math.Abs(best)) best = e;
            }
            shift = (shift + best) % loop;
        }
    }
}

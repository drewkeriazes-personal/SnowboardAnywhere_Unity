using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Riding a lift back up (sim/LiftRide.ts). In a bottom terminal's boarding zone and slow, the board key puts the
    /// rider on a chair (FEAT-323: with two or more lifts in range, on the one picked from a list); the rider then
    /// follows the cable at chair speed. Pressing again skips to the top; lifts run at RIDE_SPEEDUP x real speed and
    /// holding tuck multiplies that by FAST_FORWARD. At the top the rider steps off beside the station, clear of its roof
    /// and the cable, pushing off downhill at UNLOAD_PUSH (BUG-151); out of a gondola they step out on foot (BUG-058).
    /// </summary>
    public sealed class LiftRide : IRideState
    {
        public const double PROMPT_RANGE = 60; // m: show the boarding card
        /// <summary>FEAT-323: the boarding zone, metres from a lift's loading point (BUG-150: the gold ring's radius)</summary>
        public const double BOARD_RANGE = 28;
        /// <summary>BUG-150: how far from the loading point a lift-line maze's corral can reach</summary>
        const double MAZE_REACH = 40;
        /// <summary>FEAT-323: the gentle coast-down near the loading point stays at the old 14 m zone</summary>
        public const double COAST_RANGE = 14;
        public const double BOARD_SPEED = 6; // m/s
        public const double RIDE_SPEEDUP = 4;
        public const double FAST_FORWARD = 5;
        const double UNLOAD_CLEAR = 1.5, UNLOAD_RUN = 10, UNLOAD_SEARCH = 60, UNLOAD_MIN_SLOPE = 4;
        const double STATION_CLEAR = 2, CABLE_CLEAR = 4;
        public const double UNLOAD_PUSH = 2.5;

        /// <summary>
        /// BUG-151: where the rider may not be set down at the top of lift `l`: under the station's roof, inside the drawn
        /// terminal (14 x 7 m chair, 20 x 9 m gondola), or under the cable coming up to it; to the left, further by as much as
        /// the rope going down is (<see cref="LiftLine.downWider"/>). True: keep out.
        /// </summary>
        public static Func<double, double, bool> unloadKeepOut(LiftLine l, IReadOnlyList<BuildingFeature> buildings)
        {
            double d = Geom2D.Length(l.top[0] - l.bottom[0], l.top[1] - l.bottom[1]);
            var (ux, uy) = l.UpAtTop;
            double nx = l.top[0] + ux * LiftLine.LOAD_OFFSET, ny = l.top[1] + uy * LiftLine.LOAD_OFFSET;
            double tl = l.kind == LiftKind.gondola ? 20 : l.kind == LiftKind.chair ? 14 : 4;
            double tw = l.kind == LiftKind.gondola ? 9 : l.kind == LiftKind.chair ? 7 : 4;
            var roofs = buildings.Where(b => b.Points.Length >= 3 && Buildings.polyDist(b.Points, nx, ny) < 60).Select(b => b.Points).ToArray();
            return (x, y) =>
            {
                double a = (x - nx) * ux + (y - ny) * uy, right = (x - nx) * uy - (y - ny) * ux;
                double c = Math.Max(right, -right - l.downWider);
                if (Math.Abs(a) < tl / 2 + STATION_CLEAR && c < tw / 2 + STATION_CLEAR) return true;
                if (a < 0 && a > -(d + 2 * LiftLine.LOAD_OFFSET) && c < CABLE_CLEAR) return true;
                foreach (var r in roofs) if (Buildings.polyDist(r, x, y) < STATION_CLEAR) return true;
                return false;
            };
        }

        public LiftLine lift;
        /// <summary>metres travelled from the bottom terminal</summary>
        public double up;
        /// <summary>nearest boardable lift within PROMPT_RANGE (for the prompt card), and its distance</summary>
        public LiftLine nearby;
        public double nearbyDist = double.PositiveInfinity;
        /// <summary>cable height at the rider's position along the line</summary>
        public double cableY;
        /// <summary>up and cableY one step back, for drawing between the two</summary>
        double upWas, cableWas;
        /// <summary>true on the step the chair passes a tower (for the clunk sound)</summary>
        public bool passedTower;
        public bool airborneRide => lift != null && (lift.kind == LiftKind.chair || lift.kind == LiftKind.gondola);
        public bool canBoard;
        /// <summary>FEAT-323: the boarding zone radius in metres (BOARD_RANGE, or ?boardRange=)</summary>
        public double boardRange = BOARD_RANGE;
        /// <summary>FEAT-323: every lift whose boarding zone the rider is in, nearest first</summary>
        public List<LiftLine> choices = new List<LiftLine>();
        /// <summary>reason shown when in range but not boardable: "fast", "air" or ""</summary>
        public string blocker = "";
        /// <summary>true while fast-forwarding (for the prompt)</summary>
        public bool fast;
        /// <summary>FEAT-073 / BUG-150: a lift-line maze's corral, which also boards past the zone; null: no corrals</summary>
        public Func<LiftLine, double, double, bool> gate;

        readonly Vec3 seat = new Vec3(), seat2 = new Vec3();
        readonly IGround pack;
        readonly IReadOnlyList<BuildingFeature> buildings;
        readonly ILiftNetwork lifts;
        readonly Func<double, double, double, double, bool> blocked;

        /// <param name="blocked">TS Collider.blocked(x, y, z, clear) (Collider.blocked), or null for no collider</param>
        public LiftRide(IGround pack, IReadOnlyList<BuildingFeature> buildings, ILiftNetwork lifts, Func<double, double, double, double, bool> blocked = null)
        {
            this.pack = pack; this.buildings = buildings ?? new BuildingFeature[0]; this.lifts = lifts; this.blocked = blocked;
        }

        public bool riding => lift != null;

        /// <summary>up, as drawn `alpha` of a step past the last one (RideSteps.Alpha)</summary>
        public double upAt(double alpha) => upWas + (up - upWas) * alpha;
        /// <summary>cableY, as drawn `alpha` of a step past the last one</summary>
        public double cableAt(double alpha) => cableWas + (cableY - cableWas) * alpha;
        LiftLine IRideState.lift => lift;
        double IRideState.up => up;
        bool IRideState.fast => fast;

        /// <summary>Call every step before the rider's. Returns true when the rider is on a lift (his own step skipped).</summary>
        public bool update(Rider rider, double dt, bool boardPressed, bool fastHeld = false)
        {
            if (lift == null)
            {
                var g = gate; double r = boardRange;
                choices = lifts.boardableNear(rider.X, rider.Y, g != null ? Math.Max(r, MAZE_REACH) : r)
                    .Where(l => Geom2D.Length(l.bottom[0] - rider.X, l.bottom[1] - rider.Y) < r || (g != null && g(l, rider.X, rider.Y)))
                    .ToList();
                nearby = choices.Count > 0 ? choices[0] : lifts.nearestBoardable(rider.X, rider.Y, PROMPT_RANGE);
                nearbyDist = nearby != null
                    ? Geom2D.Length(nearby.bottom[0] - rider.X, nearby.bottom[1] - rider.Y)
                    : double.PositiveInfinity;
                bool inZone = choices.Count > 0;
                blocker = !inZone ? "" : !rider.OnGround ? "air" : rider.Speed > BOARD_SPEED ? "fast" : "";
                canBoard = inZone && blocker == "";
                if (inZone && nearbyDist < COAST_RANGE && rider.OnGround && rider.Speed > 0.5) { double f = Math.Exp(-dt * 1.2); rider.Vx *= f; rider.Vy *= f; }
                if (boardPressed && canBoard && nearby != null && choices.Count == 1) board(rider, nearby);
                return lift != null;
            }
            double len = lifts.rideLength(lift);
            if (boardPressed) up = len; // skip to the top
            double before = upWas = up;
            cableWas = cableY;
            fast = fastHeld;
            up += lift.speed * dt * RIDE_SPEEDUP * (fastHeld ? FAST_FORWARD : 1);
            passedTower = lift.towerUp.Any(t => t > before + LiftLine.LOAD_OFFSET && t <= up + LiftLine.LOAD_OFFSET);
            if (up >= len) { unload(rider); return false; }
            rider.KeepPose();
            place(rider);
            rider.TakePose();
            return true;
        }

        /// <summary>FEAT-323: board a lift picked from `choices` (the lift picker). False when it is no longer in reach.</summary>
        public bool boardLift(Rider rider, LiftLine l)
        {
            if (lift != null || !canBoard || !choices.Contains(l)) return false;
            board(rider, l);
            return true;
        }

        void board(Rider rider, LiftLine l)
        {
            rider.StrapInNow();
            lift = l;
            up = 0;
            choices = new List<LiftLine>(); canBoard = false;
            rider.Vx = rider.Vy = rider.Vz = 0; rider.Speed = 0; rider.Skid = 0; rider.Crashed = 0;
            place(rider);
            upWas = up; cableWas = cableY;
        }

        void place(Rider rider)
        {
            var l = lift;
            lifts.seatAt(l, up, seat);
            cableY = seat.z + l.riderDrop;
            lifts.seatAt(l, Math.Min(lifts.rideLength(l), up + 2), seat2);
            rider.X = seat.x; rider.Y = seat.y;
            double len = lifts.rideLength(l);
            double ground = pack.groundHeight(rider.X, rider.Y);
            bool onSnow = l.kind == LiftKind.surface || l.kind == LiftKind.carpet;
            if (onSnow) rider.Z = ground;
            else
            {
                // the chair dips to the snow at the loading and unloading points
                double edge = Math.Min(up, len - up);
                rider.Z = edge < 12 ? ground + 0.7 + (seat.z - ground - 0.7) * Math.Max(0, edge / 12) : seat.z;
            }
            rider.OnGround = true;
            rider.Normal[0] = 0; rider.Normal[1] = 0; rider.Normal[2] = 1;
            double dx = seat2.x - seat.x, dy = seat2.y - seat.y;
            double gap = Geom2D.Length(dx, dy), dl = gap > 0 ? gap : 1;
            if (gap > 0.01) rider.Heading = rider.BoardYaw = Math.Atan2(dx, dy);
            rider.Vx = (dx / dl) * l.speed; rider.Vy = (dy / dl) * l.speed;
            rider.Speed = l.speed;
            if (onSnow) pack.groundNormal(rider.X, rider.Y, rider.Normal);
        }

        void unload(Rider rider)
        {
            var l = lift;
            lift = null;
            var spot = unloadSpot(l);
            rider.Reset(spot[0], spot[1], spot[2]);
            if (l.kind == LiftKind.gondola)
            {
                // BUG-058: out of the cabin on foot with the board from the rack, and strapping in where you stand
                rider.IsOnFoot = true; rider.StrapState = StrapState.On; rider.StrapT = 0;
                rider.Vx = rider.Vy = rider.Vz = 0; rider.Speed = 0;
                return;
            }
            // BUG-151: push off the chair, moving away from the station
            rider.Vx = Math.Sin(spot[2]) * UNLOAD_PUSH; rider.Vy = Math.Cos(spot[2]) * UNLOAD_PUSH; rider.Speed = UNLOAD_PUSH;
        }

        /// <summary>Where the rider steps off at the top of `l`, and the heading they push off on: [x, y, heading].</summary>
        public double[] unloadSpot(LiftLine l)
        {
            var (ux, uy) = l.UpAtTop;
            double side = l.upFromA ? 1 : -1;
            double nx = l.top[0] + ux * LiftLine.LOAD_OFFSET, ny = l.top[1] + uy * LiftLine.LOAD_OFFSET;
            double halfW = l.kind == LiftKind.gondola ? 4.5 : 3.5;
            double x = nx + l.lateral[0] * (halfW + 6) * side, y = ny + l.lateral[1] * (halfW + 6) * side;
            return clearSpot(x, y, Math.Atan2(l.lateral[0] * side, l.lateral[1] * side), unloadKeepOut(l, buildings), nx, ny);
        }

        /// <summary>FEAT-054: the mountain view's drop: the nearest clear snow round (x, y) with a clear run downhill. [x, y, heading]</summary>
        public double[] dropSpot(double x, double y) => clearSpot(x, y, downhill(x, y, 0), (a, b) => false, x, y);

        readonly double[] nrm = new double[3];
        double downhill(double x, double y, double fallback)
        {
            var n = pack.groundNormal(x, y, nrm);
            return Geom2D.Length(n[0], n[1]) > 0.02 ? Math.Atan2(n[0], n[1]) : fallback;
        }

        /// <summary>
        /// Rings outward from the nominal point (2 m steps, out to UNLOAD_SEARCH) for the nearest spot clear of buildings
        /// and trees, outside `keepOut`, with a clear run away from the station and at least UNLOAD_MIN_SLOPE; on each ring
        /// the lowest. The nearest clear flatter spot is the fallback.
        /// </summary>
        double[] clearSpot(double x0, double y0, double fallback, Func<double, double, bool> keepOut, double sx, double sy)
        {
            bool free(double x, double y, double clear)
            {
                if (keepOut(x, y)) return false;
                double z = pack.groundHeight(x, y);
                return !double.IsNaN(z) && (blocked == null || !blocked(x, y, z, clear));
            }
            bool runClear(double x, double y, double h)
            {
                double dx = Math.Sin(h), dy = Math.Cos(h);
                if (dx * (x - sx) + dy * (y - sy) < 0) return false;
                for (int t = 1; t <= UNLOAD_RUN; t++) if (!free(x + dx * t, y + dy * t, 0.5)) return false;
                return true;
            }
            double heading(double x, double y)
            {
                double h = downhill(x, y, fallback);
                return Math.Sin(h) * (x - sx) + Math.Cos(h) * (y - sy) >= 0 ? h : Math.Atan2(x - sx, y - sy);
            }
            double minNz = Math.Cos(UNLOAD_MIN_SLOPE * (Math.PI / 180));
            double[] flat = null;
            for (double r = 0; r <= UNLOAD_SEARCH; r += 2)
            {
                double steps = r == 0 ? 1 : Math.Ceiling((2 * Math.PI * r) / 2);
                double[] best = null, bestFlat = null;
                double bestZ = double.PositiveInfinity, bestFlatZ = double.PositiveInfinity;
                for (int k = 0; k < steps; k++)
                {
                    double a = (k / steps) * Math.PI * 2;
                    double x = x0 + Math.Cos(a) * r, y = y0 + Math.Sin(a) * r;
                    if (!free(x, y, UNLOAD_CLEAR)) continue;
                    double h = heading(x, y);
                    if (!runClear(x, y, h)) continue;
                    double z = pack.groundHeight(x, y);
                    bool steep = pack.groundNormal(x, y, nrm)[2] <= minNz;
                    if (steep && z < bestZ) { bestZ = z; best = new[] { x, y, h }; }
                    if (!steep && z < bestFlatZ) { bestFlatZ = z; bestFlat = new[] { x, y, h }; }
                }
                if (best != null) return best;
                if (flat == null && bestFlat != null) flat = bestFlat;
            }
            return flat ?? new[] { x0, y0, heading(x0, y0) };
        }

        /// <summary>Leave the lift at the current spot (used on R while riding).</summary>
        public void cancel() { lift = null; }
    }
}

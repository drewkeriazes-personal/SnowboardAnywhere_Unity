using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// FEAT-307 (U-63): static people on the runs, a port of TS world/StaticPeople.ts: a pair of skiers stopped across the
    /// fall line facing each other, chatting (1 in 10 pairs dead centre), or a lone snowboarder sitting facing downhill.
    /// The spots are <see cref="PeoplePlan"/>'s. A spot is settled once the rider comes within PLACE_R and its mask and
    /// 1 m terrain are in: the run's real middle and edges from the groomed mask, then the spot is checked (not in the
    /// trees or on rock, not too steep, not just below a rollover, clear of the trunks and roofs in the collider), trying
    /// the other side and then nearer the middle before it is dropped. Settled people are a few cylinders in the
    /// collider (kind 0, a hard obstacle: through <see cref="ColliderFeed"/>, one owner per spot) and a baked mesh within
    /// SHOW_R (PeopleBake), dropped past DROP_R, casting shadows within SHADOW_R; a spot's first mesh waits
    /// for the drawn terrain under it (<see cref="GroundReady"/>). Not ported: `visible` (hiding them and their posts, for a
    /// later Nature mode or People setting). This file is the rules, engine-free; the meshes are StaticPeople.Unity.cs.
    /// </summary>
    public sealed partial class StaticPeople
    {
        const double PLACE_R = 450, SHOW_R = 450, DROP_R = 650, SHADOW_R = 200;
        const double GROOMED = 0.35, EDGE_SEARCH = 60, DEFAULT_HALF = 10, MIN_HALF = 5, MAX_HALF = 40, MIN_SIDE = 4;
        const double MAX_SLOPE_PAIR = 28, MAX_SLOPE_SIT = 32, ROLLOVER = 8, MAX_CANOPY = 0.25, MAX_ROCK = 0.3;
        const int PER_FRAME = 2;
        /// <summary>a rollover is looked for this far up the fall line (m)</summary>
        static readonly double[] UPHILL = { 8, 14 };
        /// <summary>a pair: each skier this far along the contour from the middle, and this far up / down the fall line (m)</summary>
        const double PAIR_HALF = 0.78, PAIR_STAGGER = 0.24;

        public enum State { planned, placed, dropped }

        /// <summary>a collider part: offset from the spot (pack metres), radius, top above the snow</summary>
        public struct Part { public double x, y, r, top; }

        public sealed partial class Spot
        {
            public PlannedPerson plan;
            public State state;
            /// <summary>where it stands (pack metres) and the snow height there; the fall line and slope (rad)</summary>
            public double x, y, z, fx, fy, slope;
            /// <summary>the terrain resolution it was seated on (re-seated when finer arrives)</summary>
            public double res = double.PositiveInfinity;
            /// <summary>pair: +1 / -1, which way along the contour the first skier faces</summary>
            public int turn;
            public readonly Part[] parts = new Part[3];
            /// <summary>each post's top (m)</summary>
            public readonly double[] tops = new double[3];
            /// <summary>its mesh is drawn (built within SHOW_R once the ground under it is real, dropped past DROP_R)</summary>
            public bool built;
        }

        /// <summary>is the terrain drawn over (minX, minY, maxX, maxY) pack metres real? null builds at once</summary>
        public Func<double, double, double, double, bool> GroundReady;
        /// <summary>is there room for someone at (x, y) pack metres, clear of what else stands there? null: not known yet</summary>
        public Func<double, double, bool?> RoomAt;
        public readonly List<Spot> spots = new List<Spot>();
        readonly PackReader pack;
        readonly DemGround ground;
        readonly ColliderFeed feed;
        readonly double[] maskTmp = new double[4];

        /// <summary>Settings.OUTFIT_PRESETS as TS has them, in their order (no Snow day)</summary>
        public static readonly Outfit[] OUTFITS =
        {
            new Outfit { name = "Classic red", jacket = "#ef4444", pants = "#1f2937", helmet = "#111111", board = "#1d4ed8", gloves = "#111111" },
            new Outfit { name = "All black", jacket = "#15171c", pants = "#0f1114", helmet = "#0a0a0a", board = "#2a2a2a", gloves = "#111111" },
            new Outfit { name = "Neon 90s", jacket = "#d6ff00", pants = "#ff2d95", helmet = "#00e5ff", board = "#ff6a00", gloves = "#d6ff00" },
            new Outfit { name = "Powder blue", jacket = "#7dd3fc", pants = "#1e3a8a", helmet = "#f8fafc", board = "#0ea5e9", gloves = "#1e3a8a" },
            new Outfit { name = "Forest", jacket = "#2f6b3a", pants = "#3b2f2f", helmet = "#20382a", board = "#8b5a2b", gloves = "#3b2f2f" },
            new Outfit { name = "Safety orange", jacket = "#ff7a00", pants = "#111827", helmet = "#ffffff", board = "#111827", gloves = "#ff7a00" },
        };

        /// <summary>
        /// The plan for the pack (its start, landmarks and SLOW sign sites kept clear) in -people's mode, none settled yet,
        /// with nothing drawn. Internal: Unity code takes the public constructor, which also makes the group and the bake.
        /// </summary>
        internal StaticPeople(PackReader pack, DemGround ground, ColliderFeed feed, PeopleMode mode)
        {
            this.pack = pack; this.ground = ground; this.feed = feed;
            var (avoid, signs) = PeoplePlan.Clearances(pack);
            foreach (var p in PeoplePlan.Plan(pack.Features, pack.Meta.Slug, avoid, signs, mode))
                spots.Add(new Spot { plan = p, x = p.x, y = p.y, z = p.z, fx = p.dx, fy = p.dy, turn = p.seed < 0.5 ? 1 : -1 });
        }

        /// <summary>the outfit person `k` (0, or 1 for a pair's second) wears (TS StaticPeople.build)</summary>
        public static Outfit OutfitOf(PlannedPerson p, int k)
        {
            int n = OUTFITS.Length;
            return OUTFITS[(int)Math.Floor((p.seed * 997 + k * 0.618) % 1 * n) % n];
        }

        public int Placed { get { int n = 0; foreach (var s in spots) if (s.state == State.placed) n++; return n; } }
        public int Shown { get { int n = 0; foreach (var s in spots) if (s.built) n++; return n; } }

        /// <summary>Every frame: settle the spots coming into range, build or drop meshes by distance, re-seat on finer terrain.</summary>
        public void Maintain(double rx, double ry)
        {
            int budget = PER_FRAME;
            foreach (var s in spots)
            {
                if (s.state == State.dropped) continue;
                double d = Geom2D.Length(rx - s.x, ry - s.y);
                if (s.state == State.planned)
                {
                    if (d > PLACE_R || budget <= 0) continue;
                    if (!Settle(s)) continue;
                    budget--;
                    if (s.state != State.placed) continue;
                }
                if (d > DROP_R) { Hide(s); continue; }
                if (d > SHOW_R) continue;
                double res = pack.FinestRes(s.x, s.y);
                if (!s.built || res < s.res)
                {
                    if (budget <= 0) continue;
                    if (!s.built && GroundReady != null && !GroundReady(s.x - 4, s.y - 4, s.x + 4, s.y + 4)) continue;
                    budget--;
                    Seat(s);
                    Show(s);
                }
                CastShadows(s, d < SHADOW_R);
            }
        }

        /// <summary>the snow's fall line and slope at (x, y) from a 3 m difference of the DEM; false under 3 deg (flat)</summary>
        bool Fall(double x, double y, out double fx, out double fy, out double slope)
        {
            const double e = 3;
            double gx = (pack.DemHeight(x + e, y) - pack.DemHeight(x - e, y)) / (2 * e), gy = (pack.DemHeight(x, y + e) - pack.DemHeight(x, y - e)) / (2 * e);
            // DetMath: the fall line settles TS's seeded people where TS does
            double g = DetMath.hypot(gx, gy);
            fx = fy = slope = 0;
            if (g < Math.Tan(3 * Math.PI / 180)) return false;
            fx = -gx / g; fy = -gy / g; slope = Math.Atan(g);
            return true;
        }

        double Groomed(double x, double y) => pack.Mask != null ? pack.Mask.Sample(x, y, maskTmp)[2] : 0;

        bool TileIn(double x, double y)
        {
            var mask = pack.Mask;
            var fine = pack.Fine;
            return (mask == null || !mask.Contains(x, y) || mask.Has(x, y)) && (fine == null || !fine.Contains(x, y) || !double.IsNaN(fine.SampleNearest(x, y)));
        }

        /// <summary>find the run's middle and the spot, or drop it; false while its tiles are not in</summary>
        public bool Settle(Spot s)
        {
            var p = s.plan;
            double nx = p.dy, ny = -p.dx; // right of the run's direction
            if (!TileIn(p.x - nx * EDGE_SEARCH, p.y - ny * EDGE_SEARCH) || !TileIn(p.x, p.y) || !TileIn(p.x + nx * EDGE_SEARCH, p.y + ny * EDGE_SEARCH)) return false;
            double mid = 0, half = DEFAULT_HALF;
            if (Groomed(p.x, p.y) >= GROOMED)
            {
                int l = 0, r = 0;
                while (r < EDGE_SEARCH && Groomed(p.x + nx * (r + 1), p.y + ny * (r + 1)) >= GROOMED) r++;
                while (l < EDGE_SEARCH && Groomed(p.x - nx * (l + 1), p.y - ny * (l + 1)) >= GROOMED) l++;
                mid = (r - l) / 2.0;
                half = Math.Max(MIN_HALF, Math.Min(MAX_HALF, (r + l) / 2.0));
            }
            var offs = p.center ? new[] { mid }
                : new[] { mid + p.side * Math.Max(MIN_SIDE, p.frac * half), mid - p.side * Math.Max(MIN_SIDE, p.frac * half), mid + p.side * Math.Max(MIN_SIDE, 0.35 * half) };
            foreach (double o in offs)
            {
                double x = p.x + nx * o, y = p.y + ny * o;
                bool? room = RoomAt == null ? true : RoomAt(x, y);
                if (room == null) return false;
                if (room == true && Ok(s, x, y)) { s.x = x; s.y = y; s.state = State.placed; Seat(s); return true; }
            }
            s.state = State.dropped;
            return true;
        }

        /// <summary>can a person stop here?</summary>
        bool Ok(Spot s, double x, double y)
        {
            if (pack.Mask != null)
            {
                var m = pack.Mask.Sample(x, y, maskTmp);
                if (m[3] > MAX_CANOPY || m[0] > MAX_ROCK) return false;
            }
            bool fell = Fall(x, y, out double fx, out double fy, out double sl);
            double deg = fell ? sl * 180 / Math.PI : 0;
            if (deg > (s.plan.kind == PersonKind.pair ? MAX_SLOPE_PAIR : MAX_SLOPE_SIT)) return false;
            if (fell)
                foreach (double up in UPHILL)
                {
                    // just below a rollover: where a rider coming over it lands
                    double du = Fall(x - fx * up, y - fy * up, out _, out _, out double su) ? su * 180 / Math.PI : 0;
                    if (deg - du > ROLLOVER) return false;
                }
            double z = ground.terrainHeight(x, y);
            if (feed == null) return true;
            double floor = feed.Collider.floorAt(x, y, z, 3); // a roof or a deck
            return !feed.Collider.blocked(x, y, z, 2) && (double.IsNaN(floor) || double.IsInfinity(floor));
        }

        /// <summary>the snow height, fall line and collider parts at its spot, on the terrain loaded now</summary>
        void Seat(Spot s)
        {
            var p = s.plan;
            s.res = pack.FinestRes(s.x, s.y);
            s.z = ground.terrainHeight(s.x, s.y);
            if (Fall(s.x, s.y, out double fx, out double fy, out double sl)) { s.fx = fx; s.fy = fy; s.slope = sl; }
            else { s.fx = p.dx; s.fy = p.dy; s.slope = 0; }
            double cx = -s.fy * s.turn, cy = s.fx * s.turn; // along the contour
            if (p.kind == PersonKind.pair)
            {
                s.parts[0] = new Part { x = -cx * PAIR_HALF - s.fx * PAIR_STAGGER, y = -cy * PAIR_HALF - s.fy * PAIR_STAGGER, r = 0.45, top = 1.8 };
                s.parts[1] = new Part { x = cx * PAIR_HALF + s.fx * PAIR_STAGGER, y = cy * PAIR_HALF + s.fy * PAIR_STAGGER, r = 0.45, top = 1.8 };
                s.parts[2] = new Part { x = 0, y = 0, r = 0.45, top = 0.35 }; // the ski tips between them
            }
            else
            {
                s.parts[0] = new Part { x = s.fx * 0.2, y = s.fy * 0.2, r = 0.45, top = 1.1 };
                s.parts[1] = new Part { x = s.fx * 0.62 + cx * 0.6, y = s.fy * 0.62 + cy * 0.6, r = 0.3, top = 0.35 }; // the board's ends
                s.parts[2] = new Part { x = s.fx * 0.62 - cx * 0.6, y = s.fy * 0.62 - cy * 0.6, r = 0.3, top = 0.35 };
            }
            if (feed == null) return;
            feed.Drop(s);
            for (int i = 0; i < 3; i++)
            {
                var q = s.parts[i];
                double g = ground.terrainHeight(s.x + q.x, s.y + q.y);
                s.tops[i] = g + q.top;
                feed.Cylinder(s, s.x + q.x, s.y + q.y, q.r, g - 1, s.tops[i], 0);
            }
        }

        /// <summary>(re)build its mesh; `built` only once the bake returns, so a failed bake is tried again next frame</summary>
        void Show(Spot s)
        {
            Hide(s);
            Build(s);
            s.built = true;
        }

        void Hide(Spot s)
        {
            if (!s.built) return;
            DropMesh(s);
            s.built = false;
        }

        /// <summary>every person hidden and their posts out of the collider, then the Unity side's group and bake</summary>
        public void Destroy()
        {
            foreach (var s in spots) { Hide(s); feed?.Drop(s); }
            Destroyed();
        }

        /// <summary>bake the spot's mesh at its seat (Unity)</summary>
        partial void Build(Spot s);
        /// <summary>destroy the spot's mesh (Unity)</summary>
        partial void DropMesh(Spot s);
        /// <summary>a shown spot casts shadows within SHADOW_R, asked every frame (Unity)</summary>
        partial void CastShadows(Spot s, bool on);
        /// <summary>the group and the bake are gone (Unity)</summary>
        partial void Destroyed();
    }

    /// <summary>an outfit's five colours (TS ui/Settings.ts Outfit), as hex</summary>
    public struct Outfit
    {
        public string name, jacket, pants, helmet, board, gloves;
    }
}

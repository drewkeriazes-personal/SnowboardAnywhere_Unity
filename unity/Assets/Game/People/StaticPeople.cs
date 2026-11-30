using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using static SnowboardAnywhere.Game.RiderBody.RigMath;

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
    /// SHOW_R (<see cref="PeopleBake"/>), dropped past DROP_R, casting shadows within SHADOW_R. Not ported: TS's wait for
    /// the drawn terrain under a spot (BUG-088; the spike terrain has no such query yet) and the ?people= modes (U-80).
    /// </summary>
    public sealed class StaticPeople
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

        public sealed class Spot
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
            /// <summary>each cylinder's real base and top</summary>
            public readonly double[] bases = new double[3], tops = new double[3];
            public readonly float[][] cyl = new float[3][];
            public MeshRenderer mesh;
        }

        public readonly Transform group;
        public readonly List<Spot> spots = new List<Spot>();
        readonly PackReader pack;
        readonly DemGround ground;
        readonly ColliderFeed feed;
        readonly PeopleBake bake;
        readonly double[] maskTmp = new double[4];
        bool visible = true;

        /// <summary>the plan for the pack (its start, landmarks and SLOW sign sites kept clear), nothing settled yet</summary>
        public StaticPeople(PackReader pack, DemGround ground, ColliderFeed feed, Transform parent = null)
        {
            this.pack = pack; this.ground = ground; this.feed = feed;
            group = new GameObject("static people").transform;
            group.SetParent(parent, false);
            bake = new PeopleBake(group);
            var (avoid, signs) = PeoplePlan.Clearances(pack);
            foreach (var p in PeoplePlan.Plan(pack.Features, pack.Meta.Slug, avoid, signs))
                spots.Add(new Spot { plan = p, x = p.x, y = p.y, z = p.z, fx = p.dx, fy = p.dy, turn = p.seed < 0.5 ? 1 : -1 });
        }

        /// <summary>the outfit person `k` (0, or 1 for a pair's second) wears (TS StaticPeople.build)</summary>
        public static Outfit OutfitOf(PlannedPerson p, int k)
        {
            int n = PeopleBake.OUTFITS.Length;
            return PeopleBake.OUTFITS[(int)Math.Floor((p.seed * 997 + k * 0.618) % 1 * n) % n];
        }

        /// <summary>hidden, they are not in the collider either (a later Nature mode or People setting)</summary>
        public bool Visible
        {
            get => visible;
            set
            {
                if (value == visible) return;
                visible = value;
                group.gameObject.SetActive(value);
                foreach (var s in spots) SetCollider(s);
            }
        }

        public int Placed { get { int n = 0; foreach (var s in spots) if (s.state == State.placed) n++; return n; } }
        public int Shown { get { int n = 0; foreach (var s in spots) if (s.mesh != null) n++; return n; } }

        /// <summary>Every frame: settle the spots coming into range, build or drop meshes by distance, re-seat on finer terrain.</summary>
        public void Maintain(double rx, double ry)
        {
            int budget = PER_FRAME;
            foreach (var s in spots)
            {
                if (s.state == State.dropped) continue;
                double d = Js.hypot(rx - s.x, ry - s.y);
                if (s.state == State.planned)
                {
                    if (d > PLACE_R || budget <= 0) continue;
                    if (!Settle(s)) continue;
                    budget--;
                    if (s.state != State.placed) continue;
                }
                if (d > DROP_R) { DropMesh(s); continue; }
                if (d > SHOW_R) continue;
                double res = pack.FinestRes(s.x, s.y);
                if (s.mesh == null || res < s.res)
                {
                    if (budget <= 0) continue;
                    budget--;
                    Seat(s);
                    Build(s);
                }
                var mode = d < SHADOW_R ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                if (s.mesh.shadowCastingMode != mode) s.mesh.shadowCastingMode = mode;
            }
        }

        /// <summary>the snow's fall line and slope at (x, y) from a 3 m difference of the DEM; false under 3 deg (flat)</summary>
        bool Fall(double x, double y, out double fx, out double fy, out double slope)
        {
            const double e = 3;
            double gx = (pack.DemHeight(x + e, y) - pack.DemHeight(x - e, y)) / (2 * e), gy = (pack.DemHeight(x, y + e) - pack.DemHeight(x, y - e)) / (2 * e);
            double g = Js.hypot(gx, gy);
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
                if (Ok(s, x, y)) { s.x = x; s.y = y; s.state = State.placed; Seat(s); return true; }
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
            double floor = feed.collider.floorAt(x, y, z, 3); // a roof or a deck
            return !feed.collider.blocked(x, y, z, 2) && (double.IsNaN(floor) || double.IsInfinity(floor));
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
                s.bases[i] = g - 1; s.tops[i] = g + q.top;
                s.cyl[i] = feed.Cylinder(s, s.x + q.x, s.y + q.y, q.r, s.bases[i], s.tops[i], 0);
            }
            SetCollider(s);
        }

        void SetCollider(Spot s)
        {
            for (int i = 0; i < 3; i++)
            {
                var c = s.cyl[i];
                if (c == null) continue;
                c[3] = visible ? (float)s.bases[i] : float.NegativeInfinity;
                c[4] = visible ? (float)s.tops[i] : float.NegativeInfinity;
            }
        }

        /// <summary>bake its mesh (both skiers of a pair, or the sitter) at its spot</summary>
        void Build(Spot s)
        {
            DropMesh(s);
            var p = s.plan;
            if (p.kind == PersonKind.pair)
            {
                double cx = -s.fy * s.turn, cy = s.fx * s.turn;
                for (int k = 0; k < 2; k++)
                {
                    int sg = k == 0 ? -1 : 1;
                    double px = sg * (cx * PAIR_HALF + s.fx * PAIR_STAGGER), py = sg * (cy * PAIR_HALF + s.fy * PAIR_STAGGER);
                    double pz = ground.terrainHeight(s.x + px, s.y + py) - s.z;
                    // the first faces along the contour toward the second, the second back at the first
                    double hx = -sg * cx, hy = -sg * cy;
                    double rx = hy, ry = -hx; // its right
                    float downhill = rx * s.fx + ry * s.fy >= 0 ? 1 : -1;
                    // the skis just on the snow (the drawn terrain is not quite the sampled one)
                    var frame = Matrix4x4.TRS(V((float)px, (float)pz + 0.02f, (float)-py), Euler(0, (float)Math.Atan2(-hx, hy), 0), Vector3.one);
                    bake.Skier(frame, OutfitOf(p, k), (float)s.slope, downhill, (k == 0 ? 1 : -1) * 0.12f * (float)(p.seed - 0.5));
                }
            }
            else bake.Sitter(Matrix4x4.TRS(V(0, -0.02f, 0), Euler(0, (float)Math.Atan2(s.fy, s.fx), 0), Vector3.one), OutfitOf(p, 0), (float)s.slope);
            var go = new GameObject(p.kind == PersonKind.pair ? $"skier pair {p.id}" : $"sitting snowboarder {p.id}");
            go.transform.SetParent(group, false);
            go.transform.position = WorldFrame.ToUnity(s.x, s.y, s.z);
            go.AddComponent<MeshFilter>().sharedMesh = bake.Take(go.name, out var mats);
            s.mesh = go.AddComponent<MeshRenderer>();
            s.mesh.sharedMaterials = mats;
        }

        void DropMesh(Spot s)
        {
            if (s.mesh == null) return;
            RiderBody.RiderRig.Gone(s.mesh.GetComponent<MeshFilter>().sharedMesh);
            RiderBody.RiderRig.Gone(s.mesh.gameObject);
            s.mesh = null;
        }

        public void Destroy()
        {
            foreach (var s in spots) { DropMesh(s); feed?.Drop(s); }
            bake.Destroy();
            RiderBody.RiderRig.Gone(group.gameObject);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    public enum OutrunDifficulty { chill, normal, skifree }
    public enum Escape { endless, @base }
    public enum OutrunPhase { off, countdown, headstart, chase, caught, escaped }
    public enum MonsterMode { trail, direct, lift, wait }
    public enum OutrunEventKind { spawn, roar, sight, closecall, caught, escaped, second, boost, footfall, treecrack, wake }

    public sealed class OutrunConfig
    {
        public OutrunDifficulty difficulty = OutrunDifficulty.normal;
        public Escape escape = Escape.@base;
        public bool gentle;
        public OutrunConfig copy() => (OutrunConfig)MemberwiseClone();
    }

    public sealed class Crumb { public double x, y, z, s, t; }

    public sealed class MonsterState
    {
        public int id;
        public double x, y, z, heading, speed;
        public MonsterMode mode;
        /// <summary>arc length along the trail (trail mode)</summary>
        public double along;
        /// <summary>metres up the lift line (lift mode)</summary>
        public double liftUp;
        public LiftLine lift;
        /// <summary>gap behind the chair on the lift (m), and the climb rate once the rider has unloaded (m/s)</summary>
        public double liftGap, liftRate;
        public bool sight;
        public double sightLost;
        /// <summary>seconds since the gap was last sampled, the gap then, and seconds left of taking the direct line</summary>
        public double frustration, lastDist, frustrated;
        /// <summary>horizontal distance to the rider this step</summary>
        public double dist;
        /// <summary>gallop phase 0..1 (a stride)</summary>
        public double phase;
        /// <summary>a foot came down since the last clearNews</summary>
        public bool footfall;
        /// <summary>in the air between towers</summary>
        public double hop;

        MonsterPose was;
        internal void keepPose() => was = new MonsterPose { x = x, y = y, z = z, heading = heading, phase = phase };

        /// <summary>
        /// where it is drawn `alpha` of a step past the last one, 1 being the sim's own (RideSteps.Alpha). A heading that
        /// jumps is not blended, as the rider's is not; the gait only runs forward.
        /// </summary>
        public MonsterPose poseAt(double alpha)
        {
            var p = new MonsterPose { x = x, y = y, z = z, heading = heading, phase = phase };
            if (alpha >= 1) return p;
            p.x = was.x + (x - was.x) * alpha; p.y = was.y + (y - was.y) * alpha; p.z = was.z + (z - was.z) * alpha;
            double turn = Math.IEEERemainder(heading - was.heading, 2 * Math.PI);
            if (Math.Abs(turn) < 1) p.heading = was.heading + turn * alpha;
            double stride = phase - was.phase;
            p.phase = (was.phase + (stride < 0 ? stride + 1 : stride) * alpha) % 1;
            return p;
        }
    }

    /// <summary>What a monster is drawn from: pack metres, radians, and the gallop phase 0..1.</summary>
    public struct MonsterPose { public double x, y, z, heading, phase; }

    public sealed class OutrunEvent
    {
        public OutrunEventKind kind;
        public MonsterState m;
        public double x, y, z;
    }

    public sealed class OutrunBest { public double score, time; public string date; }

    /// <summary>What the chase reads of the rider's lift ride (TS Pick&lt;LiftRide, 'riding' | 'lift' | 'up' | 'fast'&gt;).</summary>
    public interface IRideState { bool riding { get; } LiftLine lift { get; } double up { get; } bool fast { get; } }

    /// <summary>
    /// Outrun mode (sim/Outrun.ts, FEAT-097 to FEAT-101): a snow monster chases the rider down the mountain, in pack
    /// coordinates. It follows the rider's breadcrumbs (a 4 Hz ring) by arc length; inside SIGHT m with line of sight it
    /// charges straight. Speed is a rubber band on the rider's recent average. On a lift it follows the cable a fixed gap
    /// behind the chair. Reaching the base is the escape on 'base' runs; 'endless' runs add a second monster after SECOND s.
    /// TS drops a crumb on the first frame at or after 0.25 s and zeroes its timer, so at 60 fps crumbs land 0.267 s apart.
    /// This port drops them on the sim's fixed step instead: the driver calls `step` from Rider.OnStep, and every
    /// CRUMB_STEPS-th step is a crumb, a true 4 Hz at any frame rate. The rider does not step on a lift, so no crumbs there.
    /// `update` too is one fixed step (RideSteps.Stepped); its news stays until the frame has drawn it and calls clearNews.
    /// Every draw comes from `seed` (U-20 Rng); null draws a fresh one per run, as TS does.
    /// </summary>
    public sealed class Outrun
    {
        /// <summary>fixed steps between crumbs: 30 x 1/120 s = 0.25 s</summary>
        public const int CRUMB_STEPS = 30;
        const int MAX_CRUMBS = 600;
        const double SIGHT = 60, CHASE_MIN = 20, CHASE_GRADE = 0.8, CATCH = 2.4, CLOSE_IN = 10, CLOSE_OUT = 25, FAR = 200;
        const double SECOND = 180, STRIDE = 3.4, BASE_R = 120;
        /// <summary>slower than this (m/s) along its path it keeps its heading (TS: 0.05 m in a 1/60 s frame)</summary>
        const double TURN_SPEED = 3;
        /// <summary>past the last crumb it stands this many seconds of its speed ahead of it (TS: one 1/60 s frame)</summary>
        const double LEAD = 1.0 / 60;
        public const double BOOST_TIME = 4, BOOST_COST = 0.5;

        public sealed class Preset { public double head, k0, kRate, ramp, max, min; }
        static readonly Dictionary<OutrunDifficulty, Preset> PRESETS = new Dictionary<OutrunDifficulty, Preset>
        {
            [OutrunDifficulty.chill] = new Preset { head = 10, k0 = 0.9, kRate = 0.0008, ramp = 0.005, max = 19, min = 5 },
            [OutrunDifficulty.normal] = new Preset { head = 7, k0 = 1.0, kRate = 0.0015, ramp = 0.012, max = 26, min = 6 },
            [OutrunDifficulty.skifree] = new Preset { head = 5, k0 = 1.15, kRate = 0.002, ramp = 0.025, max = 32, min = 8 },
        };

        public OutrunPhase phase = OutrunPhase.off;
        public OutrunConfig cfg = new OutrunConfig();
        /// <summary>seconds in the current phase</summary>
        public double t;
        /// <summary>chase clock (s survived)</summary>
        public double time;
        public int closeCalls;
        public double descended, score;
        public OutrunBest best;
        public bool isBest;
        public List<MonsterState> monsters = new List<MonsterState>();
        /// <summary>nearest monster's horizontal distance (Infinity when none)</summary>
        public double dist = double.PositiveInfinity;
        public MonsterState nearest;
        public double adrenaline, boostT;
        public readonly List<OutrunEvent> events = new List<OutrunEvent>();
        /// <summary>base cluster centre (x, y) when the pack has one</summary>
        public double[] @base;
        /// <summary>'base' asked for but the pack has no buildings: runs endless</summary>
        public bool baseMissing;
        /// <summary>BUG-070: the seed each run starts from; null draws a fresh one per run</summary>
        public uint? seed;
        /// <summary>false for the out of bounds yeti (FEAT-305): its runs keep no best score</summary>
        public bool keepBest = true;

        List<Crumb> crumbs = new List<Crumb>();
        double sLast, riderAvg, lastZ, airStart;
        readonly StepSampler crumbTimer = new StepSampler(CRUMB_STEPS);
        bool closeState, wasAir, secondDone, wasRiding;
        int nextId = 1;
        readonly Rng prng = new Rng();
        double rng() => prng.next();

        readonly IGround pack;
        readonly Features features;
        readonly string slug;
        readonly ILiftNetwork lifts;
        readonly ISaveStore store;
        readonly double[] nrm = new double[3];

        public Outrun(IGround pack, Features features, string slug, ILiftNetwork lifts, ISaveStore store)
        {
            this.pack = pack; this.features = features; this.slug = slug; this.lifts = lifts; this.store = store;
        }

        public bool active => phase != OutrunPhase.off;
        public bool running => phase == OutrunPhase.countdown || phase == OutrunPhase.headstart || phase == OutrunPhase.chase;
        public bool boosting => boostT > 0;
        public Preset preset => PRESETS[cfg.difficulty];
        public double headStart => preset.head;

        /// <summary>Start a run from where the rider is.</summary>
        public void start(OutrunConfig c, Rider rider)
        {
            cfg = c.copy();
            prng.seed(seed ?? Rng.freshSeed());
            phase = OutrunPhase.countdown; t = 0; time = 0;
            closeCalls = 0; descended = 0; score = 0; isBest = false;
            monsters = new List<MonsterState>(); dist = double.PositiveInfinity; nearest = null;
            adrenaline = 0; boostT = 0; events.Clear();
            crumbs = new List<Crumb>(); sLast = 0; crumbTimer.Restart(); riderAvg = rider.Speed;
            lastZ = rider.Z; closeState = false; wasAir = false; secondDone = false;
            wasRiding = false; keepBest = true;
            @base = c.escape == Escape.@base ? findBase(rider) : null;
            baseMissing = c.escape == Escape.@base && @base == null;
            best = loadBest();
            pushCrumb(rider, 0);
        }

        /// <summary>
        /// FEAT-305, the out of bounds yeti: straight into the chase, the monster `back` m behind the rider (against its
        /// travel, or uphill standing still), nearer (down to CHASE_MIN m) where a crest would hide it or the ground that
        /// way climbs steeper than CHASE_GRADE. No base, no best score.
        /// </summary>
        public void startChase(OutrunConfig c, Rider rider, double back)
        {
            var e = c.copy(); e.escape = Escape.endless;
            start(e, rider);
            keepBest = false; best = null;
            phase = OutrunPhase.chase; t = 0;
            double sp = Geom2D.Length(rider.Vx, rider.Vy), ux, uy;
            if (sp > 2) { ux = -rider.Vx / sp; uy = -rider.Vy / sp; }
            else
            {
                var n = pack.groundNormal(rider.X, rider.Y, nrm); double h = Geom2D.Length(n[0], n[1]);
                ux = h > 0.02 ? -n[0] / h : 0; uy = h > 0.02 ? -n[1] / h : 1;
            }
            double d = Math.Min(CHASE_MIN, back), occl = double.NegativeInfinity;
            for (double s = 5; s <= back; s += 5)
            {
                double g = pack.groundHeight(rider.X + ux * s, rider.Y + uy * s);
                if (double.IsNaN(g)) break;
                double rise = g - rider.Z;
                if (s > d && (rise > s * CHASE_GRADE || (rise + 2 - 1.5) / s < occl)) break; // yeti head 2 m, rider eye 1.5 m
                occl = Math.Max(occl, (rise - 1.5) / s);
                if (s > d) d = s;
            }
            double x = rider.X + ux * d, y = rider.Y + uy * d; var c0 = crumbs[0];
            crumbs.Insert(0, new Crumb { x = x, y = y, z = ground(x, y, rider.Z), s = c0.s - d, t = c0.t });
            spawn(d);
        }

        public void stop() { phase = OutrunPhase.off; monsters = new List<MonsterState>(); dist = double.PositiveInfinity; nearest = null; boostT = 0; events.Clear(); }

        /// <summary>The boost key: burn adrenaline for a few seconds of speed.</summary>
        public bool boost()
        {
            if (!running || boostT > 0 || adrenaline < BOOST_COST) return false;
            adrenaline -= BOOST_COST; boostT = BOOST_TIME;
            events.Add(new OutrunEvent { kind = OutrunEventKind.boost });
            return true;
        }

        string bestKey() => $"outrun:{slug}:{cfg.difficulty}:{(cfg.escape == Escape.@base ? "base" : "endless")}";

        public OutrunBest loadBest()
        {
            if (!(JsonOut.read(store, bestKey()) is Dictionary<string, object> o)) return null;
            return new OutrunBest { score = JsonOut.numOr(o, "score", 0), time = JsonOut.numOr(o, "time", 0), date = o.TryGetValue("date", out var d) ? d as string : null };
        }

        void saveBest()
        {
            if (!keepBest) return;
            if (best != null && best.score >= score) return;
            best = new OutrunBest
            {
                score = Math.Floor(score + 0.5), time = time, date = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            };
            isBest = true;
            store?.setItem(bestKey(), JsonOut.obj(("score", JsonOut.num(best.score)), ("time", JsonOut.num(best.time)), ("date", JsonOut.str(best.date))));
        }

        /// <summary>
        /// The base area: 150 m grid cells with 5 or more buildings, within 250 m of a lift's bottom station and within
        /// 150 m of height of the lowest such cluster; of those, the nearest to the rider. Without any, the lowest cluster.
        /// </summary>
        double[] findBase(Rider rider)
        {
            var keys = new List<string>();
            var cells = new Dictionary<string, double[]>(); // n, x, y, z
            foreach (var b in features.Buildings)
            {
                if (b.Points.Length == 0) continue;
                double cx = 0, cy = 0;
                foreach (var p in b.Points) { cx += p[0]; cy += p[1]; }
                cx /= b.Points.Length; cy /= b.Points.Length;
                string k = $"{(long)Math.Floor(cx / 150)},{(long)Math.Floor(cy / 150)}";
                if (!cells.TryGetValue(k, out var c)) { cells[k] = c = new double[4]; keys.Add(k); }
                c[0]++; c[1] += cx; c[2] += cy; c[3] += b.ZBase;
            }
            var clusters = keys.Select(k => cells[k]).Where(c => c[0] >= 5).Select(c => new[] { c[1] / c[0], c[2] / c[0], c[3] / c[0] }).ToList();
            if (clusters.Count == 0) return null;
            var bottoms = features.Lifts.Select(l => l.Stations.Aggregate((a, b) => b[2] < a[2] ? b : a)).ToList();
            var bases = clusters.Where(c => bottoms.Any(b => Geom2D.Length(b[0] - c[0], b[1] - c[1]) < 250)).ToList();
            double[] pick;
            if (bases.Count > 0)
            {
                double lowest = bases.Min(c => c[2]);
                pick = bases.Where(c => c[2] < lowest + 150)
                    .Aggregate((a, b) =>
                        Geom2D.Length(b[0] - rider.X, b[1] - rider.Y) < Geom2D.Length(a[0] - rider.X, a[1] - rider.Y) ? b : a);
            }
            else pick = clusters.Aggregate((a, b) => b[2] < a[2] ? b : a);
            return new[] { pick[0], pick[1] };
        }

        // ---------------------------------------------------------------- breadcrumbs
        void pushCrumb(Rider r, double at)
        {
            var last = crumbs.Count > 0 ? crumbs[crumbs.Count - 1] : null;
            double d = last != null ? Geom2D.Length(r.X - last.x, r.Y - last.y) : 0;
            if (last != null && d < 0.3) return; // standing still: no new crumb
            sLast += d;
            crumbs.Add(new Crumb { x = r.X, y = r.Y, z = r.Z, s = sLast, t = at });
            if (crumbs.Count > MAX_CRUMBS) crumbs.RemoveAt(0);
        }
        public double trailLength => sLast;
        public double trailStart => crumbs.Count > 0 ? crumbs[0].s : 0;

        /// <summary>Point on the trail at arc length s (clamped).</summary>
        void trailAt(double s, Vec3 @out)
        {
            var c = crumbs;
            if (c.Count == 0) return;
            if (s <= c[0].s) { @out.x = c[0].x; @out.y = c[0].y; @out.z = c[0].z; return; }
            int n = c.Count;
            if (s >= c[n - 1].s) { @out.x = c[n - 1].x; @out.y = c[n - 1].y; @out.z = c[n - 1].z; return; }
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (c[mid].s <= s) lo = mid; else hi = mid; }
            var a = c[lo]; var b = c[hi]; double u = (s - a.s) / Math.Max(1e-6, b.s - a.s);
            @out.x = a.x + (b.x - a.x) * u; @out.y = a.y + (b.y - a.y) * u; @out.z = a.z + (b.z - a.z) * u;
        }

        /// <summary>Arc length of the trail point nearest (x, y).</summary>
        double nearestAlong(double x, double y)
        {
            double best = double.PositiveInfinity, s = trailStart;
            foreach (var c in crumbs) { double d = Geom2D.Length(c.x - x, c.y - y); if (d < best) { best = d; s = c.s; } }
            return s;
        }

        /// <summary>Line of sight between two points: 2 m march, the line must stay above the ground.</summary>
        bool lineOfSight(double x0, double y0, double z0, double x1, double y1, double z1) =>
            Sight.Clear(pack, x0, y0, z0, x1, y1, z1, 0.6);

        double ground(double x, double y, double fallback) { double g = pack.groundHeight(x, y); return double.IsNaN(g) ? fallback : g; }

        // ---------------------------------------------------------------- spawning
        MonsterState spawn(double back)
        {
            var p = new Vec3();
            double avail = sLast - trailStart, along;
            if (avail >= back) { along = sLast - back; trailAt(along, p); }
            else
            {
                // short trail (started from a standstill): the oldest crumb, then straight uphill for the rest
                along = trailStart; trailAt(along, p);
                var n = pack.groundNormal(p.x, p.y, nrm);
                double h = Geom2D.Length(n[0], n[1]);
                double ux = h > 0.02 ? -n[0] / h : 0, uy = h > 0.02 ? -n[1] / h : 1;
                double extra = back - avail;
                p.x += ux * extra; p.y += uy * extra;
                p.z = ground(p.x, p.y, p.z);
                var c0 = crumbs[0];
                crumbs.Insert(0, new Crumb { x = p.x, y = p.y, z = p.z, s = c0.s - extra, t = c0.t });
                along = c0.s - extra;
            }
            var m = new MonsterState
            {
                id = nextId++, x = p.x, y = p.y, z = ground(p.x, p.y, p.z), mode = MonsterMode.trail, along = along,
                sightLost = 99, lastDist = double.PositiveInfinity, dist = double.PositiveInfinity, phase = rng(),
            };
            m.keepPose();
            monsters.Add(m);
            events.Add(new OutrunEvent { kind = OutrunEventKind.spawn, m = m, x = m.x, y = m.y, z = m.z });
            return m;
        }

        /// <summary>One fixed sim step (hook to Rider.OnStep): every CRUMB_STEPS-th step after the countdown drops a crumb.</summary>
        public void step(Rider rider)
        {
            if (phase == OutrunPhase.off || phase == OutrunPhase.countdown) return;
            if (crumbTimer.Step()) pushCrumb(rider, time);
        }

        /// <summary>
        /// Once a frame, its events and footfalls drawn and heard: a frame can hold several steps, or none. Also once the
        /// chase is over (TS left the footfall set, so a monster caught mid-stride sprayed and printed all through the eat).
        /// </summary>
        public void clearNews()
        {
            events.Clear();
            foreach (var m in monsters) m.footfall = false;
        }

        // ---------------------------------------------------------------- per step
        /// <summary>`ride` is the lift ride when the rider is on a lift (physics skipped), else null.</summary>
        public void update(double dt, Rider rider, IRideState ride)
        {
            foreach (var m in monsters) m.keepPose(); // in every phase: one standing still is drawn standing still
            if (!active) return;
            t += dt;
            var P = preset;
            if (phase == OutrunPhase.countdown) { if (t >= 3) { phase = OutrunPhase.headstart; t = 0; } return; }
            bool riding = ride != null && ride.riding;
            if (wasRiding && !riding) { crumbs = new List<Crumb>(); crumbTimer.Restart(); pushCrumb(rider, time); }
            double k = Math.Min(1, dt / 5);
            double rs = riding ? rider.Speed * LiftRide.RIDE_SPEEDUP : rider.Speed;
            riderAvg += (rs - riderAvg) * k;
            if (phase == OutrunPhase.headstart)
            {
                if (t >= P.head) { phase = OutrunPhase.chase; t = 0; spawn(150 + rng() * 100); events.Add(new OutrunEvent { kind = OutrunEventKind.wake }); }
                wasRiding = riding;
                return;
            }
            if (phase == OutrunPhase.caught || phase == OutrunPhase.escaped) { wasRiding = riding; return; }
            // ---- chase
            time += dt;
            boostT = Math.Max(0, boostT - dt);
            double drop = lastZ - rider.Z; if (drop > 0 && drop < 50) descended += drop; lastZ = rider.Z;
            if (rider.OnGround && rider.Speed > 15 && Math.Abs(rider.EdgeAngle) > 0.4 && !riding) adrenaline = Math.Min(1, adrenaline + 0.05 * dt);
            if (!rider.OnGround && !riding) { if (!wasAir) airStart = time; }
            else if (wasAir && !riding)
            {
                double air = time - airStart;
                if (air > 0.5 && rider.Crashed <= 0 && rider.LandingShock < 0.35) adrenaline = Math.Min(1, adrenaline + 0.1 + (Math.Abs(rider.Spin) > 2.5 ? 0.2 : 0));
            }
            wasAir = !rider.OnGround;
            double kt = P.k0 + P.kRate * time;
            double ramp = P.ramp * time;
            double nearestD = double.PositiveInfinity; MonsterState near = null;
            foreach (var m in monsters)
            {
                double d = Geom2D.Length(rider.X - m.x, rider.Y - m.y);
                m.dist = d;
                if (m.mode == MonsterMode.wait) continue;
                double speed = Math.Max(P.min, Math.Min(P.max, riderAvg * kt + ramp));
                if (d > FAR) speed += Math.Min(4, (d - FAR) / 50);
                if (d < CLOSE_OUT) speed -= 2;
                m.speed += (speed - m.speed) * Math.Min(1, dt * 2);
                // frustration: the gap has not moved 5 m in 8 s: take the direct line for a while
                m.frustration += dt;
                if (m.frustration >= 8) { if (Math.Abs(d - m.lastDist) < 5 && d > CATCH * 2) m.frustrated = 6; m.lastDist = d; m.frustration = 0; }
                m.frustrated = Math.Max(0, m.frustrated - dt);
                if (riding && ride != null) updateLift(m, ride, rider, dt);
                else if (m.mode == MonsterMode.lift) leaveLift(m, rider, dt);
                else updateGround(m, rider, d, dt);
                double strideRate = m.mode == MonsterMode.lift ? 0 : Math.Max(0.3, m.speed / STRIDE);
                double before = m.phase;
                m.phase = (m.phase + strideRate * dt) % 1;
                if (m.mode != MonsterMode.lift && (Math.Floor(before * 2) != Math.Floor(m.phase * 2) || m.phase < before)) { m.footfall = true; events.Add(new OutrunEvent { kind = OutrunEventKind.footfall, m = m, x = m.x, y = m.y, z = m.z }); }
                if (d < nearestD) { nearestD = d; near = m; }
                double dz = Math.Abs(rider.Z - m.z);
                if (d < CATCH && dz < 4 && !riding) { caught(m); return; }
            }
            dist = nearestD; nearest = near;
            if (nearestD < CLOSE_IN) closeState = true;
            else if (closeState && nearestD > CLOSE_OUT) { closeState = false; closeCalls++; adrenaline = Math.Min(1, adrenaline + 0.25); events.Add(new OutrunEvent { kind = OutrunEventKind.closecall, m = near }); }
            score = time + descended / 10 + 50 * closeCalls;
            if (cfg.escape == Escape.endless && !secondDone && time > SECOND) { secondDone = true; spawn(250); events.Add(new OutrunEvent { kind = OutrunEventKind.second }); }
            if (@base != null && Geom2D.Length(rider.X - @base[0], rider.Y - @base[1]) < BASE_R)
            {
                phase = OutrunPhase.escaped; t = 0;
                foreach (var m in monsters) { m.mode = MonsterMode.wait; m.speed = 0; }
                saveBest();
                events.Add(new OutrunEvent { kind = OutrunEventKind.escaped });
            }
            wasRiding = riding;
        }

        void caught(MonsterState m)
        {
            phase = OutrunPhase.caught; t = 0; boostT = 0;
            foreach (var o in monsters) { o.mode = MonsterMode.wait; o.speed = 0; }
            dist = m.dist; nearest = m;
            saveBest();
            events.Add(new OutrunEvent { kind = OutrunEventKind.caught, m = m });
        }

        /// <summary>move m straight at (tx, ty) by up to speed * dt on the snow</summary>
        static void stepToward(MonsterState m, double tx, double ty, double dt)
        {
            double dx = tx - m.x, dy = ty - m.y, len = Geom2D.Length(dx, dy), L = len > 0 ? len : 1;
            double step = Math.Min(L, m.speed * dt);
            m.x += dx / L * step; m.y += dy / L * step;
        }

        void updateGround(MonsterState m, Rider rider, double d, double dt)
        {
            var p = new Vec3();
            bool sight = d < SIGHT && lineOfSight(m.x, m.y, m.z + 1.8, rider.X, rider.Y, rider.Z + 1);
            if (sight && !m.sight && m.sightLost > 2) events.Add(new OutrunEvent { kind = OutrunEventKind.sight, m = m });
            m.sight = sight;
            m.sightLost = sight ? 0 : m.sightLost + dt;
            bool direct = sight || m.frustrated > 0;
            if (direct)
            {
                if (m.mode == MonsterMode.trail) m.mode = MonsterMode.direct;
                double dx = rider.X - m.x, dy = rider.Y - m.y;
                stepToward(m, rider.X, rider.Y, dt);
                m.heading = Math.Atan2(dx, dy);
                m.z = ground(m.x, m.y, m.z);
                return;
            }
            if (m.mode == MonsterMode.direct)
            {
                // back onto the trail at the nearest point behind the rider
                if (m.sightLost > 1) { m.mode = MonsterMode.trail; m.along = nearestAlong(m.x, m.y); }
                else { stepToward(m, rider.X, rider.Y, dt); m.z = ground(m.x, m.y, m.z); return; }
            }
            m.along = Math.Min(sLast, m.along + m.speed * dt);
            trailAt(m.along, p);
            // past the last crumb: straight at the rider's live position
            if (m.along >= sLast - 0.01)
            {
                double dx = rider.X - p.x, dy = rider.Y - p.y, len = Geom2D.Length(dx, dy), L = len > 0 ? len : 1;
                double step = Math.Min(L, m.speed * LEAD);
                p.x += dx / L * step; p.y += dy / L * step;
            }
            double hx = p.x - m.x, hy = p.y - m.y;
            if (Geom2D.Length(hx, hy) > TURN_SPEED * dt) m.heading = Math.Atan2(hx, hy);
            m.x = p.x; m.y = p.y;
            m.z = ground(m.x, m.y, p.z);
        }

        /// <summary>On a lift: run to the bottom terminal, then follow the cable a fixed gap behind the chair.</summary>
        void updateLift(MonsterState m, IRideState ride, Rider rider, double dt)
        {
            var l = ride.lift;
            if (m.mode != MonsterMode.lift)
            {
                double bx = l.bottom[0], by = l.bottom[1];
                double d = Geom2D.Length(bx - m.x, by - m.y);
                if (d > 6)
                {
                    if (m.mode == MonsterMode.trail && m.along < sLast - 1)
                    {
                        var p = new Vec3(); m.along = Math.Min(sLast, m.along + m.speed * dt); trailAt(m.along, p);
                        // JS `||`: a bearing of exactly 0 (due north, or no move) or NaN keeps the old heading
                        double bearing = Math.Atan2(p.x - m.x, p.y - m.y);
                        if (bearing != 0 && !double.IsNaN(bearing)) m.heading = bearing;
                        m.x = p.x; m.y = p.y; m.z = ground(m.x, m.y, p.z);
                    }
                    else
                    {
                        double step = Math.Min(d, m.speed * dt); m.x += (bx - m.x) / d * step; m.y += (by - m.y) / d * step;
                        m.heading = Math.Atan2(bx - m.x, by - m.y); m.z = ground(m.x, m.y, m.z);
                    }
                    return;
                }
                m.mode = MonsterMode.lift; m.lift = l; m.liftRate = 0;
                m.liftGap = Math.Max(25, Math.Min(150, Geom2D.Length(rider.X - m.x, rider.Y - m.y)));
                m.liftUp = Math.Max(0, ride.up - m.liftGap);
                events.Add(new OutrunEvent { kind = OutrunEventKind.roar, m = m });
            }
            // keep the gap: move as fast as the chair (fast-forward included)
            double want = Math.Max(0, ride.up - m.liftGap);
            double rate = l.speed * LiftRide.RIDE_SPEEDUP * (ride.fast ? LiftRide.FAST_FORWARD : 1);
            m.liftUp = Math.Min(want, m.liftUp + rate * dt * 1.2);
            placeOnLift(m, dt);
        }

        /// <summary>The rider has unloaded: finish the climb, tower to tower, then drop onto the new trail at the top.</summary>
        void leaveLift(MonsterState m, Rider rider, double dt)
        {
            var l = m.lift;
            double len = lifts.rideLength(l);
            if (m.liftRate <= 0) m.liftRate = Math.Max(l.speed * LiftRide.RIDE_SPEEDUP * 2, (len - m.liftUp) / (preset.head * 1.5));
            m.liftUp += m.liftRate * dt;
            if (m.liftUp < len) { placeOnLift(m, dt); return; }
            m.mode = MonsterMode.trail; m.lift = null; m.hop = 0;
            m.along = trailStart;
            var p = new Vec3(); trailAt(m.along, p);
            m.x = p.x; m.y = p.y; m.z = ground(p.x, p.y, p.z);
            m.heading = Math.Atan2(rider.X - m.x, rider.Y - m.y);
            events.Add(new OutrunEvent { kind = OutrunEventKind.roar, m = m });
        }

        readonly Vec3 seat = new Vec3();
        void placeOnLift(MonsterState m, double dt)
        {
            var l = m.lift;
            var s = lifts.seatAt(l, m.liftUp, seat);
            double hx = s.x - m.x, hy = s.y - m.y;
            if (Geom2D.Length(hx, hy) > TURN_SPEED * dt) m.heading = Math.Atan2(hx, hy);
            m.x = s.x; m.y = s.y;
            // hops between towers: a bounce whose period is the tower spacing
            double prev = 0, next = l.length;
            foreach (var tw in l.towerUp) { if (tw <= m.liftUp) prev = tw; else { next = tw; break; } }
            double u = (m.liftUp - prev) / Math.Max(1, next - prev);
            double wasHop = m.hop;
            m.hop = Math.Sin(u * Math.PI);
            if (wasHop > 0.1 && m.hop <= 0.1 && u < 0.5) { m.footfall = true; events.Add(new OutrunEvent { kind = OutrunEventKind.footfall, m = m, x = m.x, y = m.y, z = m.z }); }
            m.z = s.z + l.riderDrop + 1.0 + 4 * m.hop;
        }
    }
}

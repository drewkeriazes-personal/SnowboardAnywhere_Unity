using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>a needled crown the rider is in (pack metres), from <see cref="ICrownSource"/></summary>
    public sealed class CrownHit
    {
        /// <summary>the tree's base and height (m), its drawn crown radius (m) and kit species</summary>
        public double X, Y, Z, H, Cr;
        public int Species;
        /// <summary>0 (at the crown's edge) .. 1 (CONTACT_DEEP m in, or more)</summary>
        public double Overlap;
        /// <summary>the height (pack z) of the body sample that is deepest in, and the crown's radius there</summary>
        public double At, R;

        public void Set(double x, double y, double z, double h, double cr, int species, double overlap, double at, double r)
        {
            X = x; Y = y; Z = z; H = h; Cr = cr; Species = species; Overlap = overlap; At = at; R = r;
        }
    }

    /// <summary>the trees a rider can brush (TS Vegetation.crownContact and trunkAt; <see cref="TreeCrowns"/> over the streamed cells)</summary>
    public interface ICrownSource
    {
        /// <summary>the needled crown a rider at (x, y, z) (the board, pack metres) is deepest in, into hit; false when none</summary>
        bool CrownContact(double x, double y, double z, CrownHit hit);
        /// <summary>the tree whose trunk the rider is up against (within its collider radius plus reach m), any species</summary>
        bool TrunkAt(double x, double y, double z, double reach, CrownHit hit);
        /// <summary>
        /// every tree based within r m of (x, y) across the map (any species, any height), each set into hit and handed to visit
        /// </summary>
        void TreesNear(double x, double y, double r, CrownHit hit, Action<CrownHit> visit);
    }

    /// <summary>
    /// where the snow goes: U-50's Spray (TS PuffSink). Pack metres (x east, y north, z up) and m/s, life (s), size (m),
    /// kind 0 a falling clump, 1 a hanging cloud; Commit uploads the frame's batch.
    /// </summary>
    public interface IPuffSink
    {
        void Emit(double x, double y, double z, double vx, double vy, double vz, double life, double size, int kind);
        void Commit();
    }

    /// <summary>the rider as TreeBrush reads it each frame: pack metres and m/s at the render pose, and this frame's collision</summary>
    public struct BrushRider
    {
        public double X, Y, Z, Vx, Vy, Vz;
        /// <summary>Rider.LastHit ("wall", "graze", ...) and hitSpeed (m/s into it), cleared each frame (TS RideFrame)</summary>
        public string LastHit;
        public double HitSpeed;

        /// <summary>the sim's rider at its render pose (interpolated between the last two steps, as TS RideFrame.syncView reads it)</summary>
        public static BrushRider Of(Rider r)
        {
            r.ApplyRenderPose();
            try { return new BrushRider { X = r.X, Y = r.Y, Z = r.Z, Vx = r.Vx, Vy = r.Vy, Vz = r.Vz, LastHit = r.LastHit, HitSpeed = r.HitSpeed }; }
            finally { r.RestoreSimPose(); }
        }
    }

    /// <summary>
    /// U-47: what the ride tells the trees each frame (U-29's RideDriver implements it): the rider after the frame's steps
    /// (read every frame, so Brush must not throw) and whether it can brush anything (false on a lift or with the camera detached: only the regrowth clock runs).
    /// </summary>
    public interface ITreeSnowRide
    {
        BrushRider Brush { get; }
        bool Brushing { get; }
    }

    /// <summary>the day's snow on the trees (TS treeSnowUniforms uTreeSnow and uGhostZ, pack z) and one tree's load (treeSnowLoadAt)</summary>
    public sealed class TreeSnowDay
    {
        public double Load = 0.4, Melt, Ghost, GhostLo = 3450, GhostHi = 3560;

        /// <summary>
        /// Port of TS trees/snow.ts treeSnowState: the day's snow on the trees. The load is the season's base (by
        /// Snow conditions, deeper in mid-winter) topped up by new snow (full at 2/3 of a storm's); the sun side melts back
        /// from late morning to mid-afternoon, far more in spring, under a clear sky, less where new snow lies; snow ghosts
        /// only in deep winter, never in spring. `newSnow` 0..1, `month` 1..12, `hour` local, `clear` 0..1 the sun let through.
        /// </summary>
        public static (double load, double melt, double ghost) OfDay(double newSnow, SnowDay day, int month, double hour, double clear)
        {
            double baseLoad = BaseLoad(day, month);
            double load = baseLoad + StormLoad(newSnow, day, month);
            double sun = TreeBrush.Smooth(10.5, 15, hour) * (1 - TreeBrush.Smooth(17, 19, hour) * 0.3);
            double melt = TreeBrush.Clamp01(Warm(day) * sun * clear * (1 - newSnow));
            double ghost = day == SnowDay.spring ? 0 : TreeBrush.Smooth(0.55, 0.95, WinterDepth(month));
            return (load, melt, ghost);
        }

        /// <summary>
        /// the storm's part of the load: what new snow adds over the season's base (0..1, 0 on a day with none). It is the
        /// part that unloads in a gust; the frozen-on base holds (docs/research/canopy-snow.md section 4).
        /// </summary>
        public static double StormLoad(double newSnow, SnowDay day, int month) =>
            (1 - BaseLoad(day, month)) * TreeBrush.Clamp01(newSnow * 1.5);

        /// <summary>
        /// the midday warmth that drops loaded snow (0..0.3): late morning to mid-afternoon, under a clear sky, more in
        /// spring (research section 5's warm term, on the melt's warmth by snow conditions)
        /// </summary>
        public static double UnloadWarmth(SnowDay day, double hour, double clear) =>
            0.3 * Warm(day) * clear * TreeBrush.Smooth(11, 15, hour);

        /// <summary>how warm the day's snow runs by conditions (TS treeSnowState's `warm`)</summary>
        static double Warm(SnowDay day) => day == SnowDay.spring ? 0.9 : day == SnowDay.mid ? 0.45 : 0.2;

        /// <summary>the season's base load before any new snow, deeper in mid-winter</summary>
        static double BaseLoad(SnowDay day, int month) =>
            BaseLoad(day) * (0.4 + 0.6 * WinterDepth(month) * (day == SnowDay.spring ? 0.6 : 1));

        /// <summary>how deep in the winter a month is: 1 January to March, 0.7 in December (early season), 0 in summer</summary>
        static double WinterDepth(int month) => month >= 1 && month <= 12 ? WinterByMonth[month - 1] : 0;
        static readonly double[] WinterByMonth = { 1, 1, 1, 0.75, 0.4, 0.15, 0, 0, 0, 0.15, 0.6, 0.7 };

        /// <summary>the load on the trees at the base of the season, before any new snow</summary>
        static double BaseLoad(SnowDay day) => day == SnowDay.fresh ? 0.55 : day == SnowDay.spring ? 0.12 : 0.35;

        /// <summary>
        /// FEAT-217: the load on a tree based at (x, y, z) (pack metres), 0..1, as the shader gives it (TreeKit.hlsl
        /// TreeSnowLoad): the day's load +-15 % by the tree, or the snow-ghost load in the ghost band. The tree's share
        /// is <see cref="Hash.position01"/>, not TS's sin hash (#77), so it is the same on every platform and on the GPU.
        /// </summary>
        public double LoadAt(double x, double y, double z) => LoadFor(Hash.position01(x, y), z);

        /// <summary>the load of a tree based at height z whose hash share is h (0..1): TS treeSnowLoadAt after its hash</summary>
        public double LoadFor(double h, double z)
        {
            double g = Ghost * TreeBrush.Smooth(GhostLo, GhostHi, z + (h - 0.5) * 50);
            return Math.Max(TreeBrush.Clamp01(Load * (0.85 + 0.3 * h)), g);
        }
    }

    /// <summary>
    /// U-47 (FEAT-217, TS world/TreeBrush.ts): snow puffs off the boughs when the rider brushes a tree, and the whole tree
    /// shakes when they hit its trunk. Each frame <see cref="Update"/> asks the trees (<see cref="ICrownSource"/>) for the
    /// needled crown the rider's body is deepest in. The first touch drops a share of the snow on its near side and riding on
    /// through it keeps shaking more down, faster and deeper in; standing still drops nothing. What falls goes out through
    /// the spray (<see cref="IPuffSink"/>): clumps from bough height and a fine cloud that hangs, from the near side of the
    /// crown, carried a little along with the rider.
    ///
    /// How much: the tree's snow load (<see cref="TreeSnowDay.LoadAt"/>, the one the shader draws; nothing under LOAD_FROM)
    /// less what has melted, times its size. A tree remembers what it has shed (SHED_KEEP trees at most) and builds back to
    /// full over RECOVER_S, so a second pass drops less. Aspen, snags and bare hardwoods hold no snow.
    ///
    /// The unload: the <see cref="ShedMax"/> shaken trees nearest the rider go to the near tree shader (<see cref="Shown"/>,
    /// TreeNear's _TreeShed), which draws each bare on the side the snow fell from, filling back in as it builds back.
    ///
    /// A slam: riding into a trunk (lastHit "wall" or "graze", hitSpeed the speed into it) shakes the whole tree, TrunkAt
    /// finding which. From SLAM_FROM m/s some of it, from SLAM_FULL all of it: bare all round top to bottom, its snow coming
    /// down from the whole crown over the next few frames, clumps falling all the way to the snow.
    ///
    /// Plain C# so dotnet test checks it against the TS vectors (fixtures/trees/snow.json); the random draws come from
    /// <c>random</c> (TS Math.random).
    /// </summary>
    public sealed class TreeBrush
    {
        /// <summary>TS TREE_SHED_MAX: the most shaken trees the near LODs draw bare</summary>
        public const int ShedMax = 8;
        /// <summary>heights on the body (m above the board) tested against the crown, and its half width (m)</summary>
        static readonly double[] BODY = { 0.3, 0.9, 1.6 };
        const double HALF_W = 0.35, CONTACT_DEEP = 0.8;
        /// <summary>no puff below this load (a spring day's 0.1), full from LOAD_FULL</summary>
        const double LOAD_FROM = 0.15, LOAD_FULL = 0.75;
        /// <summary>the share of the near side's snow the first touch drops (full overlap and speed), and a second riding on through it</summary>
        const double ENTRY = 0.45, RATE = 1.6;
        /// <summary>particles from shedding the near side of a full-loaded tree with a 2 m crown; most in one frame</summary>
        const double FULL = 320;
        const int FRAME_CAP = 96;
        /// <summary>the shed snow builds back over this many seconds; the most trees remembered</summary>
        public const double RECOVER_S = 240;
        const int SHED_KEEP = 256;
        /// <summary>clumps' share of the particles (the rest is the fine cloud)</summary>
        const double CLUMPS = 0.6;
        /// <summary>a slam into the trunk: the speed (m/s) that starts shaking the whole tree, and that shakes all of it off</summary>
        const double SLAM_FROM = 2.5, SLAM_FULL = 7;
        /// <summary>past the trunk's collider radius, how far the rider can be and still have hit it (the collider keeps them 0.4 m out)</summary>
        const double TRUNK_REACH = 0.7;
        /// <summary>the whole tree's snow, in near sides</summary>
        const double WHOLE = 4;
        /// <summary>added to a tree's distance when it let go by itself, so the rider's shaken trees sort first for the slots</summary>
        const double UnloadedLast = 1e6;
        /// <summary>a snow bomb's cloud round the camera (particles), and how far round it (m)</summary>
        const int BOMB = 48;
        const double BOMB_R = 1.4;

        /// <summary>the species that hold snow (aspen, bare hardwood and snags have no needles)</summary>
        static readonly bool[] HOLDS = Array.ConvertAll(TreeSpecies.All, s => s.Form != TreeForm.Aspen && s.Form != TreeForm.Snag && s.Form != TreeForm.Hardwood);

        /// <summary>whether a kit species holds snow (needled)</summary>
        internal static bool Holds(int species) => HOLDS[species];
        internal static double Clamp01(double v) => v < 0 ? 0 : v > 1 ? 1 : v;
        internal static double Smooth(double a, double b, double x) { double t = Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }

        /// <summary>
        /// 0..1 how deep a rider at (x, y, z) (the board, pack metres) is in the crown of a tree of kit species sp, base
        /// (tx, ty, tz), height h and crown radius cr; writes the contact height and the crown's radius there into hit. reach
        /// gives the drawn radius at y m above the base from the profile's r (the glade trim, the lean), at most grow m past cr.
        /// </summary>
        public static double CrownOverlap(int sp, double tx, double ty, double tz, double h, double cr, double x, double y, double z, CrownHit hit,
            Func<double, double, double> reach = null, double grow = 0)
        {
            if (!HOLDS[sp] || h <= 0) return 0;
            double d = Geom2D.Length(x - tx, y - ty);
            if (d >= cr + grow + HALF_W) return 0;
            var s = TreeSpecies.All[sp];
            double bse = s.CrownBase, best = 0;
            foreach (double b in BODY)
            {
                double t = ((z + b - tz) / h - bse) / (1 - bse);
                if (t < 0 || t > 1) continue;
                double r0 = cr * CrownProfile.At(s.Form, t), r = reach != null ? reach(z + b - tz, r0) : r0;
                double o = r > 0 ? Clamp01((r + HALF_W - d) / CONTACT_DEEP) : 0;
                if (o > best) { best = o; hit.At = z + b; hit.R = r; }
            }
            return best;
        }

        /// <summary>what a tree remembers: the share of its near-side snow left and when, its base, the near side (unit), the contact height above its drawn base, and how much of it is all round</summary>
        sealed class Shed { public double Left, T, X, Y, Dx, Dy, At, All, Top; public bool Unloaded; }

        /// <summary>
        /// a shaken tree as the near shader draws it (pack metres): base, share gone, contact height over the drawn base, near
        /// side, share all round, and for a tree that let go by itself (<see cref="Unload"/>) the share bare all round above At
        /// </summary>
        public struct ShedView { public double X, Y, Gone, At, Dx, Dy, All, Top; }

        /// <summary>particles released in the last update, and in all</summary>
        public int Released, Total;
        /// <summary>the shaken trees nearest the rider after the last update, nearest first (the first <see cref="ShownCount"/>)</summary>
        public readonly ShedView[] Shown = new ShedView[ShedMax];
        public int ShownCount;

        readonly ICrownSource trees;
        readonly IPuffSink sink;
        readonly TreeSnowDay day;
        readonly Func<double> random;
        readonly CrownHit hit = new CrownHit(), slamHit = new CrownHit();
        /// <summary>the tree in contact last frame (NaN none)</summary>
        double cur = double.NaN;
        /// <summary>per tree, in the order last touched (TS Map: re-inserted on each touch, the oldest dropped first)</summary>
        readonly Memory shed = new Memory(), replayShed = new Memory();
        bool wasLive = true;
        Memory drawn;
        readonly List<(double d, Shed s, double gone)> near = new List<(double, Shed, double)>();
        double time, acc, slamAcc;
        /// <summary>the memory the last update used (live or the replay's)</summary>
        Memory current;
        /// <summary>
        /// a tree letting go (<see cref="Unload"/>): its crown, the particles still to come, the wind its cloud drifts on, its own
        /// draws
        /// </summary>
        readonly CrownHit unloadHit = new CrownHit();
        double unloadAcc, windX, windY, bombLeft, camX, camY, camZ;
        Func<double> unloadRandom;

        public TreeBrush(ICrownSource trees, IPuffSink sink, TreeSnowDay day, Func<double> random = null)
        {
            this.trees = trees; this.sink = sink; this.day = day;
            this.random = random ?? new Random().NextDouble;
            drawn = current = shed;
        }

        /// <summary>insertion-ordered tree memory: TS's Map semantics</summary>
        sealed class Memory
        {
            readonly Dictionary<double, LinkedListNode<(double id, Shed s)>> at = new Dictionary<double, LinkedListNode<(double, Shed)>>();
            public readonly LinkedList<(double id, Shed s)> Order = new LinkedList<(double, Shed)>();
            public Shed Get(double id) => at.TryGetValue(id, out var n) ? n.Value.s : null;
            public void Set(double id, Shed s)
            {
                if (at.TryGetValue(id, out var n)) Order.Remove(n);
                at[id] = Order.AddLast((id, s));
            }
            public void DropOldest() { at.Remove(Order.First.Value.id); Order.RemoveFirst(); }
            public int Count => Order.Count;
            public void Clear() { at.Clear(); Order.Clear(); }
        }

        /// <summary>a stable id for a tree from its base (pack metres, 0.25 m)</summary>
        static double TreeId(double x, double y) => (Math.Floor(x * 4 + 0.5) + 2e5) * 1e6 + Math.Floor(y * 4 + 0.5) + 2e5;

        /// <summary>the share of a tree's near-side snow left (1 untouched or built back)</summary>
        public double Left(double x, double y) => LeftIn(shed, x, y);

        /// <summary>whether a tree is still bare from a shed (brushed, slammed or let go) in the memory the last update used</summary>
        public bool Shedding(double x, double y) => Gone(current.Get(TreeId(x, y))) > 0.01;

        double LeftIn(Memory mem, double x, double y)
        {
            var s = mem.Get(TreeId(x, y));
            return s != null ? Math.Min(1, s.Left + (time - s.T) / RECOVER_S) : 1;
        }

        /// <summary>
        /// Per frame, at the render pose. active false (on a lift, the camera detached) only runs the clock; live false (a
        /// replay playing back) shakes the trees without taking their snow. Returns how hard a puff started this frame (0..1, the thump).
        /// </summary>
        public double Update(in BrushRider r, double dt, bool active = true, bool live = true)
        {
            time += dt;
            Released = 0;
            if (!live && wasLive) replayShed.Clear();
            wasLive = live;
            var mem = current = live ? shed : replayShed;
            if (active) drawn = mem;
            double k = Math.Max(Brush(r, dt, active, mem), active ? Slam(r, mem) : 0);
            if (slamAcc >= 1)
            {
                int n = Math.Min(FRAME_CAP - Released, (int)Math.Floor(slamAcc));
                if (n > 0) { slamAcc -= n; Shake(slamHit, n); }
            }
            DropUnload();
            if (Released > 0) sink.Commit();
            Show(r);
            return k;
        }

        /// <summary>the share of a tree's near-side snow that is gone</summary>
        double Gone(Shed s) => s != null ? Math.Max(0, 1 - (s.Left + (time - s.T) / RECOVER_S)) : 0;

        /// <summary>the tree's snow load as the shader draws it less the melt, times its size (0 .. 1.6)</summary>
        internal double SnowOn(CrownHit h) =>
            Smooth(LOAD_FROM, LOAD_FULL, day.LoadAt(h.X, h.Y, h.Z)) * (1 - 0.5 * day.Melt) * Math.Max(0.6, Math.Min(1.6, h.Cr / 2));

        /// <summary>a slam into a trunk this frame: shake the whole tree (some of it under SLAM_FULL); the thump (0..1)</summary>
        double Slam(in BrushRider r, Memory mem)
        {
            if (r.LastHit != "wall" && r.LastHit != "graze") return 0;
            double k = Smooth(SLAM_FROM, SLAM_FULL, r.HitSpeed);
            var h = slamHit;
            if (k <= 0 || !trees.TrunkAt(r.X, r.Y, r.Z, TRUNK_REACH, h) || !HOLDS[h.Species]) return 0;
            double snow = SnowOn(h);
            if (snow <= 0) return 0;
            double id = TreeId(h.X, h.Y);
            var old = mem.Get(id);
            double gone = Gone(old), all = gone > 0 && old != null ? old.All : 0, l = 1 - gone;
            // what is still on the tree, in near sides: the rest of a tree that was only brushed is full
            double still = all > 0 ? l * WHOLE : WHOLE - 1 + l;
            Remember(mem, id, l * (1 - k), l * k, r, h, Math.Max(all, k));
            slamAcc = Math.Min(slamAcc + still * k * snow * FULL, 16 * FRAME_CAP);
            return Clamp01(0.4 + 0.6 * k) * Clamp01(snow * 1.5);
        }

        /// <summary>
        /// A tree letting go of its snow by itself (<see cref="TreeUnload"/>): <paramref name="share"/> of the whole tree's
        /// snow from the upper crown, which goes bare all round from the crown's middle up; clumps fall to the snow and a fine
        /// cloud drifts on the wind (m/s east, north), over the next frames under the frame's cap. <paramref name="random"/>
        /// draws the particles (seeded by the event, so a replay draws the same). <paramref name="bombAt"/>: the camera
        /// (pack metres) when the crown is over the rider, which gets a cloud round it. Call after this frame's
        /// <see cref="Update"/>, which picked the memory (live or replay). Returns the thump (0..1), 0 when it holds no snow.
        /// </summary>
        public double Unload(CrownHit h, double share, double windEast, double windNorth, Func<double> random,
            (double X, double Y, double Z)? bombAt = null)
        {
            double snow = SnowOn(h);
            if (snow <= 0 || !HOLDS[h.Species]) return 0;
            var s = TreeSpecies.All[h.Species];
            unloadHit.Set(h.X, h.Y, h.Z, h.H, h.Cr, h.Species, 0, 0, 0);
            // the bare top from the crown's middle; At is over the drawn base, which sits 0.3 m under the ground
            unloadHit.At = h.Z + h.H * (s.CrownBase + (1 - s.CrownBase) * 0.5);
            double id = TreeId(h.X, h.Y), l = 1 - Gone(current.Get(id));
            // no rider side: the near side is set to east and unused, as Top draws the tree bare all round
            Remember(current, id, l * (1 - share), l * share, new BrushRider { X = h.X + 1, Y = h.Y }, unloadHit, 0, 1, true);
            unloadAcc = Math.Min(WHOLE * share * snow * FULL, 16 * FRAME_CAP);
            (windX, windY, unloadRandom) = (windEast, windNorth, random);
            bombLeft = bombAt.HasValue ? BOMB : 0;
            if (bombAt.HasValue) (camX, camY, camZ) = bombAt.Value;
            return Clamp01(snow * 1.5);
        }

        /// <summary>this frame's share of an unload's particles, under what the frame has left of FRAME_CAP: the bomb first</summary>
        void DropUnload()
        {
            int n = Math.Min(FRAME_CAP - Released, (int)bombLeft);
            if (n > 0) { bombLeft -= n; Bomb(n); }
            n = Math.Min(FRAME_CAP - Released, (int)Math.Floor(unloadAcc));
            if (n > 0) { unloadAcc -= n; Drop(n); }
        }

        double Brush(in BrushRider r, double dt, bool active, Memory mem)
        {
            var h = hit;
            if (!active || !trees.CrownContact(r.X, r.Y, r.Z, h)) { cur = double.NaN; acc = 0; return 0; }
            double id = TreeId(h.X, h.Y);
            bool entry = id != cur;
            cur = id;
            double sp = Geom2D.Length(r.Vx, r.Vy, r.Vz), move = Clamp01(0.2 + sp / 10);
            double frac = entry ? ENTRY * (0.5 + 0.5 * h.Overlap) * move : RATE * h.Overlap * move * Clamp01(sp / 3) * dt;
            double left = LeftIn(mem, h.X, h.Y), drop = left * Math.Min(1, frac);
            if (drop <= 0) return 0;
            var old = mem.Get(id);
            Remember(mem, id, left - drop, drop, r, h, old != null && Gone(old) > 0 ? old.All : 0);
            double snow = SnowOn(h);
            acc += drop * snow * FULL;
            int n = Math.Min(FRAME_CAP, (int)Math.Floor(acc));
            acc = Math.Min(FRAME_CAP, acc - n);
            if (n > 0) Puff(r, h, n);
            return entry ? Clamp01(drop * snow * 2.5) : 0;
        }

        void Remember(Memory mem, double id, double left, double drop, in BrushRider r, CrownHit h, double all,
            double top = 0, bool unloaded = false)
        {
            // the near side and height: the last shed's, blended with what the tree already lost so a second side adds to the first
            double dx = r.X - h.X, dy = r.Y - h.Y, d = Geom2D.Length(dx, dy);
            if (d > 0.05) { dx /= d; dy /= d; } else { dx = 1; dy = 0; }
            double at = h.At - (h.Z - 0.3); // above the drawn base (sunk 0.3 m under the ground)
            var old = mem.Get(id);
            if (old != null)
            {
                double gone = Math.Max(0, 1 - (old.Left + (time - old.T) / RECOVER_S)), w = gone / (gone + drop);
                double bx = old.Dx * w + dx * (1 - w), by = old.Dy * w + dy * (1 - w), bl = Geom2D.Length(bx, by);
                if (bl > 0.05) { dx = bx / bl; dy = by / bl; }
                at = old.At * w + at * (1 - w);
            }
            // a rider touching a tree that let go by itself makes it the rider's: it keeps its bare top but takes a brush's slot
            if (old != null && Gone(old) > 0 && !unloaded) top = old.Top;
            mem.Set(id, new Shed { Left = left, T = time, X = h.X, Y = h.Y, Dx = dx, Dy = dy, At = at, All = all,
                Top = top, Unloaded = unloaded });
            if (mem.Count > SHED_KEEP) mem.DropOldest();
        }

        /// <summary>
        /// the shaken trees into <see cref="Shown"/>: the rider's (brushed or slammed) first, then those that let go by
        /// themselves, each nearest first (stable, as TS's sort), so an unload never takes a slot from a tree the rider shook
        /// </summary>
        void Show(in BrushRider r)
        {
            near.Clear();
            foreach (var (_, s) in drawn.Order)
            {
                double gone = 1 - Math.Min(1, s.Left + (time - s.T) / RECOVER_S);
                if (gone <= 0.01) continue;
                near.Add((Geom2D.Length(s.X - r.X, s.Y - r.Y) + (s.Unloaded ? UnloadedLast : 0), s, gone));
            }
            if (near.Count > ShedMax)
                for (int i = 1; i < near.Count; i++) // insertion sort: stable, and SHED_KEEP at most
                {
                    var e = near[i];
                    int j = i - 1;
                    for (; j >= 0 && near[j].d > e.d; j--) near[j + 1] = near[j];
                    near[j + 1] = e;
                }
            ShownCount = Math.Min(ShedMax, near.Count);
            for (int i = 0; i < ShownCount; i++)
            {
                var (_, s, gone) = near[i];
                Shown[i] = new ShedView { X = s.X, Y = s.Y, Gone = gone, At = s.At, Dx = s.Dx, Dy = s.Dy, All = s.All, Top = s.Top };
            }
        }

        /// <summary>n particles off the near side of the crown, from the contact height up</summary>
        void Puff(in BrushRider r, CrownHit h, int n)
        {
            double ux = r.X - h.X, uy = r.Y - h.Y, d = Geom2D.Length(ux, uy);
            if (d > 0.05) { ux /= d; uy /= d; } else { ux = 1; uy = 0; }
            var s = TreeSpecies.All[h.Species];
            double bse = s.CrownBase, top = h.Z + h.H;
            for (int i = 0; i < n; i++)
            {
                double pz = Math.Min(top - 0.1, h.At - 0.2 + 1.8 * random());
                double t = Clamp01(((pz - h.Z) / h.H - bse) / (1 - bse));
                double rr = h.Cr * CrownProfile.At(s.Form, t) * (0.55 + 0.45 * random());
                double side = (random() - 0.5) * 1.6;
                double px = h.X + ux * rr - uy * side, py = h.Y + uy * rr + ux * side;
                double outk = random();
                if (random() < CLUMPS)
                {
                    // a clump: knocked out toward the rider and along with them, then falls
                    double keep = 0.2 + 0.2 * random(), o = 0.3 + 0.9 * outk;
                    double vx = ux * o + r.Vx * keep, vz = -0.6 + 1.2 * random() + r.Vz * keep * 0.5, vy = uy * o + r.Vy * keep;
                    double life = 0.9 + 0.7 * random(), size = 0.16 + 0.12 * random();
                    size += random() < 0.15 ? 0.12 : 0;
                    sink.Emit(px, py, pz, vx, vy, vz, life, size, 0);
                }
                else
                {
                    // the fine cloud: slow, hangs and drifts on the wind
                    double keep = 0.08 + 0.1 * random();
                    double vx = ux * 0.4 * outk + r.Vx * keep + (random() - 0.5) * 0.6, vz = 0.2 + 0.6 * random();
                    double vy = uy * 0.4 * outk + r.Vy * keep - (random() - 0.5) * 0.6;
                    double life = 2 + 1.5 * random(), size = 0.35 + 0.25 * random();
                    sink.Emit(px, py, pz, vx, vy, vz, life, size, 1);
                }
            }
            Released += n; Total += n;
        }

        /// <summary>n particles off the upper half of an unloading crown: clumps falling the whole way, a cloud drifting downwind</summary>
        void Drop(int n)
        {
            var h = unloadHit;
            var s = TreeSpecies.All[h.Species];
            double bse = s.CrownBase;
            for (int i = 0; i < n; i++)
            {
                double t = 0.5 + 0.5 * unloadRandom();
                double pz = h.Z + h.H * (bse + (1 - bse) * t);
                double rr = h.Cr * CrownProfile.At(s.Form, t) * (0.5 + 0.5 * unloadRandom());
                double a = unloadRandom() * Math.PI * 2, ux = Math.Cos(a), uy = Math.Sin(a);
                double px = h.X + ux * rr, py = h.Y + uy * rr, fall = pz - h.Z;
                if (unloadRandom() < CLUMPS)
                {
                    // a clump: slides off the bough and falls the whole way (the wisp settles at 3.5 m/s)
                    double o = 0.2 + 0.6 * unloadRandom(), vz = -0.5 + 1.0 * unloadRandom();
                    double life = Math.Min(6, 0.8 + fall / 3.5) * (0.85 + 0.3 * unloadRandom()), size = 0.18 + 0.14 * unloadRandom();
                    size += unloadRandom() < 0.2 ? 0.15 : 0;
                    sink.Emit(px, py, pz, ux * o, uy * o, vz, life, size, 0);
                }
                else
                {
                    // the fine cloud, carried off on the wind
                    double w = 0.5 + 0.4 * unloadRandom();
                    double vx = windX * w + (unloadRandom() - 0.5) * 0.6;
                    double vy = windY * w + (unloadRandom() - 0.5) * 0.6, vz = 0.1 + 0.4 * unloadRandom();
                    double life = 3 + 2 * unloadRandom(), size = 0.45 + 0.35 * unloadRandom();
                    sink.Emit(px, py, pz, vx, vy, vz, life, size, 1);
                }
            }
            Released += n; Total += n;
        }

        /// <summary>n particles of a snow bomb: a cloud round the camera, falling through it</summary>
        void Bomb(int n)
        {
            for (int i = 0; i < n; i++)
            {
                double a = unloadRandom() * Math.PI * 2, rr = 0.3 + (BOMB_R - 0.3) * unloadRandom();
                double px = camX + Math.Cos(a) * rr, py = camY + Math.Sin(a) * rr, pz = camZ - 0.6 + 1.8 * unloadRandom();
                double vz = -0.6 - 1.2 * unloadRandom(), life = 1.2 + 0.8 * unloadRandom(), size = 0.3 + 0.25 * unloadRandom();
                sink.Emit(px, py, pz, (unloadRandom() - 0.5) * 0.4, (unloadRandom() - 0.5) * 0.4, vz, life, size, 1);
            }
            Released += n; Total += n;
        }

        /// <summary>n particles off the whole crown (a slam): all round, crown base to top, clumps falling to the snow</summary>
        void Shake(CrownHit h, int n)
        {
            var s = TreeSpecies.All[h.Species];
            double bse = s.CrownBase;
            for (int i = 0; i < n; i++)
            {
                double t = Math.Pow(random(), 0.8); // a little more low down, where the crown is wide
                double pz = h.Z + h.H * (bse + (1 - bse) * t);
                double rr = h.Cr * CrownProfile.At(s.Form, t) * (0.5 + 0.5 * random());
                double a = random() * Math.PI * 2, ux = Math.Cos(a), uy = Math.Sin(a);
                double px = h.X + ux * rr, py = h.Y + uy * rr, outk = random(), fall = pz - h.Z;
                if (random() < CLUMPS)
                {
                    // a clump: shaken out, then falls the whole way (the wisp settles at 3.5 m/s)
                    double o = 0.3 + 1.2 * outk, vz = -0.5 + 1.0 * random();
                    double life = Math.Min(6, 0.8 + fall / 3.5) * (0.85 + 0.3 * random()), size = 0.18 + 0.14 * random();
                    size += random() < 0.2 ? 0.15 : 0;
                    sink.Emit(px, py, pz, ux * o, uy * o, vz, life, size, 0);
                }
                else
                {
                    // the cloud the tree stands in for a while
                    double vx = ux * 0.5 * outk + (random() - 0.5) * 0.6, vz = 0.1 + 0.5 * random(), vy = uy * 0.5 * outk - (random() - 0.5) * 0.6;
                    double life = 2.5 + 2 * random(), size = 0.45 + 0.35 * random();
                    sink.Emit(px, py, pz, vx, vy, vz, life, size, 1);
                }
            }
            Released += n; Total += n;
        }
    }
}

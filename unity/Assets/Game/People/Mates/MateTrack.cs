using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The way down for one of the three: the run he is on, how far along it he is, and for the stretch ahead how much room
    /// there is either side between the trees and how fast it can be ridden. Offsets are metres right of the run's line.
    /// </summary>
    public sealed class MateTrack
    {
        /// <summary>the stretch ahead is looked at every StepM, this many steps of it</summary>
        const double StepM = 8;
        const int Steps = 20;
        /// <summary>room is felt out this far from the run's line, this finely, and kept this far from a trunk</summary>
        const double Widest = 15, FeelM = 1.5, TrunkM = 1.3;
        /// <summary>what stands on the snow is felt for at this height (m)</summary>
        const double ChestM = 0.6;
        /// <summary>trees closer overhead than this are forest (the surface mask's canopy), and rock more than this is rock</summary>
        const double Forest = 0.25, Rocky = 0.4;
        /// <summary>where the run goes through trees he squeezes by them, this near and no faster than this</summary>
        const double SqueezeM = 0.7, TreeSpeed = 6;
        /// <summary>snow steeper across than this is a bank or a cliff, not room</summary>
        const double Bank = 0.9;
        /// <summary>the pulls he plans on (m/s^2): round a bend, over a roll before he leaves the snow for long, and slowing down</summary>
        const double BendPull = 5, RollPull = 11, SlowPull = 3;
        /// <summary>bumps this high (m) hold him to this speed</summary>
        const double Bumps = 0.15, BumpSpeed = 12;
        /// <summary>the forest's trunks are solid only near the player (StemColliders.Reach): what was read from farther is read again</summary>
        const double SolidR = 130;
        /// <summary>another run goes on from this one's end if it passes within JoinR and has JoinRun left</summary>
        const double JoinR = 45, JoinRun = 150;

        struct Station
        {
            public int K;
            public double Lo, Hi, Cap;
            public bool Solid, Roll;
        }

        readonly CrowdLines _lines;
        readonly IGround _ground;
        readonly Collider _collider;
        readonly Station[] _ring = new Station[Steps + 4];
        readonly List<CrowdSlot> _slots = new List<CrowdSlot>();
        readonly double[] _mask = new double[4], _worn = new double[1];
        CrowdLine _next;
        bool _looked;

        public CrowdLine Line { get; private set; }
        /// <summary>how far along the line he is, how far right of it, and the line's way there</summary>
        public double S { get; private set; }
        public double Off { get; private set; }
        public double Tx { get; private set; }
        public double Ty { get; private set; }
        /// <summary>he is past the end of a run that no other goes on from</summary>
        public bool Over { get; private set; }

        public MateTrack(CrowdLines lines, IGround ground, Collider collider)
        {
            _lines = lines;
            _ground = ground;
            _collider = collider;
        }

        public void Start(CrowdLine line, double s)
        {
            Line = line;
            S = s;
            Over = false;
            Forget();
        }

        void Forget()
        {
            _next = null;
            _looked = false;
            for (int i = 0; i < _ring.Length; i++) _ring[i].K = int.MinValue;
        }

        /// <summary>he is at (x, y) now; the line the player is on is the one he would go on to</summary>
        public void Follow(double x, double y, double playerX, double playerY, CrowdLine playerLine)
        {
            Place(x, y);
            if (!_looked && Line.Length - S < Steps * StepM) { _next = Onward(playerLine); _looked = true; }
            if (S >= Line.Length)
            {
                if (_next == null) Over = true;
                else
                {
                    Line = _next;
                    S = Line.Nearest(x, y, out _);
                    Forget();
                    Place(x, y);
                }
            }
            int k0 = (int)Math.Floor(S / StepM);
            for (int k = k0; k <= k0 + Steps; k++)
            {
                ref var st = ref _ring[Slot(k)];
                if (st.K == k && (st.Solid || !Near(k, playerX, playerY))) continue;
                st = Look(k, Near(k, playerX, playerY));
            }
        }

        static int Slot(int k) => ((k % (Steps + 4)) + Steps + 4) % (Steps + 4);

        bool Near(int k, double px, double py)
        {
            At(k * StepM, out double x, out double y, out _, out _);
            return Geom2D.Length(x - px, y - py) < SolidR;
        }

        void Place(double x, double y)
        {
            At(S, out double lx, out double ly, out double tx, out double ty);
            S = Math.Max(0, S + (x - lx) * tx + (y - ly) * ty);
            At(S, out lx, out ly, out tx, out ty);
            Tx = tx;
            Ty = ty;
            Off = (x - lx) * ty - (y - ly) * tx;
        }

        /// <summary>the run's line at `s`, a drawn corner as a bend, and straight on past its end</summary>
        public void At(double s, out double x, out double y, out double tx, out double ty)
        {
            Line.Bend(s, out x, out y, out tx, out ty);
            double past = s - Line.Length;
            if (past <= 0) return;
            Line.At(Line.Length, out _, out _, out tx, out ty);
            x += tx * past;
            y += ty * past;
        }

        /// <summary>a place from the line: the player's, or another rider's</summary>
        public void Find(double x, double y, out double s, out double off)
        {
            s = Line.Nearest(x, y, out _);
            At(s, out double lx, out double ly, out double tx, out double ty);
            s += (x - lx) * tx + (y - ly) * ty;
            off = (x - lx) * ty - (y - ly) * tx;
        }

        /// <summary>the room from `s` to `to`, whichever stations are in between, with `edge` to spare; false when there is none</summary>
        public bool Room(double s, double to, double edge, out double lo, out double hi)
        {
            lo = double.NegativeInfinity;
            hi = double.PositiveInfinity;
            int first = (int)Math.Floor(s / StepM), last = (int)Math.Ceiling(to / StepM), here = (int)Math.Floor(S / StepM);
            for (int k = Math.Max(here, first); k <= Math.Min(here + Steps, last); k++)
            {
                lo = Math.Max(lo, _ring[Slot(k)].Lo);
                hi = Math.Min(hi, _ring[Slot(k)].Hi);
            }
            lo += edge;
            hi -= edge;
            return lo <= hi;
        }

        /// <summary>the fastest he can go here and still be slow enough for everything in the stretch ahead</summary>
        public double Fastest()
        {
            double most = double.PositiveInfinity;
            int here = (int)Math.Floor(S / StepM);
            for (int k = here; k <= here + Steps; k++)
            {
                double cap = _ring[Slot(k)].Cap, d = Math.Max(0, k * StepM - S - StepM);
                most = Math.Min(most, Math.Sqrt(cap * cap + 2 * SlowPull * d));
            }
            return most;
        }

        /// <summary>the snow rolls over `m` metres on: a place to pop</summary>
        public bool RollsIn(double m) => _ring[Slot((int)Math.Floor((S + m) / StepM))].Roll;

        Station Look(int k, bool solid)
        {
            double s = k * StepM;
            At(s, out double x, out double y, out double tx, out double ty);
            At(s - 1.5 * StepM, out _, out _, out double bx, out double by);
            At(s + 1.5 * StepM, out double fx, out double fy, out double ax, out double ay);
            var st = new Station { K = k, Solid = solid };
            double middle = Middle(x, y, tx, ty);
            bool trees = double.IsNaN(middle);
            if (trees) middle = Middle(x, y, tx, ty, trees);
            st.Lo = st.Hi = double.IsNaN(middle) ? 0 : middle;
            if (!double.IsNaN(middle))
            {
                st.Lo = Feel(x, y, tx, ty, middle, -1, trees);
                st.Hi = Feel(x, y, tx, ty, middle, 1, trees);
            }
            double bend = Math.Abs(Math.Atan2(bx * ay - by * ax, bx * ax + by * ay)) / (3 * StepM);
            st.Cap = Math.Sqrt(BendPull / Math.Max(1e-4, bend));
            st.Cap = Math.Min(st.Cap, double.IsNaN(middle) ? 0 : trees ? TreeSpeed : 8 + 1.7 * (st.Hi - st.Lo));
            double cx = x + ty * (st.Lo + st.Hi) / 2, cy = y - tx * (st.Lo + st.Hi) / 2;
            double z = _ground.groundHeight(cx, cy);
            double up = _ground.groundHeight(cx - tx * StepM, cy - ty * StepM);
            double down = _ground.groundHeight(cx + tx * StepM, cy + ty * StepM);
            double over = (2 * z - up - down) / (StepM * StepM);
            if (over > 0) st.Cap = Math.Min(st.Cap, Math.Sqrt(RollPull / over));
            st.Roll = over > 0.008;
            if (_ground.mogulAmp(cx, cy, false, _worn) > Bumps) st.Cap = Math.Min(st.Cap, BumpSpeed);
            if (s > Line.Length) st.Cap = Math.Min(st.Cap, EndSpeed(tx, ty));
            if (double.IsNaN(st.Cap)) st.Cap = 6;
            return st;
        }

        double EndSpeed(double tx, double ty)
        {
            if (_looked && _next == null) return 0;
            if (_next == null) return double.PositiveInfinity;
            Line.At(Line.Length, out double x, out double y, out _, out _);
            _next.At(_next.Nearest(x, y, out _) + StepM, out _, out _, out double nx, out double ny);
            double with = nx * tx + ny * ty;
            return with > 0.85 ? double.PositiveInfinity : with > 0.5 ? 15 : 9;
        }

        /// <summary>where the open snow is nearest the line here; NaN where there is none</summary>
        double Middle(double x, double y, double tx, double ty, bool trees = false)
        {
            for (double o = 0; o <= Widest; o += FeelM)
            {
                if (Clear(x, y, tx, ty, o, trees)) return o;
                if (o > 0 && Clear(x, y, tx, ty, -o, trees)) return -o;
            }
            return double.NaN;
        }

        /// <summary>out from `from` to that side as far as the snow goes on</summary>
        double Feel(double x, double y, double tx, double ty, double from, int side, bool trees)
        {
            double o = from, z = _ground.groundHeight(x + ty * o, y - tx * o);
            while (Math.Abs(o + side * FeelM) <= Widest)
            {
                double to = o + side * FeelM, zt = _ground.groundHeight(x + ty * to, y - tx * to);
                if (!(Math.Abs(zt - z) < Bank * FeelM) || !Clear(x, y, tx, ty, to, trees)) break;
                o = to;
                z = zt;
            }
            return o;
        }

        /// <summary>
        /// the whole of this step of the way, `off` m right of the line, is snow with nothing standing on it; in the trees, only that
        /// no trunk is in the way
        /// </summary>
        bool Clear(double x, double y, double tx, double ty, double off, bool trees)
        {
            x += ty * off;
            y -= tx * off;
            double pad = trees ? SqueezeM : TrunkM;
            if (!trees && !Snow(_ground, x, y, _mask)) return false;
            if (_collider != null && _collider.blocked(x, y, _ground.groundHeight(x, y), pad)) return false;
            double ax = x - tx * StepM / 2, ay = y - ty * StepM / 2, bx = x + tx * StepM / 2, by = y + ty * StepM / 2;
            double az = _ground.groundHeight(ax, ay), bz = _ground.groundHeight(bx, by);
            return _collider == null || _collider.segmentHit(ax, ay, az + ChestM, bx, by, bz + ChestM, pad) >= 1;
        }

        /// <summary>open snow: no forest over it and no rock, as the pack's surface has it</summary>
        public static bool Snow(IGround ground, double x, double y, double[] mask)
        {
            if (double.IsNaN(ground.groundHeight(x, y))) return false;
            var m = ground.maskSample(x, y, mask);
            return m == null || (m[3] <= Forest && m[0] <= Rocky);
        }

        /// <summary>the same with nothing standing on it or near it</summary>
        public static bool Open(IGround ground, Collider collider, double x, double y, double[] mask) =>
            Snow(ground, x, y, mask) && (collider == null || !collider.blocked(x, y, ground.groundHeight(x, y), TrunkM));

        /// <summary>the run that goes on from the end of this one: near, the same way, and the player's over any other</summary>
        CrowdLine Onward(CrowdLine players)
        {
            Line.At(Line.Length, out double x, out double y, out double tx, out double ty);
            _lines.Near(x, y, JoinR, _slots);
            CrowdLine best = null;
            double least = double.PositiveInfinity;
            foreach (var slot in _slots)
            {
                if (slot.Line == Line || slot.Line.Length - slot.S < JoinRun) continue;
                slot.Line.At(slot.S, out _, out _, out double ox, out double oy);
                double with = ox * tx + oy * ty;
                if (with < -0.2) continue;
                double score = Geom2D.Length(slot.X - x, slot.Y - y) + 25 * (1 - with) - (slot.Line == players ? 40 : 0);
                if (score < least) { least = score; best = slot.Line; }
            }
            return best;
        }
    }
}

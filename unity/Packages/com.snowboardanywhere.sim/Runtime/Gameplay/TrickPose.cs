using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// What a trick adds to a recorded moment (<see cref="ReplaySample"/>): the grab, the press, the board swung across, the
    /// butter, the grind, and how his body leads and balances. Fixed once taken. Every value is 0 when he just rides, and a take's
    /// file leaves those out, so a take from before these were kept reads as plain riding.
    /// </summary>
    public sealed class TrickPose
    {
        /// <summary>the values in <see cref="Keys"/>' order; those before <see cref="Eased"/> switch, the rest are eased between samples</summary>
        enum At
        {
            Grab, Pressing, PressDir, BrakeSide, Swung, Flat, GrindTime, GrindStyle, HalfTurns, Asked,
            PressBalance, Brake, BrakeEdge, BrakeForce, Turned, GrindBalance, GrindRate, GrindDrop,
            Chest, Head, Under, Across, Along, PushAcross, PushAlong, Work, Near,
        }
        const At Eased = At.PressBalance;

        /// <summary>the names in a take's file, beside the sample's own</summary>
        static readonly string[] Keys =
        {
            "gb", "pr", "pd", "bs", "sw", "bu", "gt", "gs", "gh", "ga",
            "pb", "ba", "bp", "bf", "tu", "rb", "rr", "rd",
            "lc", "lh", "lu", "wa", "wl", "qa", "ql", "wk", "wn",
        };
        /// <summary>a grind's first moment, told from none (s)</summary>
        const double JustOn = 1e-3;
        /// <summary>how far off a jib's ends and its top a recorded grind is still that jib's (m)</summary>
        const double EndSlack = 1, TopSlack = 1.5;

        readonly double[] _v = new double[Keys.Length];

        double this[At i] { get => _v[(int)i]; set => _v[(int)i] = value; }

        public bool Grab => this[At.Grab] != 0;

        /// <summary>rider `r` now; whether he holds a grab is his input's to say</summary>
        public static TrickPose Of(Rider r, bool grab)
        {
            var p = new TrickPose
            {
                [At.Grab] = grab ? 1 : 0, [At.Pressing] = r.Pressing ? 1 : 0, [At.PressDir] = r.PressDir, [At.PressBalance] = r.PressBalance,
                [At.BrakeSide] = r.BrakeSide, [At.Brake] = r.BrakeAmt, [At.BrakeEdge] = r.BrakePsi, [At.BrakeForce] = r.BrakeAcc,
                [At.Swung] = r.Triggers.Swung ? 1 : 0, [At.Flat] = r.Triggers.Flat ? 1 : 0, [At.Turned] = r.Triggers.Turned,
                [At.Chest] = r.BodyLead.Chest, [At.Head] = r.BodyLead.Head, [At.Under] = r.BodyLead.Under,
                [At.Across] = r.BodyWeight.Across, [At.Along] = r.BodyWeight.Along, [At.PushAcross] = r.BodyWeight.PushAcross,
                [At.PushAlong] = r.BodyWeight.PushAlong, [At.Work] = r.BodyWeight.Work, [At.Near] = r.BodyWeight.Near,
            };
            if (!r.Grinding) return p;
            var g = r.Rail;
            p[At.GrindTime] = Math.Max(JustOn, g.Time); p[At.GrindStyle] = (double)g.Style; p[At.HalfTurns] = g.Halves;
            p[At.Asked] = g.Asked ? 1 : 0; p[At.GrindBalance] = g.Balance; p[At.GrindRate] = g.Rate; p[At.GrindDrop] = g.Drop;
            return p;
        }

        /// <summary>this one taken the share `k` of the way from `a` to `b`, either of which may be none</summary>
        internal void Between(TrickPose a, TrickPose b, double k)
        {
            for (int i = 0; i < _v.Length; i++)
            {
                double u = a?._v[i] ?? 0, v = b?._v[i] ?? 0;
                _v[i] = i < (int)Eased ? (k < 0.5 ? u : v) : u + (v - u) * k;
            }
        }

        internal TrickPose Copy()
        {
            var p = new TrickPose();
            Array.Copy(_v, p._v, _v.Length);
            return p;
        }

        /// <summary>the pose on a rider who is already at the recorded place, going the recorded way</summary>
        internal void PutOn(Rider r)
        {
            r.Pressing = this[At.Pressing] != 0; r.PressDir = this[At.PressDir]; r.PressBalance = this[At.PressBalance];
            r.BrakeSide = this[At.BrakeSide]; r.BrakeAmt = this[At.Brake]; r.BrakePsi = this[At.BrakeEdge]; r.BrakeAcc = this[At.BrakeForce];
            r.Triggers.Swung = this[At.Swung] != 0; r.Triggers.Flat = this[At.Flat] != 0; r.Triggers.Turned = this[At.Turned];
            r.BodyLead = new BodyLead(this[At.Chest], this[At.Head], this[At.Under]);
            r.BodyWeight = new BodyWeight(this[At.Across], this[At.Along], this[At.PushAcross], this[At.PushAlong], this[At.Work], this[At.Near]);
            if (this[At.GrindTime] > 0) PutOnJib(r);
        }

        /// <summary>the grind as recorded, on the jib found by place; none there (another park build): he is drawn off it</summary>
        void PutOnJib(Rider r)
        {
            var j = Under(r, out double s, out double t);
            if (j == null) return;
            var g = r.Rail;
            r.TravelYaw = Math.Atan2(r.Vx, r.Vy);
            g.Jib = j; g.S = Math.Max(0, Math.Min(j.PlanLength, s)); g.T = t;
            g.Dir = Geom2D.Sign(r.Vx * Math.Sin(j.Heading) + r.Vy * Math.Cos(j.Heading));
            g.Speed = r.Speed; g.Time = this[At.GrindTime]; g.Style = (GrindStyle)(int)this[At.GrindStyle];
            g.Halves = (int)this[At.HalfTurns]; g.Asked = this[At.Asked] != 0;
            g.Balance = this[At.GrindBalance]; g.Rate = this[At.GrindRate]; g.Drop = this[At.GrindDrop];
        }

        /// <summary>the jib he is on, by place: the one whose line is nearest</summary>
        static JibShape Under(Rider r, out double s, out double t)
        {
            s = t = 0;
            JibShape best = null;
            if (r.Jibs == null) return null;
            foreach (var j in r.Jibs)
            {
                j.Local(r.X, r.Y, out double along, out double across);
                if (along < -EndSlack || along > j.PlanLength + EndSlack || Math.Abs(across) > j.HalfTop + EndSlack) continue;
                if (Math.Abs(r.Z - j.TopAt(Math.Max(0, Math.Min(j.PlanLength, along)), out _)) > TopSlack) continue;
                if (best != null && Math.Abs(across) >= Math.Abs(t)) continue;
                best = j; s = along; t = across;
            }
            return best;
        }

        /// <summary>the values that are not 0, as a take's file has them</summary>
        internal IEnumerable<(string key, double value)> Fields()
        {
            for (int i = 0; i < _v.Length; i++) if (_v[i] != 0) yield return (Keys[i], _v[i]);
        }

        /// <summary>read back by <paramref name="field"/> (0 for a key the file has not); null when nothing is there</summary>
        internal static TrickPose Read(Func<string, double> field)
        {
            TrickPose p = null;
            for (int i = 0; i < Keys.Length; i++)
            {
                double v = field(Keys[i]);
                if (v != 0) (p ??= new TrickPose())._v[i] = v;
            }
            return p;
        }
    }

    /// <summary>The rider's own trick state, kept while a recorded one is shown on him.</summary>
    struct TrickStash
    {
        bool _pressing, _swung, _flat, _asked;
        double _pressDir, _pressBalance, _brakeSide, _brake, _brakeEdge, _brakeForce, _turned, _travel;
        double _s, _t, _dir, _speed, _time, _balance, _rate, _drop;
        int _halves;
        GrindStyle _style;
        BodyLead _lead;
        BodyWeight _weight;
        JibShape _jib, _next;

        internal static TrickStash Of(Rider r)
        {
            var g = r.Rail;
            return new TrickStash
            {
                _pressing = r.Pressing, _pressDir = r.PressDir, _pressBalance = r.PressBalance,
                _brakeSide = r.BrakeSide, _brake = r.BrakeAmt, _brakeEdge = r.BrakePsi, _brakeForce = r.BrakeAcc,
                _swung = r.Triggers.Swung, _flat = r.Triggers.Flat, _turned = r.Triggers.Turned,
                _lead = r.BodyLead, _weight = r.BodyWeight, _travel = r.TravelYaw,
                _jib = g.Jib, _next = g.Next, _s = g.S, _t = g.T, _dir = g.Dir, _speed = g.Speed, _time = g.Time, _style = g.Style,
                _halves = g.Halves, _asked = g.Asked, _balance = g.Balance, _rate = g.Rate, _drop = g.Drop,
            };
        }

        /// <summary>him as he just rides, with nothing recorded</summary>
        internal static void Plain(Rider r)
        {
            r.Pressing = r.Triggers.Swung = r.Triggers.Flat = false;
            r.PressDir = r.PressBalance = r.BrakeSide = r.BrakeAmt = r.BrakePsi = r.BrakeAcc = r.Triggers.Turned = 0;
            r.BodyLead = default; r.BodyWeight = default;
            r.Rail.Jib = r.Rail.Next = null;
            r.Rail.Shown = true;
        }

        internal void PutBack(Rider r)
        {
            var g = r.Rail;
            r.Pressing = _pressing; r.PressDir = _pressDir; r.PressBalance = _pressBalance;
            r.BrakeSide = _brakeSide; r.BrakeAmt = _brake; r.BrakePsi = _brakeEdge; r.BrakeAcc = _brakeForce;
            r.Triggers.Swung = _swung; r.Triggers.Flat = _flat; r.Triggers.Turned = _turned;
            r.BodyLead = _lead; r.BodyWeight = _weight; r.TravelYaw = _travel;
            g.Jib = _jib; g.Next = _next; g.S = _s; g.T = _t; g.Dir = _dir; g.Speed = _speed; g.Time = _time; g.Style = _style;
            g.Halves = _halves; g.Asked = _asked; g.Balance = _balance; g.Rate = _rate; g.Drop = _drop;
            g.Shown = false;
        }
    }
}

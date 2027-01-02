using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>the player as the three see him this frame (pack metres, m/s), and the run he is on (null: none)</summary>
    public readonly struct MatePlayer
    {
        public readonly double X, Y, Z, Vx, Vy;
        public readonly CrowdLine Line;
        /// <summary>he rides, and a meeting is on: else he is left alone</summary>
        public readonly bool Fair;

        public MatePlayer(double x, double y, double z, double vx, double vy, CrowdLine line, bool fair)
        {
            X = x; Y = y; Z = z; Vx = vx; Vy = vy; Line = line; Fair = fair;
        }
    }

    public sealed partial class MateRider
    {
        /// <summary>the strip the player has used: his place across the run this often (s), this many of them</summary>
        const double NoteS = 0.15;
        const int Notes = 28;
        /// <summary>a strip this much wider than the one seen is allowed for where the player is heading (s of his way across)</summary>
        const double HeadsS = 0.6;
        /// <summary>the strip he was riding in is the one up to this many notes ago, and this much past it is a swerve (m)</summary>
        const int Before = 7;
        const double SwerveM = 0.8;
        /// <summary>this near the edge of his strip (m) a rider in linked turns is turning back</summary>
        const double Turning = 0.3;
        /// <summary>he makes his mind up about a side from this far back (s at the speed he closes, and m)</summary>
        const double PickS = 3.5, PickM = 14;
        /// <summary>the room he needs to go by is looked at this far down the run at most (m)</summary>
        const double ByMost = 90;
        /// <summary>with no way by he sits this far behind (m)</summary>
        const double SitM = 11;
        /// <summary>he is past when he is this far ahead (m), and cuts across no nearer than this</summary>
        const double PastM = 6, CutM = 9;
        /// <summary>in front he waits for the player at this distance (m), and gives him up at this, after this long (s)</summary>
        const double RaceM = 12, LostM = 70, LostS = 5, RaceS = 50;
        /// <summary>to get from one side of the player's strip to the other he needs about this long (s)</summary>
        const double OverS = 4.5;
        /// <summary>in front with the player coming, the near side wins: each metre across counts this much against a side</summary>
        const double OverCost = 1.5;
        /// <summary>racing, he cuts across again about this often (s), but not with the player this near on his tail (s)</summary>
        const double AgainS = 9, TooSoonS = 1.4;
        /// <summary>a swerve is answered from this far off (s), with this much between two bodies (m) past a touch</summary>
        const double SwerveS = 1.3, Clear = 0.55;
        /// <summary>waiting at the side, he sets off when the player is this near above him (m) or has gone by</summary>
        const double DropInM = 12;

        readonly double[] _notes = new double[Notes];
        int _noted;
        double _noteIn, _slashT, _lostT, _cutTo, _againIn, _raceT;
        int _side;
        bool _busy, _cuts, _slashed;

        /// <summary>how far ahead of the player he is down the run, and how far to his right (m)</summary>
        public double Ahead { get; private set; }
        public double Right { get; private set; }
        /// <summary>the side he goes by on: -1 the player's left, 1 his right, 0 none yet</summary>
        public int Side => _side;
        /// <summary>the side he has told the player, which he keeps to while there is room on it; 0 none</summary>
        public int Called { get; set; }

        /// <summary>
        /// the player has left the strip he was riding in a moment ago: what comes of it is his doing. One who holds his line, or
        /// his rhythm from side to side, never has
        /// </summary>
        public bool Swerved { get; private set; }

        double _pOff, _pAlong, _pAcross, _pLo, _pHi;

        void Meet()
        {
            _noted = 0;
            _noteIn = _slashT = _lostT = _raceT = 0;
            _side = Called = 0;
            _busy = _slashed = false;
            _cuts = _rng.next() < Style.Cuts;
        }

        /// <summary>out of the meeting: he rides on and bothers nobody</summary>
        public void Quit()
        {
            if (Phase != MatePhase.Leave) Go(MatePhase.Leave);
        }

        void See(double dt, in MatePlayer p)
        {
            Track.Find(p.X, p.Y, out double s, out _pOff);
            Ahead = Track.S - s;
            Right = Track.Off - _pOff;
            _pAlong = p.Vx * Track.Tx + p.Vy * Track.Ty;
            _pAcross = p.Vx * Track.Ty - p.Vy * Track.Tx;
            _noteIn -= dt;
            if (_noteIn <= 0)
            {
                _noteIn = NoteS;
                _notes[_noted++ % Notes] = _pOff;
            }
            Strip(0, out _pLo, out _pHi);
            Strip(Before, out double lo, out double hi);
            Swerved = _noted > 2 * Before && (_pOff < lo - SwerveM || _pOff > hi + SwerveM);
            _pLo = Math.Min(_pLo, _pOff);
            _pHi = Math.Max(_pHi, _pOff);
            double heads = Heads(HeadsS);
            _pLo = Math.Min(_pLo, heads);
            _pHi = Math.Max(_pHi, heads);
        }

        /// <summary>where across the run the player has been, but for the last `but` notes</summary>
        void Strip(int but, out double lo, out double hi)
        {
            (lo, hi) = (double.PositiveInfinity, double.NegativeInfinity);
            for (int i = _noted - but - 1; i >= Math.Max(0, _noted - Notes); i--)
            {
                lo = Math.Min(lo, _notes[i % Notes]);
                hi = Math.Max(hi, _notes[i % Notes]);
            }
        }

        /// <summary>
        /// where across the run the player will be in `t` s: on the way he goes, but one who swings from side to side turns back where
        /// he has before. Past there, or at it and still going out, he is off somewhere new
        /// </summary>
        double Heads(double t)
        {
            double to = _pOff + _pAcross * t;
            if (_pAcross > 0 ? _pOff > _pHi - Turning : _pOff < _pLo + Turning) return to;
            return Math.Max(_pLo - Turning, Math.Min(_pHi + Turning, to));
        }

        void Watch(double dt, in MatePlayer p)
        {
            See(dt, p);
            bool comes = _pAlong > 3 && Math.Abs(Right) < 40;
            if (Ahead < DropInM && Ahead > -60 && comes && p.Fair) Go(MatePhase.Hunt);
            else if (PhaseT > 90 || Ahead < -60) Go(MatePhase.Leave);
        }

        void Decide(double dt, in MatePlayer p)
        {
            See(dt, p);
            if (!p.Fair) Quit();
            _busy = false;
            Want = Style.Top;
            if (_slashT > 0) _slashT -= dt;
            if (Body.Crashed > 0) { _slashT = 0; return; }
            switch (Phase)
            {
                case MatePhase.Hunt: case MatePhase.Pass: Pass(); break;
                case MatePhase.Show: Show(); break;
                case MatePhase.Race: Race(dt); break;
                default:
                    Lane = Middle();
                    // done with him, and behind: he does not come by again unannounced
                    if (Ahead < 2 && Ahead > -25) Want = Math.Min(Want, Math.Max(3, _pAlong - 3));
                    break;
            }
            // whatever he was doing in front, the player coming up on him comes first
            double comes = _pAlong - Along;
            if (Phase >= MatePhase.Show && Ahead > 0 && Ahead < 5 + OverS * Math.Max(0, comes) && comes > 0.5)
            {
                _slashT = 0;
                MakeWay();
            }
        }

        double Middle()
        {
            Track.Room(Track.S, Track.S + 40, EdgeM, out double lo, out double hi);
            return (lo + hi) / 2;
        }

        /// <summary>coming up on the player, then by him, on the side with less room that still has enough</summary>
        void Pass()
        {
            double behind = -Ahead, closing = Along - _pAlong;
            if (behind < -PastM) { Go(MatePhase.Show); Show(); return; }
            if (behind > PickM + PickS * Math.Max(3, closing))
            {
                Lane = Middle();
                _side = 0;
                if (Phase == MatePhase.Pass) Go(MatePhase.Hunt);
                return;
            }
            _busy = true;
            int pick = PickSide(behind);
            bool stuck = behind <= 4 && behind > -3 && pick != _side && _side != 0; // beside him with the room running out: back out of it
            if (!stuck) _side = pick;
            if (_side == 0)
            {
                // no way by: on his tail until there is one
                Lane = _pOff;
                Want = Math.Min(Style.Top, Math.Max(3, _pAlong + 0.5 * (behind - SitM)));
                return;
            }
            if (Phase == MatePhase.Hunt && behind < 16) Go(MatePhase.Pass);
            Lane = LaneOn(_side);
            Want = Math.Min(Style.Top, Math.Max(_pAlong + 5, Want));
            if (stuck) Want = Math.Min(Want, _pAlong - 5);
            // not in his lane yet: no nearer until he is
            double gap = _side * (Track.Off - _pOff) - Crowd.ContactM - Clear;
            if (behind > 0 && gap < 0) Want = Math.Min(Want, _pAlong + Math.Max(0, 0.9 * (behind - 6)));
        }

        double LaneOn(int side) => side > 0 ? _pHi + Crowd.ContactM + Style.Margin : _pLo - Crowd.ContactM - Style.Margin;

        /// <summary>the tighter side wins if he fits, and the one he is on already over a new one</summary>
        int PickSide(double behind)
        {
            // the room has to last until he is by
            double till = (Math.Max(0, behind) + PastM) / Math.Max(2, Math.Max(Along, _pAlong + 4) - _pAlong);
            Track.Room(Track.S, Track.S + Math.Min(ByMost, 12 + till * Along), EdgeM, out double lo, out double hi);
            double right = hi - LaneOn(1), left = LaneOn(-1) - lo;
            if (right < 0 && left < 0) return 0;
            double Score(double spare, int side) => spare < 0 ? double.NegativeInfinity
                : 4 / (1 + spare) + (side == _side ? 3 : 0) + (side == Called ? 6 : 0)
                - (Ahead > 0 ? OverCost : 0.3) * Math.Abs(LaneOn(side) - Track.Off)
                - (Math.Abs(Ahead) < 4 && side * Right < 0 ? 20 : 0); // beside the player already: never back across him
            return Score(right, 1) >= Score(left, -1) ? 1 : -1;
        }

        /// <summary>in front of him: across his line with the board sideways and the snow flying, if that is his mood</summary>
        void Show()
        {
            _busy = PhaseT < 2.5 && Ahead < 20;
            if (Ahead < 2) { Hunt(); return; }
            if (!_cuts) { if (PhaseT > 1.5) ToRace(); return; }
            double comes = Math.Max(0.1, _pAlong - Along);
            bool clear = Ahead > CutM && (Ahead - 3) / comes > 2 * TooSoonS;
            if (PhaseT < 0.05 || (!_slashed && !clear)) { _cutTo = -_side; Lane = LaneOn(_side == 0 ? 1 : _side); }
            if (clear && !_slashed)
            {
                Lane = _pOff + _cutTo * 4;
                if (_cutTo * (Track.Off - _pOff) > -1.2) { _slashed = true; _slashT = Style.SlashS; }
            }
            if (Ahead < CutM - 3 || (Ahead - 3) / comes < TooSoonS) _slashT = 0;
            if ((_slashed && _slashT <= 0) || PhaseT > 5) ToRace();
        }

        /// <summary>the player has come by him: he goes after him again, on the side he is on</summary>
        void Hunt()
        {
            MakeWay();
            _slashed = false;
            _slashT = 0;
            _cuts = _rng.next() < Style.Cuts;
            Go(MatePhase.Hunt);
        }

        /// <summary>in front, and the player coming by: out of the strip he rides in, to the side there is room on</summary>
        void MakeWay()
        {
            _busy = true;
            int pick = PickSide(0);
            _side = pick != 0 ? pick : Right >= 0 ? 1 : -1;
            Lane = LaneOn(_side);
            Want = Math.Min(Style.Top, Math.Max(Want, _pAlong + 2));
        }

        void ToRace()
        {
            _lostT = 0;
            _againIn = AgainS * (0.6 + 0.8 * _rng.next()) / Math.Max(0.3, Style.Cuts);
            Go(MatePhase.Race);
        }

        /// <summary>he lets the player keep him in sight, and goes when the player has had enough</summary>
        void Race(double dt)
        {
            if (Ahead < 1) { Hunt(); return; }
            _raceT += dt;
            if ((_againIn -= dt) < 0 && Ahead > CutM && Ahead < 2 * RaceM)
            {
                (_cuts, _slashed, _side) = (true, false, Track.Off >= _pOff ? 1 : -1);
                Go(MatePhase.Show);
                return;
            }
            Want = Math.Min(Style.Top, Math.Max(8, _pAlong + 0.35 * (RaceM - Ahead)));
            Lane = Middle();
            _lostT = Ahead > LostM || _pAlong < 4 ? _lostT + dt : 0;
            if (_lostT > LostS || _raceT > RaceS) Quit();
        }

        /// <summary>others on the run, the two with him among them: round them, and slower when there is no way round</summary>
        void Dodge(IReadOnlyList<MateRider> mates, IReadOnlyList<CrowdRider> crowd)
        {
            for (int i = 0; i < mates.Count; i++) // by index: foreach over the interface makes garbage every frame
                if (mates[i] != this) Dodge(mates[i].Body.X, mates[i].Body.Y, mates[i].Body.Vx, mates[i].Body.Vy, 1.9);
            for (int i = 0; i < (crowd?.Count ?? 0); i++)
            {
                var g = crowd[i];
                if (Math.Abs(g.X - Body.X) < 60 && Math.Abs(g.Y - Body.Y) < 60) Dodge(g.X, g.Y, g.Vx, g.Vy, 2.4);
            }
        }

        void Dodge(double x, double y, double vx, double vy, double wide)
        {
            double dx = x - Body.X, dy = y - Body.Y;
            double ahead = dx * Track.Tx + dy * Track.Ty, right = dx * Track.Ty - dy * Track.Tx;
            double closing = Along - (vx * Track.Tx + vy * Track.Ty);
            if (ahead < -1.5 || ahead > 6 + 2 * Math.Max(1, closing)) return;
            double meets = closing > 0.5 ? Math.Min(2, Math.Max(0, ahead) / closing) : 0;
            double off = Track.Off + right + (vx * Track.Ty - vy * Track.Tx) * meets;
            if (Math.Abs(Lane - off) >= wide) return;
            _busy = true;
            Track.Room(Track.S, Track.S + ahead + 10, EdgeM, out double lo, out double hi);
            bool toRight = Track.Off > off ? off + wide <= hi : off - wide < lo;
            Lane = off + (toRight ? wide : -wide);
            if (Math.Abs(right) < wide * 0.7 && ahead > 1 && closing > 0)
                Want = Math.Min(Want, Along - closing + 0.8 * Math.Max(0, ahead - 4));
        }

        /// <summary>
        /// The player himself, whatever the plan was: where the two would be side by side with too little between them, over to the
        /// side he is on already, and off the speed while he is still behind
        /// </summary>
        void Dodge(in MatePlayer p)
        {
            double behind = -Ahead, closing = Along - _pAlong, need = Crowd.ContactM + Clear;
            if (Math.Abs(behind) > 4 + SwerveS * Math.Max(0, Geom2D.Sign(behind) * closing)) return;
            double soon = closing * behind > 0 ? Math.Min(SwerveS, Math.Max(0, Math.Abs(behind) - 2) / Math.Abs(closing)) : 0;
            double till = Math.Min(SwerveS, soon + 4 / Math.Max(3, Math.Abs(closing)));
            int side = Right >= 0 ? 1 : -1;
            double near = double.PositiveInfinity;
            for (double t = soon; ; t = Math.Min(till, t + 0.15))
            {
                near = Math.Min(near, side * (Track.Off + Across * t - Heads(t)));
                if (t >= till) break;
            }
            if (near >= need) return;
            _busy = true;
            _slashT = 0;
            double his = Heads(till);
            double away = side > 0 ? Math.Max(Math.Max(his, _pOff) + need + 0.6, Lane) : Math.Min(Math.Min(his, _pOff) - need - 0.6, Lane);
            Lane = away;
            _lane += side * Math.Max(0, side * (Track.Off - _lane)); // from where he is, not from where he meant to be
            if (behind > 1.5 && closing > 0) Want = Math.Min(Want, _pAlong - 1);
        }

        /// <summary>
        /// beside the player the run's edge does not push him over: he takes what room there is between, trees not counted so wide,
        /// and drops back out of it
        /// </summary>
        void KeepOff(ref double lo, ref double hi)
        {
            if (Math.Abs(Ahead) > 5) return;
            double least = Crowd.ContactM + Clear;
            if (Right >= 0 ? lo >= _pOff + least : hi <= _pOff - least) return;
            bool tight = Right >= 0 ? hi < _pOff + least : lo > _pOff - least;
            if (Right >= 0) { lo = Math.Max(lo, _pOff + least); hi = Math.Max(hi, lo); }
            else { hi = Math.Min(hi, _pOff - least); lo = Math.Min(lo, hi); }
            if (tight) Want = Math.Min(Want, _pAlong - 4);
        }
    }
}

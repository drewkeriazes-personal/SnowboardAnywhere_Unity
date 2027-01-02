using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>something one of the three has to say, for the HUD and the whistle that goes with it</summary>
    public enum MateSay { OnLeft, OnRight, Race, Bailed, Sorry, Ouch }

    /// <summary>who says what</summary>
    public readonly struct MateCall
    {
        public readonly MateRider By;
        public readonly MateSay Say;
        public MateCall(MateRider by, MateSay say) { By = by; Say = say; }
    }

    /// <summary>what the frame is for the three: whether a meeting may start, and whether the player can be touched</summary>
    public enum MateFrame
    {
        /// <summary>the player rides: meetings start, and a touch counts</summary>
        Live,
        /// <summary>he is on a lift, behind the map or under the free camera: they ride on, and nobody is touched</summary>
        Aside,
        /// <summary>a run that must not be disturbed (a trial, Outrun): those out ride off, and no more come</summary>
        Barred,
    }

    /// <summary>
    /// Three locals who own the mountain: now and then one of them, or two or three racing each other, comes down behind the player
    /// or waits for him round a corner, goes by close, and races him if he keeps up. This decides when, who and where, always out of
    /// the player's sight, and who leaves. Engine-free; MateView draws them.
    /// </summary>
    public sealed class Mates
    {
        /// <summary>riding time (s) before the first meeting of a ride and between two: a treat, one every few minutes (taste)</summary>
        const double FirstLeast = 45, FirstMost = 130, NextLeast = 160, NextMost = 340;
        /// <summary>a place that did not work out is tried again this much later (s)</summary>
        const double AgainS = 3;
        /// <summary>the chance of one alone, and of two; else all three</summary>
        const double Alone = 0.55, Pair = 0.3;
        /// <summary>the share of meetings where they wait at the side ahead and drop in</summary>
        const double Waits = 0.3;
        /// <summary>they come from this far behind (m), or wait this far ahead, looked for this finely</summary>
        const double BehindLeast = 70, BehindMost = 230, AheadLeast = 90, AheadMost = 300, SearchM = 10;
        /// <summary>between one and the next of a group (m)</summary>
        const double Spaced = 11;
        /// <summary>this much of the run has to be left below the player for a meeting to have room (m)</summary>
        const double RunLeft = 350;
        /// <summary>and it has to be open snow for this far, not a way through the trees (m)</summary>
        const double OpenM = 800;
        /// <summary>the player is on a run within this of its line, and rides from this speed (m, m/s)</summary>
        const double OnRun = 35, Rides = 4;
        /// <summary>out of sight, one who has gone on is let go from this far; anyone is from GoneM (m)</summary>
        const double LetGoM = 60, GoneM = 600;
        /// <summary>he calls when he is this many s, or this near (m), behind</summary>
        const double CallS = 2.2, CallM = 15;
        /// <summary>a player still close behind after this long is racing (s)</summary>
        const double KeepsUpS = 5;

        readonly CrowdLines _lines;
        readonly IGround _ground;
        readonly Collider _collider;
        readonly Rng _rng;
        readonly MateRider[] _all;
        readonly List<MateRider> _out = new List<MateRider>();
        readonly List<MateCall> _calls = new List<MateCall>();
        readonly List<CrowdSlot> _slots = new List<CrowdSlot>();
        readonly List<Mate> _pick = new List<Mate>();
        readonly MateHits _hits = new MateHits();
        readonly bool[] _called;
        readonly double[] _mask = new double[4];
        double _nextIn, _lookIn, _lastX = double.NaN, _lastY;
        CrowdLine _playerLine;
        double _playerS;
        bool _enabled, _raced;

        /// <summary>those out now</summary>
        public IReadOnlyList<MateRider> Out => _out;
        /// <summary>what was said this frame</summary>
        public IReadOnlyList<MateCall> Calls => _calls;
        /// <summary>the one the player rides as, who is not out there; null: none of them</summary>
        public Mate? RiddenAs { get; set; }
        /// <summary>a tester is waiting: meetings come one after the other, by these or (null) whoever</summary>
        public bool Soon { get; set; }
        public Mate? Only { get; set; }
        /// <summary>since the session began: meetings, and how those that touched the player went (<see cref="MateTouch"/>)</summary>
        public int Meetings { get; private set; }
        public int Bails { get; private set; }
        public int Shoves { get; private set; }
        public int Falls { get; private set; }

        public bool Enabled
        {
            get => _enabled;
            set
            {
                if (value == _enabled) return;
                _enabled = value;
                Clear();
            }
        }

        /// <param name="ground">the snow as the pack has it</param>
        /// <param name="rides">the snow they ride: the player's, decks and built shapes with it</param>
        public Mates(CrowdLines lines, IGround ground, IGround rides, Collider collider, uint seed)
        {
            _lines = lines;
            _ground = ground;
            _collider = collider;
            _rng = new Rng(seed);
            _all = new MateRider[MateStyle.All.Count];
            _called = new bool[_all.Length];
            for (int i = 0; i < _all.Length; i++)
                _all[i] = new MateRider(MateStyle.All[i], lines, ground, collider, rides, seed + 17u * (uint)i + 1);
            Clear();
        }

        /// <summary>everybody gone at once (a teleport, another start, switched off)</summary>
        public void Clear()
        {
            _out.Clear();
            _calls.Clear();
            _playerLine = null;
            _lastX = double.NaN;
            _nextIn = FirstLeast + (FirstMost - FirstLeast) * _rng.next();
        }

        /// <summary>
        /// One frame. <paramref name="viewX"/>, <paramref name="viewY"/> is the camera's forward on the map;
        /// <paramref name="crowd"/> the other riders, whom they go round
        /// </summary>
        public void Step(double dt, SimRider player, double viewX, double viewY, MateFrame frame, IReadOnlyList<CrowdRider> crowd)
        {
            _calls.Clear();
            if (!_enabled || dt <= 0) return;
            double px = player.X, py = player.Y;
            if (Geom2D.Length(px - _lastX, py - _lastY) > Crowd.TeleportM) Clear();
            _lastX = px;
            _lastY = py;
            bool live = frame == MateFrame.Live && !player.Unstrapped;
            Place(dt, player);
            var seen = new MatePlayer(px, py, player.Z, player.Vx, player.Vy, _playerLine, frame != MateFrame.Barred);
            double vl = Geom2D.Length(viewX, viewY);
            var eye = new CrowdEye(_ground, px, py, player.Z, vl > 0 ? viewX / vl : 0, vl > 0 ? viewY / vl : 0);
            if (live) _hits.Step(dt);
            for (int i = _out.Count - 1; i >= 0; i--)
            {
                var m = _out[i];
                var was = m.Phase;
                CopySnow(player.SnowWorld, m.Body.SnowWorld);
                m.Step(dt, seen, _out, crowd);
                if (live) Meet(m, player, was);
                if (Gone(m, eye)) _out.RemoveAt(i);
            }
            if (live) Next(dt, player, eye);
        }

        void Meet(MateRider m, SimRider player, MatePhase was)
        {
            double behind = -m.Ahead, closing = Geom2D.Length(m.Body.Vx, m.Body.Vy) - player.Speed;
            int who = (int)m.Style.Who;
            if (!_called[who] && m.Side != 0 && behind > 0 && behind < CallM + CallS * Math.Max(0, closing))
            {
                _called[who] = true;
                _calls.Add(new MateCall(m, m.Side < 0 ? MateSay.OnLeft : MateSay.OnRight));
            }
            // passed back: he comes again
            if (m.Phase == MatePhase.Hunt && was != MatePhase.Hunt && was != MatePhase.Wait) _called[who] = false;
            if (!_raced && m.Phase == MatePhase.Race && m.PhaseT > KeepsUpS && m.Ahead < 40)
            {
                _raced = true;
                _calls.Add(new MateCall(m, MateSay.Race));
            }
            var touch = _hits.Touch(m, player);
            if (touch == MateTouch.None) return;
            if (touch == MateTouch.Bail) Bails++;
            else if (touch == MateTouch.Shove) Shoves++;
            else Falls++;
            _calls.Add(new MateCall(m, touch == MateTouch.Bail ? MateSay.Bailed : touch == MateTouch.Shove ? MateSay.Sorry : MateSay.Ouch));
        }

        static void CopySnow(SnowWorld from, SnowWorld to)
        {
            to.hour = from.hour; to.storm = from.storm; to.newSnow = from.newSnow; to.day = from.day;
            to.zLow = from.zLow; to.zHigh = from.zHigh;
        }

        /// <summary>out of sight and done with the player, or so far off that he is nobody</summary>
        bool Gone(MateRider m, in CrowdEye eye)
        {
            double d = eye.Distance(m.Body.X, m.Body.Y);
            if (double.IsNaN(m.Body.Z) || d > GoneM) return true;
            bool done = m.Phase == MatePhase.Leave || m.Track.Over || m.Stuck > 6 || (m.Phase != MatePhase.Wait && m.Ahead < -260);
            return done && d > LetGoM && !eye.Sees(m.Body.X, m.Body.Y);
        }

        /// <summary>the run the player is on, looked up a few times a second</summary>
        void Place(double dt, SimRider player)
        {
            _lookIn -= dt;
            if (_lookIn > 0) return;
            _lookIn = 0.4;
            _lines.Near(player.X, player.Y, OnRun + CrowdLines.SlotM, _slots);
            CrowdLine best = null;
            double least = OnRun, bestS = 0;
            foreach (var slot in _slots)
            {
                if (slot.Line == best) continue;
                double s = slot.Line.Nearest(player.X, player.Y, out double off);
                slot.Line.At(s, out _, out _, out double tx, out double ty);
                if (player.Vx * tx + player.Vy * ty < 0.3 * player.Speed) continue; // across it, or up it
                if (slot.Line == _playerLine) off -= 8; // two runs side by side: the one he was on
                if (off < least) { least = off; best = slot.Line; bestS = s; }
            }
            _playerLine = best;
            _playerS = bestS;
        }

        /// <summary>the wait for the next meeting runs while he rides a run, and then the place has to be right too</summary>
        void Next(double dt, SimRider player, in CrowdEye eye)
        {
            if (_out.Count > 0 || _playerLine == null || player.Speed < Rides || player.Crashed > 0) return;
            _nextIn = Math.Min(_nextIn, Soon ? 6 : double.PositiveInfinity) - dt;
            if (_nextIn > 0) return;
            _nextIn = AgainS;
            if (_playerLine.Length - _playerS < RunLeft || !Start(eye, player.Speed)) return;
            Meetings++;
            _raced = false;
            _nextIn = NextLeast + (NextMost - NextLeast) * _rng.next();
        }

        bool Start(in CrowdEye eye, double speed)
        {
            Pick();
            if (_pick.Count == 0) return false;
            bool waits = _rng.next() < Waits;
            double s = waits ? Hidden(eye, 1, AheadLeast, AheadMost) : Hidden(eye, -1, BehindLeast, BehindMost);
            if (double.IsNaN(s) || !OpenRun(Math.Min(s, _playerS), Math.Min(_playerLine.Length, _playerS + OpenM))) return false;
            for (int i = 0; i < _pick.Count; i++)
            {
                var m = _all[(int)_pick[i]];
                double at = waits ? s + i * 4 : s - i * Spaced;
                if (at < 5) break;
                if (waits) { if (!Side(at, eye, out double off)) break; m.Start(_playerLine, at, off, 0, true); }
                else m.Start(_playerLine, at, (i % 2 == 0 ? 1 : -1) * 1.5 * i, speed + 4, false);
                _called[(int)_pick[i]] = false;
                _out.Add(m);
            }
            return _out.Count > 0;
        }

        /// <summary>the run is open snow from `s` to `to`, and not a way through the trees</summary>
        bool OpenRun(double s, double to)
        {
            for (; s < to; s += 20)
            {
                _playerLine.At(s, out double x, out double y, out double tx, out double ty);
                int open = 0;
                for (int o = -1; o <= 1; o++) if (MateTrack.Snow(_ground, x + ty * 4 * o, y - tx * 4 * o, _mask)) open++;
                if (open < 2) return false;
            }
            return true;
        }

        /// <summary>who comes, in what order</summary>
        void Pick()
        {
            _pick.Clear();
            foreach (var m in _all)
                if (m.Style.Who != RiddenAs && (Only == null || m.Style.Who == Only)) _pick.Add(m.Style.Who);
            for (int i = _pick.Count - 1; i > 0; i--)
            {
                int j = (int)(_rng.next() * (i + 1));
                (_pick[i], _pick[j]) = (_pick[j], _pick[i]);
            }
            double r = _rng.next();
            int many = r < Alone ? 1 : r < Alone + Pair ? 2 : 3;
            if (_pick.Count > many) _pick.RemoveRange(many, _pick.Count - many);
        }

        /// <summary>the nearest place up or down the run that the player does not see and whose snow is loaded; NaN: none</summary>
        double Hidden(in CrowdEye eye, int way, double least, double most)
        {
            for (double d = least; d <= most; d += SearchM)
            {
                double s = _playerS + way * d;
                if (s < 5 || s > _playerLine.Length - 120) return double.NaN;
                _playerLine.At(s, out double x, out double y, out double tx, out double ty);
                double down = _ground.groundHeight(x - tx * 10, y - ty * 10) - _ground.groundHeight(x + tx * 10, y + ty * 10);
                if (double.IsNaN(down) || (way > 0 && down < 3)) continue; // one who waits needs a slope to drop in on
                double tail = way < 0 ? 2 * Spaced : 0; // the last of the group
                if (!eye.Sees(x, y) && !eye.Sees(x - tx * tail, y - ty * tail)) return s;
            }
            return double.NaN;
        }

        /// <summary>a place to stand out of the way at `s`: near one edge of the open snow, and out of sight</summary>
        bool Side(double s, in CrowdEye eye, out double off)
        {
            _playerLine.Bend(s, out double x, out double y, out double tx, out double ty);
            int side = _rng.next() < 0.5 ? 1 : -1;
            for (int turn = 0; turn < 2; turn++, side = -side)
                for (off = side * 9; Math.Abs(off) >= 5; off -= side)
                {
                    double ox = x + ty * off, oy = y - tx * off;
                    if (MateTrack.Open(_ground, _collider, ox, oy, _mask) && !eye.Sees(ox, oy)) return true;
                }
            off = 0;
            return false;
        }
    }
}

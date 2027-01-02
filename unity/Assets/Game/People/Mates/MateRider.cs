using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// What one of the three is up to: stopped at the side, coming for the player, going by him, showing off in front of him,
    /// racing him down, or riding on out of sight
    /// </summary>
    public enum MatePhase { Wait, Hunt, Pass, Show, Race, Leave }

    /// <summary>
    /// One of the three out on the mountain. He is the game's own rider (<see cref="SimRider"/>) and this is his head: it picks a
    /// lane and a speed and works the controls, so he can do only what the board and the snow let the player do. What he does
    /// about the player is in MateRider.Meet.cs.
    /// </summary>
    public sealed partial class MateRider
    {
        /// <summary>he steers at a point this much travel ahead (s), within these distances (m)</summary>
        const double LookS = 0.75, LookLeast = 7, LookMost = 20;
        /// <summary>the sideways pull (m/s^2) a full push of the stick is taken to give, and how soon his hands follow (s)</summary>
        const double SteerPull = 9, HandsS = 0.1;
        /// <summary>he brakes from this far over the speed he wants, all the way at this much more (m/s)</summary>
        const double BrakeFrom = 1.5, BrakeFull = 7;
        /// <summary>having to get out of the way he turns before he brakes, up to this far over (m/s)</summary>
        const double Swerves = 7;
        /// <summary>a lane change moves over at this speed at most (m/s), and takes about this long to get going (s)</summary>
        const double LaneRate = 6, LaneS = 0.45;
        /// <summary>he keeps this far (m) from the edge of the room he has</summary>
        internal const double EdgeM = 0.8;
        /// <summary>on snow flatter than this (deg) he pushes with the back foot, from under the one speed up to the other (m/s)</summary>
        const double Flat = 4, PushFrom = 2.5, PushTo = 4.2;
        /// <summary>this much short of the speed he wants (m/s) he makes his turns smaller, down to this share of them</summary>
        const double Short = 7, Least = 0.3;
        const double SquatS = 0.35;

        readonly Input _input = new Input();
        readonly Rng _rng;
        double _lane, _laneV, _swing, _swingAmp, _steer, _popIn, _popT = -1, _slow;

        public MateStyle Style { get; }
        public SimRider Body { get; }
        public MateTrack Track { get; }
        public MatePhase Phase { get; private set; }
        /// <summary>s in this phase, and since he set off</summary>
        public double PhaseT { get; private set; }
        public double Out { get; private set; }
        /// <summary>the controls as he holds them, for the drawing</summary>
        public Input Held => _input;
        /// <summary>he is throwing a fan of snow with his board across</summary>
        public bool Slashing => _slashT > 0 && Body.OnGround && Body.Crashed <= 0;
        /// <summary>the lane he wants and the speed he wants now (m right of the line, m/s)</summary>
        public double Lane { get; private set; }
        public double Want { get; private set; }
        /// <summary>he has stood still on his board this long with nothing to wait for (s)</summary>
        public double Stuck { get; private set; }

        public MateRider(MateStyle style, CrowdLines lines, IGround ground, Collider collider, IGround rides, uint seed)
        {
            Style = style;
            _rng = new Rng(seed);
            Track = new MateTrack(lines, ground, collider);
            Body = new SimRider(rides, collider)
            {
                FallLine = 0, // as the menu's bot: a flat board's chance of catching an edge is for hands that feel it
                Goofy = style.Who == Mate.Playful,
            };
        }

        /// <summary>out on the mountain at `s` along `line`, `off` m right of it, going `speed`, or stopped there to wait</summary>
        public void Start(CrowdLine line, double s, double off, double speed, bool waits)
        {
            Track.Start(line, s);
            Track.At(s, out double x, out double y, out double tx, out double ty);
            x += ty * off;
            y -= tx * off;
            Body.Reset(x, y, Math.Atan2(tx, ty) + (waits ? Math.PI / 2 * (off > 0 ? -1 : 1) : 0), _rng.next() * 1e6);
            Body.Z = Body.Pack.groundHeight(x, y);
            Body.Vx = waits ? 0 : tx * speed;
            Body.Vy = waits ? 0 : ty * speed;
            Body.Speed = waits ? 0 : speed;
            _lane = Lane = off;
            _laneV = _steer = _slow = Stuck = Out = _slashT = 0;
            _popT = -1;
            _popIn = Style.PopEvery * (0.3 + 0.7 * _rng.next());
            _swing = 2 * Math.PI * _rng.next();
            _swingAmp = 0;
            Track.Follow(x, y, x, y, null);
            Go(waits ? MatePhase.Wait : MatePhase.Hunt);
            Meet();
        }

        void Go(MatePhase phase)
        {
            Phase = phase;
            PhaseT = 0;
        }

        /// <summary>one frame: what he makes of the player and the others, then his hands, then the board under him</summary>
        public void Step(double dt, in MatePlayer player, IReadOnlyList<MateRider> mates, IReadOnlyList<CrowdRider> crowd)
        {
            PhaseT += dt;
            Out += dt;
            Track.Follow(Body.X, Body.Y, player.X, player.Y, player.Line);
            if (Phase == MatePhase.Wait)
            {
                Watch(dt, player);
                if (Phase == MatePhase.Wait) return; // he stands: no step, so he does not slide off
            }
            Decide(dt, player);
            Dodge(mates, crowd);
            Dodge(player); // last, so nothing else he wants comes before it
            Hands(dt);
            Body.Update(dt, _input);
            Stuck = Body.Speed < 1 && Body.Crashed <= 0 ? Stuck + dt : 0;
        }

        /// <summary>his speed down the line and across it (m/s)</summary>
        double Along => Body.Vx * Track.Tx + Body.Vy * Track.Ty;
        double Across => Body.Vx * Track.Ty - Body.Vy * Track.Tx;

        void Hands(double dt)
        {
            double v = Geom2D.Length(Body.Vx, Body.Vy), look = Math.Max(LookLeast, Math.Min(LookMost, LookS * v));
            bool room = Track.Room(Track.S, Track.S + look + v, EdgeM, out double lo, out double hi);
            if (!room) lo = hi = (lo + hi) / 2;
            KeepOff(ref lo, ref hi);
            double lane = Math.Max(lo, Math.Min(hi, Lane));
            double go = Math.Max(-LaneRate, Math.Min(LaneRate, (lane - _lane) / LaneS));
            _laneV += (go - _laneV) * Math.Min(1, dt / 0.15);
            _lane += _laneV * dt;
            double off = Math.Max(lo, Math.Min(hi, _lane + Turns(dt, v, look, lane, lo, hi)));
            Steer(dt, v, look, off);
            Pace(v, Track.Off < lo - 0.3 || Track.Off > hi + 0.3);
            Pop(dt, v);
        }

        /// <summary>his own linked turns, as wide as the room lets him, and none while he goes by somebody</summary>
        double Turns(double dt, double v, double look, double lane, double lo, double hi)
        {
            _swing += 2 * Math.PI / Style.TurnS * dt;
            double spare = Math.Max(Least, Math.Min(1, 1.2 - (Math.Min(Want, Track.Fastest()) - v) / Short));
            double amp = _busy || v < 6 ? 0 : Math.Min(Style.Swing * spare, Math.Max(0, Math.Min(hi - lane, lane - lo)));
            _swingAmp += (amp - _swingAmp) * Math.Min(1, dt / 0.6);
            return _swingAmp * Math.Sin(_swing + 2 * Math.PI / Style.TurnS * look / Math.Max(v, 1));
        }

        /// <summary>pure pursuit: the pull that would take him through a point ahead, as a push of the stick</summary>
        void Steer(double dt, double v, double look, double off)
        {
            Track.At(Track.S + look, out double x, out double y, out double tx, out double ty);
            x += ty * off - Body.X;
            y += -tx * off - Body.Y;
            double way = v > 1.5 ? Math.Atan2(Body.Vx, Body.Vy) : Body.Heading;
            double turn = RiderMath.Wrap(Math.Atan2(x, y) - way);
            double pull = 2 * v * v * Math.Sin(Math.Max(-1.5, Math.Min(1.5, turn))) / Math.Max(1, Geom2D.Length(x, y));
            double want = v > 3 ? pull / SteerPull : 1.5 * turn;
            want = Body.OnGround ? Math.Max(-1, Math.Min(1, want)) : 0;
            _steer += (want - _steer) * Math.Min(1, dt / HandsS);
            _input.Steer = _steer;
        }

        /// <summary>tuck, brake or push for the speed he wants. `off`: he has to get over, and a board held across does not turn</summary>
        void Pace(double v, bool off)
        {
            double want = Math.Min(Want, Track.Fastest());
            if (Track.Over) want = 0;
            double over = v - want;
            _slow = over > BrakeFrom ? Math.Min(1, 0.35 + (over - BrakeFrom) / BrakeFull) : 0;
            if (off && over < Swerves) _slow = 0;
            if (_slashT > 0) _slow = Math.Max(_slow, 0.85);
            _input.Brake = _slow > 0 && Body.OnGround;
            _input.BrakeDepth = _slow;
            _input.Tuck = !_input.Brake && over < -Style.TuckUnder && Math.Abs(_steer) < 0.5;
            _input.TuckDepth = 1;
            bool pushing = Body.Skating || Body.OneFooted;
            _input.Skate = want > PushTo && v < (pushing ? PushTo : PushFrom) && Body.SlopeDeg < Flat && Body.OnGround;
        }

        /// <summary>a pop off a roll, or off nothing now and then, never with anybody close</summary>
        void Pop(double dt, double v)
        {
            _input.JumpReleased = false;
            _popIn -= dt;
            if (_popT < 0 && _popIn <= 0 && !_busy && Body.OnGround && v > 8 && v < 22 && Math.Abs(_steer) < 0.3
                && _slashT <= 0 && (Track.RollsIn(v * SquatS) || _popIn < -0.5 * Style.PopEvery))
                _popT = 0;
            if (_popT >= 0)
            {
                _popT += dt;
                if (_popT >= SquatS || _busy || !Body.OnGround)
                {
                    _input.JumpReleased = !_busy && Body.OnGround;
                    _popT = -1;
                    _popIn = Style.PopEvery * (0.6 + 0.8 * _rng.next());
                }
            }
            _input.JumpHeld = _popT >= 0;
            _input.Grab = !Body.OnGround && Body.AirTime > 0.15 && Style.Who == Mate.Playful;
            _input.Squat = !Body.OnGround && Body.AirTime > 0.45; // knees up to take a long drop
            if (_input.Squat) _input.Grab = false;
        }
    }
}

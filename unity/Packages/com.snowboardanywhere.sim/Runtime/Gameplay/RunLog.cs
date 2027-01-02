using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// The inputs of a session beside its <see cref="Replay"/>: what the rider was told on every 1/120 s step he rode, enough
    /// to ride it again (<see cref="Resim"/>). <see cref="RideSteps"/> feeds it. A new <see cref="RunPart"/> starts each
    /// minute, and wherever something other than his own step moved or changed him.
    /// </summary>
    public sealed class RunLog
    {
        /// <summary>steps in a part at the most, a minute: how far back a cut of the log has to start</summary>
        public const int PartSteps = 7200;
        /// <summary>how much is kept, s: as long as the replay's samples</summary>
        public const double Kept = 1200;

        readonly Rider _rider;
        readonly DemGround _ground;
        readonly double[] _day = new double[DayAt.Numbers];
        readonly List<RunPart> _parts = new List<RunPart>();
        readonly Input _ridden = new Input();
        RunPart _part;
        bool _stepping;
        Print _left;

        /// <summary>the recording's clock (s): one step on for each step he rides, as <see cref="Replay.t"/></summary>
        public double T { get; private set; }
        public IReadOnlyList<RunPart> Parts => _parts;

        /// <summary>`ground`: the pack's under what he rides, whose bumps and snowpack move with the day; null: his own</summary>
        public RunLog(Rider rider, DemGround ground = null)
        {
            _rider = rider;
            _ground = ground ?? rider.Pack as DemGround;
            rider.TrickLanded += name => Note(false, name);
            rider.Fell += why => Note(true, why.ToString());
        }

        void Note(bool fall, string what)
        {
            // not a fall something else gave him between steps (a catch): that is in the state the next part starts from
            if (_stepping) _part.News.Add(new NewsAt(_part.Inputs.Count - 1, fall, what));
        }

        /// <summary>something changed him that the log can't see: the next step starts a new part</summary>
        public void Break() => _part = null;

        /// <summary>he is about to step with `input`: kept, and what he steps with</summary>
        internal Input Step(Input input)
        {
            var now = new Print(_rider);
            bool same = _part != null && now.Same(_left) && PathInStep(), full = same && _part.Inputs.Count >= PartSteps;
            if (!same || full) Begin(full);
            else if (!now.SameMotion(_left)) _part.Nudges.Add(new NudgeAt(_part.Inputs.Count, _rider));
            KeepDay();
            var kept = new StepInput(input, _rider.Boost);
            _part.Inputs.Add(kept);
            kept.To(_ridden);
            _stepping = true;
            return _ridden;
        }

        /// <summary>the ghost's path is as old as his own steps make it: behind the map it ages while he stands</summary>
        bool PathInStep() =>
            !(_part.Path is PathAt from && _rider.SnowPatch is GhostPatch path) || path.Steps == from.Step + _part.Inputs.Count;

        void KeepDay()
        {
            DayAt.Read(_rider.SnowWorld, _ground, _day);
            var days = _part.Day;
            if (days.Count > 0)
            {
                var last = days[days.Count - 1];
                if (last.Same(_day)) return;
                if (_ground?.wells != null && !last.SameSnowpack(_day)) _part.Unheld = true;
            }
            days.Add(new DayAt(_part.Inputs.Count, (double[])_day.Clone()));
        }

        /// <summary>he has stepped</summary>
        internal void Stepped()
        {
            _stepping = false;
            T += Tuning.Step;
            _left = new Print(_rider);
        }

        void Begin(bool continues)
        {
            var path = _rider.SnowPatch as GhostPatch;
            _part = new RunPart
            {
                Start = T, Continues = continues, Unheld = _rider.SnowPatch != null && path == null,
                Path = path == null ? (PathAt?)null : new PathAt(path), State = RiderState.Of(_rider),
            };
            _parts.Add(_part);
            int old = 0;
            while (old + 1 < _parts.Count && _parts[old + 1].Start < T - Kept) old++;
            if (old > 0) _parts.RemoveRange(0, old);
        }

        /// <summary>the part that holds the moment `at`, or -1 with none</summary>
        int Holding(double at)
        {
            int i = _parts.Count - 1;
            while (i > 0 && _parts[i].Start > at + Tuning.Step / 2) i--;
            return i;
        }

        static int StepsTo(RunPart p, double at) => (int)Math.Round((at - p.Start) / Tuning.Step);

        /// <summary>the ride went back to the moment `at` (a rewind): what came after goes</summary>
        public void Truncate(double at)
        {
            int i = Holding(at);
            if (i >= 0)
            {
                var kept = _parts[i].Upto(StepsTo(_parts[i], at));
                _parts.RemoveRange(i, _parts.Count - i);
                if (kept.Inputs.Count > 0) _parts.Add(kept);
            }
            T = at;
            Break();
        }

        /// <summary>
        /// the run between two moments, from the start of the part that holds the first: up to a minute early, since that is
        /// where the rider's whole state is
        /// </summary>
        public RunRecording Cut(double from, double to)
        {
            var cut = new List<RunPart>();
            if (from >= T) return new RunRecording(cut, from);
            int first = Holding(from);
            for (int i = Math.Max(0, first); i < _parts.Count && (i == first || _parts[i].Start < to); i++)
            {
                var p = _parts[i].Upto(StepsTo(_parts[i], to));
                if (p.Inputs.Count > 0) cut.Add(p);
            }
            return new RunRecording(cut, from);
        }

        /// <summary>
        /// What others may write on him between two of his steps. <see cref="Rider.Steps"/> tells a reset; the feel numbers are
        /// told apart by reference, since a setting always makes new ones.
        /// </summary>
        readonly struct Print
        {
            // tuples: in them a NaN equals itself
            readonly (double, double, double, double, double, double) _place;
            readonly (double, double, double, double, double) _motion;
            readonly int _steps;
            readonly (bool, bool, bool, bool, StrapState) _stance;
            readonly (Discipline, JumpMode, PressMode, SnowTriggers, SpinBite) _modes;
            readonly (object, object, object, object, object, object) _air;
            readonly (object, object, object, object, object, object, object) _world;

            public Print(Rider r)
            {
                _place = (r.Z, r.Heading, r.BoardYaw, r.Crashed, r.FallLine, r.LandingShock);
                _motion = (r.X, r.Y, r.Vx, r.Vy, r.Vz);
                _steps = r.Steps;
                _stance = (r.OnGround, r.IsOnFoot, r.Switch, r.Goofy, r.StrapState);
                _modes = (r.Discipline, r.JumpMode, r.PressMode, r.SnowTriggers, r.SpinBite);
                _air = (r.HoldKnobs, r.AirKnobs, r.LandKnobs, r.GrindKnobs, r.SpinTune, r.SkateTune);
                _world = (r.PumpTune, r.LineAssist, r.Lines, r.Jibs, r.Pipes, r.SnowPatch, r.Board);
            }

            /// <summary>nothing differs but what a <see cref="NudgeAt"/> holds</summary>
            public bool Same(in Print o) =>
                _place.Equals(o._place) && _steps == o._steps && _stance.Equals(o._stance) && _modes.Equals(o._modes)
                && _air.Equals(o._air) && _world.Equals(o._world);

            public bool SameMotion(in Print o) => _motion.Equals(o._motion);
        }
    }
}

using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The park's riders: they wait at the top of a line, drop in one at a time, and ride its jumps by the jumps' own numbers. Each
    /// is on his route exactly, not steering after it, so he fits between a kicker's walls. Before each jump he knows whether he
    /// will land it; when he won't, or somebody is on the landing, he goes round. Once over a run-in nothing changes his mind.
    /// <see cref="Crowd"/> steps them with everybody else. Engine-free.
    /// </summary>
    public sealed partial class ParkRiders
    {
        /// <summary>how many ride the parks round you, by Rider density (taste)</summary>
        public const int Few = 3, Normal = 6, Busy = 12;
        /// <summary>a route this near you has riders (m), and no more than this many wait at its top</summary>
        const double Reach = 350;
        const int Slots = 5;
        /// <summary>one in this many goes round a jump of the line because he feels like it</summary>
        const double RoundShare = 0.125;
        /// <summary>
        /// between jumps they cruise at this (m/s), stop at no more than this (m/s²), push along on the flat up to SkateTo, or
        /// <see cref="ParkSpeeds.SkateMost"/> with a jump to reach, and never ride slower than Least
        /// </summary>
        const double Cruise = 9, Stop = 1.5, SkateTo = 5, Least = 3;
        /// <summary>somebody this close to the line is on it, and this close to where a rider will be is hit (m)</summary>
        const double OnLine = 2.5, Hit = 3;
        /// <summary>the slot is left, and the turns taken up, over this (m)</summary>
        const double LeaveSlot = 14;
        const double TurnRate = 220 * Math.PI / 180;
        /// <summary>a frame longer than this is ridden in parts (s)</summary>
        const double Longest = 1.0 / 60;

        readonly ParkGround _ground;
        readonly Rng _rng;
        /// <summary>the last trick anybody did: the next rider rarely does the same</summary>
        ParkTrick _last;
        readonly double[] _normal = new double[3];

        public ParkRoutes Routes { get; }

        /// <summary>every jump as a rider lands it or turns off for the way round</summary>
        public event Action<ParkPass> Passed;

        public ParkRiders(ParkGround ground, uint seed)
        {
            _ground = ground;
            _rng = new Rng(seed);
            Routes = new ParkRoutes(ground);
        }

        /// <summary>how many more there should be with you at (px, py); 0 with no park near</summary>
        public int Wanted(List<CrowdRider> riders, CrowdDensity density, double px, double py)
        {
            bool near = false;
            foreach (var route in Routes.All) near |= Within(route, px, py);
            if (!near) return 0;
            int all = 0;
            foreach (var g in riders) if (g.Park != null || g.Bound != null) all++;
            return Math.Max(0, (density == CrowdDensity.Few ? Few : density == CrowdDensity.Busy ? Busy : Normal) - all);
        }

        static bool Within(ParkRoute route, double px, double py)
        {
            route.Near(px, py, Reach, out double off);
            return off < Reach;
        }

        /// <summary>the route near (px, py) with fewest riders that has room for one more at its top; null: none</summary>
        public ParkRoute Next(List<CrowdRider> riders, double px, double py)
        {
            ParkRoute best = null;
            int fewest = int.MaxValue;
            foreach (var route in Routes.All)
            {
                if (!Within(route, px, py)) continue;
                int on = 0;
                foreach (var g in riders) if (g.Park?.Route == route || g.Bound == route) on++;
                if (on < fewest && Waiting(route, riders) < Slots) { fewest = on; best = route; }
            }
            return best;
        }

        static int Waiting(ParkRoute route, List<CrowdRider> riders)
        {
            int waiting = 0;
            foreach (var g in riders) if (g.Bound == route || (g.Park?.Route == route && g.Park.Phase <= ParkPhase.Wait)) waiting++;
            return waiting;
        }

        /// <summary>
        /// A new rider for `route`: in a free place at its top, or riding in down its line, where `eye` can't see him appear; null when
        /// it sees both. `any`: the player has just come here, so he can be anywhere but on top of him
        /// </summary>
        public CrowdRider Spawn(ParkRoute route, List<CrowdRider> riders, in CrowdEye eye, bool any)
        {
            const double near = 15, room = 10, apart = 8;
            var ride = Slot(route, riders);
            if (ride == null) return null;
            route.At(ride.SlotAt, null, ride.SlotAside, out double x, out double y, out _, out _);
            if (any ? eye.Distance(x, y) > near : !eye.Sees(x, y)) return Seat(ride, ParkPhase.Wait, riders);
            route.At(route.Top, null, 0, out x, out y, out _, out _);
            if (route.Start - route.Top < room || (any ? eye.Distance(x, y) <= near : eye.Sees(x, y))) return null;
            foreach (var g in riders) if (Geom2D.Length(g.X - x, g.Y - y) < apart) return null; // one behind the other
            return Seat(ride, ParkPhase.Arrive, riders);
        }

        /// <summary>
        /// A rider of the runs, passing the top of `route`: he leaves his run and comes in to wait there. False: no room, or no clear way
        /// </summary>
        public bool TakeIn(CrowdRider g, ParkRoute route, List<CrowdRider> riders)
        {
            const double room = 8, drop = 0.5, every = 2;
            var ride = Slot(route, riders);
            if (ride == null) return false;
            double end = Math.Max(route.Top, ride.SlotAt - room);
            route.At(end, null, 0, out double x, out double y, out double hx, out double hy);
            if (_ground.Ground.groundHeight(g.X, g.Y) < _ground.Ground.groundHeight(x, y) + drop) return false;
            var knots = new List<double[]> { new[] { g.X, g.Y, g.Hx, g.Hy }, new[] { x, y, hx, hy } };
            var points = new List<double[]> { new[] { g.X, g.Y } };
            ParkDraft.Curve(knots, (px, py) => points.Add(new[] { px, py }));
            var way = new CrowdLine(-1, Grade.Blue, points.ToArray());
            // time to slow down on, by a check at the most
            if (g.Speed * g.Speed > 2 * ParkSpeeds.Check * (way.Length + ride.SlotAt - end)) return false;
            for (double s = 0; s <= way.Length; s += every)
            {
                way.At(s, out x, out y, out _, out _);
                if (!_ground.Open(x, y) || !_ground.Known(x, y) || _ground.InTheWay(x, y)) return false;
            }
            Fit(g, ride);
            ride.In = way;
            ride.Phase = ParkPhase.Arrive;
            g.Park = ride;
            g.Bound = null;
            g.Line = route.Guide;
            g.S = end;
            g.State = CrowdState.Ride;
            g.Aside = g.AsideTarget = 0;
            return true;
        }

        /// <summary>a free place at the top of `route` for somebody to wait at; null: none</summary>
        ParkRide Slot(ParkRoute route, List<CrowdRider> riders)
        {
            for (int slot = 0; slot < Slots; slot++)
            {
                bool taken = false;
                foreach (var g in riders)
                    taken |= g.Park?.Route == route && g.Park.Phase <= ParkPhase.Wait && g.Park.Slot == slot;
                if (taken) continue;
                double at = Math.Max(route.Top, route.Start - 1.5 * (slot / 2));
                double aside = (slot % 2 == 0 ? 1 : -1) * (2.6 + 1.8 * (slot / 2));
                route.At(at, null, aside, out double x, out double y, out _, out _);
                if (_ground.Open(x, y)) return new ParkRide { Route = route, Slot = slot, SlotAt = at, SlotAside = aside, TurnsFrom = at };
            }
            return null;
        }

        /// <summary>
        /// the park outfit for somebody new: `drawn`, or the next that nobody in a park or on his way to one wears. One who turns in
        /// from a run keeps his own
        /// </summary>
        public static int Unworn(int drawn, List<CrowdRider> riders) =>
            Wardrobe.Unworn(drawn, Wardrobe.Park, o => riders.Exists(g => g.Outfit == o && (g.Park != null || g.Bound != null)));

        /// <summary>somebody new to ride it, on its first spot; his turns are for the runs he goes on to</summary>
        CrowdRider Seat(ParkRide ride, ParkPhase phase, List<CrowdRider> riders)
        {
            const double boards = 0.7; // most of a park rides a board
            bool waits = phase == ParkPhase.Wait;
            double skill = Asks(ride.Route);
            skill += (1 - skill) * _rng.next();
            double lean = Crowd.LeanMin + (Crowd.MaxLean - Crowd.LeanMin) * skill;
            var g = new CrowdRider
            {
                Park = ride, Line = ride.Route.Guide, State = waits ? CrowdState.Wait : CrowdState.Ride,
                S = waits ? ride.SlotAt : ride.Route.Top, Speed = waits ? 0 : 4, Skis = _rng.next() >= boards, Skill = skill,
                Outfit = Unworn((int)(_rng.next() * Wardrobe.Park), riders), Cruise = Cruise * (0.85 + 0.3 * _rng.next()), LeanMax = lean,
                Grip = Crowd.G * Math.Tan(lean), Amp = 3 + 3 * _rng.next(), Phase = 2 * Math.PI * _rng.next(),
            };
            g.Wave = Crowd.Wave(g.Amp, g.Cruise, g.Grip * Crowd.TurnUse);
            ride.Phase = phase;
            Fit(g, ride);
            ride.Body = ParkBody.OnSnow(double.PositiveInfinity, ride.Since);
            OnSnow(g, 0, true);
            return g;
        }

        /// <summary>how `g` rides it: no two alike</summary>
        void Fit(CrowdRider g, ParkRide ride)
        {
            const double sits = 0.4, speed = 12, chance = 0.3;
            double least = Asks(ride.Route), better = least < 1 ? Math.Max(0, (g.Skill - least) / (1 - least)) : 1;
            // most come down high on the landing, as people do; only the best go deep
            ride.Place = Math.Max(0, Math.Min(1, 0.06 + 0.84 * better * better + chance * (_rng.next() - 0.5)));
            ride.Skips = _rng.next() < RoundShare ? (int)(_rng.next() * ride.Route.Stops.Count) : -1;
            ride.WaitLeft = 1.5 + 6 * _rng.next();
            ride.Rests = !g.Skis && _rng.next() < sits;
            ride.Flair = ParkFlair.Draw(_rng);
            ride.Wide = 0.4 + 0.6 * _rng.next();
            ride.Phase0 = 2 * Math.PI * _rng.next();
            ride.Wave = Crowd.Wave(ParkDraft.MostSway * ride.Wide, speed, g.Grip * Crowd.TurnUse);
        }

        /// <summary>the skill a line asks for: the bigger its biggest jump, the better the riders on it</summary>
        public static double Asks(ParkRoute route)
        {
            var biggest = JumpSize.Small;
            foreach (var stop in route.Stops) foreach (var j in stop.Jumps) if (j.Size > biggest) biggest = j.Size;
            return biggest == JumpSize.Large ? 0.7 : biggest == JumpSize.Medium ? 0.5 : 0.3;
        }

        /// <summary>
        /// One rider's frame. `player`: you, or null when you are nowhere near. False: he is past the last jump, and can go on to a
        /// run from here
        /// </summary>
        public bool Move(CrowdRider g, double dt, SimRider player, List<CrowdRider> riders)
        {
            var ride = g.Park;
            ride.Since += dt;
            if (ride.Phase == ParkPhase.Wait) { Wait(g, dt, player, riders); return true; }
            if (ride.Phase == ParkPhase.Arrive) { Arrive(g, dt); return true; }
            // what is left of the frame goes on over a lip or a landing, so the frame rate changes neither
            for (int part = 0; dt > 1e-9 && part < 64; part++)
            {
                dt = ride.Phase == ParkPhase.Air ? Fly(g, dt) : ride.Committed ? RunIn(g, dt) : Ride(g, dt, player, riders);
                if (Through(ride, g.S)) return false;
            }
            return true;
        }

        static bool Through(ParkRide ride, double s)
        {
            return ride.Phase == ParkPhase.Snow && ride.Next >= ride.Route.Stops.Count && ride.Over == null
                && s >= Math.Min(ride.Route.End - 0.01, Math.Max(ride.LooksAt, ride.Route.Stops[ride.Route.Stops.Count - 1].End));
        }

        void Arrive(CrowdRider g, double dt)
        {
            var ride = g.Park;
            bool off = ride.In != null;
            double left = ride.SlotAt - g.S + (off ? ride.In.Length - ride.InS : 0);
            if (!off && left < 0.05)
            {
                ride.Phase = ParkPhase.Wait;
                g.S = ride.SlotAt;
                g.State = CrowdState.Wait;
                g.Speed = g.Lean = 0;
                OnSnow(g, dt, false);
                return;
            }
            double want = Math.Max(0.4, Math.Sqrt(2 * Stop * left));
            g.Speed = Math.Max(g.Speed - ParkSpeeds.Check * dt, Math.Min(g.Speed + ParkSpeeds.Skate * dt, want));
            double on = g.Speed * dt;
            if (!off) g.S = Math.Min(ride.SlotAt, g.S + on);
            else if ((ride.InS += on) >= ride.In.Length)
            {
                g.S = Math.Min(ride.SlotAt, g.S + ride.InS - ride.In.Length);
                ride.In = null;
            }
            OnSnow(g, dt, false);
        }

        void Wait(CrowdRider g, double dt, SimRider player, List<CrowdRider> riders)
        {
            const double again = 0.2; // what is on the line changes no faster, and looking costs
            var ride = g.Park;
            ride.WaitLeft -= dt;
            OnSnow(g, dt, false);
            if (ride.WaitLeft > 0 || !IsNext(g, riders)) return;
            if (!Clear(g, player, riders)) { ride.WaitLeft = again; return; }
            ride.Phase = ParkPhase.Snow;
            g.State = CrowdState.Ride;
            g.Speed = 0.5;
        }

        /// <summary>the longest at the top goes first</summary>
        static bool IsNext(CrowdRider g, List<CrowdRider> riders)
        {
            foreach (var o in riders)
                if (o != g && o.Park?.Route == g.Park.Route && o.Park.Phase == ParkPhase.Wait && o.Park.WaitLeft < g.Park.WaitLeft)
                    return false;
            return true;
        }

        /// <summary>
        /// Whether the line is free from above its top to past the first landing, and stays so until he is down: nobody on it, round its
        /// first jump or about to ride onto it. You standing beside it to watch hold nobody up.
        /// </summary>
        bool Clear(CrowdRider g, SimRider player, List<CrowdRider> riders)
        {
            const double reach = 350, past = 8;
            var route = g.Park.Route;
            if (player != null && Comes(route, player.X, player.Y, player.Vx, player.Vy)) return false;
            foreach (var o in riders)
            {
                if (o == g || (o.Park != null && o.Park.Phase <= ParkPhase.Wait)) continue;
                if (o.Park?.Route == route) { if (o.S < route.Stops[0].End + past) return false; }
                else if (Geom2D.Length(o.X - g.X, o.Y - g.Y) < reach && Comes(route, o.X, o.Y, o.Vx, o.Vy)) return false;
            }
            return true;
        }

        /// <summary>
        /// whether somebody at (x, y) going (vx, vy) is on the line down to the first landing, crosses it soon, or comes down it and would
        /// be with a rider who sets off now before he is past that landing
        /// </summary>
        static bool Comes(ParkRoute route, double x, double y, double vx, double vy)
        {
            const double above = 25, past = 8, wide = 12, faster = 2, gap = 2;
            const int soon = 3, far = 10;
            double to = route.Stops[0].End + past;
            bool timed = false;
            int look = vx * vx + vy * vy < 1 ? 0 : far;
            for (int t = 0; t <= (timed ? soon : look); t++)
            {
                double at = route.Near(x + vx * t, y + vy * t, wide, out double off);
                if (off > wide || at >= to) continue;
                if (t <= soon && off < OnLine && at > route.Start - above) return true;
                if (timed) continue;
                timed = true;
                route.At(at, null, 0, out _, out _, out double hx, out double hy);
                double along = vx * hx + vy * hy;
                if (along < Least) continue;
                along += faster; // the hill does that much by then
                for (int i = Math.Max(0, (int)(at / WayFinder.Step) + 1); i < route.Clock.Length; i++)
                    if (i * WayFinder.Step > route.Start && t + (i * WayFinder.Step - at) / along < route.Clock[i] + gap) return true;
            }
            return false;
        }

        /// <summary>on the snow with his mind not made up: to the next place he decides, or the end; the time left over</summary>
        double Ride(CrowdRider g, double dt, SimRider player, List<CrowdRider> riders)
        {
            var ride = g.Park;
            var next = ride.Instead ?? (ride.Next < ride.Route.Stops.Count ? ride.Route.Stops[ride.Next] : null);
            double part = Math.Min(dt, Longest), until = next?.At ?? ride.Route.End;
            double pace = Pace(g, next, until), slow = Yield(g, player, riders, until);
            double drop = Drop(g), pull = JumpGlide.Pull(g.Speed, drop);
            bool jumps = next != null && next.Rideable;
            double pushes = jumps ? Math.Max(SkateTo, Math.Min(ParkSpeeds.SkateMost, next.Least)) : SkateTo;
            if (g.Speed < pushes) pull = Math.Max(pull, ParkSpeeds.Skate);
            double want = Math.Max(Least, pace * slow);
            double gain = Math.Min(pull, (want - g.Speed) / part);
            if (g.Speed > want) gain = Math.Max(-ParkSpeeds.Check, gain);
            double swing = Offset(g, g.S + 0.5) - Offset(g, g.S - 0.5); // his turns make his way longer
            double stretch = ride.Route.Stretch(g.S, ride.Round, Offset(g, g.S)) * Math.Sqrt(1 + swing * swing);
            double speed = Math.Max(0.3, g.Speed + gain * part), on = (g.Speed + speed) / 2 * part / stretch;
            if (on > until - g.S && on > 0)
            {
                part *= Math.Max(0, until - g.S) / on;
                on = Math.Max(0, until - g.S);
                speed = g.Speed + gain * part;
            }
            g.Speed = speed;
            g.S += on;
            Rejoin(g);
            ride.Body = ParkBody.OnSnow(double.PositiveInfinity, ride.Since);
            OnSnow(g, part, false);
            if (next != null && g.S >= next.At - 1e-6) Decide(g, next, player, riders);
            return dt - part;
        }

        static void Rejoin(CrowdRider g)
        {
            var ride = g.Park;
            // one that never comes back to the line goes on to the route's end
            if (ride.Round == null || g.S < ride.Round.RoundEnd || ride.Round.RoundEnd >= ride.Route.End) return;
            ride.TurnsFrom = g.S;
            ride.Round = null;
        }

        /// <summary>the speed he wants where he decides: his own place in what lands him and leaves him fit for the next</summary>
        static double Aimed(CrowdRider g, ParkStop stop)
        {
            const double spare = 0.15;
            double least = stop.FlowLeast + spare, most = Math.Max(least, stop.FlowMost - spare);
            return Math.Sqrt(least * least + (most * most - least * least) * g.Park.Place); // by its square, as the lip gives it back
        }

        /// <summary>
        /// The speed he keeps to: cruising, but never under what he wants at the next jump; and coming to it, no more than a check will
        /// bring down to it. A line that flows never has him brake.
        /// </summary>
        static double Pace(CrowdRider g, ParkStop next, double until)
        {
            double cruise = Math.Max(g.Cruise, Cruise);
            if (next == null || !next.Rideable) return cruise;
            double aim = Aimed(g, next);
            int above = (int)Math.Ceiling((until - g.S) / WayFinder.Step);
            double keeps = Math.Sqrt(aim * aim + next.Costs[Math.Max(0, Math.Min(next.Costs.Length - 1, above))]);
            return Math.Min(Math.Max(cruise, keeps), Math.Sqrt(aim * aim + ParkSpeeds.Check * Math.Max(0, until - g.S)));
        }

        /// <summary>
        /// Somebody ahead on his way: he slows and moves over, never to a stop. Returns the share of his pace he keeps. Over by the
        /// time he decides, so he lines up straight
        /// </summary>
        double Yield(CrowdRider g, SimRider player, List<CrowdRider> riders, double until)
        {
            double look = Crowd.LookM + Crowd.LookS * g.Speed, slow = 1, push = 0;
            void See(double x, double y)
            {
                double dx = x - g.X, dy = y - g.Y, along = dx * g.Hx + dy * g.Hy, right = dx * g.Hy - dy * g.Hx;
                if (along <= 0 || along > look || Math.Abs(right) > OnLine) return;
                slow = Math.Min(slow, 0.4 + 0.6 * along / look);
                push = right >= 0 ? -1 : 1;
            }
            if (player != null) See(player.X, player.Y);
            foreach (var o in riders) if (o != g && o.State != CrowdState.Stand && o.State != CrowdState.Wait) See(o.X, o.Y);
            // no further than the ways are clear of things
            double room = 0.5 + (g.Park.Round == null ? WayFinder.Between(g.Park.Route.Sway, 0, g.S) : 0);
            double most = room * Math.Max(0, Math.Min(1, (until - g.S - 5) / 20));
            g.AsideTarget = push * most;
            g.Aside = Math.Max(-most, Math.Min(most, g.Aside));
            return slow;
        }

        /// <summary>
        /// how far right of his line he is at `s`: his turns, a step aside, and the slot he waited in while he leaves it
        /// </summary>
        static double Offset(CrowdRider g, double s)
        {
            var ride = g.Park;
            double off = g.Aside;
            if (ride.Phase == ParkPhase.Snow && ride.Round == null && !ride.Committed)
                off += ride.Wide * Geom2D.SmoothStep(s, ride.TurnsFrom, ride.TurnsFrom + LeaveSlot)
                    * WayFinder.Between(ride.Route.Sway, 0, s) * Math.Sin(ride.Phase0 + 2 * Math.PI * s / ride.Wave);
            if (ride.Phase == ParkPhase.Arrive) off += ride.SlotAside * Geom2D.SmoothStep(s, ride.SlotAt - LeaveSlot, ride.SlotAt);
            else if (ride.Phase == ParkPhase.Wait) off = ride.SlotAside;
            else
            {
                // straight by the first run-in, however short the way to it
                double over = Math.Min(LeaveSlot, Math.Max(4, ride.Route.Stops[0].Starts[0] - 3 - ride.SlotAt));
                off += ride.SlotAside * (1 - Geom2D.SmoothStep(s, ride.SlotAt, ride.SlotAt + over));
            }
            return off;
        }

        /// <summary>how much the snow falls a metre the way he goes</summary>
        double Drop(CrowdRider g)
        {
            var n = _ground.Ground.groundNormal(g.X, g.Y, _normal);
            return n[2] > 0 ? (n[0] * g.Hx + n[1] * g.Hy) / n[2] : 0;
        }

        /// <summary>
        /// on the snow at his place on the route: where he is, the way he faces and how far he leans. `now`: with no turning to
        /// it
        /// </summary>
        void OnSnow(CrowdRider g, double dt, bool now)
        {
            var ride = g.Park;
            g.Aside += Math.Max(-Crowd.AsideRate * dt, Math.Min(Crowd.AsideRate * dt, g.AsideTarget - g.Aside));
            double x, y, hx, hy, off = 0, swing = 0;
            if (ride.In != null) ride.In.Bend(ride.InS, out x, out y, out hx, out hy);
            else
            {
                ride.Route.At(g.S, ride.Round, 0, out x, out y, out hx, out hy);
                off = Offset(g, g.S);
                swing = Offset(g, g.S + 0.5) - Offset(g, g.S - 0.5); // his own turns swing him off the line's way
            }
            g.X = x + hy * off;
            g.Y = y - hx * off;
            double wx = hx + hy * swing, wy = hy - hx * swing, l = Geom2D.Length(wx, wy);
            wx /= l;
            wy /= l;
            if (ride.Phase == ParkPhase.Wait) (wx, wy) = Across(hx, hy, ride.SlotAside);
            double turned = Turn(g, wx, wy, now ? Math.PI : TurnRate * dt);
            bool moving = ride.Phase != ParkPhase.Wait;
            g.Vx = moving ? g.Hx * g.Speed : 0;
            g.Vy = moving ? g.Hy * g.Speed : 0;
            if (dt > 0)
            {
                double lean = moving ? Math.Atan(g.Speed * turned / dt / Crowd.G) : 0, roll = Crowd.RollRate * dt;
                lean = Math.Max(-g.LeanMax, Math.Min(g.LeanMax, ride.Committed ? 0 : lean));
                g.Lean += Math.Max(-roll, Math.Min(roll, lean - g.Lean));
            }
            g.Z = _ground.Ground.groundHeight(g.X, g.Y);
            _ground.Ground.groundNormal(g.X, g.Y, _normal);
            g.Nx = _normal[0]; g.Ny = _normal[1]; g.Nz = _normal[2];
        }

        /// <summary>waiting, he stands across the hill, facing the line</summary>
        static (double x, double y) Across(double hx, double hy, double aside)
        {
            double toward = aside > 0 ? -1 : 1;
            const double down = 0.35; // a little down it, to see it
            double x = toward * hy + down * hx, y = -toward * hx + down * hy, l = Geom2D.Length(x, y);
            return (x / l, y / l);
        }

        /// <summary>turns him toward the unit way (x, y) by `most` rad at most; how far, + to his right</summary>
        static double Turn(CrowdRider g, double x, double y, double most)
        {
            double right = x * g.Hy - y * g.Hx, along = x * g.Hx + y * g.Hy, turn = Math.Atan2(right, along);
            if (Math.Abs(turn) <= most || g.Hx * g.Hx + g.Hy * g.Hy < 0.5) { g.Hx = x; g.Hy = y; return turn; }
            turn = Math.Sign(turn) * most;
            double c = Math.Cos(turn), s = Math.Sin(turn), hx = g.Hx * c + g.Hy * s, hy = g.Hy * c - g.Hx * s;
            g.Hx = hx;
            g.Hy = hy;
            return turn;
        }
    }
}

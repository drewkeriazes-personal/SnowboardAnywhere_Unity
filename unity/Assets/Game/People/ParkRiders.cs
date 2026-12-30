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
    public sealed class ParkRiders
    {
        /// <summary>how many ride the parks round you, by Rider density (taste)</summary>
        public const int Few = 3, Normal = 6, Busy = 12;
        /// <summary>a route this near you has riders (m), and no more than this many wait at its top</summary>
        const double Reach = 350;
        const int Slots = 5;
        /// <summary>they wear this many of the crowd's outfits: each is a set of baked meshes</summary>
        const int Outfits = 3;
        /// <summary>one in this many goes round a jump because he feels like it</summary>
        const double RoundShare = 0.125;
        /// <summary>
        /// between jumps they cruise at this (m/s), check their speed and stop at no more than these (m/s²), push along on the flat up
        /// to SkateTo, or SkateMost with a jump to reach, and never ride slower than Least
        /// </summary>
        const double Cruise = 9, Check = 2, Stop = 1.5, Skate = 0.7, SkateTo = 5, SkateMost = 7, Least = 3;
        /// <summary>somebody this close to the line is on it, and this close to where a rider will be is hit (m)</summary>
        const double OnLine = 2.5, Hit = 3;
        /// <summary>the slot is left, and the turns taken up, over this (m)</summary>
        const double LeaveSlot = 14;
        const double TurnRate = 220 * Math.PI / 180;

        readonly ParkGround _ground;
        readonly Rng _rng;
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

        static int Most(CrowdDensity density) => density == CrowdDensity.Few ? Few : density == CrowdDensity.Busy ? Busy : Normal;

        /// <summary>
        /// A new rider for a route near (px, py) that has fewest, or null: enough of them, or nowhere to appear that `unseen` allows.
        /// `any`: the player has just come here, so they can be anywhere but on top of him
        /// </summary>
        public CrowdRider Spawn(IReadOnlyList<CrowdRider> riders, CrowdDensity density, double px, double py, bool any,
            Func<double, double, bool> unseen)
        {
            int all = 0;
            foreach (var g in riders) if (g.Park != null) all++;
            if (all >= Most(density)) return null;
            ParkRoute best = null;
            int fewest = int.MaxValue;
            foreach (var route in Routes.All)
            {
                route.Guide.Nearest(px, py, out double far);
                if (far > Reach) continue;
                int on = 0, waiting = 0;
                foreach (var g in riders)
                    if (g.Park?.Route == route)
                    {
                        on++;
                        if (g.Park.Phase <= ParkPhase.Wait) waiting++;
                    }
                if (waiting < Slots && on < fewest) { fewest = on; best = route; }
            }
            var ride = best != null ? Place(best, riders, px, py, any, unseen) : null;
            return ride != null ? Seat(ride) : null;
        }

        ParkRide Place(ParkRoute route, IReadOnlyList<CrowdRider> riders, double px, double py, bool any,
            Func<double, double, bool> unseen)
        {
            const double near = 15;
            for (int slot = 0; slot < Slots; slot++)
            {
                if (Taken(route, slot, riders)) continue;
                double at = Math.Max(route.Top, route.Start - 1.5 * (slot / 2));
                double aside = (slot % 2 == 0 ? 1 : -1) * (2.6 + 1.8 * (slot / 2));
                route.At(at, null, aside, out double x, out double y, out _, out _);
                if (!_ground.Open(x, y)) continue;
                var ride = new ParkRide
                {
                    Route = route, Slot = slot, SlotAt = at, SlotAside = aside, WaitLeft = 1.5 + 4 * _rng.next(),
                    TurnsFrom = at, Wave = 24 + 10 * _rng.next(), Phase0 = 2 * Math.PI * _rng.next(), Grabs = _rng.next() < 0.6,
                };
                bool Fits(double fx, double fy) => any ? Geom2D.Length(fx - px, fy - py) > near : unseen(fx, fy);
                if (Fits(x, y)) { ride.Phase = ParkPhase.Wait; return ride; }
                route.At(route.Top, null, 0, out double tx, out double ty, out _, out _);
                // looking down the line from its top you never see them come: they ride in from behind you
                if (route.Start - route.Top < 10 || !Fits(tx, ty)) return null;
                foreach (var g in riders) if (Geom2D.Length(g.X - tx, g.Y - ty) < 8) return null; // one behind the other
                ride.Phase = ParkPhase.Arrive;
                return ride;
            }
            return null;
        }

        static bool Taken(ParkRoute route, int slot, IReadOnlyList<CrowdRider> riders)
        {
            foreach (var g in riders)
                if (g.Park?.Route == route && g.Park.Phase <= ParkPhase.Wait && g.Park.Slot == slot) return true;
            return false;
        }

        /// <summary>somebody to ride it, on its first spot; his turns are for the runs he goes on to</summary>
        CrowdRider Seat(ParkRide ride)
        {
            const double boards = 0.7; // most of a park rides a board
            bool waits = ride.Phase == ParkPhase.Wait;
            double skill = Skill(ride.Route), lean = Crowd.LeanMin + (Crowd.MaxLean - Crowd.LeanMin) * skill;
            var g = new CrowdRider
            {
                Park = ride, Line = ride.Route.Guide, State = waits ? CrowdState.Wait : CrowdState.Ride,
                S = waits ? ride.SlotAt : ride.Route.Top, Speed = waits ? 0 : 4, Skis = _rng.next() >= boards, Skill = skill,
                Outfit = (int)(_rng.next() * Outfits), Cruise = Cruise * (0.85 + 0.3 * _rng.next()), LeanMax = lean,
                Grip = Crowd.G * Math.Tan(lean), Amp = 3 + 3 * _rng.next(), Phase = 2 * Math.PI * _rng.next(),
            };
            g.Wave = Crowd.Wave(g.Amp, g.Cruise, g.Grip * Crowd.TurnUse);
            ride.Body = ParkBody.OnSnow(double.PositiveInfinity, ride.Since);
            OnSnow(g, 0, true);
            return g;
        }

        /// <summary>the skill a line asks for: the bigger its biggest jump, the better the riders on it</summary>
        double Skill(ParkRoute route)
        {
            var biggest = JumpSize.Small;
            foreach (var stop in route.Stops) foreach (var j in stop.Jumps) if (j.Size > biggest) biggest = j.Size;
            double least = biggest == JumpSize.Large ? 0.7 : biggest == JumpSize.Medium ? 0.5 : 0.3;
            return least + (1 - least) * _rng.next();
        }

        /// <summary>
        /// One rider's frame. `player`: you, or null when you are nowhere near. False: his route is over, and he is somebody else's
        /// </summary>
        public bool Move(CrowdRider g, double dt, SimRider player, IReadOnlyList<CrowdRider> riders)
        {
            var ride = g.Park;
            ride.Since += dt;
            switch (ride.Phase)
            {
                case ParkPhase.Wait:
                    Wait(g, dt, player, riders);
                    return true;
                case ParkPhase.Arrive:
                    Arrive(g, dt);
                    return true;
            }
            // what is left of the frame goes on over a lip or a landing, so the frame rate changes neither
            for (int part = 0; dt > 1e-9 && part < 64; part++)
            {
                dt = ride.Phase == ParkPhase.Air ? Fly(g, dt) : ride.Committed ? RunIn(g, dt) : Ride(g, dt, player, riders);
                if (g.S >= ride.Route.End - 0.01 && ride.Phase == ParkPhase.Snow) return false;
            }
            return true;
        }

        void Arrive(CrowdRider g, double dt)
        {
            var ride = g.Park;
            double left = ride.SlotAt - g.S;
            if (left < 0.05)
            {
                ride.Phase = ParkPhase.Wait;
                g.S = ride.SlotAt;
                g.State = CrowdState.Wait;
                g.Speed = g.Lean = 0;
            }
            else
            {
                g.Speed = Math.Min(g.Speed + Skate * dt, Math.Max(0.4, Math.Sqrt(2 * Stop * left)));
                g.S = Math.Min(ride.SlotAt, g.S + g.Speed * dt);
            }
            OnSnow(g, dt, false);
        }

        void Wait(CrowdRider g, double dt, SimRider player, IReadOnlyList<CrowdRider> riders)
        {
            var ride = g.Park;
            ride.WaitLeft -= dt;
            OnSnow(g, dt, false);
            if (ride.WaitLeft > 0 || !IsNext(g, riders) || !Clear(g, player, riders)) return;
            ride.Phase = ParkPhase.Snow;
            g.State = CrowdState.Ride;
            g.Speed = 0.5;
        }

        /// <summary>the longest at the top goes first</summary>
        static bool IsNext(CrowdRider g, IReadOnlyList<CrowdRider> riders)
        {
            foreach (var o in riders)
                if (o != g && o.Park?.Route == g.Park.Route && o.Park.Phase == ParkPhase.Wait && o.Park.WaitLeft < g.Park.WaitLeft)
                    return false;
            return true;
        }

        /// <summary>
        /// Whether the line is free from above its top to past the first landing: nobody on it or about to ride onto it. You standing
        /// beside it to watch hold nobody up.
        /// </summary>
        bool Clear(CrowdRider g, SimRider player, IReadOnlyList<CrowdRider> riders)
        {
            const double above = 25, past = 8;
            var route = g.Park.Route;
            double from = route.Start - above, to = route.Stops[0].End + past;
            bool On(double x, double y)
            {
                double s = route.Guide.Nearest(x, y, out double off);
                return off < OnLine && s > from && s < to && s < route.Guide.Length - 0.01;
            }
            if (player != null)
                for (int soon = 0; soon <= 3; soon++)
                    if (On(player.X + player.Vx * soon, player.Y + player.Vy * soon)) return false;
            foreach (var o in riders)
            {
                if (o == g || (o.Park != null && o.Park.Phase <= ParkPhase.Wait)) continue;
                if (Geom2D.Length(o.X - g.X, o.Y - g.Y) < 250 && (On(o.X, o.Y) || On(o.X + 2 * o.Vx, o.Y + 2 * o.Vy))) return false;
            }
            return true;
        }

        /// <summary>on the snow with his mind not made up: to the next place he decides, or the end; the time left over</summary>
        double Ride(CrowdRider g, double dt, SimRider player, IReadOnlyList<CrowdRider> riders)
        {
            const double longest = 1.0 / 60;
            var ride = g.Park;
            var next = ride.Next < ride.Route.Stops.Count ? ride.Route.Stops[ride.Next] : null;
            double part = Math.Min(dt, longest), until = next?.At ?? ride.Route.End;
            double pace = Pace(g, next, until), slow = Yield(g, player, riders, until);
            double drop = Drop(g), pull = JumpGlide.Pull(g.Speed, drop);
            double pushes = next != null && next.Rideable ? Math.Max(SkateTo, Math.Min(SkateMost, next.Least)) : SkateTo;
            if (g.Speed < pushes) pull = Math.Max(pull, Skate);
            double want = Math.Max(Least, pace * slow);
            double gain = Math.Min(pull, (want - g.Speed) / part);
            if (g.Speed > want) gain = Math.Max(-Check, gain);
            double speed = Math.Max(0.3, g.Speed + gain * part), stretch = ride.Route.Stretch(g.S, ride.Round, Offset(g, g.S));
            double on = (g.Speed + speed) / 2 * part / stretch;
            if (on > until - g.S && on > 0)
            {
                part *= Math.Max(0, until - g.S) / on;
                on = Math.Max(0, until - g.S);
                speed = g.Speed + gain * part;
            }
            g.Speed = speed;
            g.S += on;
            if (ride.Round != null && g.S >= ride.Round.RoundEnd)
            {
                ride.TurnsFrom = g.S;
                ride.Round = null;
            }
            ride.Body = ParkBody.OnSnow(double.PositiveInfinity, ride.Since);
            OnSnow(g, part, false);
            if (next != null && g.S >= next.At - 1e-6) Decide(g, next, player, riders);
            return dt - part;
        }

        /// <summary>
        /// The speed he keeps to: cruising, but never under what the next jump asks; and coming to it, no more than a check or two will
        /// bring down to it. A line that flows never has him brake.
        /// </summary>
        static double Pace(CrowdRider g, ParkStop next, double until)
        {
            double cruise = Math.Max(g.Cruise, Cruise);
            if (next == null || !next.Rideable) return cruise;
            double most = next.Most - 0.15;
            return Math.Min(Math.Max(cruise, most), Math.Sqrt(most * most + 2 * (Check / 2) * Math.Max(0, until - g.S)));
        }

        /// <summary>
        /// Somebody ahead on his way: he slows and moves over, never to a stop. Returns the share of his pace he keeps. Over by the
        /// time he decides, so he lines up straight
        /// </summary>
        double Yield(CrowdRider g, SimRider player, IReadOnlyList<CrowdRider> riders, double until)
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
                off += Geom2D.SmoothStep(s, ride.TurnsFrom, ride.TurnsFrom + LeaveSlot) * WayFinder.Between(ride.Route.Sway, 0, s)
                    * Math.Sin(ride.Phase0 + 2 * Math.PI * s / ride.Wave);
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

        /// <summary>at the last place he can still leave the line: over what comes next, or round it</summary>
        void Decide(CrowdRider g, ParkStop stop, SimRider player, IReadOnlyList<CrowdRider> riders)
        {
            var ride = g.Park;
            ride.Next++;
            g.Aside = g.AsideTarget = 0;
            var choice = Choose(g, stop, player, riders, out double lip);
            if (choice == ParkChoice.Ride)
            {
                ride.Over = stop;
                ride.Jump = 0;
                Aim(g, lip);
                return;
            }
            ride.Round = stop;
            Passed?.Invoke(new ParkPass(g, ride.Route, stop, 0, choice, double.NaN));
            // the way round can pass the next jumps too, where there is no room to come back between
            for (var stops = ride.Route.Stops; ride.Next < stops.Count && stops[ride.Next].At < stop.RoundEnd; ride.Next++)
                Passed?.Invoke(new ParkPass(g, ride.Route, stops[ride.Next], 0, choice, double.NaN));
        }

        ParkChoice Choose(CrowdRider g, ParkStop stop, SimRider player, IReadOnlyList<CrowdRider> riders, out double lip)
        {
            lip = 0;
            if (!stop.Rideable) return ParkChoice.NoSpeed;
            if (_rng.next() < RoundShare) return ParkChoice.Choice;
            var jump = stop.Jumps[0];
            lip = jump.LipFrom(g.S - stop.Starts[0], g.Speed, _ground.Ground);
            if (!(lip >= stop.LeastLip)) return ParkChoice.Slow;
            if (lip > stop.MostLip) return ParkChoice.Fast;
            if (!ParkRoutes.Lands(stop, lip, _ground.Ground)) return ParkChoice.Slow;
            if (player != null && (Meets(g, stop, lip, player.X, player.Y, player.Vx, player.Vy)
                || Meets(g, stop, lip, player.X, player.Y, player.Vx / 2, player.Vy / 2))) return ParkChoice.Blocked;
            foreach (var o in riders)
                if (o != g && !(o.Park != null && o.Park.Phase <= ParkPhase.Wait) && Geom2D.Length(o.X - g.X, o.Y - g.Y) < 150
                    && Meets(g, stop, lip, o.X, o.Y, o.Vx, o.Vy)) return ParkChoice.Blocked;
            return ParkChoice.Ride;
        }

        /// <summary>
        /// Whether somebody at (x, y) going (vx, vy) will be where he is on the way to his last landing, or on a landing or just below it
        /// when he comes down
        /// </summary>
        static bool Meets(CrowdRider g, ParkStop stop, double lip, double x, double y, double vx, double vy)
        {
            const double every = 0.25, below = 12, beside = 3;
            double time = 0, s = g.S, speed = g.Speed;
            for (int i = 0; i < stop.Jumps.Count; i++)
            {
                var jump = stop.Jumps[i];
                var fly = jump.Fly(lip);
                double start = stop.Starts[i], up = start + jump.LipS - s, toLip = up / Math.Max(1, (speed + lip) / 2);
                for (double t = 0; t < toLip + fly.Time; t += every)
                {
                    double on = t < toLip ? s + up * t / toLip : start + jump.LipS + fly.Along(t - toLip);
                    jump.PointAt(on - start, out double mx, out double my);
                    if (Geom2D.Length(x + vx * (time + t) - mx, y + vy * (time + t) - my) < Hit) return true;
                }
                time += toLip + fly.Time;
                jump.Local(x + vx * time, y + vy * time, out double at, out double off);
                if (at > jump.LipS && at < jump.EndS + below && Math.Abs(off) < jump.Spec.LandingWidth / 2 + beside) return true;
                s = start + fly.DownS;
                speed = fly.After;
                // near enough here: the glide to the next lip is worked out for real when he lands
                if (i + 1 < stop.Jumps.Count) lip = Math.Max(stop.Jumps[i + 1].LeastSpeed, Math.Min(stop.Jumps[i + 1].MostSpeed, speed));
            }
            return false;
        }

        /// <summary>the glide from here to the lip of his next jump, which gets there at `lip`</summary>
        void Aim(CrowdRider g, double lip)
        {
            var ride = g.Park;
            var jump = ride.Over.Jumps[ride.Jump];
            double start = ride.Over.Starts[ride.Jump];
            ride.LipAt = start + jump.LipS;
            ride.LipSpeed = lip;
            ride.GlideFrom = g.S;
            ride.Glide.Clear();
            double v2 = g.Speed * g.Speed, s = g.S;
            for (; s < start; s++)
            {
                ride.Glide.Add(v2);
                double step = Math.Min(1, start - s);
                jump.PointAt(s - start, out double x, out double y);
                jump.PointAt(s - start + step, out double bx, out double by);
                v2 = JumpGlide.Over(v2, (_ground.Ground.groundHeight(x, y) - _ground.Ground.groundHeight(bx, by)) / step, step);
            }
            // up the kicker it eases to the lip's
            double from = Math.Max(g.S, start), rest = Math.Max(0.01, ride.LipAt - from);
            for (; s < ride.LipAt; s++) ride.Glide.Add(v2 + (lip * lip - v2) * Math.Max(0, s - from) / rest);
            ride.Glide.Add(lip * lip);
        }

        double GlideAt(ParkRide ride, double s)
        {
            double at = Math.Max(0, s - ride.GlideFrom);
            int i = Math.Min((int)at, ride.Glide.Count - 1);
            double next = ride.Glide[Math.Min(i + 1, ride.Glide.Count - 1)];
            return Math.Sqrt(Math.Max(1, ride.Glide[i] + (next - ride.Glide[i]) * Math.Min(1, at - i)));
        }

        /// <summary>down the run-in and up to the lip, as the glide says; the time left over once he is off it</summary>
        double RunIn(CrowdRider g, double dt)
        {
            const double longest = 1.0 / 60;
            var ride = g.Park;
            double part = Math.Min(dt, longest), left = ride.LipAt - g.S, v = GlideAt(ride, g.S);
            double on = GlideAt(ride, g.S + v * part / 2) * part;
            bool off = on >= left;
            if (off)
            {
                part *= left / on;
                on = left;
            }
            g.S += on;
            g.Speed = off ? ride.LipSpeed : GlideAt(ride, g.S);
            ride.Body = ParkBody.OnSnow((ride.LipAt - g.S) / g.Speed, ride.Since);
            OnSnow(g, part, false);
            if (off) Leave(g);
            return dt - part;
        }

        void Leave(CrowdRider g)
        {
            var ride = g.Park;
            var jump = ride.Over.Jumps[ride.Jump];
            ride.Flight = jump.Fly(ride.LipSpeed);
            ride.AirT = 0;
            ride.LipZ = g.Z;
            _ground.Ground.groundNormal(g.X - 0.3 * g.Hx, g.Y - 0.3 * g.Hy, ride.LipN);
            jump.PointAt(ride.Flight.DownS, out double x, out double y);
            _ground.Ground.groundNormal(x, y, ride.DownN);
            ride.Phase = ParkPhase.Air;
            g.State = CrowdState.Air;
            g.Lean = 0;
        }

        /// <summary>on in the air; the time left over once he is down</summary>
        double Fly(CrowdRider g, double dt)
        {
            var ride = g.Park;
            var fly = ride.Flight;
            double part = Math.Min(dt, fly.Time - ride.AirT);
            ride.AirT += part;
            if (ride.AirT >= fly.Time - 1e-9) { Down(g); return dt - part; }
            g.S = ride.LipAt + fly.Along(ride.AirT);
            ride.Route.At(g.S, null, 0, out g.X, out g.Y, out g.Hx, out g.Hy);
            double snow = _ground.Ground.groundHeight(g.X, g.Y), z = ride.LipZ + fly.Rise(ride.AirT);
            g.Z = snow > z ? snow : z;
            g.Speed = fly.Speed;
            g.Vx = g.Hx * g.Speed;
            g.Vy = g.Hy * g.Speed;
            double u = Geom2D.SmoothStep(ride.AirT / fly.Time, 0, 1);
            double nx = ride.LipN[0] + (ride.DownN[0] - ride.LipN[0]) * u, ny = ride.LipN[1] + (ride.DownN[1] - ride.LipN[1]) * u;
            double nz = ride.LipN[2] + (ride.DownN[2] - ride.LipN[2]) * u, l = Geom2D.Length(nx, ny, nz);
            g.Nx = nx / l; g.Ny = ny / l; g.Nz = nz / l;
            ride.Body = ParkBody.InAir(ride.AirT, fly.Time, ride.Grabs && g.Skill > 0.6 && fly.Time > ParkBody.GrabS);
            return dt - part;
        }

        /// <summary>down: on to the next lip when it was decided with this one, else free again</summary>
        void Down(CrowdRider g)
        {
            var ride = g.Park;
            var stop = ride.Over;
            int jump = ride.Jump;
            g.S = stop.Starts[jump] + ride.Flight.DownS;
            g.Speed = ride.Flight.After;
            g.State = CrowdState.Ride;
            ride.Phase = ParkPhase.Snow;
            ride.Since = 0;
            ride.Body = ParkBody.OnSnow(double.PositiveInfinity, 0);
            if (jump + 1 < stop.Jumps.Count)
            {
                ride.Jump++;
                Aim(g, ParkRoutes.LipAfter(stop, jump, ride.Flight, _ground.Ground));
            }
            else ride.Over = null;
            OnSnow(g, 0, false);
            Passed?.Invoke(new ParkPass(g, ride.Route, stop, jump, ParkChoice.Ride, ride.Flight.DownS));
        }

        /// <summary>
        /// on the snow at his place on the route: where he is, the way he faces and how far he leans. `now`: with no turning to
        /// it
        /// </summary>
        void OnSnow(CrowdRider g, double dt, bool now)
        {
            var ride = g.Park;
            g.Aside += Math.Max(-Crowd.AsideRate * dt, Math.Min(Crowd.AsideRate * dt, g.AsideTarget - g.Aside));
            ride.Route.At(g.S, ride.Round, 0, out double x, out double y, out double hx, out double hy);
            double off = Offset(g, g.S);
            g.X = x + hy * off;
            g.Y = y - hx * off;
            // his own turns swing him off the line's way
            double swing = (Offset(g, g.S + 0.5) - Offset(g, g.S - 0.5));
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

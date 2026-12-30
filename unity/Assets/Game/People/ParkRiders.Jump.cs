using System;
using System.Collections.Generic;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>The park's riders at a jump: over it or round, the run-in, the flight and the landing.</summary>
    public sealed partial class ParkRiders
    {
        /// <summary>at the last place he can still leave the line: over what comes next, or round it</summary>
        void Decide(CrowdRider g, ParkStop stop, SimRider player, List<CrowdRider> riders)
        {
            var ride = g.Park;
            g.Aside = g.AsideTarget = 0;
            ride.Next = stop.Index + 1;
            ride.Instead = null;
            var choice = Choose(g, stop, player, riders, out double lip);
            if (choice == ParkChoice.Ride)
            {
                ride.Over = stop;
                ride.Jump = 0;
                Aim(g, lip);
                return;
            }
            ride.Round = stop;
            ride.Instead = stop.After;
            Passed?.Invoke(new ParkPass(g, ride.Route, stop, 0, choice, double.NaN));
            // the way round can pass the next jumps too, where there is no room to come back between
            for (var stops = ride.Route.Stops; ride.Next < stops.Count; ride.Next++)
            {
                if (stop.After != null ? ride.Next == stop.After.Index : stops[ride.Next].At >= stop.RoundEnd) break;
                Passed?.Invoke(new ParkPass(g, ride.Route, stops[ride.Next], 0, choice, double.NaN));
            }
        }

        ParkChoice Choose(CrowdRider g, ParkStop stop, SimRider player, List<CrowdRider> riders, out double lip)
        {
            var ride = g.Park;
            lip = 0;
            if (!stop.Rideable) return ParkChoice.NoSpeed;
            if (stop.Index == ride.Skips) return ParkChoice.Choice;
            lip = stop.Jumps[0].LipFrom(g.S - stop.Starts[0], g.Speed, _ground.Ground);
            if (!(lip >= stop.LeastLip)) return ParkChoice.Slow;
            if (lip > stop.MostLip) return ParkChoice.Fast;
            // a set close together is worked out with everybody at the fast end of it
            ride.SetPlace = ParkSpeeds.Lands(stop, lip, ride.Place, _ground.Ground) ? ride.Place : 1;
            if (ride.SetPlace == 1 && !ParkSpeeds.Lands(stop, lip, 1, _ground.Ground)) return ParkChoice.Slow;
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
                if (i + 1 < stop.Jumps.Count) lip = Math.Max(stop.Jumps[i + 1].LeastSpeed, Math.Min(stop.Tops[i + 1], speed));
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
            ride.Trick = _last = Pick(g, jump.Fly(lip).Time, jump.Size);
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
            // with a check on the way when that is faster than he wants to be at the lip
            double over = g.S < start ? v2 - Math.Pow(jump.SpeedAbove(lip, 0, _ground.Ground), 2) : 0;
            for (int i = 0; i < ride.Glide.Count; i++) ride.Glide[i] -= over * i / Math.Max(1, start - g.S);
            v2 -= over;
            // up the kicker it eases to the lip's
            double from = Math.Max(g.S, start), rest = Math.Max(0.01, ride.LipAt - from);
            for (; s < ride.LipAt; s++) ride.Glide.Add(v2 + (lip * lip - v2) * Math.Max(0, s - from) / rest);
            ride.Glide.Add(lip * lip);
        }

        /// <summary>what he will do over it, the bigger the nearer he is to the end of the line</summary>
        ParkTrick Pick(CrowdRider g, double time, JumpSize size)
        {
            var ride = g.Park;
            var stops = ride.Route.Stops;
            int last = stops[stops.Count - 1].First + stops[stops.Count - 1].Jumps.Count - 1;
            double far = last > 0 ? (double)(ride.Over.First + ride.Jump) / last : 1;
            return ParkTrick.Pick(ride.Flair, g.Skill, time, size, far, ride.Trick, _last, _rng);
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
            var ride = g.Park;
            double part = Math.Min(dt, Longest), left = ride.LipAt - g.S, v = GlideAt(ride, g.S);
            double on = GlideAt(ride, g.S + v * part / 2) * part;
            bool off = on >= left;
            if (off)
            {
                part *= left / on;
                on = left;
            }
            g.S += on;
            Rejoin(g);
            g.Speed = off ? ride.LipSpeed : GlideAt(ride, g.S);
            ride.Body = ParkBody.OnSnow((ride.LipAt - g.S) / g.Speed, ride.Since, ride.Trick.Spin);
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
            ride.TurnedFrom = g.Turned;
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
            ride.Body = ParkBody.InAir(ride.AirT, fly.Time, ride.Trick);
            double turned = ParkTrick.Share(ride.AirT, fly.Time);
            double pushed = ride.Trick.Pushed(ride.AirT, fly.Time);
            g.Turned = ride.TurnedFrom + ride.Trick.Spin * turned + pushed;
            g.Tipped = pushed / 2; // the board comes up on the side it is pushed to
            g.Flipped = ride.Trick.Flip * turned;
            return dt - part;
        }

        /// <summary>down: on to the next lip when it was decided with this one, else free again</summary>
        void Down(CrowdRider g)
        {
            var ride = g.Park;
            var stop = ride.Over;
            int jump = ride.Jump;
            var trick = ride.Trick;
            g.S = stop.Starts[jump] + ride.Flight.DownS;
            g.Speed = ride.Flight.After;
            g.State = CrowdState.Ride;
            g.LandTurned(ride.TurnedFrom, trick.Spin);
            ride.Phase = ParkPhase.Snow;
            ride.Since = 0;
            ride.Body = ParkBody.OnSnow(double.PositiveInfinity, 0);
            if (jump + 1 < stop.Jumps.Count)
            {
                ride.Jump++;
                Aim(g, ParkSpeeds.LipAfter(stop, jump, ride.Flight, ride.SetPlace, _ground.Ground));
            }
            else ride.Over = null;
            OnSnow(g, 0, false);
            Passed?.Invoke(new ParkPass(g, ride.Route, stop, jump, ParkChoice.Ride, ride.Flight.DownS, trick));
        }
    }
}

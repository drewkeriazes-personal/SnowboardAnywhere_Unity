using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>The halfpipe under the board (null: not in one) and where on its unrolled sheet the rider is.</summary>
    public sealed class PipeState
    {
        public PipeShape Shape;
        /// <summary>metres down the pipe, and metres across the curve from its centre, + to the right looking down</summary>
        public double S, U;
        /// <summary>the pipe he is in the air of (<see cref="PipeAir"/>; null: none), and whether it comes down on a deck</summary>
        public PipeShape Air;
        public bool Decked;
        /// <summary>he is in that air off a deck, dropping in (<see cref="PipeDrop"/>)</summary>
        public bool DroppedIn;
        /// <summary>in the air: the board's sheet yaw (rad) without the rider's own spin, and its turn with his line (rad/s)</summary>
        public double Yaw, Turn;

        public void Clear() { Shape = null; Air = null; }

        internal void Take(PipeState from)
        {
            Shape = from.Shape; S = from.S; U = from.U; Air = from.Air; Decked = from.Decked; DroppedIn = from.DroppedIn;
            Yaw = from.Yaw; Turn = from.Turn;
        }
    }

    /// <summary>
    /// Riding a halfpipe, a state of its own beside the snow, the air and the grind. The snow's step keeps the speed over the
    /// map and cannot turn speed into height up a wall. Here the same carve, brake, grip and drag run on the pipe unrolled
    /// flat, where every speed, length and angle is the true one: X is across, Y down the pipe. Gravity pulls along the
    /// surface, and the curve's push adds to the weight on the edge. Unity-only (no TS twin).
    /// </summary>
    public static class PipeRide
    {
        /// <summary>the board this near the pipe's snow is on it (m): a reset drops the rider in from half a metre</summary>
        internal const double Near = 0.6;
        /// <summary>the snow past an end falling away this much faster than the rider leaves him in the air (m/s)</summary>
        const double OffEnd = 0.5;
        /// <summary>
        /// how long after a landing he has the edge up while the board comes round to his travel (s): a touchdown up to 53 deg off
        /// counts as clean, and the least steer then would catch the edge at once
        /// </summary>
        const double Settle = 0.25;

        static readonly RideStep RS = new RideStep();
        static readonly double[] Past = new double[3];

        /// <summary>Takes up the pipe a rider on the snow stands in, at the speed he has. True when there is one.</summary>
        public static bool Catch(Rider r)
        {
            if (r.Pipes == null) return false;
            foreach (var p in r.Pipes)
            {
                if (!p.SheetAt(r.X, r.Y, out double s, out double u)) continue;
                var c = p.At(u);
                p.Point(s, c.Across, c.Height, out _, out _, out double z);
                if (!(Math.Abs(r.Z - z) <= Near)) continue;
                r.Pipe.Shape = p; r.Pipe.S = s; r.Pipe.U = u;
                var f = p.FrameAt(c);
                double heading = r.Heading, plan = Geom2D.Length(r.Vx, r.Vy), had = Math.Max(plan / p.CosPitch, r.Speed);
                // a rewind puts the rider back with no climb and the heading he was drawn with
                bool putBack = r.Vz == 0 && plan > 0;
                if (putBack) r.Vz = f.Climb(r.Vx, r.Vy);
                double across = f.Across(r.Vx, r.Vy, r.Vz), down = f.Down(r.Vx, r.Vy, r.Vz), speed = Geom2D.Length(across, down);
                // rolling in over a lip the snow's step reads the wall as a fall far faster than the rider: the pipe adds no speed
                double keep = !putBack && speed > had ? had / speed : 1;
                r.Vx = across * keep; r.Vy = down * keep;
                r.Heading = putBack ? f.FromDrawn(heading) : f.FromMap(heading);
                r.BoardYaw = putBack ? f.FromDrawn(r.BoardYaw) : f.FromMap(r.BoardYaw);
                r.TravelYaw = f.FromMap(r.TravelYaw);
                Place(r, heading);
                return true;
            }
            return false;
        }

        /// <summary>
        /// The pipe he is in or over by place alone, whatever he is doing there; null: none. `u` is the place on the curve under
        /// him, `over` how high over it he is (m, square to the hill).
        /// </summary>
        public static PipeShape Around(Rider r, out double u, out double over)
        {
            u = over = 0;
            if (r.Pipes == null) return null;
            foreach (var p in r.Pipes)
            {
                p.Section(r.X, r.Y, r.Z, out double s, out double across, out double height);
                if (!(s >= 0 && s <= p.Length && Math.Abs(across) <= p.HalfWidth)) continue;
                over = height - p.Under(across, out u).Height;
                return p;
            }
            return null;
        }

        /// <summary>
        /// A recorded pose put on the rider (<see cref="Replay"/>), which keeps no pipe: found by place, with the wall's normal, so
        /// he is drawn and filmed as he was.
        /// </summary>
        internal static void Replayed(Rider r)
        {
            var g = r.Pipe;
            g.Clear();
            var p = Around(r, out double u, out _);
            if (p == null) return;
            if (r.OnGround) g.Shape = p; else g.Air = p;
            g.U = u; g.Decked = g.DroppedIn = false;
            var f = p.FrameAt(p.At(u));
            r.Normal[0] = f.Nx; r.Normal[1] = f.Ny; r.Normal[2] = f.Nz;
        }

        /// <summary>One step in the pipe: the phases of <see cref="Ride.RideStep"/> in its order, then the lip, the jump and the ends.</summary>
        public static void Step(Rider r, double dt, Input input)
        {
            var g = r.Pipe;
            var p = g.Shape;
            double heading = r.Heading;
            ToSheet(r);
            Surface(r, p);
            var c = RS;
            double load = Load(r, c, dt);
            if (EdgeModel.Carve(r, c, dt, input)) { Place(r, heading); return; } // washed out: down where he is on the wall
            Brake.BrakeStep(r, c, dt, input);
            EdgeModel.Grip(r, c, dt);
            if (r.Crashed <= 0) r.TrackTurn(dt, c.Spd, c.Skidding);
            double ax = c.Ax, ay = c.Ay;
            Ride.Drag(r, c, dt, input);
            Rub(r, c, dt, load);
            c.Ax = ax + (c.Ax - ax) * p.Spec.Drag; c.Ay = ay + (c.Ay - ay) * p.Spec.Drag;
            Pump(r, c, dt, input);
            double vu = r.Vx, vs = r.Vy;
            Ride.Glide(r, c, dt, input);
            // the mean of the old and new speed, with gravity taken half way (Load): the energy holds round the curve
            g.U += (vu + r.Vx) / 2 * dt; g.S += (vs + r.Vy) / 2 * dt;
            bool lip = Math.Abs(g.U) > p.LipU;
            if (lip) g.U = Geom2D.Sign(g.U) * p.LipU;
            Place(r, heading);
            r.MaxSpeed = Math.Max(r.MaxSpeed, r.Speed);
            r.Distance += r.Speed * dt;
            r.LandingShock = Math.Max(0, r.LandingShock - dt * 3);
            if (lip && r.Crashed <= 0) { PipeAir.OffLip(r, input); return; }
            if (Pop(r, dt, input)) return;
            if (g.S >= 0 && g.S <= p.Length) return;
            Leave(r);
            // straight on from the flat; off the end of a wall into the air
            var n = Collision.GroundNormalAt(r, r.X, r.Y, r.Z, Past);
            if (r.Vz > -(r.Vx * n[0] + r.Vy * n[1]) / Math.Max(0.2, n[2]) + OffEnd) r.LeaveSnow(LateAtOnce, Math.Abs(r.Lean) > 0.5);
        }

        /// <summary>Out of the pipe, if in one: the snow and the air read a yaw over the map.</summary>
        public static void Leave(Rider r)
        {
            var g = r.Pipe;
            if (g.Shape == null && g.Air == null) return;
            var f = g.Air != null ? PipeAir.Frame(r) : g.Shape.FrameAt(g.Shape.At(g.U));
            double board = f.ToMap(f.FromDrawn(r.BoardYaw));
            r.Heading += RiderMath.Wrap(f.ToMap(f.FromDrawn(r.Heading)) - r.Heading);
            r.BoardYaw = r.Heading + RiderMath.Wrap(board - r.Heading);
            g.Clear();
        }

        /// <summary>a pipe is cut and groomed every night: one packed snow, wall to wall, whatever the terrain says there</summary>
        internal static void Surface(Rider r, PipeShape p)
        {
            var s = r.Surface;
            s.Rock = s.Scree = s.Moguls = s.Shrub = s.Worn = 0; s.Groomed = 1;
            var flat = p.FrameAt(default);
            var n = RS.N;
            n[0] = flat.Nx; n[1] = flat.Ny; n[2] = flat.Nz;
            SnowConditions.snowAt(s, n, r.Z, r.SnowWorld, r.Snow);
        }

        /// <summary>
        /// The step's start on the sheet: gravity along the surface, the weight on the board, and the board's turn to its travel
        /// while it has too little weight for an edge to hold. Returns the weight the snow really carries (g).
        /// </summary>
        static double Load(Rider r, RideStep c, double dt)
        {
            var g = r.Pipe;
            var p = g.Shape;
            c.Hx = Math.Sin(r.Heading); c.Hy = Math.Cos(r.Heading); c.Lx = c.Hy; c.Ly = -c.Hx;
            c.Spd = Geom2D.Length(r.Vx, r.Vy);
            Ride.ReadSnow(r, c);
            var here = p.At(g.U);
            c.Ax = -G * p.CosPitch * Math.Sin(p.At(g.U + r.Vx * dt / 2).Wall);
            c.Ay = G * p.SinPitch;
            double load = p.CosPitch * Math.Cos(here.Wall) + here.Curve * r.Vx * r.Vx / G;
            double edge = Math.Min(p.Spec.Load, load);
            // the phases read the fall line in the normal's first two, and the weight on the snow in its third
            c.N[0] = c.Ax / G; c.N[1] = c.Ay / G; c.N[2] = edge;
            c.GripBase *= edge;
            double landed = (r.Steps - r.LandStep) * Tuning.Step; // under 0: from before a restart
            c.Weight = landed >= 0 && landed < Settle ? 0 : Math.Min(1, load);
            double along = r.Vx * c.Hx + r.Vy * c.Hy, aside = r.Vx * c.Lx + r.Vy * c.Ly;
            c.LineCheck = 0;
            c.LinePull = c.Spd > 0.3
                ? p.Spec.Follow * Math.Max(0, 1 - load) * (1 - r.BrakeAmt) * Math.Max(-1, Math.Min(1, along / FallLeadV)) * aside / c.Spd
                : 0;
            return load;
        }

        /// <summary>
        /// The base's friction on the snow, a share of the weight on it. The hill's drag has a flat friction, near enough where the
        /// weight is always about 1 g; in the curve it is up to 3.5 g, and near the lip almost none.
        /// </summary>
        static void Rub(Rider r, RideStep c, double dt, double load)
        {
            if (!(c.Spd > 0.01)) return;
            double k = Math.Min(r.Pipe.Shape.Spec.Mu * G * Math.Max(0, load - 1), c.Spd / dt) / c.Spd;
            c.Ax -= r.Vx * k; c.Ay -= r.Vy * k;
        }

        /// <summary>
        /// The squat's pump, Realistic only: standing up where the curve pushes back is work, and it goes into his speed; going
        /// down there costs the same. On the flat, or holding still, it is nothing. A held jump keeps his legs bent for its pop.
        /// </summary>
        static void Pump(Rider r, RideStep c, double dt, Input input)
        {
            if (r.SquatRate == 0 || input.JumpHeld || r.JumpMode == JumpMode.Arcade || !(c.Spd > 0.01)) return;
            var p = r.Pipe.Shape;
            double push = p.At(r.Pipe.U).Curve * r.Vx * r.Vx;
            double k = Math.Max(-push * p.Spec.Pump * r.SquatRate / (c.Spd * c.Spd), -1 / dt);
            c.Ax += r.Vx * k; c.Ay += r.Vy * k;
        }

        /// <summary>the jump off the snow into the pipe's air: up the wall just under the lip, else square off the snow</summary>
        static bool Pop(Rider r, double dt, Input input)
        {
            if (input.JumpReleased && r.JumpCharge > 0.1 && PipeAir.OffEarly(r)) return true;
            double vx = r.Vx, vy = r.Vy, climb = r.Vz;
            var n = r.Normal;
            if (!Jumps.Jump(r, dt, input, n, r.Z)) return false;
            // Arcade's slope kick works the climb out over the map, which on a wall loses most of it: the climb plus the
            // pop's own lift, read back from its push along the normal (never level where he climbs), is the least he gets
            if (climb > 0)
                r.Vz = Math.Max(r.Vz, climb + n[2] * ((r.Vx - vx) * n[0] + (r.Vy - vy) * n[1]) / (n[0] * n[0] + n[1] * n[1]));
            PipeAir.Off(r);
            return true;
        }

        static void ToSheet(Rider r)
        {
            var p = r.Pipe.Shape;
            var f = p.FrameAt(p.At(r.Pipe.U));
            double across = f.Across(r.Vx, r.Vy, r.Vz), down = f.Down(r.Vx, r.Vy, r.Vz);
            r.Vx = across; r.Vy = down;
            r.Heading = f.FromDrawn(r.Heading); r.BoardYaw = f.FromDrawn(r.BoardYaw); r.TravelYaw = f.FromDrawn(r.TravelYaw);
        }

        /// <summary>
        /// The rider from the sheet back into the world, at the pipe's place: true velocity, the wall's normal, and yaws as he is
        /// drawn, the heading the short way round from `heading`. The speed counts the way down the pipe over the map, as the
        /// snow does, so it reads the same at the ends, and the way up a wall in full.
        /// </summary>
        internal static void Place(Rider r, double heading)
        {
            var g = r.Pipe;
            var p = g.Shape;
            var c = p.At(g.U);
            var f = p.FrameAt(c);
            double across = r.Vx, down = r.Vy;
            p.Point(g.S, c.Across, c.Height, out r.X, out r.Y, out r.Z);
            f.Velocity(across, down, out r.Vx, out r.Vy, out r.Vz);
            r.Normal[0] = f.Nx; r.Normal[1] = f.Ny; r.Normal[2] = f.Nz;
            r.SlopeDeg = Math.Acos(f.Nz) / D2R;
            r.Speed = Geom2D.Length(across, down * p.CosPitch);
            double board = f.ToDrawn(r.BoardYaw);
            r.TravelYaw = f.ToDrawn(r.TravelYaw);
            r.Heading = heading + RiderMath.Wrap(f.ToDrawn(r.Heading) - heading);
            r.BoardYaw = r.Heading + RiderMath.Wrap(board - r.Heading);
        }
    }
}

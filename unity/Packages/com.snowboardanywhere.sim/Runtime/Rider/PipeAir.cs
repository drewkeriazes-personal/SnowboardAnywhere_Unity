using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>What <see cref="Tricks.Touch"/> is told of a landing in a pipe.</summary>
    internal readonly struct PipeTouch
    {
        /// <summary>the board along its travel on the snow: 1 straight on, 0 square across, -1 backwards</summary>
        public readonly double Along;
        /// <summary>what the speed into the snow counts for over the hill's, and the share of a clean landing's fixed cost</summary>
        public readonly double Hard, Cost;

        public PipeTouch(double along, double hard, double cost) { Along = along; Hard = hard; Cost = cost; }
    }

    /// <summary>
    /// The air out of a halfpipe, from its lip or its snow back to its snow or a deck. The rider turns a takeoff in at the lip so
    /// it comes back to the wall, and turns with his line in the air, so with no input he lands with the board along his travel;
    /// the player's spin and flip go on top. The heading and the landing are worked out on the pipe's sheet
    /// (<see cref="PipeRide"/>), since over the map the way up a wall and the way down it look almost the same. Unity-only.
    /// </summary>
    public static class PipeAir
    {
        /// <summary>a line that would turn him further than this comes down backwards instead (rad): within 10 deg of straight up</summary>
        const double FakieTurn = 160 * D2R;
        /// <summary>the least drop under the lip an air is aimed at (m), and the longest air looked ahead over (s)</summary>
        const double LeastDrop = 0.1, LookAhead = 10;

        static readonly double[] N = new double[3];

        /// <summary>Out over the lip: turned in as well as he is lined up, with the pop if jump is let go now.</summary>
        public static void OffLip(Rider r, Input input)
        {
            double wide = Wide(r);
            UpTheWall(r);
            r.LeaveSnow(LateAtOnce, Math.Abs(r.Lean) > 0.5);
            if (input.JumpReleased && r.JumpCharge > 0.1) Pop(r);
            else
            {
                // held through the lip: the hill's lip preload, handed back if the pop comes after all
                double flex = LipFlex * Math.Max(0, Math.Abs(r.Lean) - 0.5) / 0.5;
                var late = r.LatePop;
                late.Lift = LipPreload * Math.Max(r.JumpCharge, flex);
                late.Left = r.Pipe.Shape.Spec.Pop; late.Spent = true;
                r.Vz += late.Lift;
                if (!(late.Left > 0)) r.SpendJump();
            }
            Off(r);
            Aim(r, wide);
        }

        /// <summary>
        /// A pop just before the lip, up the wall instead of off it; it leaves the snow before the lip can throw him out, so it is
        /// always turned in. False too far under the lip.
        /// </summary>
        public static bool OffEarly(Rider r)
        {
            var g = r.Pipe;
            UpTheWall(r);
            var up = r.LatePop.N;
            double climb = r.Vx * up[0] + r.Vy * up[1] + r.Vz * up[2];
            if (!(g.Shape.LipU - Math.Abs(g.U) < climb * g.Shape.Spec.Pop)) return false;
            r.LeaveSnow(LateAtOnce, Math.Abs(r.Lean) > 0.5);
            Pop(r);
            Off(r);
            Aim(r, 0);
            return true;
        }

        /// <summary>From the pipe's snow into its air, at the velocity he has.</summary>
        public static void Off(Rider r)
        {
            var g = r.Pipe;
            g.Yaw = g.Shape.FrameAt(g.Shape.At(g.U)).FromDrawn(r.Heading);
            g.Air = g.Shape; g.Shape = null; g.Decked = g.DroppedIn = false;
            r.LateFrom = LateAtOnce; // a wall is built snow
            TurnWithLine(r);
        }

        /// <summary>
        /// Into the pipe's air over its lip from the deck side, at the velocity he has: not aimed, so how far down the wall he
        /// lands is his speed across the lip. The board keeps its angle to the lip and turns with his line from there.
        /// </summary>
        internal static void DropIn(Rider r, PipeShape p, in PipeFrame deck)
        {
            var g = r.Pipe;
            g.Air = p; g.Decked = false; g.DroppedIn = true;
            g.Yaw = deck.FromMap(r.Heading) - r.Spin;
            r.EndLatePop();
            r.LateFrom = LateAtOnce;
            TurnWithLine(r);
        }

        /// <summary>One step in the pipe's air, as <see cref="Jumps.AirStep"/>, then the landing when its snow comes up.</summary>
        public static void Step(Rider r, double dt, Input input)
        {
            var g = r.Pipe;
            var p = g.Air;
            var late = r.LatePop;
            if (late.Left > 0 && input.JumpReleased && r.JumpCharge > 0.1)
            {
                r.Vz -= late.Lift;
                Pop(r);
                if (g.Decked) TurnWithLine(r); else Aim(r, 0);
            }
            else Jumps.LatePopStep(r, dt, input);
            Jumps.Turn(r, dt, input);
            g.Yaw += g.Turn * dt;
            r.Vz -= G * dt;
            // the mean of the old and new speed: a flight that neither gains nor loses
            r.X += r.Vx * dt; r.Y += r.Vy * dt; r.Z += (r.Vz + G * dt / 2) * dt;
            r.AirTime += dt;
            if (Over(r, p, 0) <= 0) { Land(r, dt, input); return; }
            Pose(r);
            r.Speed = Geom2D.Length(r.Vx, r.Vy, r.Vz);
            p.Section(r.X, r.Y, r.Z, out double s, out double across, out _);
            if (s < 0 || s > p.Length || Math.Abs(across) > p.HalfWidth + (g.Decked ? PipeSnow.Deck : 0)) PipeRide.Leave(r);
        }

        /// <summary>the snow he is over as three directions: the wall's, or the deck's once that is where he is going</summary>
        internal static PipeFrame Frame(Rider r)
        {
            var g = r.Pipe;
            g.Air.Section(r.X, r.Y, r.Z, out _, out double across, out _);
            return g.Air.FrameAt(g.Decked ? default : g.Air.Under(across, out _));
        }

        /// <summary>
        /// How far off a good takeoff he is, 0 to 1: the board's angle off its travel, and the edge still set up the wall, which
        /// carves him out over the deck. Steer wound up for a spin is in the body, not the edge.
        /// </summary>
        static double Wide(Rider r)
        {
            if (r.JumpMode == JumpMode.Arcade) return 0;
            var g = r.Pipe;
            var f = g.Shape.FrameAt(g.Shape.At(g.U));
            double across = f.Across(r.Vx, r.Vy, r.Vz), down = f.Down(r.Vx, r.Vy, r.Vz);
            double slip = Math.Abs(RiderMath.Wrap(f.FromDrawn(r.BoardYaw) - Math.Atan2(across, down)));
            double off = Math.Min(slip, Math.PI - slip) + Math.Max(0, r.Edge * Geom2D.Sign(g.U)) * (1 - Math.Abs(r.SpinCharge));
            double aim = g.Shape.Spec.Aim;
            return Math.Clamp((off / D2R - aim) / Math.Max(1, aim), 0, 1);
        }

        /// <summary>the way up the wall here, for a pop at the lip (<see cref="LatePop.N"/>)</summary>
        static void UpTheWall(Rider r)
        {
            var g = r.Pipe;
            var up = r.LatePop.N;
            g.Shape.FrameAt(g.Shape.At(g.U)).Velocity(Geom2D.Sign(g.U), 0, out up[0], out up[1], out up[2]);
        }

        /// <summary>
        /// the pop along <see cref="LatePop.N"/>, on top of the climb he has, which Arcade's slope kick would work out over the map
        /// </summary>
        static void Pop(Rider r)
        {
            var up = r.LatePop.N;
            double vx = r.Vx, vy = r.Vy, vz = r.Vz;
            Jumps.Pop(r, up);
            r.Vz = vz + up[2] * ((r.Vx - vx) * up[0] + (r.Vy - vy) * up[1]) / (up[0] * up[0] + up[1] * up[1]);
        }

        /// <summary>
        /// Turns the takeoff in, its speed kept, so the flight meets the wall <see cref="PipeSpec.Drop"/> under the lip; `wide` is
        /// the share of the lip's own drift out over the deck left in it.
        /// </summary>
        static void Aim(Rider r, double wide)
        {
            var g = r.Pipe;
            var p = g.Air;
            Flight(r, out double across, out double height, out double vAcross, out double vUp, out double down);
            double speed = Geom2D.Length(vAcross, vUp), fall = G * p.CosPitch;
            double low = Math.Min(p.Spec.Wall, height) - Math.Max(LeastDrop, p.Spec.Drop);
            double time = (speed + Math.Sqrt(speed * speed + 2 * fall * (height - low))) / fall;
            int side = Geom2D.Sign(across);
            double aimed = (side * p.WallAt(low) - across) / time;
            vAcross = Math.Clamp(aimed + (vAcross - aimed) * wide, -speed, speed);
            vUp = Math.Sqrt(speed * speed - vAcross * vAcross);
            var flat = p.FrameAt(default);
            flat.Velocity(vAcross, down, out r.Vx, out r.Vy, out r.Vz);
            r.Vx += flat.Nx * vUp; r.Vy += flat.Ny * vUp; r.Vz += flat.Nz * vUp;
            if (wide > 0 && vAcross * side >= 0)
            {
                // over the deck: from here the board's yaw is on the deck, seen from above
                g.Yaw = flat.FromMap(Frame(r).ToMap(g.Yaw));
                g.Decked = true;
            }
            TurnWithLine(r);
        }

        /// <summary>where he is and how he moves over the cross-section, square to the hill</summary>
        static void Flight(Rider r, out double across, out double height, out double vAcross, out double vUp, out double down)
        {
            var p = r.Pipe.Air;
            var flat = p.FrameAt(default);
            p.Section(r.X, r.Y, r.Z, out _, out across, out height);
            down = flat.Down(r.Vx, r.Vy, r.Vz); vAcross = flat.Across(r.Vx, r.Vy, r.Vz);
            vUp = r.Vx * flat.Nx + r.Vy * flat.Ny + r.Vz * flat.Nz;
        }

        /// <summary>The steady turn that has the board along his travel, either way round, where this flight comes down.</summary>
        static void TurnWithLine(Rider r)
        {
            var g = r.Pipe;
            var p = g.Air;
            Flight(r, out double across, out double height, out double vAcross, out double vUp, out double down);
            double fall = G * p.CosPitch, t = 0, wall = 0;
            while (t < LookAhead)
            {
                t += Tuning.Step;
                var c = p.Under(across + vAcross * t, out _);
                wall = g.Decked ? 0 : c.Wall;
                if (height + vUp * t - fall * t * t / 2 <= c.Height) break;
            }
            double land = vAcross * Math.Cos(wall) + (vUp - fall * t) * Math.Sin(wall);
            double turn = RiderMath.Wrap(Math.Atan2(land, down + G * p.SinPitch * t) - g.Yaw);
            if (Math.Abs(turn) > FakieTurn && r.Discipline == Discipline.Board) turn = RiderMath.Wrap(turn + Math.PI);
            g.Turn = turn / t;
        }

        /// <summary>how high over the pipe's snow, or its deck, he was `ago` seconds back (m, square to the hill)</summary>
        static double Over(Rider r, PipeShape p, double ago)
        {
            p.Section(r.X - r.Vx * ago, r.Y - r.Vy * ago, r.Z - (r.Vz + G * ago / 2) * ago, out _, out double across, out double height);
            return height - p.Under(across, out _).Height;
        }

        /// <summary>the pipe's normal under him, and the yaws as he is drawn on it</summary>
        static void Pose(Rider r)
        {
            var g = r.Pipe;
            var f = Frame(r);
            r.Normal[0] = f.Nx; r.Normal[1] = f.Ny; r.Normal[2] = f.Nz;
            double turned = RiderMath.Wrap(f.ToDrawn(g.Yaw + r.Spin) - r.Heading);
            r.Heading += turned; r.BoardYaw += turned; r.TravelYaw += turned;
        }

        /// <summary>Down on the pipe's snow, taken back to the moment he met it: judged on it, and riding on from there.</summary>
        static void Land(Rider r, double dt, Input input)
        {
            var g = r.Pipe;
            var p = g.Air;
            double under = 0, over = dt;
            for (int i = 0; i < 24; i++)
            {
                double mid = (under + over) / 2;
                if (Over(r, p, mid) > 0) over = mid; else under = mid;
            }
            r.X -= r.Vx * over; r.Y -= r.Vy * over; r.Z -= (r.Vz + G * over / 2) * over; r.Vz += G * over;
            p.Section(r.X, r.Y, r.Z, out double s, out double across, out _);
            p.Under(across, out double u);
            var f = Frame(r);
            double vx = f.Across(r.Vx, r.Vy, r.Vz), vy = f.Down(r.Vx, r.Vy, r.Vz);
            double travel = Math.Atan2(vx, vy), yaw = g.Yaw + r.Spin;
            double along = Geom2D.Length(vx, vy) > 0.5 ? Math.Cos(yaw - travel) : 1;
            N[0] = f.Nx; N[1] = f.Ny; N[2] = f.Nz;
            r.OnGround = true; r.RockOn = false;
            r.EndLatePop();
            bool stance = r.Switch;
            var quality = Tricks.Touch(r, N, input, new PipeTouch(along, p.Spec.Hard, g.Decked ? 1 : p.Spec.Land));
            r.Vz = f.Climb(r.Vx, r.Vy); // the landing's cost came off the speed over the map
            if (r.Switch != stance) yaw += Math.PI;
            if (quality != LandingQuality.Clean) yaw = travel; // as Touch snaps the heading
            if (g.Decked || r.Crashed > 0)
            {
                r.Heading = r.BoardYaw = r.TravelYaw = f.ToMap(yaw);
                r.Speed = Geom2D.Length(r.Vx, r.Vy, r.Vz);
                g.Clear();
                return;
            }
            double heading = r.Heading;
            vx = f.Across(r.Vx, r.Vy, r.Vz); vy = f.Down(r.Vx, r.Vy, r.Vz);
            r.Vx = vx; r.Vy = vy;
            r.Heading = r.BoardYaw = r.TravelYaw = yaw;
            g.Clear();
            g.Shape = p; g.S = s; g.U = u;
            PipeRide.Place(r, heading);
        }
    }
}

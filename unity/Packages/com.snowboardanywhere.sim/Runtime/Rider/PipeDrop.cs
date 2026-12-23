using System;
using static SnowboardAnywhere.Sim.Tuning;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// Into a halfpipe off its deck. Deck and wall are one sheet of snow bent at the lip, so a rider rolling over it keeps his
    /// speed and his angle to the lip; the park's rule for a ramp (<see cref="Jumps.FollowGround"/>) reads the bend as a crease
    /// and takes nearly all of it. Over the lip in the air, off a hop or too fast to roll, is the pipe's air. Realistic only:
    /// Arcade drops in as it always has.
    /// </summary>
    public static class PipeDrop
    {
        /// <summary>how far over the deck an air starts at the least (m), as off the hill's lips: any lower he lands on the corner</summary>
        const double Clear = 0.02;

        /// <summary>Takes a rider who crosses a lip inward this step into the pipe, on its snow or in its air.</summary>
        public static void Step(Rider r, double dt, Input input)
        {
            if (r.Pipes == null || r.JumpMode == JumpMode.Arcade || r.InPipe || r.Pipe.Air != null) return;
            foreach (var p in r.Pipes)
            {
                p.Section(r.X, r.Y, r.Z, out double s, out double across, out double height);
                if (!(s >= 0 && s <= p.Length)) continue;
                var deck = p.FrameAt(default);
                int side = Geom2D.Sign(across);
                double inward = -side * deck.Across(r.Vx, r.Vy, r.Vz), step = inward * dt, off = Math.Abs(across) - p.HalfWidth;
                // a hop popped on the step before is already just inside
                if (!(inward > 0 && off < step && off >= -step)) continue;
                double over = height - p.Spec.Wall;
                if (over < -PipeRide.Near || r.OnGround && over > PipeRide.Near) continue;
                if (r.OnGround)
                {
                    if (input.JumpReleased && r.JumpCharge > 0.1) return; // off the deck first
                    r.Vz = deck.Climb(r.Vx, r.Vy);
                    if (inward <= p.Spec.Roll) { Roll(r, p, deck, s, side); return; }
                    r.LeaveSnow(LateAtOnce, Math.Abs(r.Lean) > 0.5);
                }
                r.Z += Math.Max(0, Clear - over);
                PipeAir.DropIn(r, p, deck);
                return;
            }
        }

        /// <summary>over the lip on the snow: what he had on the deck's side of the bend is what he has on the wall's</summary>
        static void Roll(Rider r, PipeShape p, in PipeFrame deck, double s, int side)
        {
            var g = r.Pipe;
            double heading = r.Heading, across = deck.Across(r.Vx, r.Vy, r.Vz), down = deck.Down(r.Vx, r.Vy, r.Vz);
            g.Shape = p; g.S = s; g.U = side * p.LipU;
            r.Vx = across; r.Vy = down;
            r.Heading = deck.FromMap(heading); r.BoardYaw = deck.FromMap(r.BoardYaw); r.TravelYaw = deck.FromMap(r.TravelYaw);
            PipeRide.Place(r, heading);
        }
    }
}

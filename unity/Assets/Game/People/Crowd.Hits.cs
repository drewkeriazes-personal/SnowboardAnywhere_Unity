using System;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People
{
    public sealed partial class CrowdRider
    {
        /// <summary>how long ago he was knocked down (s), how far over he is (0 up, 1 flat), and which way (+ to his left)</summary>
        public double DownFor, Fallen, FallSide;
        /// <summary>he was standing about when he was hit, and goes back to it</summary>
        internal bool Stood;
    }

    /// <summary>
    /// The player and a rider running into each other: by the speed they close at a brush, a stagger, or both of them down.
    /// </summary>
    public sealed partial class Crowd
    {
        /// <summary>two bodies touch at this distance (2 x Tuning.BodyR, about), within this height (m)</summary>
        public const double ContactM = 0.85, ContactDz = 1.5;
        /// <summary>closing this fast (m/s) is a stagger and no brush, and a fall: what a tree throws you at (Collision.Strike)</summary>
        public const double StaggerFrom = 3, FallFrom = 7;
        /// <summary>a brush keeps this much of the speed (Collision.RideCollide's graze), and a stagger</summary>
        public const double GrazeKeep = 0.85, StaggerKeep = 0.7;
        /// <summary>he stays down this long at least (s), and gets up once he slides slower than this (m/s)</summary>
        public const double DownS = 2.5, UpSpeed = 0.5;
        /// <summary>a body's friction on the snow (Tuning.CrashMuTumble), and the brake (m/s²) he digs in with after this long (s)</summary>
        const double SlideMu = 0.5, DigIn = 6, DigsAfter = 3;
        /// <summary>how long it takes to go over and to get up again (s)</summary>
        const double OverS = 0.3, UpS = 0.9;

        /// <summary>
        /// The player touching a rider: put back at contact distance, the speed they close at taken out. Slow, it is a brush; faster,
        /// both are checked hard; past FallFrom both go down, but the player only when it was he who rode into the other. Arcade
        /// only ever brushes.
        /// </summary>
        public static bool Bump(CrowdRider g, SimRider player)
        {
            if (!g.Grounded) return false;
            double dx = player.X - g.X, dy = player.Y - g.Y, d = Geom2D.Length(dx, dy);
            if (d >= ContactM || Math.Abs(player.Z - g.Z) >= ContactDz) return false;
            double nx = d > 1e-4 ? dx / d : g.Hy, ny = d > 1e-4 ? dy / d : -g.Hx;
            player.X = g.X + nx * ContactM;
            player.Y = g.Y + ny * ContactM;
            double his = -(player.Vx * nx + player.Vy * ny), others = g.Vx * nx + g.Vy * ny, closing = his + others;
            bool hard = player.JumpMode == JumpMode.Real && !player.IsOnFoot && closing >= StaggerFrom;
            // a park rider keeps his feet: slowed on a run-in he would come down on the knuckle
            bool falls = hard && closing >= FallFrom && g.Park == null;
            if (closing > 0)
            {
                double share = falls ? 0.5 : 1, keep = hard ? StaggerKeep : GrazeKeep;
                player.Vx = (player.Vx + share * closing * nx) * keep;
                player.Vy = (player.Vy + share * closing * ny) * keep;
                player.HitSpeed = Math.Max(player.HitSpeed, closing);
                bool down = hard && closing >= FallFrom && his >= others && player.Crashed <= 0;
                player.LastHit = down ? "rider" : "graze";
                if (down) player.Crash(1.2, 0);
            }
            double side = nx * g.Hy - ny * g.Hx; // + when the player is on its right
            if (falls) KnockDown(g, closing / 2 * nx, closing / 2 * ny, side);
            if (g.State == CrowdState.Down || (g.Park != null && g.Park.Committed)) return true;
            g.Speed *= hard ? 0.3 : 0.5;
            g.AsideTarget = Math.Max(-AsideMax, Math.Min(AsideMax, g.Aside - Math.Sign(side == 0 ? 1 : side) * 2));
            return true;
        }

        /// <summary>over he goes, away from who hit him, with what that took off his speed gone</summary>
        static void KnockDown(CrowdRider g, double lostX, double lostY, double side)
        {
            g.Vx -= lostX;
            g.Vy -= lostY;
            g.DownFor = 0;
            if (g.State == CrowdState.Down) return;
            g.Stood = g.State == CrowdState.Stand;
            g.State = CrowdState.Down;
            g.FallSide = side < 0 ? -1 : 1;
            g.Lean = g.Turned = 0;
        }

        /// <summary>down: he slides on the snow as a body does, lies a moment, gets up and rides on</summary>
        void Tumble(CrowdRider g, double dt)
        {
            g.DownFor += dt;
            double vx = g.Vx + G * g.Nz * g.Nx * dt, vy = g.Vy + G * g.Nz * g.Ny * dt, v = Geom2D.Length(vx, vy);
            double slowed = (SlideMu * G * g.Nz + (g.DownFor > DigsAfter ? DigIn : 0)) * dt;
            double keep = v > 1e-6 ? Math.Max(0, v - slowed) / v : 0;
            g.Vx = vx * keep;
            g.Vy = vy * keep;
            g.X += g.Vx * dt;
            g.Y += g.Vy * dt;
            var hit = _collider == null || double.IsNaN(g.Z) ? null : _collider.resolve(g.X, g.Y, g.Z, Tuning.BodyR);
            if (hit != null)
            {
                (g.X, g.Y) = (hit.x, hit.y);
                g.Vx = g.Vy = 0;
            }
            g.Speed = Geom2D.Length(g.Vx, g.Vy);
            g.Line.At(g.S, out _, out _, out double tx, out double ty);
            g.S += Math.Max(0, g.Vx * tx + g.Vy * ty) * dt;
            Ground(g);
            bool up = g.DownFor > DownS && g.Speed < UpSpeed;
            g.Fallen = up ? Math.Max(0, g.Fallen - dt / UpS) : Math.Min(1, g.Fallen + dt / OverS);
            if (g.Fallen > 0) return;
            g.State = g.Stood ? CrowdState.Stand : CrowdState.Ride;
            g.Vx = g.Vy = g.Speed = g.Aside = g.AsideTarget = g.Spread = 0;
            // where he slid to, his place at the line's end may be behind him
            g.Stopping = false;
            g.Ending = null;
        }
    }
}

using System;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>how the player and one of the three met: not at all, the other throwing himself clear, a shove, or both of them down</summary>
    public enum MateTouch { None, Bail, Shove, Down }

    /// <summary>
    /// The player and one of the three touching. A player who held his line is never touched: the other misjudged it, and goes down
    /// himself. One who swerved into him gets a shove shared out by weight, with lost speed and a stagger, and both go down when it
    /// was hard. Nothing of the player is read into his ride, or changed, without a swerve and a touch.
    /// </summary>
    public sealed class MateHits
    {
        /// <summary>closing faster than this (m/s) is hard: Collision.RideCollide's own line between a graze and a fall is 7 head on</summary>
        const double Hard = 7;
        const double PlayerWeight = 85, Bounce = 0.2;
        /// <summary>what each keeps of his speed in a shove, and the stagger it gives (Rider.LandingShock)</summary>
        const double Keeps = 0.8, Stagger = 0.5;
        /// <summary>how long a fall lasts at least (s), and after a touch how long until the next can count (s)</summary>
        const double FallS = 1.2, Apart = 0.6;

        double _apart;

        /// <summary>each live frame, before any touch is looked for</summary>
        public void Step(double dt) => _apart -= dt;

        public MateTouch Touch(MateRider mate, SimRider player)
        {
            var m = mate.Body;
            double dx = m.X - player.X, dy = m.Y - player.Y, d = Geom2D.Length(dx, dy);
            if (_apart > 0 || d >= Crowd.ContactM || Math.Abs(m.Z - player.Z) >= Crowd.ContactDz) return MateTouch.None;
            if (player.Crashed > 0 || m.Crashed > 0) return MateTouch.None;
            double nx = d > 1e-4 ? dx / d : Math.Cos(player.Heading), ny = d > 1e-4 ? dy / d : -Math.Sin(player.Heading);
            double closing = (player.Vx - m.Vx) * nx + (player.Vy - m.Vy) * ny;
            if (!mate.Swerved)
            {
                _apart = Apart;
                Clear(m, player, nx, ny);
                m.Crash(FallS);
                return MateTouch.Bail;
            }
            if (closing <= 0) return MateTouch.None;
            _apart = Apart;
            Push(mate, player, nx, ny, closing);
            player.LastHit = "graze";
            player.HitSpeed = Math.Max(player.HitSpeed, closing);
            if (closing <= Hard) return MateTouch.Shove;
            player.Crash(FallS);
            m.Crash(FallS);
            return MateTouch.Down;
        }

        static void Clear(SimRider m, SimRider p, double nx, double ny)
        {
            m.X = p.X + nx * Crowd.ContactM;
            m.Y = p.Y + ny * Crowd.ContactM;
        }

        static void Push(MateRider mate, SimRider p, double nx, double ny, double closing)
        {
            var m = mate.Body;
            double wm = mate.Style.Weight, hit = (1 + Bounce) * closing / (1 / PlayerWeight + 1 / wm);
            double his = hit / PlayerWeight, theirs = hit / wm;
            p.Vx = (p.Vx - nx * his) * Keeps;
            p.Vy = (p.Vy - ny * his) * Keeps;
            Settle(p);
            m.Vx = (m.Vx + nx * theirs) * Keeps;
            m.Vy = (m.Vy + ny * theirs) * Keeps;
            Clear(m, p, nx, ny);
            p.LandingShock = Math.Max(p.LandingShock, Stagger);
            m.LandingShock = Math.Max(m.LandingShock, Stagger);
        }

        /// <summary>
        /// a shove never leaves him sliding sideways fast enough to catch an edge (Tuning.CatchDrift), which would be a fall by chance
        /// </summary>
        static void Settle(SimRider p)
        {
            double lx = Math.Cos(p.Heading), ly = -Math.Sin(p.Heading), side = p.Vx * lx + p.Vy * ly;
            double over = Math.Abs(side) - Tuning.CatchDrift;
            if (over <= 0) return;
            p.Vx -= Math.Sign(side) * over * lx;
            p.Vy -= Math.Sign(side) * over * ly;
        }
    }
}

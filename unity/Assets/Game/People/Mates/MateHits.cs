using System;
using SnowboardAnywhere.Sim;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>how the player and one of the three met: not at all, a shove, or both of them down</summary>
    public enum MateTouch { None, Shove, Down }

    /// <summary>
    /// The player and one of the three touching: a shove shared out by weight, with lost speed and a stagger. Both go down only
    /// when it was hard and the player's own doing: he turned into him, or ran into him from behind. Nothing of the player is
    /// touched, or changed, without a touch.
    /// </summary>
    public sealed class MateHits
    {
        /// <summary>closing faster than this (m/s) is hard: Collision.RideCollide's own line between a graze and a fall is 7 head on</summary>
        const double Hard = 7;
        /// <summary>the share of the closing speed that has to be the player's for it to be his doing</summary>
        const double HisShare = 0.5;
        const double PlayerWeight = 85, Bounce = 0.2;
        /// <summary>what each keeps of his speed in a shove, and the stagger it gives (Rider.LandingShock)</summary>
        const double Keeps = 0.8, Stagger = 0.5;
        /// <summary>after a touch the same two do not touch again for this long (s)</summary>
        const double Apart = 0.6;
        /// <summary>the player's way this long ago (s) is what he would have gone on doing</summary>
        const double Ago = 0.8, NoteS = 0.1;
        const int Notes = 8;

        readonly double[] _vx = new double[Notes], _vy = new double[Notes];
        int _noted;
        double _noteIn, _apart;

        /// <summary>each live frame, before any touch is looked for</summary>
        public void Note(double dt, SimRider player)
        {
            _apart -= dt;
            _noteIn -= dt;
            if (_noteIn > 0) return;
            _noteIn = NoteS;
            _vx[_noted % Notes] = player.Vx;
            _vy[_noted++ % Notes] = player.Vy;
        }

        public void Forget() => _noted = 0;

        public MateTouch Touch(MateRider mate, SimRider player)
        {
            var m = mate.Body;
            double dx = m.X - player.X, dy = m.Y - player.Y, d = Geom2D.Length(dx, dy);
            if (_apart > 0 || d >= Crowd.ContactM || Math.Abs(m.Z - player.Z) >= Crowd.ContactDz) return MateTouch.None;
            if (player.Crashed > 0 || m.Crashed > 0) return MateTouch.None;
            _apart = Apart;
            double nx = d > 1e-4 ? dx / d : Math.Cos(player.Heading), ny = d > 1e-4 ? dy / d : -Math.Sin(player.Heading);
            double closing = (player.Vx - m.Vx) * nx + (player.Vy - m.Vy) * ny;
            if (closing <= 0) return MateTouch.None;
            bool down = closing > Hard && HisDoing(player, m, nx, ny, closing);
            Push(mate, player, nx, ny, closing);
            player.LastHit = "graze";
            player.HitSpeed = Math.Max(player.HitSpeed, closing);
            if (!down) return MateTouch.Shove;
            player.Crash(1.2);
            m.Crash(1.2);
            return MateTouch.Down;
        }

        /// <summary>
        /// Most of the closing speed is his: what he turned into the other since a moment ago, or, with the other in front of him,
        /// how much faster he came up
        /// </summary>
        bool HisDoing(SimRider p, SimRider m, double nx, double ny, double closing)
        {
            double was = 0;
            if (_noted > 0)
            {
                int i = (_noted > (int)(Ago / NoteS) - 1 ? _noted - (int)(Ago / NoteS) + Notes : 0) % Notes;
                was = (p.Vx - _vx[i]) * nx + (p.Vy - _vy[i]) * ny;
            }
            double v = Geom2D.Length(p.Vx, p.Vy);
            bool inFront = v > 1 && (nx * p.Vx + ny * p.Vy) / v > 0.7;
            double up = inFront ? v - (m.Vx * p.Vx + m.Vy * p.Vy) / v : 0;
            return Math.Max(was, up) >= HisShare * closing;
        }

        static void Push(MateRider mate, SimRider p, double nx, double ny, double closing)
        {
            var m = mate.Body;
            double wm = mate.Style.Weight, hit = (1 + Bounce) * closing / (1 / PlayerWeight + 1 / wm);
            double his = hit / PlayerWeight, theirs = hit / wm;
            p.Vx = p.Vx * Keeps - nx * his * Keeps;
            p.Vy = p.Vy * Keeps - ny * his * Keeps;
            Settle(p);
            m.Vx = (m.Vx + nx * theirs) * Keeps;
            m.Vy = (m.Vy + ny * theirs) * Keeps;
            m.X = p.X + nx * Crowd.ContactM;
            m.Y = p.Y + ny * Crowd.ContactM;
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

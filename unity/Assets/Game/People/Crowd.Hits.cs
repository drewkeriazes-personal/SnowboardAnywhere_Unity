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
        public bool Stood;
        /// <summary>the player has hit him and is not clear of him yet: one hit, however many frames it lasts</summary>
        internal bool Touched;
    }

    /// <summary>
    /// The player and a rider running into each other: by the speed they close at a brush, a stagger, or both of them down.
    /// </summary>
    public sealed partial class Crowd
    {
        /// <summary>two bodies touch at this distance (2 x Tuning.BodyR, about), within this height (m)</summary>
        public const double ContactM = 0.85, ContactDz = 1.5;
        /// <summary>closing this fast (m/s) is a stagger and no brush, and a fall: as a tree's (Collision.Strike)</summary>
        public const double StaggerFrom = 3, FallFrom = 7;
        /// <summary>a brush keeps this much of the speed (Collision.RideCollide's graze), and a stagger</summary>
        public const double GrazeKeep = 0.85, StaggerKeep = 0.7;
        /// <summary>and what the other keeps of his</summary>
        const double TouchedKeep = 0.5, ShovedKeep = 0.3;
        /// <summary>he stays down this long at least (s), and gets up once he slides slower than this (m/s)</summary>
        public const double DownS = 2.5, UpSpeed = 0.5;
        /// <summary>a body's friction on the snow (Tuning.CrashMuTumble), and the brake (m/s²) he digs in with after this long (s)</summary>
        const double SlideMu = 0.5, DigIn = 6, DigsAfter = 3;
        /// <summary>how long it takes to go over and to get up again (s)</summary>
        const double OverS = 0.3, UpS = 0.9;
        /// <summary>his lean and the way he was turned go by this much of what is left a second</summary>
        const double Limp = 8;

        /// <summary>nobody falls this soon (s) after the player is put somewhere: a rewind, a teleport, off a lift</summary>
        public const double GraceS = 1.5;
        /// <summary>a fall takes this share of the speed between them straight on: past it a trunk only grazes him too</summary>
        const double Square = 0.5;
        /// <summary>over a rider lying down this much room is enough (m), and this far from touching they are clear (m)</summary>
        const double LyingDz = 0.5, ClearBy = 0.2;
        /// <summary>the jolt (Rider.LandingShock) of the lightest and the hardest stagger</summary>
        const double JoltFrom = 0.25, JoltTo = 0.6;

        /// <summary>no falls, only staggers: a run on the clock or a chase is not lost to who happened to be on the hill</summary>
        public bool Gentle { get; set; }
        /// <summary>somebody was knocked down</summary>
        public Action<CrowdRider> Fell;
        /// <summary>how long the player has been riding since he was last put somewhere (s)</summary>
        double _riding;

        void Meet(CrowdRider g, SimRider player, double dt)
        {
            bool up = g.State != CrowdState.Down;
            Bump(g, player, dt, !Gentle && _riding > GraceS);
            if (up && g.State == CrowdState.Down) Fell?.Invoke(g);
        }

        /// <summary>
        /// The player touching a rider in the last `dt` s: put back at contact distance, the speed they close at taken out. Slow, it is
        /// a brush; faster, both are checked hard; square on past FallFrom both go down (with `falls`), but the player only when it
        /// was he who rode into the other. Arcade only ever brushes.
        /// </summary>
        public static bool Bump(CrowdRider g, SimRider player, double dt = 0, bool falls = true)
        {
            if (!g.Grounded) return false;
            double dx = player.X - g.X, dy = player.Y - g.Y, vx = player.Vx - g.Vx, vy = player.Vy - g.Vy;
            double ago = Touch(dx, dy, vx, vy, dt), tall = ContactDz + (LyingDz - ContactDz) * g.Fallen;
            if (double.IsNaN(ago) || Math.Abs(player.Z - g.Z) >= tall)
            {
                if (Geom2D.Length(dx, dy) > ContactM + ClearBy) g.Touched = false;
                return false;
            }
            bool first = !g.Touched;
            g.Touched = true;
            // the way they met, and since then he has slid on past
            double nx = dx - vx * ago, ny = dy - vy * ago, d = Geom2D.Length(nx, ny);
            (nx, ny) = d > 1e-4 ? (nx / d, ny / d) : (g.Hy, -g.Hx);
            double his = -(player.Vx * nx + player.Vy * ny), others = g.Vx * nx + g.Vy * ny, closing = his + others;
            player.X = g.X + nx * ContactM + (vx + closing * nx) * ago;
            player.Y = g.Y + ny * ContactM + (vy + closing * ny) * ago;

            bool hard = first && player.JumpMode == JumpMode.Real && !player.IsOnFoot && closing >= StaggerFrom, hisDoing = his >= others;
            // a park rider keeps his feet: lying on a landing he would be under the next one down
            bool fall = hard && falls && closing >= FallFrom && closing >= Square * Geom2D.Length(vx, vy) && g.Park == null;
            if (closing > 0)
            {
                double share = fall ? 0.5 : 1, keep = !first ? 1 : hard && hisDoing ? StaggerKeep : GrazeKeep;
                player.Vx = (player.Vx + share * closing * nx) * keep;
                player.Vy = (player.Vy + share * closing * ny) * keep;
                if (first) Jar(player, closing, hard, fall && hisDoing);
            }
            double side = nx * g.Hy - ny * g.Hx; // + when the player is on its right
            if (fall) KnockDown(g, closing / 2 * nx, closing / 2 * ny, side);
            if (g.State == CrowdState.Down || (g.Park != null && g.Park.Committed)) return true;
            g.Speed *= hard ? ShovedKeep : TouchedKeep;
            g.AsideTarget = Math.Max(-AsideMax, Math.Min(AsideMax, g.Aside - Math.Sign(side == 0 ? 1 : side) * 2));
            return true;
        }

        /// <summary>
        /// how long ago (s, up to `dt`) two bodies now (dx, dy) apart and passing at (vx, vy) first touched; NaN: they have not. Looked
        /// for along the way and not only where the frame ends, so a hit is as hard at any frame rate and nobody rides through anybody
        /// </summary>
        static double Touch(double dx, double dy, double vx, double vy, double dt)
        {
            double v2 = vx * vx + vy * vy, apart = dx * dx + dy * dy - ContactM * ContactM, along = dx * vx + dy * vy;
            if (v2 < 1e-9) return apart < 0 ? 0 : double.NaN;
            double root = along * along - v2 * apart;
            double ago = root < 0 ? double.NaN : (along + Math.Sqrt(root)) / v2;
            if (apart < 0) return Math.Min(ago, dt);
            return ago > 0 && ago <= dt ? ago : double.NaN; // else not yet, or on his way out already
        }

        /// <summary>what the player feels and hears of it: a thump, a jolt as hard as the hit, or down he goes</summary>
        static void Jar(SimRider player, double closing, bool hard, bool down)
        {
            down &= player.Crashed <= 0;
            player.HitSpeed = Math.Max(player.HitSpeed, closing);
            player.LastHit = down ? "rider" : "graze";
            if (down) player.Crash(1.2, 0); // as off a wall: the hit itself has taken the speed
            else if (hard && player.OnGround && player.Crashed <= 0)
                player.LandingShock = Math.Max(player.LandingShock,
                    JoltFrom + (JoltTo - JoltFrom) * Geom2D.SmoothStep(closing, StaggerFrom, FallFrom));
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
            g.Bound = null; // he may slide past the way into the park he was bound for
        }

        /// <summary>down: he slides on the snow as a body does, lies a moment, gets up and rides on</summary>
        void Tumble(CrowdRider g, double dt)
        {
            g.DownFor += dt;
            double left = Math.Exp(-Limp * dt);
            g.Lean *= left;
            g.Turned *= left;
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
            g.Vx = g.Vy = g.Speed = g.Aside = g.AsideTarget = g.Spread = g.Lean = g.Turned = 0;
            // where he slid to, his place at the line's end may be behind him
            g.Stopping = false;
            g.Ending = null;
        }
    }
}

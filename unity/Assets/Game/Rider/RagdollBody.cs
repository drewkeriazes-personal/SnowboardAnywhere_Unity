using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-046 (U-62): the crash ragdoll's particles (TS world/Ragdoll.ts), a light Verlet body. One particle per rig
    /// joint plus the top of the head (19), held together by the bone lengths and a few braces that keep the torso and
    /// pelvis rigid, with fold limits on the knees and elbows. Seeded from the posed joints and the rider's velocity, with
    /// a random tumble. Particles collide with the snow (the sim's ground, with the sim's body-on-snow friction) and the
    /// pelvis, chest, head and feet with trunks, rocks and walls (the sim's collider); the whole body is pulled toward the
    /// sim's crash position, so the rider gets up where the sim is. RiderRagdoll turns the bones to follow it.
    ///
    /// Plain C# in double precision and in three.js's frame (x east, y up, z = -north), as TS, so the numbers carry over
    /// and dotnet/SnowboardAnywhere.Rider.Tests checks it against the TS ragdoll. Particle indices are RiderRig.B's.
    /// Allocates nothing per step.
    /// </summary>
    public sealed class RagdollBody
    {
        const double STEP = 1.0 / 120, G = 9.81, DAMP = 0.995;
        /// <summary>FEAT-288: the friction until the sim gives its own (Rider.CrashMu)</summary>
        const double DEFAULT_MU = 0.3;
        /// <summary>pull of the whole body toward the sim's crash position (1/s)</summary>
        const double TETHER = 2.5;
        const int ITER = 8;
        /// <summary>Collider.resolve tests a 1.5 m body span from the z it is given; half of it centres the span on the particle</summary>
        const double COLLIDE_HALF_SPAN = 0.75;

        public const int N = 19, HEAD_TOP = 18;
        const int HIPS = 0, SPINE = 1, SPINE2 = 3, NECK = 4, HEAD = 5, L_ARM = 6, L_FORE = 7, L_HAND = 8, R_ARM = 9, R_FORE = 10,
            R_HAND = 11, L_UP = 12, L_LEG = 13, L_FOOT = 14, R_UP = 15, R_LEG = 16, R_FOOT = 17;
        /// <summary>each bone's parent (RiderRig's tree), -1 for the pelvis</summary>
        static readonly int[] Parent = { -1, 0, 1, 2, 3, 4, 3, 6, 7, 3, 9, 10, 0, 12, 13, 0, 15, 16 };
        /// <summary>extra rigid braces: pelvis, chest, and pelvis to chest corners</summary>
        static readonly int[] Braces = { L_UP, R_UP, L_ARM, R_ARM, L_ARM, SPINE, R_ARM, SPINE, L_UP, SPINE2, R_UP, SPINE2,
            L_ARM, L_UP, R_ARM, R_UP, HIPS, NECK, SPINE2, HEAD };
        /// <summary>limbs fold but not past this share of their straight length: [root, middle, end] and the share</summary>
        static readonly int[] Fold = { L_UP, L_LEG, L_FOOT, R_UP, R_LEG, R_FOOT, L_ARM, L_FORE, L_HAND, R_ARM, R_FORE, R_HAND };
        static readonly double[] FoldK = { 0.35, 0.35, 0.3, 0.3 };
        const int LINKS = 17 + 1 + 10 + 4;

        /// <summary>particle radius (m) for the ground: the head and hips are bulkier</summary>
        public static double Radius(int i) => i == HEAD_TOP || i == HEAD ? 0.12 : i == HIPS ? 0.14 : 0.07;

        public bool active;
        /// <summary>particle positions (three.js frame, pack metres)</summary>
        public readonly double[] px = new double[N], py = new double[N], pz = new double[N];
        readonly double[] ox = new double[N], oy = new double[N], oz = new double[N];
        readonly int[] la = new int[LINKS], lb = new int[LINKS];
        readonly double[] rest = new double[LINKS];
        readonly bool[] minOnly = new bool[LINKS];
        int links;
        double acc, mu = DEFAULT_MU;
        /// <summary>particles that have taken this step's friction already</summary>
        readonly bool[] rubbed = new bool[N];
        /// <summary>the most speed off the snow a particle keeps from a step's push out of it (m a step)</summary>
        const double BOUNCE = 0.02;
        /// <summary>halvings to find how far a particle is into a wall</summary>
        const int WALL_CUTS = 10;
        readonly double[] normal = new double[3];
        IGround ground;
        ICollider collider;

        /// <summary>
        /// Start from the posed joints (`joints`, N x 3 in three.js's frame) moving at `vel`, with a tumble from two draws
        /// of `random` (TS Math.random: the axis's swing, then the spin's sign). `fall`: a horizontal direction (x, z) to
        /// topple toward (FEAT-140 a press over its loaded end, FEAT-148 a washout to the inside), or both 0 for random.
        /// </summary>
        public void Start(double[] joints, double vx, double vy, double vz, double fallX, double fallZ, Func<double> random,
            IGround ground, ICollider collider)
        {
            this.ground = ground; this.collider = collider;
            for (int i = 0; i < N; i++) { px[i] = joints[3 * i]; py[i] = joints[3 * i + 1]; pz[i] = joints[3 * i + 2]; }
            // tumble: a spin about a horizontal axis across the travel, faster at speed
            double spd = Math.Sqrt(vx * vx + vy * vy + vz * vz);
            double ax = vz, az = -vx;
            if (ax * ax + az * az < 1e-6) { ax = 1; az = 0; }
            double al = Math.Sqrt(ax * ax + az * az);
            ax /= al; az /= al;
            double sw = (random() - 0.5) * 0.8, c = Math.Cos(sw), s = Math.Sin(sw);
            (ax, az) = (ax * c + az * s, -ax * s + az * c); // about +y
            double w = Math.Min(6, 1.5 + spd * 0.25) * (random() < 0.5 ? 1 : -1);
            // the top of the body moves along w (r x axis) for r up, so an axis of fall x up topples it toward `fall`
            if (fallX != 0 || fallZ != 0)
            {
                ax = -fallZ; az = fallX;
                al = Math.Sqrt(ax * ax + az * az); ax /= al; az /= al;
                w = Math.Max(3, Math.Abs(w));
            }
            double cx = px[HIPS], cy = py[HIPS], cz = pz[HIPS];
            for (int i = 0; i < N; i++)
            {
                double rx = px[i] - cx, ry = py[i] - cy, rz = pz[i] - cz;
                // r x axis (axis.y is 0), times w
                double tx = ry * az * w, ty = (rz * ax - rx * az) * w, tz = -ry * ax * w;
                ox[i] = px[i] - vx * STEP - tx * STEP; oy[i] = py[i] - vy * STEP - ty * STEP; oz[i] = pz[i] - vz * STEP - tz * STEP;
            }
            // constraints at the seeded lengths: bones, the head top, braces and fold limits
            links = 0;
            for (int i = 1; i < Parent.Length; i++) Link(Parent[i], i, Dist(Parent[i], i), false);
            Link(HEAD, HEAD_TOP, Dist(HEAD, HEAD_TOP), false);
            for (int i = 0; i < Braces.Length; i += 2) Link(Braces[i], Braces[i + 1], Dist(Braces[i], Braces[i + 1]), false);
            for (int i = 0; i < Fold.Length; i += 3)
            {
                int a = Fold[i], m = Fold[i + 1], b = Fold[i + 2];
                Link(a, b, (Dist(a, m) + Dist(m, b)) * FoldK[i / 3], true);
            }
            acc = 0;
            active = true;
        }

        double Dist(int a, int b)
        {
            double dx = px[a] - px[b], dy = py[a] - py[b], dz = pz[a] - pz[b];
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        void Link(int a, int b, double r, bool min)
        {
            la[links] = a; lb[links] = b; rest[links] = r; minOnly[links] = min; links++;
        }

        /// <summary>Step the particles toward the sim's crash position (`tx`, `ty`, `tz`, three.js) with the sim's friction `mu`.</summary>
        public void Step(double dt, double tx, double ty, double tz, double mu)
        {
            this.mu = mu;
            acc += Math.Min(dt, 0.1);
            while (acc >= STEP) { acc -= STEP; Tick(tx, tz); }
        }

        void Tick(double tx, double tz)
        {
            double pullX = (tx - px[HIPS]) * TETHER * STEP, pullZ = (tz - pz[HIPS]) * TETHER * STEP;
            Array.Clear(rubbed, 0, N);
            for (int i = 0; i < N; i++)
            {
                double vx = (px[i] - ox[i]) * DAMP, vy = (py[i] - oy[i]) * DAMP, vz = (pz[i] - oz[i]) * DAMP;
                ox[i] = px[i]; oy[i] = py[i]; oz[i] = pz[i];
                px[i] += vx + pullX; py[i] += vy - G * STEP * STEP; pz[i] += vz + pullZ;
            }
            for (int it = 0; it < ITER; it++)
            {
                for (int l = 0; l < links; l++)
                {
                    int a = la[l], b = lb[l];
                    double dx = px[b] - px[a], dy = py[b] - py[a], dz = pz[b] - pz[a];
                    double d = Geom2D.Length(dx, dy, dz);
                    if (d == 0) d = 1e-6;
                    if (minOnly[l] && d >= rest[l]) continue;
                    double k = (d - rest[l]) / d * 0.5;
                    px[a] += dx * k; py[a] += dy * k; pz[a] += dz * k;
                    px[b] -= dx * k; py[b] -= dy * k; pz[b] -= dz * k;
                }
                Collide(tx, tz);
            }
        }

        /// <summary>
        /// A particle `deep` m under the snow over it, but nearer its face than that (a pipe's wall): put out through the face,
        /// square to it. Straight up, as on a hill, would throw the body to the top of the wall. The way out is down the slope,
        /// or, inside the wall past its lip, where the snow on top is flat, toward the sim's body. False on a slope under 45 deg.
        /// </summary>
        bool OutOfWall(int i, double deep, double radius, double fric, double tx, double tz)
        {
            double foot = py[i] - radius;
            ground.groundNormal(px[i], -pz[i], normal);
            double dx = normal[0], dz = -normal[1], l = Geom2D.Length(dx, dz);
            if (l < Math.Sqrt(0.5)) { dx = tx - px[i]; dz = tz - pz[i]; l = Geom2D.Length(dx, dz); }
            if (l < 1e-6) return false;
            dx /= l; dz /= l;
            if (ground.groundHeight(px[i] + dx * deep, -(pz[i] + dz * deep)) >= foot) return false;
            double inside = 0, outside = deep;
            for (int k = 0; k < WALL_CUTS; k++)
            {
                double mid = (inside + outside) / 2;
                if (ground.groundHeight(px[i] + dx * mid, -(pz[i] + dz * mid)) >= foot) inside = mid; else outside = mid;
            }
            // the face runs from `outside` level with him to `deep` over him: the short way to it is square to that line
            double h = Geom2D.Length(outside, deep), across = deep / h, up = outside / h, push = outside * across;
            double nx = dx * across, nz = dz * across;
            px[i] += nx * push; py[i] += up * push; pz[i] += nz * push;
            double vx = px[i] - ox[i], vy = py[i] - oy[i], vz = pz[i] - oz[i], off = vx * nx + vy * up + vz * nz;
            vx -= off * nx; vy -= off * up; vz -= off * nz;
            double s = Geom2D.Length(vx, vy, vz), keep = rubbed[i] || s < 1e-9 ? 1 : Math.Max(0, s - fric) / s;
            rubbed[i] = true;
            off = Math.Min(off, BOUNCE);
            ox[i] = px[i] - vx * keep - nx * off; oy[i] = py[i] - vy * keep - up * off; oz[i] = pz[i] - vz * keep - nz * off;
            return true;
        }

        void Collide(double tx, double tz)
        {
            double fric = mu * G * STEP * STEP;
            for (int i = 0; i < N; i++)
            {
                double r = Radius(i);
                double g = ground.groundHeight(px[i], -pz[i]) + r;
                if (py[i] < g && !OutOfWall(i, g - py[i], r, fric, tx, tz))
                {
                    py[i] = g;
                    // friction: the slide along the snow loses mu g STEP of speed (as displacement per step), never past a stop;
                    // Collide runs ITER times a step, so it is taken once, at the particle's first touch
                    double sx = px[i] - ox[i], sz = pz[i] - oz[i], s = Geom2D.Length(sx, sz);
                    double keep = rubbed[i] ? 1 : s > 1e-9 ? Math.Max(0, s - fric) / s : 0;
                    rubbed[i] = true;
                    ox[i] = px[i] - sx * keep; oz[i] = pz[i] - sz * keep;
                    if (oy[i] < py[i] - BOUNCE) oy[i] = py[i] - BOUNCE; // a little bounce, no more
                }
                if (collider != null && (i == HIPS || i == HEAD || i == SPINE2 || i == L_FOOT || i == R_FOOT))
                {
                    var hit = collider.resolve(px[i], -pz[i], py[i] - COLLIDE_HALF_SPAN, r);
                    if (hit != null) { px[i] = hit.x; pz[i] = -hit.y; ox[i] = px[i]; oz[i] = pz[i]; }
                }
            }
        }

        public void Stop() => active = false;
    }
}

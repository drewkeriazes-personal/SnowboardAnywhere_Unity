using System;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// A short spring chain a piece of the rider's clothes swings on (the hem, a cuff, the hood): a pivot fixed in its
    /// parent bone's frame and a few joints of fixed length hanging from it. Verlet at a fixed step, as VRM SpringBone and
    /// JigglePhysics do: each joint keeps its velocity less a drag share, is pulled toward its rest place off the joint
    /// above, takes the frame's acceleration, then is put back at its length from the joint above.
    ///
    /// The accelerations come from the sim (the turn, the air, gravity) expressed in the parent's frame, not from the
    /// parent bone's motion, so a jump in the drawn pose (a snap, a blend) never whips the cloth. Plain C# in double and in
    /// whatever frame the caller gives, so dotnet/SnowboardAnywhere.Rider.Tests checks it. No TS source: TS has no cloth.
    /// Allocates nothing per step.
    /// </summary>
    public sealed class ClothChain
    {
        /// <summary>the fixed step (s), the ragdoll's</summary>
        public const double Step = 1.0 / 120;
        /// <summary>the most steps a frame takes; a longer frame drops the rest, so a hitch never spirals</summary>
        public const int MaxSteps = 12;
        /// <summary>the share of a joint's velocity lost each step: it decays at Drag / Step = 7.2 /s</summary>
        const double Drag = 0.06;
        /// <summary>
        /// the share of the way to rest a joint is pulled each step, (2 pi f)^2 Step^2 for a 3 Hz swing: gravity at 0.3 g
        /// sags a joint under 1 cm, so a tuck never swings the hem into the thighs
        /// </summary>
        const double Stiffness = 0.0247;

        /// <summary>the pivot then each joint, x y z, at rest and now and a step ago</summary>
        readonly double[] rest, p, prev;
        readonly double[] len;
        double acc;

        /// <summary>
        /// a chain from <paramref name="points"/>: the pivot's x y z then each joint's, in the parent's frame at rest
        /// </summary>
        public ClothChain(params double[] points)
        {
            if (points.Length < 6 || points.Length % 3 != 0) throw new ArgumentException("a pivot and at least one joint, x y z each");
            rest = (double[])points.Clone();
            p = (double[])points.Clone();
            prev = (double[])points.Clone();
            len = new double[points.Length / 3 - 1];
            for (int j = 0; j < len.Length; j++) len[j] = Dist(rest, j, rest, j + 1);
        }

        /// <summary>the joints hanging from the pivot</summary>
        public int Joints => len.Length;

        /// <summary>point <paramref name="i"/> now: 0 the pivot, then the joints down the chain</summary>
        public double X(int i) => p[3 * i];
        public double Y(int i) => p[3 * i + 1];
        public double Z(int i) => p[3 * i + 2];

        /// <summary>point <paramref name="i"/> at rest</summary>
        public double RestX(int i) => rest[3 * i];
        public double RestY(int i) => rest[3 * i + 1];
        public double RestZ(int i) => rest[3 * i + 2];

        /// <summary>back at rest and still (a new view, a teleport, first person, a ghost out of range)</summary>
        public void Reset()
        {
            Array.Copy(rest, p, p.Length);
            Array.Copy(rest, prev, prev.Length);
            acc = 0;
        }

        /// <summary>still where it is: a get-up settles from the frozen pose instead of whipping out of it</summary>
        public void Calm()
        {
            Array.Copy(p, prev, p.Length);
            acc = 0;
        }

        /// <summary>
        /// move joint <paramref name="j"/> by (dx, dy, dz) (m) with its velocity unchanged: a collision's push. A NaN push,
        /// the pivot or a joint past the end is none.
        /// </summary>
        public void Shift(int j, double dx, double dy, double dz)
        {
            if (j < 1 || j > len.Length || !Finite(dx, dy, dz)) return;
            for (int k = 0, i = 3 * j; k < 3; k++, i++)
            {
                double d = k == 0 ? dx : k == 1 ? dy : dz;
                p[i] += d; prev[i] += d;
            }
        }

        /// <summary>add a velocity (m/s) to every joint: a landing's jolt. A NaN kick is none.</summary>
        public void Kick(double vx, double vy, double vz)
        {
            if (!Finite(vx, vy, vz)) return;
            for (int i = 3; i < p.Length; i += 3)
            {
                prev[i] -= vx * Step; prev[i + 1] -= vy * Step; prev[i + 2] -= vz * Step;
            }
        }

        /// <summary>
        /// run <paramref name="dt"/> s of fixed steps under the acceleration (ax, ay, az) (m/s^2); dt 0 is no step, and a NaN
        /// acceleration is none, so a sim NaN never moves the cloth
        /// </summary>
        public void Advance(double dt, double ax, double ay, double az)
        {
            if (!(dt > 0)) return;
            if (!Finite(ax, ay, az)) ax = ay = az = 0;
            acc += dt;
            int n = (int)(acc / Step);
            if (n > MaxSteps) { n = MaxSteps; acc = 0; }
            else acc -= n * Step;
            double h2 = Step * Step;
            for (int s = 0; s < n; s++)
                for (int j = 1; j <= len.Length; j++)
                {
                    int i = 3 * j, up = i - 3;
                    for (int k = 0; k < 3; k++)
                    {
                        double a = k == 0 ? ax : k == 1 ? ay : az;
                        double target = p[up + k] + rest[i + k] - rest[up + k];
                        double next = p[i + k] + (p[i + k] - prev[i + k]) * (1 - Drag) + (target - p[i + k]) * Stiffness + a * h2;
                        prev[i + k] = p[i + k];
                        p[i + k] = next;
                    }
                    Hold(j);
                }
        }

        /// <summary>joint <paramref name="j"/> back at its length from the joint above, along where it is now</summary>
        void Hold(int j)
        {
            int i = 3 * j, up = i - 3;
            double d = Dist(p, j - 1, p, j);
            if (!(d > 1e-9)) { Reset(); return; }
            double k = len[j - 1] / d;
            for (int c = 0; c < 3; c++) p[i + c] = p[up + c] + (p[i + c] - p[up + c]) * k;
        }

        static double Dist(double[] a, int i, double[] b, int j)
        {
            double dx = b[3 * j] - a[3 * i], dy = b[3 * j + 1] - a[3 * i + 1], dz = b[3 * j + 2] - a[3 * i + 2];
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        static bool Finite(double x, double y, double z) => !double.IsNaN(x + y + z) && !double.IsInfinity(x + y + z);
    }
}

using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The TS rider is written in three.js's frame (right-handed, y up, the board's nose toward -z). Unity's frame is that
    /// frame mirrored in z, so every constant from the TS code goes through here: a point or direction has its z negated,
    /// and a rotation (x, y, z, w) becomes (-x, -y, z, w). Lengths, dot products and the y axis are the same in both; a
    /// cross product changes sign. With that, the TS joint angles, offsets and IK carry over number for number.
    /// </summary>
    public static class RigMath
    {
        public const float D2R = Mathf.PI / 180;

        /// <summary>a three.js point or direction in Unity's frame</summary>
        public static Vector3 V(float x, float y, float z) => new Vector3(x, y, -z);

        /// <summary>a three.js rotation in Unity's frame</summary>
        public static Quaternion Mirror(Quaternion q) => new Quaternion(-q.x, -q.y, q.z, q.w);

        /// <summary>three.js Euler angles (rad), order XYZ, or YXZ, as a Unity rotation</summary>
        public static Quaternion Euler(float x, float y, float z, bool yxz = false)
        {
            Quaternion qx = Axis(Vector3.right, x), qy = Axis(Vector3.up, y), qz = Axis(Vector3.forward, z);
            return Mirror(yxz ? qy * qx * qz : qx * qy * qz);
        }

        public static Quaternion Euler(Vector3 e, bool yxz = false) => Euler(e.x, e.y, e.z, yxz);

        static Quaternion Axis(Vector3 axis, float rad) => Quaternion.AngleAxis(rad * Mathf.Rad2Deg, axis);

        public static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        public static float Wrap(float a) => Mathf.Atan2(Mathf.Sin(a), Mathf.Cos(a));

        /// <summary>
        /// the share of the way an exponential ease at `rate` (1/s) moves in `dt`: the same as TS's min(1, dt * rate) at a
        /// small dt, but the same motion at any frame rate and never past the goal
        /// </summary>
        public static float Ease(float rate, float dt) => 1 - Mathf.Exp(-rate * dt);
    }

    /// <summary>BUG-056: a critically damped follow of a target: no overshoot, and a steady ramp is tracked `lag` s behind</summary>
    public sealed class Follow
    {
        public float x, v;

        public void To(float target, float lag, float dt)
        {
            if (lag < 0.005f) { x = target; v = 0; return; }
            float w = 2 / lag, h;
            int n = Mathf.Min(40, Mathf.CeilToInt(dt * w / 0.5f));
            h = dt / n;
            for (int i = 0; i < n; i++) { v += (w * w * (target - x) - 2 * w * v) * h; x += v * h; }
        }

        /// <summary>
        /// the same follow solved exactly over the frame (the same motion at any frame rate), its speed capped at
        /// `maxRate` per s, so a target that flips side to side sways across rather than jumping
        /// </summary>
        public void Spring(float target, float lag, float dt, float maxRate = float.PositiveInfinity)
        {
            if (lag < 0.005f) { x = target; v = 0; return; }
            float w = 2 / lag, j0 = x - target, j1 = v + j0 * w, e = Mathf.Exp(-w * dt), step = maxRate * dt;
            x = Mathf.Clamp(target + e * (j0 + j1 * dt), x - step, x + step);
            v = Mathf.Clamp(e * (v - j1 * w * dt), -maxRate, maxRate);
        }

        /// <summary>
        /// as <see cref="Spring(float, float, float, float)"/> with damping ratio `zeta` below 1: the same natural frequency,
        /// a little overshoot and settle (Holden's damped spring, exact over dt, so it is the same at any frame rate)
        /// </summary>
        public void Bouncy(float target, float lag, float zeta, float dt)
        {
            if (!(zeta < 1)) { Spring(target, lag, dt); return; }
            if (lag < 0.005f) { x = target; v = 0; return; }
            float w = 2 / lag, a = zeta * w, wd = w * Mathf.Sqrt(1 - zeta * zeta), j0 = x - target;
            float c = (v + a * j0) / wd, e = Mathf.Exp(-a * dt), cos = Mathf.Cos(wd * dt), sin = Mathf.Sin(wd * dt);
            x = target + e * (j0 * cos + c * sin);
            v = e * (v * cos - (a * v + w * w * j0) / wd * sin);
        }

        public void Snap(float to) { x = to; v = 0; }
    }
}

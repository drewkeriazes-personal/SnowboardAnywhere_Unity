using System;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>A critically damped follow of a target: no overshoot, and a steady ramp is tracked `lag` s behind</summary>
    public sealed class Follow
    {
        /// <summary>a lag under this (s) is none: straight to the target</summary>
        public const float NoLag = 0.005f;
        /// <summary>the longest step of <see cref="Ease"/> (s), so a slow frame moves as fast ones do</summary>
        const float EaseStep = 1 / 120f;

        public float x, v;

        public void To(float target, float lag, float dt)
        {
            if (lag < NoLag) { x = target; v = 0; return; }
            float w = 2 / lag, h;
            int n = Math.Min(40, (int)Math.Ceiling(dt * w / 0.5f));
            h = dt / n;
            for (int i = 0; i < n; i++) { v += (w * w * (target - x) - 2 * w * v) * h; x += v * h; }
        }

        /// <summary>
        /// the same follow solved exactly over the frame (the same motion at any frame rate), its speed capped at
        /// `maxRate` per s, so a target that flips side to side sways across rather than jumping
        /// </summary>
        public void Spring(float target, float lag, float dt, float maxRate = float.PositiveInfinity)
        {
            if (lag < NoLag) { x = target; v = 0; return; }
            float w = 2 / lag, j0 = x - target, j1 = v + j0 * w, e = (float)Math.Exp(-w * dt), step = maxRate * dt;
            x = Clamp(target + e * (j0 + j1 * dt), x - step, x + step);
            v = Clamp(e * (v - j1 * w * dt), -maxRate, maxRate);
        }

        /// <summary>
        /// as <see cref="Spring(float, float, float, float)"/>, its speed also changing by at most `maxAcc` per s^2: a target that
        /// jumps turns it round over a few frames, not in one. It slows in time to stop at a target that stays put
        /// </summary>
        public void Ease(float target, float lag, float dt, float maxRate, float maxAcc)
        {
            if (lag < NoLag) { x = target; v = 0; return; }
            if (!(dt > 0)) return;
            int n = Math.Max(1, (int)Math.Ceiling(dt / EaseStep - 0.01f));
            float h = dt / n, w = 2 / lag, e = (float)Math.Exp(-w * h), dv = maxAcc * h;
            for (int i = 0; i < n; i++)
            {
                float j0 = x - target, to = target + e * (j0 + (v + j0 * w) * h);
                // no faster than it can still stop from, with a little in hand; already over that, down to it at the same pace
                float stops = (float)Math.Sqrt(2 * 0.9f * maxAcc * Math.Abs(j0));
                float most = Math.Max(Math.Min(maxRate, stops), Math.Abs(v) - dv);
                v = Clamp(Clamp((to - x) / h, -most, most), v - dv, v + dv);
                x += v * h;
            }
        }

        /// <summary>
        /// as <see cref="Spring(float, float, float, float)"/> with damping ratio `zeta` below 1: the same natural frequency,
        /// a little overshoot and settle (Holden's damped spring, exact over dt, so it is the same at any frame rate)
        /// </summary>
        public void Bouncy(float target, float lag, float zeta, float dt)
        {
            if (!(zeta < 1)) { Spring(target, lag, dt); return; }
            if (lag < NoLag) { x = target; v = 0; return; }
            float w = 2 / lag, a = zeta * w, wd = w * (float)Math.Sqrt(1 - zeta * zeta), j0 = x - target;
            float c = (v + a * j0) / wd, e = (float)Math.Exp(-a * dt), cos = (float)Math.Cos(wd * dt), sin = (float)Math.Sin(wd * dt);
            x = target + e * (j0 * cos + c * sin);
            v = e * (v * cos - (a * v + w * w * j0) / wd * sin);
        }

        public void Snap(float to) { x = to; v = 0; }

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
    }
}

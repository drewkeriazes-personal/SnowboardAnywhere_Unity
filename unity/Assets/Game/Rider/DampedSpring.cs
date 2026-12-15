using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// An underdamped spring toward 0, stepped in closed form, so it moves the same at any frame rate. Tuned in Chou's
    /// terms (https://allenchou.net/2015/04/game-math-precise-control-over-numeric-springing/): it rings at `hz` and its
    /// swing settles to `share` of itself in `settle` s, so a tuning reads "1.6 Hz, settles to 10 % in 0.45 s".
    /// </summary>
    public sealed class DampedSpring
    {
        readonly float _omega, _zeta;

        /// <summary>the spring's position and rate</summary>
        public float X { get; private set; }
        public float V { get; private set; }

        public DampedSpring(float hz, float settle, float share)
        {
            _omega = 2 * Mathf.PI * hz;
            // Chou: zeta = ln(share) / (-omega * settle); kept under critical, which the step's closed form needs
            _zeta = Mathf.Min(0.99f, Mathf.Log(share) / (-_omega * settle));
        }

        /// <summary>an impulse: the rate jumps by dv</summary>
        public void Kick(float dv) => V += dv;

        public void Reset() { X = 0; V = 0; }

        /// <summary>move on by dt s; returns the position</summary>
        public float Step(float dt)
        {
            float a = _zeta * _omega, wd = _omega * Mathf.Sqrt(1 - _zeta * _zeta);
            float c1 = X, c2 = (V + a * X) / wd;
            float e = Mathf.Exp(-a * dt), cos = Mathf.Cos(wd * dt), sin = Mathf.Sin(wd * dt);
            X = e * (c1 * cos + c2 * sin);
            V = e * ((c2 * wd - a * c1) * cos - (c1 * wd + a * c2) * sin);
            return X;
        }
    }
}

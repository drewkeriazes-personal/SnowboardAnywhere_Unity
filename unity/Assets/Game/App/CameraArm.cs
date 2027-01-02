using System;
using SnowboardAnywhere.Game.RiderBody;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>A camera's view as plain numbers: where its eye is, what it looks at (m) and its vertical field of view (deg).</summary>
    public readonly struct CameraView : IEquatable<CameraView>
    {
        public readonly float EyeX, EyeY, EyeZ, LookX, LookY, LookZ, Fov;

        public CameraView(float eyeX, float eyeY, float eyeZ, float lookX, float lookY, float lookZ, float fov) =>
            (EyeX, EyeY, EyeZ, LookX, LookY, LookZ, Fov) = (eyeX, eyeY, eyeZ, lookX, lookY, lookZ, fov);

        /// <summary>the same view from `x`, `z` further along the floor</summary>
        public CameraView Moved(float x, float z) => new CameraView(EyeX + x, EyeY, EyeZ + z, LookX + x, LookY, LookZ + z, Fov);

        public CameraView Wider(float by) => new CameraView(EyeX, EyeY, EyeZ, LookX, LookY, LookZ, Fov + by);

        /// <summary>a share `k` of the way from a to b, the eye in a straight line</summary>
        public static CameraView Between(in CameraView a, in CameraView b, float k) =>
            Past(a, ((a.EyeX + b.EyeX) / 2, (a.EyeY + b.EyeY) / 2, (a.EyeZ + b.EyeZ) / 2), b, k);

        /// <summary>the same with the eye drawn toward `by` on the way (a quadratic curve), to go round what stands between</summary>
        public static CameraView Past(in CameraView a, (float X, float Y, float Z) by, in CameraView b, float k)
        {
            float Bent(float from, float through, float to) => (1 - k) * (1 - k) * from + 2 * k * (1 - k) * through + k * k * to;
            float Straight(float from, float to) => from + (to - from) * k;
            return new CameraView(Bent(a.EyeX, by.X, b.EyeX), Bent(a.EyeY, by.Y, b.EyeY), Bent(a.EyeZ, by.Z, b.EyeZ),
                Straight(a.LookX, b.LookX), Straight(a.LookY, b.LookY), Straight(a.LookZ, b.LookZ), Straight(a.Fov, b.Fov));
        }

        public bool Equals(CameraView o) => (EyeX, EyeY, EyeZ, LookX, LookY, LookZ, Fov)
            == (o.EyeX, o.EyeY, o.EyeZ, o.LookX, o.LookY, o.LookZ, o.Fov);
        public override bool Equals(object o) => o is CameraView v && Equals(v);
        public override int GetHashCode() => (EyeX, EyeY, EyeZ, LookX, LookY, LookZ, Fov).GetHashCode();
    }

    /// <summary>
    /// A camera on an arm round a post: its goal is followed in the arm's own terms (how far round, how far out, how high), so
    /// that a move swings round whoever stands at the post and never through him. Round is measured from the post's front (-z)
    /// and never goes by its back, where the others sit. Critically damped, so it can be sent elsewhere at any moment and
    /// settles without overshoot.
    /// </summary>
    public sealed class CameraArm
    {
        /// <summary>s the camera lags its goal: 97 % of the way in 0.55 s</summary>
        const float Lag = 0.2f;
        const int Round = 0, Out = 1, High = 2, LookX = 3, LookY = 4, LookZ = 5, Fov = 6;

        readonly float _postX, _postZ;
        readonly Follow[] _at = new Follow[7];

        public CameraArm(float postX, float postZ)
        {
            (_postX, _postZ) = (postX, postZ);
            for (int i = 0; i < _at.Length; i++) _at[i] = new Follow();
        }

        public CameraView View => new CameraView(_postX + _at[Out].x * (float)Math.Sin(_at[Round].x), _at[High].x,
            _postZ - _at[Out].x * (float)Math.Cos(_at[Round].x), _at[LookX].x, _at[LookY].x, _at[LookZ].x, _at[Fov].x);

        float Of(in CameraView v, int i)
        {
            float x = v.EyeX - _postX, z = _postZ - v.EyeZ;
            return i switch
            {
                Round => (float)Math.Atan2(x, z),
                Out => (float)Math.Sqrt(x * x + z * z),
                High => v.EyeY,
                LookX => v.LookX,
                LookY => v.LookY,
                LookZ => v.LookZ,
                _ => v.Fov,
            };
        }

        public void Snap(in CameraView to)
        {
            for (int i = 0; i < _at.Length; i++) _at[i].Snap(Of(to, i));
        }

        public void Follow(in CameraView to, float dt)
        {
            for (int i = 0; i < _at.Length; i++) _at[i].Spring(Of(to, i), Lag, dt);
        }

        /// <summary>moved by someone else for this frame: the arm keeps the speed, to go on smoothly from there</summary>
        public void Carry(in CameraView to, float dt)
        {
            if (!(dt > 0)) return;
            for (int i = 0; i < _at.Length; i++)
            {
                float by = Of(to, i) - _at[i].x;
                if (i == Round) by = (float)Math.IEEERemainder(by, 2 * Math.PI);
                _at[i].x += by;
                _at[i].v = by / dt;
            }
        }
    }
}

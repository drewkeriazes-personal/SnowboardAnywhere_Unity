using System;

namespace SnowboardAnywhere.Game.Audio.Chase
{
    /// <summary>a point or direction in pack metres (x east, y north, z up: right-handed, as WebAudio's frame)</summary>
    public readonly struct V3
    {
        public readonly double x, y, z;
        public V3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public V3((double x, double y, double z) v) : this(v.x, v.y, v.z) { }
        public static V3 operator -(V3 a, V3 b) => new V3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static V3 operator *(V3 a, double k) => new V3(a.x * k, a.y * k, a.z * k);
        public double Dot(V3 b) => x * b.x + y * b.y + z * b.z;
        public V3 Cross(V3 b) => new V3(y * b.z - z * b.y, z * b.x - x * b.z, x * b.y - y * b.x);
        public double Length => Math.Sqrt(Dot(this));
        public V3 Unit { get { double l = Length; return l > 0 ? this * (1 / l) : this; } }
    }

    /// <summary>
    /// TS's monster PannerNode as the WebAudio spec defines it: the `inverse` distance model at TS's numbers (ref 20 m,
    /// rolloff 1.5) and `equalpower` panning of a mono input. TS asked for HRTF, whose Chromium database can't be
    /// ported, and Unity's own 3D panning is plain stereo too without a spatializer plugin; what is lost is telling a
    /// monster behind from one ahead (docs/port-decisions.md).
    /// </summary>
    public static class ChasePanner
    {
        public const double RefDistance = 20, Rolloff = 1.5;

        /// <summary>
        /// each ear's gain for a source at `source` heard at `listener` facing `forward` with `up` up: the equal-power pan
        /// times the distance gain. A source at the listener, or straight above, plays centred (the spec's azimuth 0).
        /// </summary>
        public static (double left, double right) Gains(V3 listener, V3 forward, V3 up, V3 source)
        {
            var rel = source - listener;
            double distance = rel.Length, gain = DistanceGain(distance);
            double x = (Fold(Azimuth(rel, forward, up)) + 90) / 180;
            return (Math.Cos(x * Math.PI / 2) * gain, Math.Sin(x * Math.PI / 2) * gain);
        }

        /// <summary>the spec's inverse model: ref / (ref + rolloff (max(d, ref) - ref))</summary>
        public static double DistanceGain(double distance) =>
            RefDistance / (RefDistance + Rolloff * (Math.Max(distance, RefDistance) - RefDistance));

        /// <summary>degrees from straight ahead, positive to the right, -180..180 (the spec's azimuth and elevation, azimuth part)</summary>
        public static double Azimuth(V3 rel, V3 forward, V3 up)
        {
            if (rel.Length == 0) return 0;
            var f = forward.Unit;
            var right = f.Cross(up).Unit;
            var upP = right.Cross(f);
            var s = rel.Unit;
            var projected = s - upP * s.Dot(upP);
            if (projected.Length == 0) return 0;
            projected = projected.Unit;
            double az = Math.Acos(Math.Max(-1, Math.Min(1, projected.Dot(right)))) * 180 / Math.PI;
            if (projected.Dot(f) < 0) az = 360 - az;
            return az <= 270 ? 90 - az : 450 - az;
        }

        /// <summary>equal-power pans a source behind as its mirror in front</summary>
        static double Fold(double az) => az < -90 ? -180 - az : az > 90 ? 180 - az : az;
    }
}

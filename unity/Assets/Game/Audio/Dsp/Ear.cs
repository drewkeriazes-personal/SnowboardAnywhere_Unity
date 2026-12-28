using System;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>a point or direction in pack metres (x east, y north, z up: right-handed, as WebAudio's frame)</summary>
    public readonly struct V3
    {
        public readonly double x, y, z;
        public V3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
        public V3((double x, double y, double z) v) : this(v.x, v.y, v.z) { }
        public static V3 operator +(V3 a, V3 b) => new V3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static V3 operator -(V3 a, V3 b) => new V3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static V3 operator *(V3 a, double k) => new V3(a.x * k, a.y * k, a.z * k);
        public double Dot(V3 b) => x * b.x + y * b.y + z * b.z;
        public V3 Cross(V3 b) => new V3(y * b.z - z * b.y, z * b.x - x * b.z, x * b.y - y * b.x);
        public double Length => Math.Sqrt(Dot(this));
        public V3 Unit { get { double l = Length; return l > 0 ? this * (1 / l) : this; } }
        public bool Finite => !double.IsNaN(Length) && !double.IsInfinity(Length);
        /// <summary><paramref name="k"/> (0..1) of the way to <paramref name="to"/></summary>
        public V3 Toward(V3 to, double k) => this + (to - this) * k;
    }

    /// <summary>
    /// Where the world is heard from (the camera) and which side of it a sound is on: WebAudio's `equalpower` panning of a
    /// mono source, so a sound behind is its mirror in front (docs/port-decisions.md: no HRTF).
    /// </summary>
    public readonly struct Ear
    {
        public Ear(V3 at, V3 forward, V3 up) { At = at; Forward = forward; Up = up; }

        public V3 At { get; }
        public V3 Forward { get; }
        public V3 Up { get; }
        public bool Finite => At.Finite && Forward.Finite && Up.Finite;

        public Ear Toward(in Ear to, double k) =>
            new Ear(At.Toward(to.At, k), Forward.Toward(to.Forward, k), Up.Toward(to.Up, k));

        /// <summary>
        /// each side's gain for a source, at full power whatever the distance; <paramref name="width"/> 0..1 draws it to the
        /// middle. A source at the ear, or straight above, plays centred (the spec's azimuth 0).
        /// </summary>
        public (double left, double right) Pan(V3 source, double width = 1)
        {
            double x = (Fold(Azimuth(source - At, Forward, Up)) * width + 90) / 180;
            return (Math.Cos(x * Math.PI / 2), Math.Sin(x * Math.PI / 2));
        }

        /// <summary>degrees from straight ahead, positive to the right, -180..180 (the spec's azimuth)</summary>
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

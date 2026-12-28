using System;
using SnowboardAnywhere.Game.Audio.Dsp;

namespace SnowboardAnywhere.Game.Audio.Chase
{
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
        /// (<see cref="Ear.Pan"/>) times the distance gain
        /// </summary>
        public static (double left, double right) Gains(V3 listener, V3 forward, V3 up, V3 source)
        {
            double gain = DistanceGain((source - listener).Length);
            var (left, right) = new Ear(listener, forward, up).Pan(source);
            return (left * gain, right * gain);
        }

        /// <summary>the spec's inverse model: ref / (ref + rolloff (max(d, ref) - ref))</summary>
        public static double DistanceGain(double distance) =>
            RefDistance / (RefDistance + Rolloff * (Math.Max(distance, RefDistance) - RefDistance));
    }
}

using System;
using System.Globalization;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// What the speed readout shows, apart from how it is drawn (<see cref="SpeedReadout"/> paints it): the speed in whole km/h or
    /// mph, steady at a steady speed, and on the way to a park jump where the speed he will have at the lip sits against the ones
    /// that land. A frame that changes nothing makes no text.
    /// </summary>
    public sealed class SpeedReadoutState
    {
        /// <summary>where the speeds that land lie along the gauge (0 to 1): the middle, with room to read how far off he is</summary>
        public const double LandsFrom = 0.3, LandsTo = 0.7;
        /// <summary>how far the speed moves off the number shown before it changes: past half, so it does not flicker between two</summary>
        const double Sticky = 0.6;
        const int Most = 999;
        /// <summary>how close to the gauge's ends the marker goes, and how fast it eases to its place (per second)</summary>
        const double End = 0.02, Ease = 12;

        /// <summary>the speed shown</summary>
        public int Speed { get; private set; }
        public bool Metric { get; private set; }
        public string Unit => Metric ? "km/h" : "mph";
        /// <summary>the gauge is on: a jump is ahead</summary>
        public bool Gauge { get; private set; }
        /// <summary>the marker's place along the gauge; it stays where it was while the gauge fades out</summary>
        public double Marker { get; private set; }
        public LipSpeed Verdict { get; private set; }
        /// <summary>the slowest and the fastest speed that lands, as on the jump's sign</summary>
        public string From { get; private set; } = "";
        public string To { get; private set; } = "";

        JumpShape _jump;
        bool _jumpMetric;

        public string Word => Verdict == LipSpeed.Short ? "SHORT" : Verdict == LipSpeed.Long ? "LONG" : "GOOD";

        /// <summary>`speed` in m/s; `ahead`: the jump he is riding at, null for no gauge</summary>
        public void Update(double dt, double speed, bool metric, JumpAhead ahead)
        {
            double now = speed * (metric ? 3.6 : 2.23694);
            // a NaN keeps the last
            if (now >= 0 && (metric != Metric || Math.Abs(now - Speed) > Sticky)) Speed = (int)Math.Min(Most, Math.Round(now));
            Metric = metric;
            var jump = ahead?.Jump;
            bool was = Gauge;
            Gauge = jump != null;
            if (!Gauge) return;
            if (jump != _jump || metric != _jumpMetric)
            {
                _jump = jump; _jumpMetric = metric; was = false;
                var (from, to) = jump.Lands(metric);
                From = from.ToString(CultureInfo.InvariantCulture);
                To = to.ToString(CultureInfo.InvariantCulture);
            }
            Verdict = ahead.Verdict;
            double band = Math.Max(0.1, jump.MostSpeed - jump.LeastSpeed);
            double at = LandsFrom + (LandsTo - LandsFrom) * (ahead.AtLip - jump.LeastSpeed) / band;
            at = Math.Max(End, Math.Min(1 - End, at));
            Marker = was ? Marker + (at - Marker) * (1 - Math.Exp(-Ease * dt)) : at;
        }
    }
}

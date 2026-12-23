using System;
using System.Globalization;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The body's lead and the board's lag, in seconds: the head and shoulders pose for where the rider will be
    /// <see cref="Upper"/> from now, the hips <see cref="Hips"/> from now, and the board is drawn <see cref="Lag"/> behind
    /// the physics, so the body turns first. The -lead option's knobs (TS ?debug's lead tune panel, ui/LeadTunePanel.ts).
    /// Plain C#, so the dotnet tests read it.
    /// </summary>
    public readonly struct LeadTune
    {
        public static readonly LeadTune Default = new LeadTune(0.2f, 0.12f, 0.08f, 1);
        /// <summary>the board's lag on a rail or box in Realistic (s): held by steel, it is drawn where it is</summary>
        public const float RailLag = 0.02f;
        /// <summary>the most each knob takes (s): the TS sliders' ends</summary>
        public const float MaxUpper = 0.4f, MaxHips = 0.3f, MaxLag = 0.3f;
        /// <summary>the most of <see cref="Balance"/></summary>
        public const float MaxBalance = 2;

        public readonly float Upper, Hips, Lag;
        /// <summary>how much of him shows his balance (<see cref="BalanceBody"/>), times the default; 0 none</summary>
        public readonly float Balance;

        public LeadTune(float upper, float hips, float lag, float balance)
        {
            Upper = upper; Hips = hips; Lag = lag; Balance = balance;
        }

        /// <summary>
        /// <see cref="Default"/> with <c>upper=0.2,hips=0.12,lag=0.08,balance=1</c> laid on it (any subset, seconds but the last), each clamped to
        /// 0 and its slider's end. Null or empty is the default. Throws <see cref="FormatException"/> on an unknown knob or a
        /// bad number.
        /// </summary>
        public static LeadTune Parse(string text)
        {
            float upper = Default.Upper, hips = Default.Hips, lag = Default.Lag, balance = Default.Balance;
            if (string.IsNullOrWhiteSpace(text)) return Default;
            foreach (var part in text.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('=');
                // NaN and Infinity parse under NumberStyles.Float and would pass the clamps, so they are refused here
                if (kv.Length != 2 || !double.TryParse(kv[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
                    || double.IsNaN(d) || double.IsInfinity(d))
                    throw new FormatException($"lead: '{part}' is not name=number");
                switch (kv[0].Trim().ToLowerInvariant())
                {
                    case "upper": upper = Clamp(d, MaxUpper); break;
                    case "hips": hips = Clamp(d, MaxHips); break;
                    case "lag": lag = Clamp(d, MaxLag); break;
                    case "balance": balance = Clamp(d, MaxBalance); break;
                    default: throw new FormatException($"lead: unknown knob '{kv[0].Trim()}' (upper, hips, lag, balance)");
                }
            }
            return new LeadTune(upper, hips, lag, balance);
        }

        static float Clamp(double v, float max) => (float)Math.Max(0, Math.Min(max, v));
    }
}

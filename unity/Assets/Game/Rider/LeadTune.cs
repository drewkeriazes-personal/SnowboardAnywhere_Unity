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
        public static readonly LeadTune Default = new LeadTune(0.2f, 0.12f, 0.08f, 1, 0.8f);
        /// <summary>the board's lag on a rail or box in Realistic (s): held by steel, it is drawn where it is</summary>
        public const float RailLag = 0.02f;
        /// <summary>the most each knob takes (s): the TS sliders' ends</summary>
        public const float MaxUpper = 0.4f, MaxHips = 0.3f, MaxLag = 0.3f;
        /// <summary>the most of <see cref="Sway"/> (s), and the least that is not none</summary>
        public const float MaxSway = 1.2f, LeastSway = 0.3f;
        /// <summary>the most of <see cref="Balance"/></summary>
        public const float MaxBalance = 2;

        public readonly float Upper, Hips, Lag;
        /// <summary>how much of him shows his balance (<see cref="BalanceBody"/>), times the default; 0 none</summary>
        public readonly float Balance;
        /// <summary>how long his body takes over a full swing from edge to edge (s, <see cref="BodySway"/>); 0 none</summary>
        public readonly float Sway;

        public LeadTune(float upper, float hips, float lag, float balance, float sway)
        {
            Upper = upper; Hips = hips; Lag = lag; Balance = balance; Sway = sway;
        }

        public LeadTune WithSway(float sway) => new LeadTune(Upper, Hips, Lag, Balance, sway);

        /// <summary>
        /// <see cref="Default"/> with <c>upper=0.2,hips=0.12,lag=0.08,balance=1,sway=0.8</c> laid on it (any subset, seconds but balance), each clamped to
        /// 0 and its slider's end. Null or empty is the default. Throws <see cref="FormatException"/> on an unknown knob or a
        /// bad number.
        /// </summary>
        public static LeadTune Parse(string text) => Parse(text, Default);

        /// <summary>the same over `over`</summary>
        public static LeadTune Parse(string text, LeadTune over)
        {
            float upper = over.Upper, hips = over.Hips, lag = over.Lag, balance = over.Balance, sway = over.Sway;
            if (string.IsNullOrWhiteSpace(text)) return over;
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
                    case "sway": sway = d <= 0 ? 0 : Math.Max(LeastSway, Clamp(d, MaxSway)); break;
                    default: throw new FormatException($"lead: unknown knob '{kv[0].Trim()}' (upper, hips, lag, balance, sway)");
                }
            }
            return new LeadTune(upper, hips, lag, balance, sway);
        }

        static float Clamp(double v, float max) => (float)Math.Max(0, Math.Min(max, v));
    }
}

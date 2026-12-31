using System;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The two rows for how his body sways from edge to edge (<see cref="RiderBody.BodySway"/>). Unity's own, so not in TS's defaults
    /// </summary>
    public static partial class SettingsRows
    {
        /// <summary>on unless saved off</summary>
        public static bool BodySway(Settings s) => !(s["bodySway"] is false);

        /// <summary>how long (s) his body takes over a full swing with it on</summary>
        public static double BodySwayTime(Settings s) => s["bodySwayTime"] is double t && t > 0
            ? Math.Max(Round(LeadTune.LeastSway), Math.Min(Round(LeadTune.MaxSway), t)) : Round(LeadTune.Default.Sway);

        static double Round(float knob) => Math.Round(knob, 4);

        static Row BodySwayRow() =>
            Toggle("bodySway", "Body sway", "Your rider steers with the ankles and knees, and the rest of the body "
                + "takes its time to come over them. Only how it looks: the board answers you just as fast either way. "
                + "Off, the whole body moves at once.")
                .Flag().Over(FlagOptions.BodySwayOver).With(r => { r.get = s => BodySway(s); r.note = SwayNote; });

        static Row BodySwayTimeRow() =>
            Slider("bodySwayTime", "Body sway time", Round(LeadTune.LeastSway), Round(LeadTune.MaxSway), 0.05,
                t => Units.F(t, 2) + " s", "How long the body takes to sway all the way from one edge to the other. "
                + "Smaller moves are always quicker.")
                .Over(FlagOptions.BodySwayOver).With(r =>
                {
                    r.get = s => BodySwayTime(s);
                    r.off = s => BodySway(s) ? null : "Turn Body sway on to set it.";
                    r.note = SwayNote;
                });

        static string SwayNote(Settings s) =>
            Arcade(s) || s.str("discipline") == "ski" || SnowTriggersOf(s) == SnowTriggers.Classic
                ? "Only on a snowboard in Realistic, where L2 and R2 swing the board." : null;
    }
}

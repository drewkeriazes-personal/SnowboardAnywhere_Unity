using System;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The two rows for how his weight goes from edge to edge (<see cref="EdgeTune"/>). Unity's own, so not in TS's defaults</summary>
    public static partial class SettingsRows
    {
        const double LeastTime = 0.26, MostTime = 0.8;

        /// <summary>on unless saved off</summary>
        public static bool WeightDelay(Settings s) => !(s["weightDelay"] is false);

        /// <summary>how long (s) a full swing takes with the delay on</summary>
        public static double WeightTime(Settings s) =>
            s["weightDelayTime"] is double t && t > 0 ? Math.Max(LeastTime, Math.Min(MostTime, t)) : EdgeTune.RealTime;

        static Row WeightDelayRow() =>
            Toggle("weightDelay", "Weight delay", "Your rider's body takes real time to cross from edge to edge, and the turn waits for it: "
                + "a big swing is slow, a small correction stays quick. Off is the old, instant feel.")
                .Flag().Over(FlagOptions.WeightDelayOver).With(r => { r.get = s => WeightDelay(s); r.note = WeightNote; });

        static Row WeightTimeRow() =>
            Slider("weightDelayTime", "Weight delay time", LeastTime, MostTime, 0.02, t => Units.F(t, 2) + " s",
                "How long a full swing from one edge to the other takes at speed on groomed snow. Lower is snappier, higher is heavier. "
                + "Smaller moves are always quicker, and so are moguls.")
                .Over(FlagOptions.WeightTimeOver).With(r =>
                {
                    r.get = s => WeightTime(s);
                    r.off = s => WeightDelay(s) ? null : "Turn Weight delay on to set it.";
                    r.note = WeightNote;
                });

        static string WeightNote(Settings s) =>
            Arcade(s) || s.str("discipline") == "ski" || SnowTriggersOf(s) == SnowTriggers.Classic
                ? "Only on a snowboard in Realistic, where L2 and R2 swing the board." : null;
    }
}

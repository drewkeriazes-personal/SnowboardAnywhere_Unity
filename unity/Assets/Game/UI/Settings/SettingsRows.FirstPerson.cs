using System;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The row for how wide first person sees. Unity's own, so not in TS's defaults.</summary>
    public static partial class SettingsRows
    {
        /// <summary>degrees corner to corner at 16:9 (<see cref="FirstPersonLens"/>)</summary>
        public static double FpFov(Settings s) => s["fpFov"] is double d && d > 0
            ? Math.Max(FirstPersonLens.LeastFov, Math.Min(FirstPersonLens.MostFov, d)) : FirstPersonLens.Default.Fov;

        static Row FpFovRow() =>
            Slider("fpFov", "First person field of view", FirstPersonLens.LeastFov, FirstPersonLens.MostFov, 1,
                v => GameJson.Number(v) + "°",
                "How wide first person sees, corner to corner, as a camera in your glasses. Wider feels faster; narrower "
                + "brings the run closer.")
                .Over(FlagOptions.FpFovOver).With(r => r.get = s => FpFov(s));
    }
}

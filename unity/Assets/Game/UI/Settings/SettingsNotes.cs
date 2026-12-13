using System.Collections.Generic;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>the rows whose detail panel says why the Unity version does nothing with them</summary>
    public sealed partial class SettingsScreen
    {
        /// <summary>the rows the Unity version keeps but has no system for yet, with the card that brings it</summary>
        public static readonly Dictionary<string, string> Waiting = new Dictionary<string, string>
        {
            ["sfx"] = "FEAT-492",
            ["outfit.preset"] = "FEAT-657", ["outfit.jacket"] = "FEAT-657", ["outfit.pants"] = "FEAT-657", ["outfit.helmet"] = "FEAT-657",
            ["outfit.gloves"] = "FEAT-657", ["outfit.board"] = "FEAT-657",
        };

        /// <summary>
        /// the rows that only meant something in the browser: kept and saved, so a TS settings file round-trips, but
        /// nothing in Unity for them to switch (docs/port-decisions.md register)
        /// </summary>
        public static readonly Dictionary<string, string> NotNeeded = new Dictionary<string, string>
        {
            ["cachePacks"] = "Unity reads resort files from disk, so there is no browser cache to keep or skip.",
            ["keepBuiltData"] = "Unity keeps no built resort data between loads, so there is nothing to keep.",
            ["built-clear"] = "Unity keeps no built resort data between loads, so there is nothing to clear.",
        };
    }
}

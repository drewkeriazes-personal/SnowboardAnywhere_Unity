using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The menu ghost bot's numbers: the defaults of TS game/tools/ghost_lines.config.json (tuned on Vail), copied by
    /// value. Distances are metres, speeds m/s, times seconds; "from the camera" is from the menu shot's eye.
    /// </summary>
    public static class GhostLineTuning
    {
        /// <summary>a line under this many points is skipped</summary>
        public const int MinRun = 5;

        /// <summary>waypoints are SpacingFrac x the distance from the camera apart, clamped to MinM..MaxM</summary>
        public const double WaypointSpacingFrac = 0.06, WaypointMinM = 4, WaypointMaxM = 50;

        /// <summary>steering: clamp(SteerGain x heading error, +-SteerCap), eased in over SteerEaseS</summary>
        public const double SteerGain = 1.6, SteerCap = 0.75, SteerEaseS = 0.3;

        /// <summary>the speed wanted: BrakeFrac x the distance from the camera, BrakeMin..BrakeOver; MogulOver where the
        /// moguls are over MogulAmpM (no tuck there); the brake comes on BrakeBand over it and off at it</summary>
        public const double BrakeOver = 20, BrakeMin = 10, BrakeFrac = 0.3, BrakeBand = 6, MogulAmpM = 0.15, MogulOver = 10;

        /// <summary>tucked only under this speed</summary>
        public const double TuckUnder = 8;

        /// <summary>the turns are at least TurnNearShare wide inside SwingNearM, full from SwingFullM</summary>
        public const double SwingNearM = 30, SwingFullM = 200;

        /// <summary>the target skips 10 points on after StallS under StallSpeed</summary>
        public const double StallSpeed = 2.5, StallS = 2;

        /// <summary>sets off at StartSpeed out of sight up the line, never back over a crest beyond CrestBeyondM</summary>
        public const double StartSpeed = 8, CrestBeyondM = 300;

        /// <summary>ends EndAfterS after it goes out of sight, or TailS after the line while still in view; at most MaxS</summary>
        public const double EndAfterS = 1.5, TailS = 8, MaxS = 180;

        /// <summary>the path is smoothed over SmoothFrac x the distance from the camera (1..SmoothMaxM points a side)</summary>
        public const double SmoothFrac = 0.02, SmoothMaxM = 8;

        /// <summary>it aims LookFrac x its speed ahead, LookMinM..LookMaxM</summary>
        public const double LookFrac = 0.8, LookMinM = 4, LookMaxM = 14;

        /// <summary>
        /// linked turns: a wavelength of TurnBaseM + TurnFrac x the distance (TurnMinM..TurnMaxM), a width that starts at
        /// TurnStartShare of it and grows by TurnGain m per m/s over the speed wanted per s (TurnMinShare..TurnMaxShare)
        /// </summary>
        public const double TurnBaseM = 22, TurnFrac = 0.03, TurnMinM = 22, TurnMaxM = 50;
        public const double TurnStartShare = 0.2, TurnMinShare = 0.08, TurnMaxShare = 0.5, TurnGain = 1.0, TurnNearShare = 0.35;

        /// <summary>riders per variant and variants per line</summary>
        public const int Riders = 2, Variants = 3;

        /// <summary>a variant's line is shifted VariantShiftFrac x its distance from the camera (MinM..MaxM) to one side</summary>
        public const double VariantShiftFrac = 0.012, VariantShiftMinM = 3, VariantShiftMaxM = 15;

        /// <summary>the variants share a cycle of the longest ride plus RestS</summary>
        public const double RestS = 2;

        /// <summary>
        /// the formation: the first partner GapM across (+-DriftM over DriftPeriodS), LagS behind; each further one
        /// GapMinM..GapMaxM further out, LagS more behind; never two within MinGapM, else the gaps grow by Loosen
        /// </summary>
        public const double GapM = 5, DriftM = 1.5, DriftPeriodS = 23, LagS = 0.5, MinGapM = 2.5, Loosen = 0.35;
        public const int GapMinM = 4, GapMaxM = 8;

        /// <summary>a partner that would start in view within NearM swaps sides; all are cut CutBeforeS before the first is seen</summary>
        public const double NearM = 300, CutBeforeS = 1;

        /// <summary>a line whose median distance from the camera is over FarM gets the bright outfits</summary>
        public const double FarM = 250;

        public static readonly IReadOnlyList<string> Outfits =
            new[] { "Classic red", "Neon 90s", "Safety orange", "Powder blue", "Forest", "All black" };
        public static readonly IReadOnlyList<string> BrightOutfits = new[] { "Neon 90s", "Safety orange", "Classic red", "Powder blue" };
    }
}

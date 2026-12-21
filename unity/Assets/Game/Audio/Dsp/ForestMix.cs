using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// How the forest colours the rider's own sounds (docs/research/forest-sound.md sections 3.4 and 3.5): a high shelf
    /// on the self bus, a short tail under the trees, both read from the stand and the snow. Trunks scatter sound into a
    /// tail even over thick snow (Li, Meng and Kang 2022) while an open snow slope reflects almost nothing, so the open
    /// stays dry. Fresh snow takes the tail's top and level, ice gives them back. The shelf is a game cue, not physics:
    /// powder in the trees reads hushed, ice reads bright anywhere. Every input is clamped to 0..1, NaN read as 0.
    /// </summary>
    public static class ForestMix
    {
        /// <summary>the shelf's corner (Hz)</summary>
        public const double ShelfHz = 3500;
        /// <summary>how much of the rider's 1 m canopy counts toward the stand, for packs without the 10 m grid</summary>
        public const double RiderShare = 0.8;
        /// <summary>how fast the rider's canopy is eased (per s), as the light eases the 10 m one (Trees.CanopyFollow.Rate)</summary>
        public const double CanopyRate = 1.5;

        /// <summary>
        /// how closed the stand is where you hear from, 0 open .. 1 dense: the 10 m canopy at the camera (the light's,
        /// TreeRenderer.Canopy) or, where higher, the rider's eased 1 m canopy
        /// </summary>
        public static double Stand(double listenerCanopy, double riderCanopy) =>
            Math.Max(Unit(listenerCanopy), RiderShare * Unit(riderCanopy));

        /// <summary>fresh, open-celled snow under the rider (the powder share; new snow already raises it)</summary>
        public static double Soft(SnowState s) => Unit(s.powder);

        /// <summary>ice and crust under the rider</summary>
        public static double Hard(SnowState s) => Unit(s.ice + 0.5 * s.chop);

        /// <summary>the self bus's high shelf (dB)</summary>
        public static double ShelfDb(double stand, double soft, double hard) => -4 * Unit(stand) * Unit(soft) + 2 * Unit(hard);

        /// <summary>the tail's lowpass (Hz), 1.5 to 6 kHz</summary>
        public static double WetHz(double soft, double hard) =>
            Math.Max(1500, Math.Min(6000, 2500 + 3500 * Unit(hard) - 1000 * Unit(soft)));

        /// <summary>the tail's level against the dry; 0 in the open</summary>
        public static double WetGain(double stand, double soft, double hard) =>
            0.12 * Unit(stand) * (1 - 0.5 * Unit(soft)) * (1 + 0.3 * Unit(hard));

        static double Unit(double v) => v > 0 ? (v < 1 ? v : 1) : 0;
    }
}

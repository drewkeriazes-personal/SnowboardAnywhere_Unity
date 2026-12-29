using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// The air's depth past TS: haze lit from behind glows toward the sun, and sunny snow, with fine flakes in the air,
    /// stands hazier than a clear day so that each ridge steps back paler and bluer. The look's numbers are here.
    /// </summary>
    public sealed partial class SkyLight
    {
        /// <summary>sunny snow: light flakes hang in the air (<see cref="Weather.Set"/>)</summary>
        public bool Snowy;

        /// <summary>
        /// Sunny snow's haze: its density at the valley floor (1/m; a clear day has 1 / 35,000) and the climb that thins it
        /// to a third (m). A clear day's 450 leaves next to none at the height of the bowls, so ten km of ridges stood alike
        /// </summary>
        const double SnowyHaze = 2.2 / 35000, SnowyRise = 1500;
        /// <summary>
        /// the clear air's own blue there, over the real air's (TS 1.6), and how far the haze goes from the horizon ring's
        /// colour to its own (TS 0.6, to white)
        /// </summary>
        const double SnowyAir = 2.0, SnowyOwn = 0.85;
        /// <summary>its own colour, a share of the horizon's across the sun: a far ridge ends bluer and darker than the sky over it,
        /// where white would wash them together</summary>
        static readonly double[] SnowyBlue = { 0.7, 0.85, 1.04 };
        /// <summary>m: nearer than this the haze is less than half of what the air holds, so the run ahead stays clean</summary>
        const double SnowyFrom = 1200;
        public double HazeFrom => Snowy ? SnowyFrom : 0;

        /// <summary>the most of the sun's colour the haze takes on, looking right at it through a lot of haze</summary>
        const double Glowing = 0.45;
        /// <summary>how soon it comes with the haze's depth, and how close round the sun it keeps (Henyey-Greenstein's g)</summary>
        public const double GlowRise = 4, GlowForward = 0.7;

        /// <summary>the haze's colour toward the sun (display), and how much of it there is: none in a deck, a storm or the night</summary>
        public readonly double[] Glow = new double[3];
        public double GlowMost { get; private set; }

        void UpdateGlow(double elevationDeg)
        {
            GlowMost = Storm || Overcast ? 0 : Glowing * (1 - Night) * Geom2D.SmoothStep(elevationDeg, -2, 3);
            for (int i = 0; i < 3; i++) Glow[i] = Math.Pow(AtmoSunColor[i], 1 / 2.2);
        }

        void ApplySnowyHaze()
        {
            Atmo[0] = (float)SnowyHaze; Atmo[1] = (float)(1 / SnowyRise);
            Atmo[3] = (float)SnowyAir; Atmo[39] = (float)SnowyOwn;
            for (int i = 0; i < 3; i++) Atmo[36 + i] = (float)Math.Min(1, HazeDisplay[i] * SnowyBlue[i]);
        }
    }
}

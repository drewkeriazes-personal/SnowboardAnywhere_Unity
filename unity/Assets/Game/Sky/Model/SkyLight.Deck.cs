using System;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>
    /// A deck with a bright side: the cloud toward the sun is thinner to look through, so some of an overcast day's light still
    /// comes from there. TS lit such a day evenly, and on the flat top of the tone curve that left the snow one grey tone with no
    /// slope to read. A storm's deck is thick and stays even.
    /// </summary>
    public sealed partial class SkyLight
    {
        /// <summary>
        /// the main light's gain under a deck, a share of the fill's intensity; also how strong its shadows are and how much of
        /// the snow's relief the flat light gives back. 0 is TS's even deck
        /// </summary>
        public const double BrightSide = 0.75;
        /// <summary>what this light uses for <see cref="BrightSide"/>, 0 to 1 (-brightSide)</summary>
        public double DeckSide = BrightSide;
        /// <summary>the fill's intensity before the bright side was taken out of it: how bright the whole sky is</summary>
        public double WholeFill { get; private set; }

        /// <summary>the bright side now: none in any other weather, and gone with the sun, so moonlit cloud is even</summary>
        double _side;

        /// <summary>
        /// Moves light from the fill to the main light, what flat snow gets from it the same in each colour: a slope facing it
        /// turns brighter and warmer, one facing away darker and bluer. After the canopy, which dims the two differently
        /// </summary>
        void ApplyBrightSide()
        {
            WholeFill = HemiIntensity;
            if (_side <= 0) return;
            double onFlat = _side * Math.Max(0, LightDirPack[2]), left = 1 - onFlat;
            SunIntensity += _side * HemiIntensity;
            HemiIntensity *= left;
            for (int i = 0; i < 3; i++) HemiColor[i] = Math.Max(0, HemiColor[i] - onFlat * SunColor[i]) / Math.Max(left, 1e-9);
        }
    }
}

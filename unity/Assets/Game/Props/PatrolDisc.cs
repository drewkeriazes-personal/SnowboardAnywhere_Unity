using System;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// One patrol sign's disc and pole as they have come out of the shed and stood in the weather, all from its seed: colour and
    /// fade, outline, how far it bows over the pole, the pole's paint, height and lean, and the frost, rime, ice and snow on it.
    /// Sizes (m) are half again to twice a real disc's, so that it can be read in passing (an estimate from the photo).
    /// </summary>
    public sealed class PatrolDisc
    {
        /// <summary>the most any disc is from side to side (m)</summary>
        public const double Widest = 1.16;
        /// <summary>the pole goes through the disc this far out from its middle (share of half its height), so that the bow
        /// clears it over the words</summary>
        public const double SlotAt = 0.93;

        /// <summary>sun-worn plastic: green as at Copper, and what else a shed has. Orange is for hazards alone</summary>
        static readonly string[] Plastics = { "#1f8a4c", "#2f9e57", "#2b6fb3", "#e3c02a", "#d7dbd6", "#c9588a", "#56a7a0" };

        public readonly Coat Plastic;
        /// <summary>half its width and height, and how square its outline is: 2 is an ellipse</summary>
        public readonly double A, B, Square;
        /// <summary>how far its middle stands before the pole's line, and how it is turned on the pole (radians)</summary>
        public readonly double Bow, Roll;
        /// <summary>its middle and the pole's top over the snow, and the pole's lean to the reader's right and away from him
        /// (m a m)</summary>
        public readonly double Middle, PoleTop, LeanRight, LeanBack;
        /// <summary>how much of the pole's red paint is left, 0..1, and how far frost has come in from the rim, 0..1</summary>
        public readonly double Paint, Frost;
        /// <summary>the side rime has grown on: 1 the reader's right, -1 left, 0 neither</summary>
        public readonly int Rime;
        public readonly int Icicles;
        /// <summary>the snow heaped at its foot (m)</summary>
        public readonly double Mound;

        public PatrolDisc(uint seed, bool hazard)
        {
            var rng = new Rng(seed);
            double Pick(double from, double to) => from + (to - from) * rng.next();
            string colour = hazard ? "#ee5a14" : Plastics[(int)(rng.next() * Plastics.Length)];
            Plastic = Coat.Of(Surface.Enamel, colour).Mixed(Coat.Of(Surface.Enamel, "#e9e6dc"), hazard ? Pick(0, 0.12) : Pick(0.04, 0.34));
            A = Pick(0.53, Widest / 2);
            B = A * Pick(0.93, 1.02);
            Square = rng.next() < 0.7 ? 2 : Pick(2.2, 2.8);
            Bow = Pick(0.07, 0.12);
            Roll = Pick(-0.07, 0.07);
            Middle = Pick(1.45, 1.7);
            PoleTop = Middle + B + Pick(0.35, 0.85);
            LeanRight = Pick(-0.09, 0.09);
            LeanBack = Pick(-0.03, 0.07);
            Paint = Pick(0.25, 0.95);
            Frost = rng.next() < 0.6 ? Pick(0.25, 1) : 0;
            Rime = rng.next() < 0.35 ? rng.next() < 0.5 ? -1 : 1 : 0;
            Icicles = rng.next() < 0.45 ? 3 + (int)(rng.next() * 5) : 0;
            Mound = Pick(0.1, 0.24);
        }

        /// <summary>half its width `y` over its middle (m; 0 past its ends)</summary>
        public double HalfWide(double y)
        {
            double t = Math.Abs(y) / B;
            return t >= 1 ? 0 : A * Math.Pow(1 - Math.Pow(t, Square), 1 / Square);
        }

        /// <summary>how far its front is behind the pole's middle line at `y`: before it in the middle, behind it past the
        /// slots (m)</summary>
        public double Depth(double y)
        {
            double t = y / (SlotAt * B);
            return Bow * (t * t - 1);
        }
    }
}

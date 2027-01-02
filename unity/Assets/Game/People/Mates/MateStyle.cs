using System.Collections.Generic;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>The three locals who ride the mountain hard, by how each rides; who they are to the player is <see cref="MateStyle.Name"/></summary>
    public enum Mate { Smooth, Heavy, Playful }

    /// <summary>
    /// How each of the three rides: the one place to tune them. Speeds are m/s, pulls are in g, distances m, times s.
    /// </summary>
    public sealed class MateStyle
    {
        public Mate Who { get; private set; }
        /// <summary>what the player reads</summary>
        public string Name { get; private set; }
        /// <summary>
        /// The fastest he lets it run. More skilled riders' measured top speeds average 17 m/s (61.3 +- 10.2 km/h) with a fastest of
        /// 22.7, and that in slow zones (Carus and Mamaqi-Kapllani 2023, PMC10094303); these three are the best on the hill, on open runs
        /// </summary>
        public double Top { get; private set; }
        /// <summary>a turn to each side takes this long and pulls this hard, which sets how wide it is</summary>
        public double TurnS { get; private set; }
        public double TurnG { get; private set; }
        /// <summary>snow between him and the strip the player rides in as he goes by</summary>
        public double Margin { get; private set; }
        /// <summary>what he weighs, board and all (kg): a shove is shared out by it</summary>
        public double Weight { get; private set; }
        /// <summary>how often, past the player, he cuts across in front, and how long he throws the snow</summary>
        public double Cuts { get; private set; }
        public double SlashS { get; private set; }
        /// <summary>s between pops off whatever is there, about</summary>
        public double PopEvery { get; private set; }
        /// <summary>he tucks when he is this far under the speed he wants (m/s)</summary>
        public double TuckUnder { get; private set; }

        /// <summary>half the width of his turns: a swing of this pull and period (amp = a T^2 / 4 pi^2)</summary>
        public double Swing => TurnG * Crowd.G * TurnS * TurnS / (4 * System.Math.PI * System.Math.PI);

        public static readonly IReadOnlyList<MateStyle> All = new[]
        {
            // long hard carves, and the fastest way down between them
            new MateStyle
            {
                Who = Mate.Smooth, Name = "Drew", Top = 25, TurnS = 4.6, TurnG = 0.62, Margin = 1.0, Weight = 85,
                Cuts = 0.6, SlashS = 0.25, PopEvery = 22, TuckUnder = 3,
            },
            // straight down the hill, and what is in the way moves
            new MateStyle
            {
                Who = Mate.Heavy, Name = "Kyle", Top = 27, TurnS = 7, TurnG = 0.1, Margin = 0.7, Weight = 110,
                Cuts = 0.45, SlashS = 0.3, PopEvery = 40, TuckUnder = 1,
            },
            // short quick turns, slashes, pops and snow in your face
            new MateStyle
            {
                Who = Mate.Playful, Name = "Max", Top = 23, TurnS = 2.8, TurnG = 0.75, Margin = 1.2, Weight = 75,
                Cuts = 0.95, SlashS = 0.45, PopEvery = 7, TuckUnder = 6,
            },
        };

        public static MateStyle Of(Mate who) => All[(int)who];
    }
}

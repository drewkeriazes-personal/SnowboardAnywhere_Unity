using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>How groomed snow sounds, for picking one by ear (-groomed)</summary>
    public enum GroomedSound { Corduroy, Carpet, Hush }

    /// <summary>
    /// What is under the board, as the shares of the three snows the ear can tell apart; they sum to 1. Chop is broken snow,
    /// part soft and part scrape; steep, windblown snow off the groomers scrapes too; slush is powder's soft end.
    /// </summary>
    public readonly struct SnowShares
    {
        SnowShares(double powder, double groomed, double ice)
        {
            Powder = powder;
            Groomed = groomed;
            Ice = ice;
        }

        public double Powder { get; }
        public double Groomed { get; }
        public double Ice { get; }

        /// <summary>a share from which the snow is called by its name (<see cref="Landing"/>)</summary>
        const double Named = 0.4;

        public static SnowShares Of(SnowState snow, double slopeDeg, double canopy)
        {
            double chop = Unit(snow.chop), ice = Unit(snow.ice), groomed = Unit(snow.groomed), powder = Unit(snow.powder);
            double rest = Unit(1 - groomed - powder - ice - chop - snow.slush);
            double crust = rest * Unit((slopeDeg - 25) / 15) * (canopy < 0.3 ? 1 : 0.3);
            double p = powder + 0.8 * Unit(snow.slush) + 0.55 * chop;
            double i = ice + 0.3 * chop + 0.6 * crust;
            double g = groomed + 0.15 * chop + 0.2 * Unit(snow.slush) + (rest - 0.6 * crust);
            double sum = p + g + i;
            return sum > 1e-6 ? new SnowShares(p / sum, g / sum, i / sum) : new SnowShares(0, 1, 0);
        }

        /// <summary>the landing this snow makes; bare rock under the board counts as hard</summary>
        public BoardSlot Landing(double rock) =>
            Ice + rock >= Named ? BoardSlot.LandIce : Powder >= Named ? BoardSlot.LandPowder : BoardSlot.LandGroomed;

        public static double Unit(double v) => v > 0 ? (v < 1 ? v : 1) : 0;
    }

    /// <summary>One frame of the ride as the board's sounds take it (<see cref="BoardMix.Of"/>); shares and pushes are 0..1</summary>
    public struct BoardFrame
    {
        public double Speed;
        public SnowShares Snow;
        /// <summary>the snow left between the rocks</summary>
        public double SnowLeft;
        /// <summary>the board is on snow and riding: not in the air, on a rail, a lift or on foot</summary>
        public bool OnSnow;
        /// <summary>how far the board is on edge, and which one</summary>
        public double Edge;
        public bool Toe;
        /// <summary>a hard carve's bite: how hard it is driven times how hard it pulls</summary>
        public double Drive;
        /// <summary>the board going sideways, and how new that is: 1 as it starts, gone about a second later</summary>
        public double Scrub, FreshScrub;
        /// <summary>how near a press is to going over: the end he stands on digs in</summary>
        public double Give;
        /// <summary>1 as an edge sets, gone in about half a second</summary>
        public double Slice;
        /// <summary>how new the push into deep snow is, from an edge or a slide</summary>
        public double FreshPush;
        /// <summary>1 on a landing, gone in about half a second: the ride away</summary>
        public double Away;
        public bool Tuck, OnLift;
        /// <summary>rock under the board, which the wind makes room for</summary>
        public double Rock;
        public GroomedSound Groomed;
    }

    /// <summary>
    /// The board's steady sounds as a pure function: the ride's numbers in, each slot's level and lowpass corner out. The
    /// takes are levelled (<see cref="Take.SteadyRms"/>), so a level here is loudness: 1 is about -14 dB full scale.
    /// One thing stands out at a time: a carve or a brake pushes the glide down, ice takes the carve's place, and powder
    /// gives a push where hard snow gives either.
    /// </summary>
    public static class BoardMix
    {
        /// <summary>m/s: riding speed, where the snow is at its full level</summary>
        public const double FullSpeed = 20;
        /// <summary>the wind at the ears starts here (m/s), and is as loud as it gets at WindCap</summary>
        public const double WindFrom = 4, WindCap = 0.45;

        /// <summary>
        /// Writes each steady slot's level and corner (Hz) at its <see cref="BoardSlot"/>. Ice is one scrape, never clicks: it
        /// only gets louder and brighter with speed and with the edge.
        /// </summary>
        public static void Of(in BoardFrame f, float[] gain, float[] high)
        {
            double v = Math.Pow(SnowShares.Unit(f.Speed / FullSpeed), 1.2), moving = SnowShares.Unit(f.Speed / 3);
            double left = f.OnSnow ? SnowShares.Unit(f.SnowLeft) * moving : 0;
            double powder = f.Snow.Powder, groomed = f.Snow.Groomed, ice = f.Snow.Ice, firm = 1 - powder;
            double carve = Geom2D.SmoothStep(f.Edge, 0.15, 0.7) * SnowShares.Unit(f.Speed / 10) * (1 - SnowShares.Unit(f.Scrub * 1.5));
            double away = 1 + 1.2 * f.Away, push = Math.Max(f.FreshPush, 0.7 * f.Give);

            void Put(BoardSlot slot, double level, double corner)
            {
                gain[(int)slot] = (float)level;
                high[(int)slot] = (float)corner;
            }

            Put(BoardSlot.Powder, left * powder * (0.025 + 0.03 * v) * away, 300 + 6 * f.Speed);
            Put(BoardSlot.PowderPush, left * powder * 0.35 * push * (0.4 + 0.6 * v), 600 + 1000 * push);
            double glide = left * groomed * (0.09 + 0.2 * v) * (1 - 0.8 * carve) * (1 - 0.7 * SnowShares.Unit(f.Scrub)) * away;
            Put(BoardSlot.Groomed, glide, f.Groomed == GroomedSound.Hush ? 380 + 9 * f.Speed
                : f.Groomed == GroomedSound.Carpet ? 800 + 16 * f.Speed : 3200 + 40 * f.Speed);
            double slice = (0.2 + 0.3 * f.Slice + 0.08 * f.Drive) * carve * (0.4 + 0.6 * v);
            Put(BoardSlot.Carve, left * firm * (1 - 0.9 * ice) * slice,
                (4200 + 800 * f.Edge + 1000 * f.Drive) * (f.Toe ? 1.12 : 0.88));
            double grate = Math.Max(carve, SnowShares.Unit(Math.Max(f.Scrub, f.Give)));
            Put(BoardSlot.Ice, left * ice * (0.1 + 0.2 * v + 0.22 * grate) * away, 4200 + 140 * f.Speed + 3000 * grate);
            double rush = Math.Max(1.3 * f.FreshScrub + 0.12 * f.Scrub, f.Give);
            Put(BoardSlot.Brake, left * (1 - 0.9 * powder) * rush * (0.35 + 0.65 * v), 2200 + 3800 * f.FreshScrub + 1200 * ice);

            double air = f.OnLift ? 0.25 : f.OnSnow ? 1 - 0.45 * SnowShares.Unit(f.Rock) : 1;
            double wind = Math.Min(WindCap, 0.0011 * Math.Pow(Math.Max(0, f.Speed - WindFrom), 1.8)) * (f.Tuck ? 1.4 : 1) * air;
            Put(BoardSlot.Wind, wind, 280 + 22 * f.Speed);
        }
    }
}

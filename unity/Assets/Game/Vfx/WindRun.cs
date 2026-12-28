using System;

namespace SnowboardAnywhere.Game.Vfx
{
    /// <summary>
    /// How far a gusting wind has blown, summed a frame at a time, for what runs on it: the wind now times the clock would send
    /// a streak hundreds of metres on when a gust changes it.
    /// </summary>
    public sealed class WindRun
    {
        /// <summary>it starts over past this (m), where a float still holds a centimetre</summary>
        const double Wrap = 1e5;

        /// <summary>metres blown to the east and north, and in all</summary>
        public double East { get; private set; }
        public double North { get; private set; }
        public double Length { get; private set; }

        /// <summary>dt s more of a wind (m/s)</summary>
        public void Step(double dt, double east, double north)
        {
            if (!(dt > 0)) return;
            East = (East + east * dt) % Wrap;
            North = (North + north * dt) % Wrap;
            Length = (Length + Math.Sqrt(east * east + north * north) * dt) % Wrap;
        }
    }
}

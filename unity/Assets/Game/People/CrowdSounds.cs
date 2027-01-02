using System.Collections.Generic;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The crowd's skis and boards on the snow, heard as they go past: the two nearest riders who are moving and drawn, each
    /// louder the faster it goes and the harder it leans. Two, so a busy green is a rider going by and not a roar.
    /// </summary>
    public sealed class CrowdSounds
    {
        /// <summary>the level at Fast m/s, going straight, and how much a full lean adds</summary>
        const double Level = 0.2, Edge = 0.6, Fast = 11;
        /// <summary>times the recording's pitch: two thin skis hiss higher than one wide board</summary>
        const double Skis = 1.06, Board = 0.94;

        public void Step(IReadOnlyList<CrowdRider> riders, WorldSound world)
        {
            CrowdRider first = null, second = null;
            double least = double.PositiveInfinity, next = double.PositiveInfinity;
            foreach (var g in riders)
            {
                if (!g.OnSnow && !(g.Grounded && g.State == CrowdState.Down)) continue; // sliding along on his side he is heard too
                double metres = (new V3(g.X, g.Y, g.Z) - world.At).Length;
                if (metres < least) (second, next, first, least) = (first, least, g, metres);
                else if (metres < next) (second, next) = (g, metres);
            }
            Keep(first, world);
            Keep(second, world);
        }

        static void Keep(CrowdRider g, WorldSound world)
        {
            if (g == null) return;
            double level = Level * Geom2D.SmoothStep(g.Speed, 0, Fast) * (1 + Edge * System.Math.Abs(g.Lean) / g.LeanMax);
            world.Keep(g.Id, WorldSlot.RiderPass, new V3(g.X, g.Y, g.Z), level, g.Skis ? Skis : Board);
        }
    }
}

using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Audio.Dsp;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// The three as they are heard: a board hard on its edge, coming up from behind well before he is there, and a whistle with each
    /// thing said. It is the player's warning, so it is louder and carries further than the crowd going by.
    /// </summary>
    public sealed class MateSounds
    {
        /// <summary>the level at Fast m/s going straight, what a full edge adds, and a board thrown across</summary>
        const double Level = 0.5, Edge = 0.8, Slash = 1.6, Fast = 14;
        /// <summary>times the recording's pitch: lower for a heavier man</summary>
        const double Pitch = 0.9, Kg = 85;
        const double WhistleLevel = 0.5;

        public void Step(Mates mates, WorldSound world)
        {
            for (int i = 0; i < mates.Out.Count; i++)
            {
                var m = mates.Out[i];
                var b = m.Body;
                if (!b.OnGround || b.Speed < 1) continue;
                double level = Level * Geom2D.SmoothStep(b.Speed, 0, Fast) *
                    (1 + Edge * Math.Min(1, Math.Abs(b.EdgeAngle)) + (m.Slashing ? Slash : 0));
                world.Keep((int)m.Style.Who, WorldSlot.MatePass, At(b), level, Pitch * Math.Pow(Kg / m.Style.Weight, 0.3));
            }
            for (int i = 0; i < mates.Calls.Count; i++)
                if (mates.Calls[i].Say <= MateSay.Race) world.Hit(WorldSlot.Whistle, At(mates.Calls[i].By.Body), WhistleLevel);
        }

        static V3 At(Rider b) => new V3(b.X, b.Y, b.Z + 1);
    }
}

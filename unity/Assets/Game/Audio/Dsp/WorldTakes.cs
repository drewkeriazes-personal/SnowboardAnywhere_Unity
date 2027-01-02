using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Audio.Dsp
{
    /// <summary>
    /// The sounds that have a place on the mountain, each a folder of recordings (<see cref="WorldTakes.FolderOf"/>). The
    /// steady ones come first and play as long as they are asked for; the rest, from LiftClunk on, are hits.
    /// </summary>
    public enum WorldSlot { LiftMotor, Murmur, LodgeMusic, RiderPass, MatePass, LiftClunk, Chickadee, Jay, Raven, Whistle }

    /// <summary>How far a sound carries: at full level within <see cref="Near"/> m, gone at <see cref="Reach"/> m</summary>
    public readonly struct Carry
    {
        public Carry(double near, double reach) { Near = near; Reach = reach; }

        public double Near { get; }
        public double Reach { get; }

        /// <summary>half as loud at twice the distance, as in the open, and faded out over the last half of the reach</summary>
        public double Gain(double metres) =>
            Near / Math.Max(metres, Near) * (1 - Geom2D.SmoothStep(metres, Reach / 2, Reach));

        /// <summary>Hz: the lowpass corner, as far sounds are duller</summary>
        public static double Corner(double metres) => 9000 / (1 + metres / 30);
    }

    /// <summary>
    /// The world's recordings, by slot. A slot takes any number of files under any names. A new sound is a
    /// <see cref="WorldSlot"/>, its row in the tables here (and its band in <see cref="SnowBand"/> if steady) and a folder. The
    /// whistle is made in code (<see cref="Dsp.Whistle"/>), and what is in its folder is played too.
    /// </summary>
    public sealed class WorldTakes
    {
        /// <summary>under a Resources folder</summary>
        public const string Root = "WorldSounds";
        /// <summary>the slots before this one are steady</summary>
        public const int Steady = (int)WorldSlot.LiftClunk;

        static readonly string[] Folders =
            { "lift-motor", "murmur", "lodge-music", "rider-pass", "rider-pass", "lift-clunk", "chickadee", "jay", "raven", "whistle" };
        static readonly Carry[] Carries =
        {
            new Carry(12, 160), new Carry(15, 140), new Carry(12, 120), new Carry(3, 45),
            new Carry(9, 110), // the same recordings, hard on an edge: the player has to hear him coming
            new Carry(10, 110), new Carry(20, 130), new Carry(20, 160), new Carry(30, 260), new Carry(25, 160),
        };

        readonly Take[][] _takes;

        /// <param name="load">a folder's recordings; none for a folder that is missing or empty, which leaves its slot silent</param>
        public WorldTakes(Func<string, IEnumerable<WindClip>> load)
        {
            _takes = SoundTakes.Fill(Folders.Length, i => load(FolderOf((WorldSlot)i))
                .Concat((WorldSlot)i == WorldSlot.Whistle ? Dsp.Whistle.Takes() : Enumerable.Empty<WindClip>())
                .Select(c => i >= Steady ? Take.Hit(c)
                    : IsWhole((WorldSlot)i) ? Take.Whole(c, SnowBand.Of((WorldSlot)i)) : Take.Steady(c, SnowBand.Of((WorldSlot)i))));
        }

        /// <summary>a steady sound with words or a tune in it, which a cut would spoil: its takes are played from start to end</summary>
        public static bool IsWhole(WorldSlot slot) => slot == WorldSlot.Murmur || slot == WorldSlot.LodgeMusic;

        public static string FolderOf(WorldSlot slot) => $"{Root}/{Folders[(int)slot]}";
        public static Carry CarryOf(WorldSlot slot) => Carries[(int)slot];

        public Take[] Of(WorldSlot slot) => _takes[(int)slot];
    }
}

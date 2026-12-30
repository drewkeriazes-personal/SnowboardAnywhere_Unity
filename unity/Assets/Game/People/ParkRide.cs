using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>what a park rider is at: coming in to wait, waiting his turn, on the snow of his route, or in the air</summary>
    public enum ParkPhase { Arrive, Wait, Snow, Air }

    /// <summary>
    /// what he did about a jump: rode it, or went round it by choice, too slow, too fast or because somebody was in the way
    /// </summary>
    public enum ParkChoice { Ride, Choice, Slow, Fast, Blocked, NoSpeed }

    /// <summary>One rider's ride down a park route, held on his <see cref="CrowdRider"/>.</summary>
    public sealed class ParkRide
    {
        public ParkRoute Route;
        public ParkPhase Phase;
        /// <summary>
        /// the next place he decides at (its number on the route), and the jumps he is over and the way round he is on now, or
        /// null
        /// </summary>
        public int Next;
        public ParkStop Over, Round;
        /// <summary>which of <see cref="Over"/>'s jumps is next, the lip he is going for (m along) and his speed there (m/s)</summary>
        public int Jump;
        public double LipAt, LipSpeed;
        /// <summary>the glide to that lip: his squared speed at the start of each metre from GlideFrom</summary>
        public readonly List<double> Glide = new List<double>();
        public double GlideFrom;
        /// <summary>
        /// the flight he is on, how long he has been on it (s), and the lip's height and the snow's normals he goes between
        /// </summary>
        public JumpFlight Flight;
        public double AirT, LipZ;
        public readonly double[] LipN = new double[3], DownN = new double[3];
        /// <summary>seconds since he last landed, and to wait before he goes</summary>
        public double Since = 100, WaitLeft;
        /// <summary>where he waits: m along the route and to the right of it; he rides in to it and out of it</summary>
        public int Slot;
        public double SlotAt, SlotAside;
        /// <summary>turns between jumps: their length (m) and where in one he is; goes for a grab when there is time</summary>
        public double Wave, Phase0;
        /// <summary>he takes them up again from here (m along)</summary>
        public double TurnsFrom;
        public bool Grabs;
        public ParkBody Body;
        public bool Committed => Over != null;
    }

    /// <summary>a jump, or a few in one go, ridden or gone round: for the tests and the log</summary>
    public readonly struct ParkPass
    {
        public readonly CrowdRider Who;
        public readonly ParkRoute Route;
        public readonly ParkStop Stop;
        /// <summary>which of the stop's jumps, what he did, and where he came down (m along that jump; NaN: he went round)</summary>
        public readonly int Jump;
        public readonly ParkChoice Choice;
        public readonly double DownS;

        public ParkPass(CrowdRider who, ParkRoute route, ParkStop stop, int jump, ParkChoice choice, double downS)
        {
            Who = who; Route = route; Stop = stop; Jump = jump; Choice = choice; DownS = downS;
        }
    }
}

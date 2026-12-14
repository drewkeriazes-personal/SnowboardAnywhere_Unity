using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Monster
{
    /// <summary>
    /// Where the monster's big prints go: a ring of <see cref="Max"/> slots, the oldest reused first, each print laid
    /// just above the snow so it does not z-fight it. Footprints draws them.
    /// </summary>
    public sealed class FootprintRing
    {
        public const int Max = 160;
        /// <summary>m above the snow</summary>
        public const double Lift = 0.015;

        int _head;

        /// <summary>prints on the snow</summary>
        public int Count { get; private set; }

        /// <summary>the slot for a print at pack (x, y) and the height it sits at</summary>
        public (int Slot, double Z) Add(double x, double y, IGround ground)
        {
            int s = _head;
            _head = (_head + 1) % Max;
            if (Count < Max) Count++;
            return (s, ground.groundHeight(x, y) + Lift);
        }

        public void Clear() => Count = _head = 0;
    }
}

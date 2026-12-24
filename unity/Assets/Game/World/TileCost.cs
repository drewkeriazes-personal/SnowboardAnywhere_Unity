namespace SnowboardAnywhere.Game.World
{
    /// <summary>A tile that landed with data in a <see cref="PackStream"/>, and what it cost.</summary>
    public readonly struct TileCost
    {
        /// <summary>the set's folder: fine, coarse, mid, far, mask, ao, dir, moguls, traffic, afternoonBumps</summary>
        public readonly string Set;
        /// <summary>Stopwatch timestamp of its hand-over on the main thread</summary>
        public readonly long At;
        public readonly int Bytes;
        /// <summary>on a worker: the file read, then the PNG decode</summary>
        public readonly double ReadMs, DecodeMs;
        /// <summary>on the main thread: the set taking it and the <see cref="PackStream.TileLoaded"/> handlers</summary>
        public readonly double ApplyMs;

        public TileCost(string set, long at, int bytes, double readMs, double decodeMs, double applyMs)
        {
            Set = set;
            At = at;
            Bytes = bytes;
            ReadMs = readMs;
            DecodeMs = decodeMs;
            ApplyMs = applyMs;
        }
    }
}

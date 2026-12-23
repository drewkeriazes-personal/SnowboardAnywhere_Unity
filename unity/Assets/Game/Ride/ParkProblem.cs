using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// why a pack's park entry is not built. Hill: too flat, too steep or too rough for it (a rail or box also with no length).
    /// PipeSize: a pipe with no line or not all its sizes. PipeKnobs: -pipeTest's are bad, and the pipe stands at its own sizes
    /// </summary>
    public enum ParkProblemReason { UnknownSize, UnknownKind, Hill, OnPipe, PipeSize, PipeKnobs }

    /// <summary>One entry of a pack's parks that <see cref="PackParks"/> would not build, and why.</summary>
    public sealed class ParkProblem
    {
        public readonly ParkProblemReason Reason;
        /// <summary>the sentence the log prints</summary>
        public readonly string Text;
        /// <summary>the pack's entry: one of the two, the other null</summary>
        public readonly ParkFeature Feature;
        public readonly ParkPipe Pipe;
        /// <summary>the hill's grade it was tried on (degrees downhill); NaN where the hill is not the reason</summary>
        public readonly double HillDeg;

        public ParkProblem(ParkProblemReason reason, string text, ParkFeature feature = null, ParkPipe pipe = null,
            double hillDeg = double.NaN)
        {
            Reason = reason; Text = text; Feature = feature; Pipe = pipe; HillDeg = hillDeg;
        }
    }
}

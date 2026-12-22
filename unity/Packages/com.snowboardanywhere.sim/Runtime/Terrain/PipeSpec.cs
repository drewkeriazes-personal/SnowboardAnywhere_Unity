using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A halfpipe's size and how it rides, and the `-pipeTest` knobs over them. The default is a World Cup superpipe (FIS
    /// halfpipe requirements: 6.7 m walls, 19 to 21 m lip to lip, 150 m); the flat and the lip's angle are taste values.
    /// Unity-only (no TS twin).
    /// </summary>
    public sealed class PipeSpec
    {
        public static readonly PipeSpec Superpipe = new PipeSpec(6.7, 20, 4, 83, 150, 1, Tuning.HeadFollow, 1.5);

        static readonly string[] Names = { "wall", "width", "flat", "lip", "length", "drag", "follow", "load" };

        /// <summary>the wall's height square to the hill, the width lip to lip, the flat's width and the length (m)</summary>
        public readonly double Wall, Width, Flat, Length;
        /// <summary>the wall's angle at the lip (degrees from the flat)</summary>
        public readonly double Lip;
        /// <summary>the share of the snow's and the air's drag it has: 0 glides without any</summary>
        public readonly double Drag;
        /// <summary>how fast a board with no weight on it turns to its travel (1/s), fading out as the weight comes back to 1 g</summary>
        public readonly double Follow;
        /// <summary>
        /// the most weight (g) the edge gets from the curve's push: at 1.5 a full carve in the curve loads the rider about
        /// 4 g in all, where all of the push at speed would let the edge hold twice that
        /// </summary>
        public readonly double Load;

        public PipeSpec(double wall, double width, double flat, double lip, double length, double drag, double follow, double load)
        {
            Wall = wall; Width = width; Flat = flat; Lip = lip; Length = length; Drag = drag; Follow = follow; Load = load;
        }

        /// <summary>
        /// Reads `-pipeTest`: any subset of the knobs over <see cref="Superpipe"/> (<see cref="Knobs.Read"/>, which throws on a
        /// bad one). Null or empty is the superpipe.
        /// </summary>
        public static PipeSpec Parse(string text)
        {
            var d = Superpipe;
            if (string.IsNullOrWhiteSpace(text)) return d;
            var v = new[] { d.Wall, d.Width, d.Flat, d.Lip, d.Length, d.Drag, d.Follow, d.Load };
            Knobs.Read("pipe", text, Names, v);
            return new PipeSpec(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7]);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "wall={0},width={1},flat={2},lip={3},length={4},drag={5},follow={6},load={7}",
            Wall, Width, Flat, Lip, Length, Drag, Follow, Load);
    }
}

using System.Globalization;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A halfpipe's size and how it rides, and the `-pipeTest` knobs over them. The default is a World Cup superpipe (FIS
    /// halfpipe requirements: 6.7 m walls, 19 to 21 m lip to lip, 150 m); the flat, the lip's angle and the air's
    /// numbers are taste values. Unity-only (no TS twin).
    /// </summary>
    public sealed class PipeSpec
    {
        static readonly string[] Names =
            { "wall", "width", "flat", "lip", "length", "drag", "follow", "load", "aim", "drop", "pop", "land", "hard", "mu",
              "pump", "roll" };
        static readonly double[] Default =
            { 6.7, 20, 4, 83, 150, 1, Tuning.HeadFollow, 1.5, 20, 0.5, 0.15, 0.25, 4.0 / 3, 0.05, 0.2, Tuning.TakeoffSpeed };
        public static readonly PipeSpec Superpipe = new PipeSpec(Default);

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

        /// <summary>how badly aimed a takeoff the rider still turns all the way in (degrees); at twice it none of it</summary>
        public readonly double Aim;
        /// <summary>how far under the lip an aimed air comes back to the wall (m)</summary>
        public readonly double Drop;
        /// <summary>how long before the lip, and after it, a pop still goes up the wall (s)</summary>
        public readonly double Pop;
        /// <summary>the share of a hill landing's fixed cost a clean one on the wall pays: the wall runs the way he falls</summary>
        public readonly double Land;
        /// <summary>what a speed into the pipe's snow counts for over the hill's: 4/3 crashes at 12 m/s where the hill takes 16</summary>
        public readonly double Hard;

        /// <summary>
        /// the base's friction as a share of the weight on it: snowboards measure 0.026 to 0.143 (Wolfsperger et al. 2021)
        /// </summary>
        public readonly double Mu;
        /// <summary>
        /// how far his weight moves up out of a squat (m), which in the curve is work done against its push: at 0.2 a well timed
        /// stand-up at 13 m/s is worth about 0.3 m of air
        /// </summary>
        public readonly double Pump;
        /// <summary>the most speed square to the lip he rolls in off the deck with (m/s); faster he flies out</summary>
        public readonly double Roll;

        /// <summary>a number for each of <see cref="Names"/></summary>
        PipeSpec(double[] v)
        {
            Wall = v[0]; Width = v[1]; Flat = v[2]; Lip = v[3]; Length = v[4]; Drag = v[5]; Follow = v[6]; Load = v[7];
            Aim = v[8]; Drop = v[9]; Pop = v[10]; Land = v[11]; Hard = v[12]; Mu = v[13]; Pump = v[14]; Roll = v[15];
        }

        /// <summary>
        /// Reads `-pipeTest`: any subset of the knobs over `on` (null: <see cref="Superpipe"/>; <see cref="Knobs.Read"/>, which
        /// throws on a bad one). Null or empty is `on` itself.
        /// </summary>
        public static PipeSpec Parse(string text, PipeSpec on = null)
        {
            on ??= Superpipe;
            if (string.IsNullOrWhiteSpace(text)) return on;
            var v = (double[])Default.Clone();
            v[0] = on.Wall; v[1] = on.Width; v[4] = on.Length;
            Knobs.Read("pipe", text, Names, v);
            return new PipeSpec(v);
        }

        /// <summary>a pipe of these sizes (m), which rides as the superpipe does</summary>
        public static PipeSpec Sized(double wall, double width, double length)
        {
            var v = (double[])Default.Clone();
            v[0] = wall; v[1] = width; v[4] = length;
            return new PipeSpec(v);
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture,
            "wall={0},width={1},flat={2},lip={3},length={4},drag={5},follow={6},load={7},"
            + "aim={8},drop={9},pop={10},land={11},hard={12:0.##},mu={13},pump={14},roll={15}",
            Wall, Width, Flat, Lip, Length, Drag, Follow, Load, Aim, Drop, Pop, Land, Hard, Mu, Pump, Roll);
    }
}

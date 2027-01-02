using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// What the game needs of a board design besides its mesh and picture: its length, its main colour, what it is built for
    /// (<see cref="BoardTune"/> is how that rides) and how far back on it he stands. Its sizes are <see cref="BoardPlan"/>'s. Plain C#.
    /// </summary>
    public readonly struct BoardShape
    {
        static readonly Dictionary<BoardArt, BoardShape> Designs = new Dictionary<BoardArt, BoardShape>
        {
            [BoardArt.MountainRepair] = new BoardShape(BoardArt.MountainRepair, "#e4e9ea", BoardType.AllMountain),
            [BoardArt.RetroStripes] = new BoardShape(BoardArt.RetroStripes, "#191a20", BoardType.PowderSurfer),
            [BoardArt.NightMoon] = new BoardShape(BoardArt.NightMoon, "#bdbdb2", BoardType.Freestyle),
            [BoardArt.TwinSuns] = new BoardShape(BoardArt.TwinSuns, "#1d4ed0", BoardType.Park),
            [BoardArt.Ridgeline] = new BoardShape(BoardArt.Ridgeline, "#24252c", BoardType.AllMountainFreestyle),
            [BoardArt.TealLeaves] = new BoardShape(BoardArt.TealLeaves, "#74cfc4"), // what it is for is not known
            [BoardArt.Mini] = new BoardShape(BoardArt.Mini, "#8ba59b"),
        };

        /// <summary>m, tip to tip</summary>
        public float Length { get; }
        /// <summary>"#rrggbb", for where the board is drawn plain (the gondola's rack)</summary>
        public string Colour { get; }

        public BoardType Type { get; }
        /// <summary>m, how far behind the board's middle his stance is: set back from the edge's middle, which the longer nose moves too</summary>
        public float Setback { get; }

        BoardShape(BoardArt art, string colour, BoardType type = BoardType.Plain)
        {
            var plan = BoardPlan.Of(art);
            (Length, Colour, Type, Setback) = (plan.Length / 1000, colour, type, plan.Stance / 1000);
        }

        /// <summary>what the design is built for; Plain for the plain board</summary>
        public static BoardType TypeOf(BoardArt art) => Of(art)?.Type ?? BoardType.Plain;

        /// <summary>the design's, or null for the plain board, which takes the outfit's colour</summary>
        public static BoardShape? Of(BoardArt art) => Designs.TryGetValue(art, out var s) ? s : (BoardShape?)null;
    }
}

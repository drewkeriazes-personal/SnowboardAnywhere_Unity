using System.Collections.Generic;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// What the game needs of a board design besides its mesh and picture: its length, its main colour, what it is built for
    /// (<see cref="BoardTune"/> is how that rides) and how far back on it he stands. Its outline is tools/gear_art/outline.py's. Plain C#.
    /// </summary>
    public readonly struct BoardShape
    {
        static readonly Dictionary<BoardArt, BoardShape> Designs = new Dictionary<BoardArt, BoardShape>
        {
            [BoardArt.MountainRepair] = new BoardShape(1.58f, "#e4e9ea", BoardType.AllMountain, 0.02f),
            [BoardArt.RetroStripes] = new BoardShape(1.55f, "#191a20", BoardType.PowderSurfer, 0.065f),
            [BoardArt.NightMoon] = new BoardShape(1.58f, "#bdbdb2", BoardType.Park),
            [BoardArt.TealLeaves] = new BoardShape(1.48f, "#74cfc4"), // an estimate, from the board's proportions; what it is for is not known
            [BoardArt.Mini] = new BoardShape(0.90f, "#8ba59b"), // an estimate
        };

        /// <summary>m, tip to tip</summary>
        public float Length { get; }
        /// <summary>"#rrggbb", for where the board is drawn plain (the gondola's rack)</summary>
        public string Colour { get; }

        public BoardType Type { get; }
        /// <summary>m, how far behind the board's middle his stance is: set back from the edge's middle, which the longer nose moves too</summary>
        public float Setback { get; }

        BoardShape(float length, string colour, BoardType type = BoardType.Plain, float setback = 0) =>
            (Length, Colour, Type, Setback) = (length, colour, type, setback);

        /// <summary>what the design is built for; Plain for the plain board</summary>
        public static BoardType TypeOf(BoardArt art) => Of(art)?.Type ?? BoardType.Plain;

        /// <summary>the design's, or null for the plain board, which takes the outfit's colour</summary>
        public static BoardShape? Of(BoardArt art) => Designs.TryGetValue(art, out var s) ? s : (BoardShape?)null;
    }
}

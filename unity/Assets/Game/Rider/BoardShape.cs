using System.Collections.Generic;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// What the game needs of a board design besides its mesh and picture: its length and its main colour. Its outline is
    /// tools/gear_art/outline.py's. Looks only: the sim rides every design as the plain board. Plain C#.
    /// </summary>
    public readonly struct BoardShape
    {
        static readonly Dictionary<BoardArt, BoardShape> Designs = new Dictionary<BoardArt, BoardShape>
        {
            [BoardArt.MountainRepair] = new BoardShape(1.58f, "#e4e9ea"),
            [BoardArt.RetroStripes] = new BoardShape(1.55f, "#191a20"),
            [BoardArt.NightMoon] = new BoardShape(1.58f, "#bdbdb2"),
            [BoardArt.TealLeaves] = new BoardShape(1.48f, "#74cfc4"), // an estimate, from the board's proportions
            [BoardArt.Mini] = new BoardShape(0.90f, "#8ba59b"), // an estimate
        };

        /// <summary>m, tip to tip</summary>
        public float Length { get; }
        /// <summary>"#rrggbb", for where the board is drawn plain (the gondola's rack)</summary>
        public string Colour { get; }

        BoardShape(float length, string colour) => (Length, Colour) = (length, colour);

        /// <summary>the design's, or null for the plain board, which takes the outfit's colour</summary>
        public static BoardShape? Of(BoardArt art) => Designs.TryGetValue(art, out var s) ? s : (BoardShape?)null;
    }
}

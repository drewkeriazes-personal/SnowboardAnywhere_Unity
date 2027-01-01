using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>What the board picked is and how it rides.</summary>
    public static partial class SettingsRows
    {
        static string BoardLine(Settings s)
        {
            var art = RiderLook.BoardOf(s.Outfit);
            var type = BoardShape.TypeOf(art);
            string line = type switch
            {
                BoardType.Park => "Park board. Quick and forgiving, pops high, easy to press and the same both ways. "
                    + "Gives up some edge on hard snow.",
                BoardType.AllMountain => "All mountain board. Carves hardest and holds on ice, steady in rough snow. "
                    + "Slower to turn, and it rides better forward.",
                BoardType.PowderSurfer => "Powder surfer. Keeps its speed in deep snow and slashes easily. "
                    + "On a groomer the tail slides out early: ease off and it grips again.",
                _ when art == BoardArt.Plain => "Plain board, in your own colour. The all-rounder the game was tuned on.",
                _ => "Rides as the plain board.",
            };
            return type == BoardType.Plain || Str(s["jumpMode"]) == "real" ? line : line + " In Arcade it rides as the plain board.";
        }
    }
}

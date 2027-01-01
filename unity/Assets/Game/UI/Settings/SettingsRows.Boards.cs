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
                BoardType.Park => "Park board. The most pop of them all, lively both ways and easy to press. "
                    + "Sinks a little in deep snow.",
                BoardType.AllMountain => "All mountain board. Carves hardest, holds on ice and pops high. "
                    + "Stiffer: it asks more of a press and bites back when an edge catches.",
                BoardType.PowderSurfer => "Powder surfer. Keeps its speed in deep snow and slashes easily. "
                    + "On a groomer the tail slides out early: ease off and it grips again.",
                BoardType.Freestyle => "Freestyle board. Soft and forgiving: the easiest to press, butter and ride backward. "
                    + "Lets go sooner in a hard carve and on ice.",
                BoardType.AllMountainFreestyle => "All mountain freestyle board. Grips ice, floats a little and is easy to press and ride "
                    + "backward. Carves and pops a step below the all mountain board.",
                _ when art == BoardArt.Plain => "Plain board, in your own colour. The all-rounder the game was tuned on.",
                _ => "Rides as the plain board.",
            };
            return type == BoardType.Plain || Str(s["jumpMode"]) == "real" ? line : line + " In Arcade it rides as the plain board.";
        }
    }
}

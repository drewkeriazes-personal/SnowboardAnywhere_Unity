using System.Collections.Generic;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>what a run is, as it is painted: a shape and its colour (linear), and small letters under it (null: none)</summary>
    public readonly struct TrailMark
    {
        public readonly string Shape, Label;
        public readonly (float r, float g, float b) Colour;
        /// <summary>a double diamond with a white E in one and X in the other</summary>
        public readonly bool Ex;

        public TrailMark(string shape, (float, float, float) colour, string label = null, bool ex = false)
        {
            (Shape, Colour, Label, Ex) = (shape, colour, label, ex);
        }
    }

    /// <summary>
    /// What a country's trail signs look like. North America's are Vail's: blue, the arrow on a white tile and the symbol on
    /// another; extreme terrain has EX in its diamonds (Arapahoe Basin) and a park an orange oval after its symbol (Snow Summit).
    /// Europe's are the French ones (Combloux, Valloire, La Rosiere): white with dark letters, the arrow in a block of
    /// the run's colour at the end it points to, no symbol, and orange-red pads. Japan's are Vail's with Japan's colours, a guess
    /// with no photo behind it.
    /// </summary>
    public sealed class TrailSignStyle
    {
        static readonly Coat Blue = Coat.Of(Surface.Enamel, "#1d4e9c"), White = Coat.Of(Surface.Enamel, "#f4f6f8");
        public static readonly (float, float, float) Paint = Ink("#f4f6f8"), Black = Ink("#101214");
        static readonly (float, float, float) Green = Ink("#13853f"),
            SquareBlue = Ink("#1a5fb4"), Red = Ink("#d2232a"), Orange = Ink("#ee7d11");
        /// <summary>the oval of the park's own signs (ParkPaintwork)</summary>
        static readonly TrailMark Freestyle = new TrailMark("oval", Ink("#f58220"), "Freestyle Terrain");
        /// <summary>how much of a board is print, for its mean colour far off: white letters and tiles on blue, a block on white</summary>
        const double PrintShare = 0.3, BlockShare = 0.15;

        static (float, float, float) Ink(string hex) { var c = Coat.Of(Surface.Enamel, hex); return (c.R, c.G, c.B); }

        static readonly TrailSignStyle America = new TrailSignStyle(TrailGrading.NorthAmerica),
            Europe = new TrailSignStyle(TrailGrading.Europe), Japan = new TrailSignStyle(TrailGrading.Japan);

        public static TrailSignStyle Of(TrailGrading grading) => grading switch
        {
            TrailGrading.Europe => Europe, TrailGrading.Japan => Japan, _ => America,
        };

        readonly TrailGrading _grading;

        TrailSignStyle(TrailGrading grading) { _grading = grading; }

        /// <summary>the arrow's own block carries the run's colour, and there is no symbol at the other end</summary>
        public bool ColourAtArrow => _grading == TrailGrading.Europe;
        /// <summary>an orange tag beside a groomed run</summary>
        public bool Tags => !ColourAtArrow;
        public Coat Board => ColourAtArrow ? White : Blue;
        public Coat Pad => ColourAtArrow ? TimberKit.OrangePad : TimberKit.DarkPad;
        public (float, float, float) Letters => ColourAtArrow ? Black : Paint;

        /// <summary>the board's colour where the print is too small to draw</summary>
        public Coat Far(TrailPanel p)
        {
            if (!ColourAtArrow) return Blue.Mixed(White, PrintShare);
            var (r, g, b) = Arrow(p).block;
            return White.Mixed(new Coat(Surface.Enamel, r, g, b), BlockShare);
        }

        /// <summary>the arrow and the block it is on: a lift's is dark in Europe, and a run nobody graded has no colour</summary>
        public ((float, float, float) block, (float, float, float) arrow) Arrow(TrailPanel p) =>
            !ColourAtArrow ? (Paint, Black)
            : p.Kind == TrailPanelKind.Lift ? (Black, Paint)
            : Colour(p.Difficulty) is (float, float, float) colour ? (colour, Paint) : (Paint, Black);

        /// <summary>the marks at a panel's right end, from the left, each for a tile of its own</summary>
        public IEnumerable<TrailMark> Marks(TrailPanel p, bool park)
        {
            if (Grade(p) is TrailMark grade) yield return grade;
            if (park && _grading == TrailGrading.NorthAmerica) yield return Freestyle;
        }

        TrailMark? Grade(TrailPanel p) => _grading switch
        {
            TrailGrading.Europe => null,
            TrailGrading.Japan => Colour(p.Difficulty) is (float, float, float) colour
                ? new TrailMark(p.Symbol switch { TrailSymbol.Circle => "circle", TrailSymbol.Square => "square", _ => "diamond" }, colour)
                : (TrailMark?)null,
            _ => p.Symbol switch
            {
                TrailSymbol.None => null,
                TrailSymbol.Circle => new TrailMark("circle", Green, "Easiest"),
                TrailSymbol.Square => new TrailMark("square", SquareBlue, "More Difficult"),
                TrailSymbol.Diamond => new TrailMark("diamond", Black, "Most Difficult"),
                TrailSymbol.Extreme => new TrailMark("diamonds", Black, "Extreme Terrain", true),
                _ => new TrailMark("diamonds", Black, "Experts Only"),
            },
        };

        /// <summary>the colour of the pack's word where runs are graded by colour (MapPacker's docs/pack-format.md, grading)</summary>
        (float, float, float)? Colour(string difficulty) => difficulty switch
        {
            "novice" => Green,
            "easy" => _grading == TrailGrading.Europe ? SquareBlue : Green,
            "intermediate" => Red,
            "advanced" => Black, "expert" => Black,
            "freeride" => Orange, "extreme" => Orange,
            _ => ((float, float, float)?)null,
        };
    }
}

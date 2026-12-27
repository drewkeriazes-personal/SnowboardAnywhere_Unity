using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A trail sign as Vail makes them: a flat blue panel a run on two padded wooden posts, its arrow at the left end and its
    /// symbol at the right, each on a white tile, with an orange tag beside a groomed run. Four or more stand in a heavy timber
    /// frame with steel on its corners. Sizes are guessed from photos with nobody in them, and larger than real so a name reads
    /// at riding speed. Local space: x to the reader's right, y up from the higher post's snow, the faces toward -z.
    /// </summary>
    public sealed class TrailSignKit
    {
        /// <summary>a panel and the gap to the next (m, before Size); a capital's height; the tiles; the board's thickness</summary>
        const double High = 0.5, Gap = 0.05, Cap = 0.25, Tile = 0.42, Edge = 0.04, Thick = 0.035;
        const double Narrowest = 2.3, Widest = 3.3, TagWide = 0.62, TagHigh = 0.2;
        /// <summary>the lowest panel's foot over the snow, the padding's height and width, the posts, and how deep they go (m)</summary>
        const double Foot = 1.45, PadHigh = 1.15, PadWide = 0.34, PostWide = 0.15, FramePost = 0.24, Sink = 1.2;
        const int Framed = 4;
        /// <summary>the print stands off its board (m), so neither shows through the other</summary>
        const double Off = 0.003;
        /// <summary>the print goes where its letters would be under a pixel wide, into the board's mean colour</summary>
        const double PrintGoes = 0.1, WhiteShare = 0.3;

        static readonly Coat Blue = Coat.Of(Surface.Enamel, "#1d4e9c"), Orange = Coat.Of(Surface.Enamel, "#e2701a"),
            White = Coat.Of(Surface.Enamel, "#f4f6f8");
        static readonly (float, float, float) Paint = Ink("#f4f6f8"), Black = Ink("#101214"), Green = Ink("#13853f"),
            SquareBlue = Ink("#1a5fb4");

        static (float, float, float) Ink(string hex) { var c = Coat.Of(Surface.Enamel, hex); return (c.R, c.G, c.B); }

        readonly IReadOnlyList<TrailPanel> _panels;
        readonly SignFont _font;
        readonly double _heading, _size, _board;
        readonly bool _tags;

        /// <summary>the whole sign's width, and how far each post stands from its middle (m)</summary>
        public double Wide { get; }
        public double PostAside { get; }
        bool InFrame => _panels.Count >= Framed;
        double TagRoom => _tags ? (TagWide + Gap) * _size : 0;

        /// <param name="heading">the way its reader faces (radians clockwise from north)</param>
        /// <param name="size">1: as designed, for reading at speed</param>
        public TrailSignKit(IReadOnlyList<TrailPanel> panels, double heading, SignFont font, double size = 1)
        {
            (_panels, _font, _heading, _size) = (panels, font, heading, size);
            _tags = panels.Any(p => p.Groomed);
            double em = Cap / font.CapHeight, ends = 2 * (Tile + 3 * Edge);
            _board = size * Math.Max(Narrowest, Math.Min(Widest, ends + em * panels.Max(p => font.Line(p.Name).wide)));
            double rows = _board + TagRoom;
            Wide = InFrame ? rows + 2 * FramePost + 0.04 : rows;
            PostAside = InFrame ? (rows + FramePost) / 2 + 0.02 : rows / 2 - 0.3 * size;
        }

        /// <summary>the foot of the lowest panel and the top of the highest (m)</summary>
        public double Low => Foot;
        public double Top => Foot + _panels.Count * (High + Gap) * _size - Gap * _size;

        /// <summary>the sign at one level: `left` and `right` are its posts' snow under the higher one's (m, none over 0)</summary>
        public (BuiltMesh mesh, SignPrint print) Build(double left, double right, double finest = 0)
        {
            var m = new BuiltMesh(finest);
            var print = finest < PrintGoes ? new SignPrint(_font) : null;
            double post = InFrame ? FramePost : PostWide, top = Top + (InFrame ? 0.03 + FramePost : 0.12);
            foreach (var (side, snow) in new[] { (-1, left), (1, right) })
            {
                var foot = new Float3((float)(side * PostAside), (float)(snow - Sink), 0);
                TimberKit.Post(m, foot, (float)(top - snow + Sink), post, InFrame ? TimberKit.Dark : TimberKit.Timber);
                TimberKit.Padding(m, new Float3(foot.X, (float)snow, 0), PadHigh, InFrame ? PadWide + 0.12 : PadWide);
            }
            if (InFrame) Frame(m);
            double z = InFrame ? 0 : -(PostWide + Thick) / 2;
            for (int i = 0; i < _panels.Count; i++) Row(m, print, _panels[i], Top - (High / 2 + i * (High + Gap)) * _size, z);
            float edge = (float)(Wide / 2);
            if (!InFrame) TimberKit.Ridge(m, new Float3(-edge, (float)Top, (float)z),
                new Float3((float)(edge - TagRoom), (float)Top, (float)z), 0.05, 0.035);
            return (m, print);
        }

        void Frame(BuiltMesh m)
        {
            Float3 front = new Float3(0, 0, -1), right = new Float3(1, 0, 0);
            double inner = PostAside - FramePost / 2, half = FramePost / 2;
            foreach (double y in new[] { Top + 0.03 + half, Foot - 0.03 - half })
            {
                float at = (float)y;
                m.Keep = true;
                m.Beam(new Float3((float)-inner, at, 0), new Float3((float)inner, at, 0), FramePost * 0.9, FramePost, Float3.Up,
                    TimberKit.Dark, 0.015);
                m.Keep = false;
                foreach (int side in new[] { -1, 1 })
                    TimberKit.CornerPlate(m, new Float3((float)(side * PostAside), at, (float)-half), right * -side,
                        Float3.Up * (y > Foot ? -1 : 1), front, 0.42, 0.13);
            }
            float up = (float)(Top + 0.03 + FramePost);
            TimberKit.Ridge(m, new Float3((float)-inner, up, 0), new Float3((float)inner, up, 0), FramePost * 0.9, 0.09);
            // a board behind the panels carries them in the frame
            foreach (double x in new[] { -0.3, 0.3 })
                m.Box(new Float3((float)(x * Wide), (float)((Top + Foot) / 2), 0.05f), right * 0.1f, Float3.Up * (float)(Top - Foot + 0.08),
                    front * 0.05f, TimberKit.Dark);
        }

        void Row(BuiltMesh m, SignPrint print, TrailPanel p, double y, double z)
        {
            double k = _size, half = (_board + TagRoom) / 2, x = -half + _board / 2, face = z - Thick / 2 - Off;
            Float3 front = new Float3(0, 0, -1);
            void Plate(double at, double wide, double high, Coat coat)
            {
                m.Keep = true;
                m.Box(new Float3((float)at, (float)y, (float)z), new Float3((float)wide, 0, 0), new Float3(0, (float)high, 0),
                    new Float3(0, 0, (float)Thick), coat.Clear(), 0.004);
                m.Keep = false;
            }
            Plate(x, _board, High * k, print == null ? Blue.Mixed(White, WhiteShare) : Blue);
            double tag = half - TagWide * k / 2;
            if (p.Groomed) Plate(tag, TagWide * k, TagHigh * k, Orange);
            foreach (int side in new[] { -1, 1 })
                foreach (int end in new[] { -1, 1 })
                {
                    double at = InFrame ? side * 0.3 * Wide : side * PostAside;
                    if (at < x + _board / 2)
                        TimberKit.Head(m, new Float3((float)at, (float)(y + end * (High / 2 - 0.035) * k), (float)(z - Thick / 2)),
                            front, 0.013);
                }
            if (print == null) return;
            double tile = _board / 2 - (Edge + Tile / 2) * k;
            print.Symbol("tile", x - tile, y, face, Tile * k, Paint);
            print.Symbol("arrow", x - tile, y, face, Tile * 0.9 * k, Black, TrailSignSites.Arrow(p.Leaves, _heading));
            if (p.Symbol != TrailSymbol.None) Grade(print, p.Symbol, x + tile, y, face);
            Name(print, p.Name, x, y, face);
            if (p.Groomed) print.Line("GROOMED", tag, y, face, 0.085 * k,
                Math.Min(1, 0.54 * _font.CapHeight / (0.085 * _font.Line("GROOMED").wide)), Paint);
        }

        void Name(SignPrint print, string name, double x, double y, double z)
        {
            double cap = Cap * _size, room = _board - 2 * (Tile + 3 * Edge) * _size;
            var (lines, squeeze, size) = _font.Fit(name, room * _font.CapHeight / cap);
            double apart = 1.45 * cap * size;
            for (int i = 0; i < lines.Length; i++)
                print.Line(lines[i], x, y + ((lines.Length - 1) / 2.0 - i) * apart, z, cap * size, squeeze, Paint);
        }

        /// <summary>the symbol on its tile, with its meaning in small letters under it</summary>
        void Grade(SignPrint print, TrailSymbol symbol, double x, double y, double z)
        {
            double k = _size;
            var (name, ink, label) = symbol switch
            {
                TrailSymbol.Circle => ("circle", Green, "Easiest"),
                TrailSymbol.Square => ("square", SquareBlue, "More Difficult"),
                TrailSymbol.Diamond => ("diamond", Black, "Most Difficult"),
                _ => ("diamonds", Black, "Experts Only"),
            };
            print.Symbol("tile", x, y, z, Tile * k, Paint);
            print.Symbol(name, x, y + 0.03 * k, z, Tile * 0.84 * k, ink);
            print.Line(label, x, y - 0.17 * k, z, 0.032 * k, Math.Min(1, (Tile - 0.06)
                * _font.CapHeight / (0.032 * _font.Line(label).wide)), Black);
        }
    }
}

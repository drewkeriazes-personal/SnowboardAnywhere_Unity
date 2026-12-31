using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A chairlift's unload signs, after photos (docs/research/real-structures.md). North America: yellow aluminium with a black
    /// border, a ringed pictogram and black capitals, as wide as the tower they hang on, and a narrow upright UNLOAD HERE.
    /// Europe: the blue discs of ISO 7010, no words. Japan: JIS Z8210's black pictograms on white. The US and France are
    /// sourced; the other countries, and the last sign of both wordless sets, are a guess.
    /// Local space: x to the reader's right, faces toward -z; y up from the cable for a tower or a mast, from the snow for a post.
    /// </summary>
    public sealed class UnloadSignKit
    {
        const double Thick = 0.012, Wide = 2 * UnloadSignSites.HalfWide, Tall = 0.75, Between = 0.04;
        /// <summary>the top of the upper sign under the cable: just clear of a tower's crossarm (LiftKit.Head)</summary>
        const double UnderCable = 0.78;
        /// <summary>
        /// from a tower's middle to the face (m): off the tube near its top, or off the ladder in front of its widest one (LiftKit.Tower)
        /// </summary>
        const double OffTube = 0.37, OffLadder = 0.78;
        const double MastR = 0.08, PostR = 0.03, Sink = 1.5;
        /// <summary>the arms from a tower to its signs: outside the ladder's rails, inside the tube (m from the middle)</summary>
        const double ArmAside = 0.26, ArmFrom = 0.1;
        /// <summary>UNLOAD HERE: a board about head high to someone in the chair, which dips to the snow there</summary>
        const double HereWide = 0.3, HereTall = 1.45, HereLow = 0.75;
        /// <summary>the middle of a round or square one at the same place (m over the snow)</summary>
        const double HereMiddle = 1.9;
        const double Cap = 0.088, LineApart = 0.13, LetterApart = 0.11, WordGap = 0.05;
        /// <summary>the print stands off its board, and goes where its letters would be under a pixel wide (TrailSignKit)</summary>
        const double Off = 0.003, PrintGoes = 0.1;
        /// <summary>how much of a sign is print, for its mean colour far off</summary>
        const double PrintShare = 0.25;

        static readonly Coat Zinc = Coat.Of(Surface.Galvanized, "#a9afb3"), Yellow = Coat.Of(Surface.Enamel, "#f6c314"),
            Blue = Coat.Of(Surface.Enamel, "#005387"), White = Coat.Of(Surface.Enamel, "#f4f6f8"),
            Dark = Coat.Of(Surface.Enamel, "#101214");
        static readonly Float3 Right = new Float3(1, 0, 0), Up = new Float3(0, 1, 0), Back = new Float3(0, 0, 1);

        readonly SignFont _font;
        readonly TrailGrading _grading;
        bool Worded => _grading != TrailGrading.Europe && _grading != TrailGrading.Japan;

        public UnloadSignKit(SignFont font, TrailGrading grading) { (_font, _grading) = (font, grading); }

        /// <summary>one level of the signs at a place; `drop` is the snow under a mast's cable (m, down), of no use to the others</summary>
        public (BuiltMesh mesh, SignPrint print) Build(UnloadSignMount mount, double drop, double finest = 0)
        {
            var m = new BuiltMesh(finest);
            var print = finest < PrintGoes ? new SignPrint(_font) : null;
            if (mount == UnloadSignMount.Post) Here(m, print); else Warnings(m, print, mount, drop);
            return (m, print);
        }

        void Warnings(BuiltMesh m, SignPrint print, UnloadSignMount mount, double drop)
        {
            bool mast = mount == UnloadSignMount.Mast;
            double face = -(mast ? MastR + 0.02 + Thick : mount == UnloadSignMount.Tower ? OffTube : OffLadder);
            if (mast) Pole(m, MastR, -drop - Sink, -UnderCable);
            double high = Worded ? Tall : Wide, y = -UnderCable - high / 2;
            foreach (var (symbol, words) in new[]
            {
                ("raisebar", new[] { "PREPARE", "TO", "UNLOAD" }), ("tipsup", new[] { "KEEP", "SKI TIPS", "UP" }),
            })
            {
                if (!Worded) Wordless(m, print, symbol, y, face);
                else
                {
                    Plate(m, print, y, Wide, Tall, 0.05, face, Yellow, Dark);
                    if (print != null) Words(print, symbol, words, y, face - Off);
                }
                if (mast) Bracket(m, 0, y, face + Thick, 0, 0.12);
                else foreach (int side in new[] { -1, 1 }) Bracket(m, side * ArmAside, y, face + Thick, -ArmFrom, 0.03);
                y -= high + Between;
            }
        }

        void Here(BuiltMesh m, SignPrint print)
        {
            const double Face = -(PostR + 0.01 + Thick);
            if (!Worded)
            {
                Pole(m, PostR, -Sink, HereMiddle + Wide / 2 - 0.05);
                Wordless(m, print, "standup", HereMiddle, Face);
                Bracket(m, 0, HereMiddle, Face + Thick, 0, 0.12);
                return;
            }
            double middle = HereLow + HereTall / 2, top = HereLow + HereTall;
            Pole(m, PostR, -Sink, top - 0.05);
            Plate(m, print, middle, HereWide, HereTall, 0.03, Face, Yellow, Dark);
            foreach (double y in new[] { HereLow + 0.2, top - 0.2 }) Bracket(m, 0, y, Face + Thick, 0, 0.12);
            if (print == null) return;
            double at = top - 0.05 - LetterApart / 2;
            foreach (char c in "UNLOAD HERE")
            {
                if (c == ' ') { at -= WordGap; continue; }
                print.Line(c.ToString(), 0, at, Face - Off, Cap, 1, TrailSignStyle.Black);
                at -= LetterApart;
            }
            print.Symbol("arrow", 0, HereLow + 0.125, Face - Off, 0.18, TrailSignStyle.Black, 4);
        }

        /// <summary>a pictogram over its lines of capitals</summary>
        void Words(SignPrint print, string symbol, IReadOnlyList<string> words, double y, double z)
        {
            const double Ring = 0.28, RingUp = 0.2, FirstLine = -0.025, Room = Wide - 0.08;
            print.Symbol("ring", 0, y + RingUp, z, Ring, TrailSignStyle.Black);
            print.Symbol(symbol, 0, y + RingUp, z, 0.7 * Ring, TrailSignStyle.Black);
            for (int i = 0; i < words.Count; i++)
                print.Line(words[i], 0, y + FirstLine - i * LineApart, z, Cap,
                    Math.Min(1, Room * _font.CapHeight / (Cap * _font.Line(words[i]).wide)), TrailSignStyle.Black);
        }

        /// <summary>Europe's disc or Japan's square with a pictogram alone</summary>
        void Wordless(BuiltMesh m, SignPrint print, string symbol, double y, double face)
        {
            bool disc = _grading == TrailGrading.Europe;
            Plate(m, print, y, Wide, Wide, disc ? Wide / 2 : 0.03, face, disc ? Blue : White, disc ? White : Dark);
            print?.Symbol(symbol, 0, y, face - Off, (disc ? 0.66 : 0.8) * Wide, disc ? TrailSignStyle.Paint : TrailSignStyle.Black);
        }

        /// <summary>one flat sign and the line round its edge, or where that is too fine its mean colour</summary>
        static void Plate(BuiltMesh m, SignPrint print, double y, double wide, double high, double corner, double face,
            Coat board, Coat ink)
        {
            m.Keep = true;
            var outline = BuiltMesh.Rounded(0, 0, wide, high, corner, corner < wide / 2 ? 3 : 8);
            m.Extrude(new Float3(0, (float)y, (float)face), Back * (float)Thick, Right, Up, outline,
                (print == null ? board.Mixed(ink, PrintShare) : board).Clear());
            m.Keep = false;
            if (print == null) return;
            const double Inset = 0.015, FrameSide = 0.24;
            var colour = (ink.R, ink.G, ink.B);
            if (corner < wide / 2) print.Frame(0, y, face - Off, wide - 2 * Inset, high - 2 * Inset, FrameSide, colour);
            else print.Symbol("ring", 0, y, face - Off, wide - 0.01, colour);
        }

        static void Pole(BuiltMesh m, double r, double foot, double top)
        {
            m.Keep = true;
            m.Tube(new[] { new Float3(0, (float)foot, 0), new Float3(0, (float)top, 0) }, r, 10, Zinc);
            m.Keep = false;
        }

        /// <summary>a bar from the back of a sign to what holds it</summary>
        static void Bracket(BuiltMesh m, double x, double y, double from, double to, double wide) =>
            m.Box(new Float3((float)x, (float)y, (float)((from + to) / 2)), Right * (float)wide, Up * 0.05f,
                Back * (float)(to - from), Zinc);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// The timber gateway over a run (Vail's Back Bowls sign): two square posts in dark sleeves carry a rail and a deep beam,
    /// bolted through black steel plates, and the lettered board stands on the beam. Sizes are scaled from photos by the
    /// distance between the posts, so they are estimates. Local space: x to the reader's right, y up from the lower post's snow,
    /// the front toward -z.
    /// </summary>
    public sealed class GatewayKit
    {
        const double PostWide = 0.42, PostDeep = 0.4, RailHigh = 0.21, Gap = 0.09, BeamHigh = 0.5, Deep = 0.42, Over = 0.55, Sink = 1.5;
        const double BoardHigh = 0.58, BoardDeep = 0.08, BoardShort = 0.4;
        const double SleeveHigh = 1.27, SleeveTop = 0.335;
        const double SleeveFoot = 0.4;
        /// <summary>a post as the rider meets it (m from its middle): the sleeve's top, so its flare at the snow never catches an edge</summary>
        public const double Solid = 0.34;
        /// <summary>a word's first capital and the others (m), the mark's side, the height block's capitals, the board's margin</summary>
        const double Big = 0.34, Small = 0.265, Mark = 0.46, SubCap = 0.115, Margin = 0.09;
        /// <summary>letters are never stretched wider than this</summary>
        const double Widest = 1.12;
        /// <summary>the print stands off its board (m); it goes where its letters would be under a pixel wide</summary>
        const double Off = 0.003, PrintGoes = 0.1, WhiteShare = 0.22;

        static readonly Coat Wood = TimberKit.Dark, Black = Coat.Of(Surface.Enamel, "#121418", true),
            White = Coat.Of(Surface.Enamel, "#f2f0ea", true);
        static readonly (float, float, float) Paint = (White.R, White.G, White.B);

        readonly double _half, _clear;
        readonly string _text;
        readonly string[] _sub;
        readonly SignFont _font;

        double RailTop => _clear + RailHigh;
        double BeamLow => RailTop + Gap;
        double BeamTop => BeamLow + BeamHigh;
        public double Top => BeamTop + BoardHigh;
        public double BoardWide => 2 * _half - BoardShort;
        public double Wide => 2 * (_half + Over);

        /// <param name="span">between the posts' middles (m)</param>
        /// <param name="clearance">the rail's underside over the snow (m)</param>
        /// <param name="sub">two short lines at the board's right end; null for none</param>
        public GatewayKit(double span, double clearance, string text, string[] sub, SignFont font) =>
            (_half, _clear, _text, _sub, _font) = (span / 2, clearance, text ?? "", sub, font);

        /// <summary>
        /// the gateway at one level, and its lettering for the front (turned half round for the back; null where it is too far to
        /// read): `left` and `right` are its posts' snow over the lower one's (m)
        /// </summary>
        public (BuiltMesh mesh, SignPrint print) Build(double left, double right, double finest = 0)
        {
            var m = new BuiltMesh(finest);
            foreach (var (side, snow) in new[] { (-1, left), (1, right) }) Post(m, side * _half, snow);
            m.Keep = true;
            Box(m, 0, _clear + RailHigh / 2, 0, Wide, RailHigh, Deep, Wood, 0.012);
            Box(m, 0, BeamLow + BeamHigh / 2, 0, Wide, BeamHigh, Deep, Wood, 0.018);
            var print = finest < PrintGoes ? new SignPrint(_font) : null;
            Box(m, 0, BeamTop + BoardHigh / 2, 0, BoardWide, BoardHigh, BoardDeep,
                print == null ? Black.Mixed(White, WhiteShare) : Black, 0.004);
            m.Keep = false;
            foreach (double at in new[] { -0.5, 0, 0.5 }) Box(m, at * _half, RailTop + Gap / 2, 0, 0.2, Gap + 0.02, Deep - 0.08, Wood, 0);
            foreach (int side in new[] { -1, 1 })
                foreach (int face in new[] { -1, 1 })
                    Joint(m, side * _half, face);
            Snow(m);
            if (print != null) Letter(print);
            return (m, print);
        }

        static void Box(BuiltMesh m, double x, double y, double z, double wide, double high, double deep, Coat coat, double bevel) =>
            m.Box(At(x, y, z), At(wide, 0, 0), At(0, high, 0), At(0, 0, deep), coat, bevel);

        static Float3 At(double x, double y, double z) => new Float3((float)x, (float)y, (float)z);

        void Post(BuiltMesh m, double x, double snow)
        {
            double low = snow - Sink, top = BeamTop - 0.02;
            m.Keep = true;
            Box(m, x, (low + top) / 2, 0, PostWide, top - low, PostDeep, Wood, 0.02);
            m.Keep = false;
            TimberKit.Sleeve(m, At(x, snow, 0), SleeveHigh, SleeveFoot, SleeveTop);
        }

        /// <summary>the steel on one face of a joint: a plate over the post on the beam, a longer one along the rail</summary>
        void Joint(BuiltMesh m, double x, int face)
        {
            var front = At(0, 0, face);
            TimberKit.Plate(m, At(x, BeamLow + BeamHigh / 2, face * Deep / 2), front, 0.34, BeamHigh - 0.06, 2, 4);
            TimberKit.Plate(m, At(x, _clear + RailHigh / 2, face * Deep / 2), front, 0.84, RailHigh - 0.06, 6, 1);
        }

        /// <summary>what the wind leaves on the beam: a thin line in front of the board and behind it, broken, and its bare ends</summary>
        void Snow(BuiltMesh m)
        {
            double ledge = (Deep - BoardDeep) / 2, end = BoardWide / 2, tip = Wide / 2;
            void Lie(double from, double to, double z, double wide, double high) =>
                TimberKit.Ridge(m, At(from, BeamTop - 0.005, z), At(to, BeamTop - 0.005, z), wide, high);
            Lie(-tip + 0.03, -end - 0.02, 0, Deep * 0.85, 0.07);
            Lie(end + 0.02, tip - 0.03, 0, Deep * 0.85, 0.07);
            foreach (var (face, runs) in new[]
            {
                (-1, new[] { (-1.0, -0.62, 0.075), (-0.57, -0.2, 0.05), (-0.16, 0.13, 0.065), (0.2, 0.71, 0.045), (0.76, 1.0, 0.07) }),
                (1, new[] { (-1.0, -0.4, 0.09), (-0.37, 0.24, 0.06), (0.3, 1.0, 0.08) }),
            })
                foreach (var (from, to, high) in runs)
                    Lie(from * end, to * end, face * (BoardDeep + ledge) / 2, ledge * 0.9, high);
        }

        void Letter(SignPrint print)
        {
            double y = BeamTop + BoardHigh / 2, z = -BoardDeep / 2 - Off, left = -BoardWide / 2 + Margin, right = BoardWide / 2 - Margin;
            print.Symbol("mark", left + Mark / 2, y, z, Mark, Paint);
            left += Mark + 2 * Margin;
            if (_sub != null && _sub.Length >= 2)
            {
                double wide = _sub.Take(2).Max(s => Wides(s, SubCap));
                for (int i = 0; i < 2; i++)
                    print.Line(_sub[i], right - Wides(_sub[i], SubCap) / 2, y + (i == 0 ? 1 : -1) * SubCap * 0.8, z, SubCap, 1, Paint);
                right -= wide + 2 * Margin;
            }
            // small caps: each word's first letter is taller, all on one line
            var runs = new List<(string text, double cap)>();
            foreach (string word in _text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                runs.Add((word.Substring(0, 1), Big));
                if (word.Length > 1) runs.Add((word.Substring(1), Small));
                runs.Add((" ", Big));
            }
            if (runs.Count == 0) return;
            runs.RemoveAt(runs.Count - 1);
            double all = runs.Sum(r => Wides(r.text, r.cap)), room = right - left, squeeze = Math.Min(Widest, room / all);
            double x = left + (room - all * squeeze) / 2;
            foreach (var (text, cap) in runs)
            {
                double wide = Wides(text, cap) * squeeze;
                print.Line(text, x + wide / 2, y - Big / 2 + cap / 2, z, cap, squeeze, Paint);
                x += wide;
            }
        }

        double Wides(string text, double cap) => _font.Line(text).wide * cap / _font.CapHeight;
    }
}

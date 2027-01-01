using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// A patrol sign's words set on its disc as someone writes them: as big as they go, a line as long as the disc is wide there, now
    /// and then one that runs out of room, an arrow or a drawing under them and who it is from at the bottom.
    /// </summary>
    public static class PatrolFace
    {
        /// <summary>
        /// the smallest capitals (m): he rides past 5.5 to 10 m off with the camera behind him, so he reads it from about 12 m,
        /// where this is 7 pixels high at 1080p
        /// </summary>
        public const double LeastCap = 0.11;
        const double MostCap = 0.19, LineApart = 1.3;
        /// <summary>the words start under the upper slot, end over the last line; and keep off the rim (shares of the disc)</summary>
        const double Head = 0.76, Foot = 0.71, Inside = 0.9;
        const double FromCap = 0.058, MarkHigh = 0.15, Gap = 0.03;
        const string From = "SKI PATROL";
        /// <summary>a gap no line is broken at</summary>
        public const char Tied = '~';

        /// <summary>the marker's lines on the disc (m from its middle, x to the reader's right), smudges first; null when the words are
        /// too many to be read</summary>
        public static List<MarkerStroke> Write(PatrolWords words, PatrolDisc disc, uint seed) => Write(words, disc, seed, out _);

        /// <param name="cap">how high the capitals came out (m)</param>
        public static List<MarkerStroke> Write(PatrolWords words, PatrolDisc disc, uint seed, out double cap)
        {
            var hand = new MarkerHand(seed, words.Hazard);
            var rng = new Rng(seed ^ 0x5bd1e995);
            bool marked = words.Arrow != null || words.Drawing != null;
            double from = -Foot * disc.B, mark = from + FromCap / 2 + Gap + MarkHigh / 2;
            double top = Head * disc.B, foot = (marked ? mark + MarkHigh / 2 : from + FromCap / 2) + Gap;
            double over = !words.Hazard && rng.next() < 0.4 ? 1.12 : 1;
            var lines = Set(words.Text, hand, disc, top, foot, over, out cap, out double first);
            if (lines == null) return null;

            var strokes = new List<MarkerStroke>();
            int smudged = !words.Hazard && rng.next() < 0.35 ? (int)(rng.next() * lines.Count) : -1;
            for (int i = 0; i < lines.Count; i++)
            {
                double y = first - i * LineApart * cap;
                int before = strokes.Count;
                hand.Line(strokes, lines[i].Replace(Tied, ' '), 0, y, cap, Room(disc, y, cap));
                if (i == smudged) Smudge(strokes, before);
            }
            double tip = 0.17 * LeastCap;
            if (words.Arrow is int way) hand.Draw(strokes, "arrow", words.Drawing == null ? 0 : -0.13, mark, MarkHigh, 1.25 * tip, way);
            if (words.Drawing != null) hand.Draw(strokes, words.Drawing, words.Arrow == null ? 0 : 0.15, mark, 0.85 * MarkHigh, 0.75 * tip);
            Sign(strokes, hand, disc, from, !words.Hazard);
            return strokes;
        }

        /// <summary>has a marker a letter for all of it?</summary>
        public static bool Writes(string text) => MarkerHand.Writes(text.Replace(Tied, ' '));

        static void Sign(List<MarkerStroke> to, MarkerHand hand, PatrolDisc disc, double y, bool heart)
        {
            double wide = hand.Length(From) * FromCap, room = Room(disc, y, FromCap), aside = heart ? 0.045 : 0;
            hand.Line(to, From, aside, y, FromCap, room - 2 * aside);
            if (heart) hand.Draw(to, "heart", aside - Math.Min(wide, room - 2 * aside) / 2 - 0.045, y, FromCap, 0.15 * FromCap);
        }

        /// <summary>a glove went over the last of a line before it was dry</summary>
        static void Smudge(List<MarkerStroke> strokes, int from)
        {
            const double Aside = 0.014, Wider = 2.4, Ink = 0.2;
            int start = from + (strokes.Count - from) / 2;
            strokes.InsertRange(0, strokes.Skip(start).Select(s => new MarkerStroke
            {
                Points = s.Points.Select(p => (p.x + Aside, p.y - Aside / 3)).ToList(), Wide = Wider * s.Wide, Ink = Ink,
            }).ToList());
        }

        /// <summary>how long a line of capitals about `y` may be</summary>
        static double Room(PatrolDisc disc, double y, double cap) =>
            2 * Inside * disc.HalfWide(Math.Max(Math.Abs(y + cap / 2), Math.Abs(y - cap / 2)));

        /// <summary>the words in lines at the biggest size that takes them all, and the middle of the first line</summary>
        static List<string> Set(string text, MarkerHand hand, PatrolDisc disc, double top, double foot, double over, out double cap,
            out double first)
        {
            const double Step = 0.005;
            var words = text.Split(' ');
            for (cap = MostCap; cap > LeastCap - Step / 2; cap -= Step)
                for (int n = 1; ; n++)
                {
                    double high = ((n - 1) * LineApart + 1) * cap;
                    if (high > top - foot) break;
                    first = (top + foot + high - cap) / 2;
                    var lines = new List<string>();
                    int next = 0;
                    for (int i = 0; i < n && next < words.Length; i++)
                    {
                        double room = over * Room(disc, first - i * LineApart * cap, cap);
                        string line = null;
                        while (next < words.Length)
                        {
                            string longer = line == null ? words[next] : line + " " + words[next];
                            if (hand.Length(longer.Replace(Tied, ' ')) * cap > room) break;
                            (line, next) = (longer, next + 1);
                        }
                        if (line == null) break;
                        lines.Add(line);
                    }
                    if (next == words.Length && lines.Count == n) return lines;
                }
            first = 0;
            return null;
        }
    }
}

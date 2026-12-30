using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// An ordinary run's line where it meets a park: moved clear of the jumps, their run-ins and everything else built, with its
    /// turns held to the room there; or, with no way through, cut above the park and picked up again below it. By where things are,
    /// not by the run's name, so a park on an ordinary run counts too.
    /// </summary>
    static class ParkDetour
    {
        /// <summary>the line is left and joined again this far above and below what is in its way (m)</summary>
        const double Lead = 60, Gap = 6;
        /// <summary>a rope costs a way this much to cross, against a metre-odd turn's 1: only where there is no other way</summary>
        const double Rope = 5;
        /// <summary>what turns keep free of the room there is, for a rider who cuts his corners (m)</summary>
        const double Spare = 1;

        /// <summary>`line` as it is where it meets no park; else what can be ridden of it</summary>
        public static IEnumerable<CrowdLine> Round(CrowdLine line, ParkGround parks)
        {
            double from = double.NaN, to = 0;
            for (double s = 0; s <= line.Length; s += WayFinder.Step)
            {
                line.At(s, out double x, out double y, out _, out _);
                if (parks.Quiet(x, y)) continue;
                if (double.IsNaN(from)) from = s;
                to = s;
            }
            // past the last thing in its way its turns could still reach one beside it
            if (double.IsNaN(from)) { yield return Beside(line, parks); yield break; }
            var moved = Moved(line, parks, Math.Max(0, from - Lead), Math.Min(line.Length, to + Lead));
            if (moved != null) { yield return moved; yield break; }
            if (from - Gap >= CrowdLines.MinLength) yield return Beside(Part(line, 0, from - Gap), parks);
            if (line.Length - to - Gap >= CrowdLines.MinLength) yield return Beside(Part(line, to + Gap, line.Length), parks);
        }

        static CrowdLine Moved(CrowdLine line, ParkGround parks, double from, double to)
        {
            int count = (int)((to - from) / WayFinder.Step) + 1;
            if (count < 2) return null;
            void Place(double s, double off, out double x, out double y)
            {
                line.Bend(s, out x, out y, out double tx, out double ty);
                x += ty * off; // (ty, -tx) is right of travel
                y -= tx * off;
            }
            bool Open(double i, int o)
            {
                Place(from + i * WayFinder.Step, o * WayFinder.Across, out double x, out double y);
                return parks.Quiet(x, y) && parks.Stands(x, y);
            }
            double Price(int i, int o)
            {
                Place(from + i * WayFinder.Step, o * WayFinder.Across, out double x, out double y);
                return parks.Roped(x, y) ? Rope : 0;
            }
            var find = new WayFinder(count, Open, Price);
            find.Solve(i => i == count - 1, to >= line.Length, 0, count - 1);
            var way = find.Way(0, 0);
            if (way == null) return null;
            var points = new List<double[]>();
            for (double s = 0; s < from; s += WayFinder.Step) points.Add(On(line, s));
            var wide = new double[way.Count];
            for (int i = 0; i < way.Count; i++) wide[i] = way[i] * WayFinder.Across;
            for (double s = from; s <= from + (count - 1) * WayFinder.Step; s++)
            {
                Place(s, WayFinder.Between(wide, 0, s - from), out double x, out double y);
                points.Add(new[] { x, y });
            }
            for (double s = from + count * WayFinder.Step; s < line.Length; s += WayFinder.Step) points.Add(On(line, s));
            if (to < line.Length) points.Add(On(line, line.Length));
            return Beside(new CrowdLine(line.Run, line.Grade, points.ToArray()), parks);
        }

        static double[] On(CrowdLine line, double s)
        {
            line.At(s, out double x, out double y, out _, out _);
            return new[] { x, y };
        }

        static CrowdLine Part(CrowdLine line, double from, double to)
        {
            var points = new List<double[]>();
            for (double s = from; s < to; s += WayFinder.Step) points.Add(On(line, s));
            points.Add(On(line, to));
            return new CrowdLine(line.Run, line.Grade, points.ToArray());
        }

        /// <summary>`line` with its turns held to the room beside it, where anything built is in their reach</summary>
        static CrowdLine Beside(CrowdLine line, ParkGround parks)
        {
            const double reach = CrowdLine.Wide, every = 0.5;
            int count = (int)(line.Length / WayFinder.Step) + 2;
            double[] left = null, right = null;
            for (int i = 0; i < count; i++)
            {
                line.Bend(i * WayFinder.Step, out double x, out double y, out double tx, out double ty);
                double Room(int side)
                {
                    double off = 0;
                    while (off < reach && parks.Quiet(x + ty * side * (off + every), y - tx * side * (off + every))) off += every;
                    return off >= reach ? reach : Math.Max(0, off - Spare);
                }
                double l = Room(-1), r = Room(1);
                if (l >= reach && r >= reach && left == null) continue;
                if (left == null)
                {
                    left = new double[count];
                    right = new double[count];
                    for (int k = 0; k < count; k++) left[k] = right[k] = reach;
                }
                left[i] = l;
                right[i] = r;
            }
            if (left != null) line.Hold(Ease(left), Ease(right));
            return line;
        }

        /// <summary>the room closing in no faster than a rider moves over: a metre in three</summary>
        static double[] Ease(double[] room)
        {
            const double most = WayFinder.Step / 3;
            for (int i = 1; i < room.Length; i++) room[i] = Math.Min(room[i], room[i - 1] + most);
            for (int i = room.Length - 2; i >= 0; i--) room[i] = Math.Min(room[i], room[i + 1] + most);
            return room;
        }
    }
}

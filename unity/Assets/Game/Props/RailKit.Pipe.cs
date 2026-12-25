using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>a rail's pipe, swept along the line a board grinds</summary>
    static partial class RailKit
    {
        /// <summary>
        /// a pipe of radius `r` whose highest line is the top, `t` m to the right: paint, ground to steel `worn` radians either
        /// side of that line, welds round it, its uphill end bent down into the ramp and its other end open if it is fat
        /// </summary>
        static void Pipe(BuiltMesh m, JibFrame f, double t, double r, Coat paint, double worn, int most)
        {
            int bend = m.Finest > r ? 1 : 4;
            var line = new List<(double s, double dz)>();
            for (int i = bend; i > 0; i--)
            {
                double u = (double)i / bend;
                line.Add((-NoseBack * u, -NoseDown * u * u));
            }
            foreach (double s in f.Samples(m)) line.Add((s, 0));
            var rings = new Rings(f, line, t, r);
            int last = line.Count - 1, sides = Math.Max(5, m.Sides(r, most));
            int painted = Math.Max(3, sides * 3 / 4), bare = sides > 8 ? 4 : 2;
            double Bare(int i) => m.Finest > 0 ? worn : worn * (0.75 + 0.5 * JibKit.Rough(line[i].s + f.Jib.X + t));
            Strip(m, rings, 0, last, Bare, i => 2 * Math.PI - Bare(i), painted, paint);
            Strip(m, rings, 0, bend, i => -Bare(i), Bare, bare, paint); // no board slides on the bent end, so it keeps its paint
            Strip(m, rings, bend, last, i => -Bare(i), Bare, bare, Steel);
            if (m.Finest <= 0)
                for (double s = SeamEvery; s < f.End - 1; s += SeamEvery) Weld(m, f, s, t, r, 1.4 * worn, painted, paint.Times(0.45));
            // as far in as the last straight part goes, so the dark back never shows through a kink
            double straight = f.End - f.Jib.Breaks.Where(b => b < f.End - 1e-3).DefaultIfEmpty(0).Max();
            End(m, rings, last, painted + bare, paint, (float)Math.Min(0.5, 0.9 * straight));
        }

        /// <summary>the circles a pipe is swept through: at angle 0 each touches the line, and stands square to it</summary>
        sealed class Rings
        {
            public readonly double R;
            public readonly double[] Along;
            readonly Float3[] _top, _up;
            readonly Float3 _right;

            public Rings(JibFrame f, List<(double s, double dz)> line, double t, double r)
            {
                R = r;
                _right = f.Right;
                int n = line.Count;
                Along = new double[n];
                _top = new Float3[n];
                _up = new Float3[n];
                for (int i = 0; i < n; i++) _top[i] = f.At(line[i].s, t, line[i].dz);
                for (int i = 0; i < n; i++)
                {
                    // half way between the two directions, so a kink's circle stands square to both
                    var way = (i > 0 ? Way(i) : default) + (i + 1 < n ? Way(i + 1) : default);
                    _up[i] = BuiltMesh.Cross(way, _right).Normalized;
                    if (_up[i].Y < 0) _up[i] = -_up[i];
                    if (i > 0) Along[i] = Along[i - 1] + (_top[i] - _top[i - 1]).Magnitude;
                }
            }

            /// <summary>the direction into point `i` from the one before</summary>
            public Float3 Way(int i) => (_top[i] - _top[i - 1]).Normalized;

            public Float3 Out(int i, double angle) => _right * (float)Math.Sin(angle) + _up[i] * (float)Math.Cos(angle);

            public Float3 At(int i, double angle, double radius) => _top[i] - _up[i] * (float)R + Out(i, angle) * (float)radius;
        }

        /// <summary>a pipe's skin from circle `lo` to `hi`, between two angles that can wander along it</summary>
        static void Strip(BuiltMesh m, Rings rings, int lo, int hi, Func<int, double> from, Func<int, double> to, int steps, Coat coat)
        {
            int first = m.Pos.Count;
            for (int i = lo; i <= hi; i++)
                for (int k = 0; k <= steps; k++)
                {
                    double a = from(i) + (to(i) - from(i)) * k / steps;
                    m.Vert(rings.At(i, a, rings.R), rings.Out(i, a), rings.Along[i], a * rings.R, coat);
                }
            Weave(m, first, hi - lo, steps);
        }

        /// <summary>the triangles between `rows` + 1 rows of `steps` + 1 points each, from vertex `first`</summary>
        static void Weave(BuiltMesh m, int first, int rows, int steps)
        {
            for (int i = 0; i < rows; i++)
                for (int k = 0; k < steps; k++)
                {
                    int a = first + i * (steps + 1) + k, b = a + steps + 1;
                    m.Face(a, b, b + 1);
                    m.Face(a, b + 1, a + 1);
                }
        }

        /// <summary>a bead round a pipe where two lengths meet, ground off where boards slide</summary>
        static void Weld(BuiltMesh m, JibFrame f, double s, double t, double r, double from, int steps, Coat coat)
        {
            const double Proud = 0.0025, Wide = 0.005;
            var fwd = f.Forward(s);
            var up = BuiltMesh.Cross(fwd, f.Right).Normalized;
            if (up.Y < 0) up = -up;
            var middle = f.At(s, t, 0) - up * (float)r;
            int first = m.Pos.Count;
            for (int side = -1; side <= 1; side++)
                for (int k = 0; k <= steps; k++)
                {
                    double a = from + 2 * (Math.PI - from) * k / steps;
                    var away = f.Right * (float)Math.Sin(a) + up * (float)Math.Cos(a);
                    m.Vert(middle + away * (float)(side == 0 ? r + Proud : r - 0.001) + fwd * (float)(side * Wide),
                        (away + fwd * (side * 0.8f)).Normalized, side * Wide, a * r, coat);
                }
            Weave(m, first, 2, steps);
        }

        /// <summary>a thin pipe's end is capped; a fat one's is open, with its wall's edge and the dark `deep` m inside</summary>
        static void End(BuiltMesh m, Rings rings, int i, int sides, Coat paint, float deep)
        {
            var fwd = rings.Way(i);
            double r = rings.R, bore = r - Wall;
            void Circles((double radius, float back, Coat coat) a, (double radius, float back, Coat coat) b,
                bool inward = false)
            {
                int first = m.Pos.Count;
                foreach (var c in new[] { a, b })
                    for (int k = 0; k <= sides; k++)
                    {
                        double angle = 2 * Math.PI * k / sides;
                        m.Vert(rings.At(i, angle, c.radius) - fwd * c.back, inward ? -rings.Out(i, angle) : fwd,
                            inward ? c.back : c.radius * Math.Sin(angle), inward ? angle * r : c.radius * Math.Cos(angle), c.coat);
                    }
                Weave(m, first, 1, sides);
            }
            if (r < 0.1 || m.Finest > 2 * Wall) { Circles((r, 0, paint), (0, 0, paint)); return; }
            Circles((r, 0, Steel), (bore, 0, Steel));
            Circles((bore, 0, paint.Times(0.5)), (bore, deep, paint.Times(0.1)), true);
            Circles((bore, deep, Slot), (0, deep, Slot));
        }
    }
}

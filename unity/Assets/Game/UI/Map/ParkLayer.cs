using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI.Map
{
    public enum ParkMarkKind { Jump, Rail, Box, Pipe }

    /// <summary>one feature or halfpipe on the 2D map, in pack metres</summary>
    public sealed class ParkMark
    {
        public ParkMarkKind Kind;
        /// <summary>where it starts (a jump's point, a jib's or a pipe's top) and its far end down <see cref="Heading"/></summary>
        public double X, Y, EndX, EndY;
        /// <summary>degrees clockwise from north, the way down it</summary>
        public double Heading;
        /// <summary>a jump's size (Unknown for the rest)</summary>
        public ParkSize Size;
        /// <summary>metres across: a pipe's width, 0 when the pack does not say</summary>
        public double Width;
        /// <summary>a pipe's line, [x, y] each; a jib's is its two ends</summary>
        public double[][] Line;
        /// <summary>the park and the line it is in (null when none)</summary>
        public string ParkName, LineName;
        public ParkFeature Feature;
        public ParkPipe Pipe;
    }

    /// <summary>a park, or a halfpipe in no park, as the zoomed out map marks it and P frames it</summary>
    public sealed class ParkSpot
    {
        public string Name;
        public ParkSize Size;
        /// <summary>the badge: halfway down its line</summary>
        public double BadgeX, BadgeY;
        /// <summary>the top of its line, where the zoomed in map names it</summary>
        public double TopX, TopY;
        /// <summary>the park's ground, an open ring of [x, y]; empty for a pipe on its own</summary>
        public double[][] Outline;
        /// <summary>the park's ground and its pipes, which P frames</summary>
        public Box Frame;
    }

    /// <summary>
    /// The terrain parks on the 2D map (FEAT-816), from features.json `parks` (<see cref="ParksBlock"/>): zoomed out each
    /// park is a badge; from <see cref="DetailPxPerMetre"/> its ground, its jumps, rails and boxes and its pipes are drawn
    /// where the pack puts them. Engine-free: <see cref="ResortMap"/> paints it. A feature of a kind the game does not know
    /// is left off.
    /// </summary>
    public sealed class ParkLayer
    {
        /// <summary>the features show from this many screen px a metre: Vail's jibs, 45 to 50 m apart, then sit about 23 px apart</summary>
        public const double DetailPxPerMetre = 0.5;

        public static readonly ParkLayer Empty = new ParkLayer(null);

        readonly List<ParkSpot> _spots = new List<ParkSpot>();
        readonly List<ParkMark> _marks = new List<ParkMark>();

        public IReadOnlyList<ParkSpot> Spots => _spots;
        public IReadOnlyList<ParkMark> Marks => _marks;
        public bool IsEmpty => _spots.Count == 0;

        /// <param name="parks">the pack's parks, or null for none</param>
        public ParkLayer(ParksBlock parks)
        {
            if (parks == null) return;
            var byName = new Dictionary<string, ParkSpot>();
            foreach (var p in parks.Parks)
            {
                // a park with features but no line or ground still shows them; it only goes without a badge
                foreach (var line in p.Lines)
                    foreach (var f in line.Features)
                    {
                        var m = FeatureMark(f);
                        if (m == null) continue;
                        m.ParkName = p.Name; m.LineName = line.Name;
                        _marks.Add(m);
                    }
                var spot = Spot(p.Name, p.Size, p.Line.Length > 0 ? p.Line : p.Outline, p.Outline);
                if (spot == null) continue;
                _spots.Add(spot);
                if (p.Name != null) byName[p.Name] = spot;
            }
            foreach (var pipe in parks.Pipes)
            {
                if (pipe.Line.Length == 0) continue;
                var first = pipe.Line[0];
                var last = pipe.Line[pipe.Line.Length - 1];
                _marks.Add(new ParkMark
                {
                    Kind = ParkMarkKind.Pipe, X = first[0], Y = first[1], EndX = last[0], EndY = last[1], Heading = pipe.Heading,
                    Width = pipe.Width ?? 0, Line = pipe.Line, ParkName = pipe.Park, Pipe = pipe,
                });
                if (pipe.Park != null && byName.TryGetValue(pipe.Park, out var home)) Grow(home.Frame, pipe.Line);
                else _spots.Add(Spot(pipe.Name, ParkSize.Unknown, pipe.Line, new double[0][]));
            }
        }

        public static bool Detail(double pxPerMetre) => pxPerMetre >= DetailPxPerMetre;

        /// <summary>the spot <paramref name="step"/> on from <paramref name="current"/> (-1: none yet), wrapping; -1 for none</summary>
        public int Step(int current, int step)
        {
            int n = _spots.Count;
            if (n == 0) return -1;
            if (current < 0) return step > 0 ? 0 : n - 1;
            return ((current + step) % n + n) % n;
        }

        /// <summary>the mark nearest x, y within <paramref name="metres"/> (a jib or a pipe by its line), or null</summary>
        public ParkMark Nearest(double x, double y, double metres)
        {
            ParkMark best = null;
            double bestD = metres;
            foreach (var m in _marks)
            {
                double d = m.Kind == ParkMarkKind.Jump ? Math.Sqrt((x - m.X) * (x - m.X) + (y - m.Y) * (y - m.Y)) : ToLine(x, y, m);
                if (d <= bestD) { best = m; bestD = d; }
            }
            return best;
        }

        /// <summary>a jump's letter on its sign (the North American S / M / L), or null</summary>
        public static string Letter(ParkSize size) => size switch
        {
            ParkSize.Small => "S",
            ParkSize.Medium => "M",
            ParkSize.Large => "L",
            _ => null,
        };

        static ParkMark FeatureMark(ParkFeature f)
        {
            ParkMarkKind kind;
            switch (f.Type)
            {
                case ParkFeatureType.Jump when f.Size != ParkSize.Unknown: kind = ParkMarkKind.Jump; break;
                case ParkFeatureType.Rail: kind = ParkMarkKind.Rail; break;
                case ParkFeatureType.Box: kind = ParkMarkKind.Box; break;
                default: return null;
            }
            double h = f.Heading * Math.PI / 180, len = kind == ParkMarkKind.Jump ? 0 : f.Length;
            // heading is clockwise from north, pack y is north: one metre down it is (sin h, cos h)
            double ex = f.X + len * Math.Sin(h), ey = f.Y + len * Math.Cos(h);
            return new ParkMark
            {
                Kind = kind, X = f.X, Y = f.Y, EndX = ex, EndY = ey, Heading = f.Heading,
                Size = kind == ParkMarkKind.Jump ? f.Size : ParkSize.Unknown,
                Line = new[] { new[] { f.X, f.Y }, new[] { ex, ey } }, Feature = f,
            };
        }

        /// <summary>a spot over a line (its badge halfway down it by length) and the ground it frames; null with no points</summary>
        static ParkSpot Spot(string name, ParkSize size, double[][] line, double[][] outline)
        {
            if (line.Length == 0) return null;
            var (bx, by) = Halfway(line);
            var frame = new Box { MinX = line[0][0], MaxX = line[0][0], MinY = line[0][1], MaxY = line[0][1] };
            Grow(frame, line);
            Grow(frame, outline);
            return new ParkSpot
            {
                Name = name, Size = size, BadgeX = bx, BadgeY = by, TopX = line[0][0], TopY = line[0][1], Outline = outline, Frame = frame,
            };
        }

        static void Grow(Box b, double[][] pts)
        {
            foreach (var p in pts)
            {
                b.MinX = Math.Min(b.MinX, p[0]); b.MaxX = Math.Max(b.MaxX, p[0]);
                b.MinY = Math.Min(b.MinY, p[1]); b.MaxY = Math.Max(b.MaxY, p[1]);
            }
        }

        static (double x, double y) Halfway(double[][] line)
        {
            double total = 0;
            for (int i = 1; i < line.Length; i++) total += Dist(line[i - 1], line[i]);
            double left = total / 2;
            for (int i = 1; i < line.Length; i++)
            {
                double d = Dist(line[i - 1], line[i]);
                if (d >= left && d > 0)
                {
                    double t = left / d;
                    return (line[i - 1][0] + (line[i][0] - line[i - 1][0]) * t, line[i - 1][1] + (line[i][1] - line[i - 1][1]) * t);
                }
                left -= d;
            }
            return (line[0][0], line[0][1]);
        }

        static double Dist(double[] a, double[] b) => Math.Sqrt((b[0] - a[0]) * (b[0] - a[0]) + (b[1] - a[1]) * (b[1] - a[1]));

        static double ToLine(double x, double y, ParkMark m)
        {
            double best = double.MaxValue;
            for (int i = 0; i < m.Line.Length; i++)
            {
                double[] a = m.Line[i], b = m.Line[Math.Min(i + 1, m.Line.Length - 1)];
                double dx = b[0] - a[0], dy = b[1] - a[1], len2 = dx * dx + dy * dy;
                double t = len2 > 0 ? Math.Max(0, Math.Min(1, ((x - a[0]) * dx + (y - a[1]) * dy) / len2)) : 0;
                double px = a[0] + t * dx - x, py = a[1] + t * dy - y;
                best = Math.Min(best, Math.Sqrt(px * px + py * py));
            }
            return best;
        }
    }
}

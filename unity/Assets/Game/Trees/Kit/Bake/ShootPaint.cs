using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.Trees.Kit
{
    /// <summary>
    /// A needle cell painted from photos of the real branch: a stem with side twigs, each carrying short shoots, and the
    /// needles set round every shoot like a bottle brush. A shoot is a dark core stroke with lighter needles over it, so it
    /// still reads as one soft shoot once its needles are under a pixel. All paint stays <see cref="Margin"/> px inside the
    /// cell but for the stem at the trunk's end, so no branch ends in a straight cut.
    /// </summary>
    sealed class ShootPaint
    {
        public const int Margin = 8;
        const int Cell = 256;

        /// <summary>how the stem and the twigs hang (shares of the cell and of a twig's length, + is down)</summary>
        public double Droop, TwigDroop;
        /// <summary>the stretch of the stem the twigs leave from (shares of its length)</summary>
        public double TwigFrom = 0.05, TwigTo = 0.93;
        /// <summary>twigs a side, their angle off the stem (rad), and the branch's half-width over the cell's along the stem</summary>
        public int Twigs;
        public double TwigAngle;
        public Func<double, double> Outline;
        /// <summary>px between a twig's side shoots, and their length at the twig's root; 0: the twigs carry the needles alone</summary>
        public double ShootGap, ShootLen;
        /// <summary>needle length and width (px), needles a px of shoot and side, and how far they lean off the shoot (rad)</summary>
        public double NeedleLen, NeedleWidth, Density, SpreadFrom, SpreadTo;
        /// <summary>the core stroke's width over the needles' length</summary>
        public double Core;
        /// <summary>the share of the stem and of a twig that is bare wood before the needles start</summary>
        public double BareStem, BareTwig;
        /// <summary>how much of its width a shoot has lost at its tip: near 1 it ends in a point, near 0 it is a brush</summary>
        public double Taper;
        /// <summary>needles leave in pairs, as a pine's do</summary>
        public bool Pairs;
        /// <summary>how much shorter a twig stays for its height over the stem, near the tip</summary>
        const double Point = 0.3;
        /// <summary>the needles' greys, and the wood's (CardMaps takes a grey up to 115 for wood and from 145 for a needle)</summary>
        const double Lo = 150, Hi = 245, Wood = 100;

        /// <summary>Engelmann spruce: a drooping flat spray, short stiff needles on a herringbone of side shoots</summary>
        public static ShootPaint Spruce(double droop, int twigs) => new ShootPaint
        {
            Droop = droop, TwigDroop = 0.35, Twigs = twigs, TwigAngle = 0.95, ShootGap = 8, ShootLen = 30,
            Outline = u => 0.52 + 0.6 * Math.Sin(Math.PI * Math.Min(1, u * 0.9 + 0.08)),
            NeedleLen = 6.5, NeedleWidth = 1.3, Density = 0.5, SpreadFrom = 0.3, SpreadTo = 0.7, Core = 0.6, Taper = 0.6,
        };

        /// <summary>subalpine fir: a stiff level spray, flat blunt needles packed along every shoot</summary>
        public static ShootPaint Fir(double droop, int twigs) => new ShootPaint
        {
            Droop = droop, TwigDroop = -0.05, Twigs = twigs, TwigAngle = 0.92, ShootGap = 11, ShootLen = 22,
            Outline = u => 0.55 + 0.5 * Math.Sin(Math.PI * Math.Min(1, u * 0.85 + 0.1)),
            NeedleLen = 7.5, NeedleWidth = 1.7, Density = 0.55, SpreadFrom = 0.55, SpreadTo = 1, Core = 0.42, Taper = 0.25,
        };

        /// <summary>Douglas-fir and hemlock: a soft spray whose twigs hang, fine needles all round the shoots</summary>
        public static ShootPaint Douglas(double droop, double hang) => new ShootPaint
        {
            Droop = droop, TwigDroop = hang, Twigs = 10, TwigAngle = 0.85, ShootGap = 9, ShootLen = 33,
            Outline = u => 0.5 + 0.6 * Math.Sin(Math.PI * Math.Min(1, u * 0.85 + 0.1)),
            NeedleLen = 8, NeedleWidth = 1.2, Density = 0.55, SpreadFrom = 0.4, SpreadTo = 0.9, Core = 0.5, Taper = 0.5,
        };

        /// <summary>limber pine: bare bending branches that turn up, each ending in a tuft of needles in fives</summary>
        public static ShootPaint Limber() => new ShootPaint
        {
            Droop = -0.15, TwigDroop = -0.3, Twigs = 6, TwigFrom = 0.1, TwigTo = 0.84, TwigAngle = 0.8, Outline = u => 1.05 - 0.25 * u,
            NeedleLen = 24, NeedleWidth = 1.5, Density = 0.75, SpreadFrom = 0, SpreadTo = 0.9, Core = 0.3, Taper = 0.15,
            BareStem = 0.42, BareTwig = 0.24, Pairs = true,
        };

        /// <summary>
        /// lodgepole pine: a few bare grey twigs, each ending in a thick brush of long paired needles. The stem's own brush
        /// stands clear of the others (<see cref="Brush"/>), for the young pine's branches
        /// </summary>
        public static ShootPaint Lodgepole() => new ShootPaint
        {
            Droop = 0, TwigDroop = 0, Twigs = 3, TwigFrom = 0.1, TwigTo = 0.58, TwigAngle = 0.85, Outline = u => 1.05 - 0.3 * u,
            NeedleLen = 26, NeedleWidth = 1.7, Density = 0.56, SpreadFrom = 0, SpreadTo = 0.85, Core = 0.22, Taper = 0.1,
            BareStem = 0.58, BareTwig = 0.38, Pairs = true,
        };

        /// <summary>the part of the lodgepole cell with the stem's own brush alone, some bare stem at its root</summary>
        public static UvRect Brush(UvRect cell) => new UvRect
        {
            U0 = KitParts.Lerp(cell.U0, cell.U1, 0.46), V0 = KitParts.Lerp(cell.V0, cell.V1, 0.4),
            U1 = cell.U1, V1 = KitParts.Lerp(cell.V0, cell.V1, 0.6),
        };

        /// <summary>a quadratic curve in cell pixels</summary>
        sealed class Curve
        {
            readonly double x0, y0, cx, cy, x1, y1;
            public Curve(double x0, double y0, double cx, double cy, double x1, double y1)
            {
                this.x0 = x0; this.y0 = y0; this.cx = cx; this.cy = cy; this.x1 = x1; this.y1 = y1;
            }

            public double Length => Sim.Geom2D.Length(x1 - x0, y1 - y0);

            public (double x, double y) At(double t)
            {
                double u = 1 - t;
                return (u * u * x0 + 2 * u * t * cx + t * t * x1, u * u * y0 + 2 * u * t * cy + t * t * y1);
            }

            public double AngleAt(double t) =>
                Math.Atan2(2 * (1 - t) * (cy - y0) + 2 * t * (y1 - cy), 2 * (1 - t) * (cx - x0) + 2 * t * (x1 - cx));
        }

        GreyCanvas canvas;
        int ox, oy;
        Func<double> r;

        /// <summary>paint the cell whose top left is (x, y) on the canvas; gives the stems snow lies along, in cell pixels</summary>
        public List<SnowStem> Draw(GreyCanvas c, int x, int y, int seed)
        {
            (canvas, ox, oy, r) = (c, x, y, TreeSpecies.Rng(seed));
            var snow = new List<SnowStem>();
            c.Clip(x + 2, y + 2, Cell - 4, Cell - 4);
            const double mid = Cell / 2.0;
            var stem = new Curve(6, mid, Cell * 0.55, mid + Droop * Cell * 0.08, Cell - Reach, mid + Droop * Cell * 0.3);
            snow.Add(new SnowStem(stem.At));
            Bare(stem, 4, 1.5);
            // from the trunk out, so each twig lies over the one behind it
            for (int i = 0; i < Twigs * 2; i++)
            {
                var twig = Twig(stem, KitParts.Lerp(TwigFrom, TwigTo, (i + 0.4 * r()) / (Twigs * 2)), i % 2 == 0 ? -1 : 1);
                if (twig == null) continue;
                snow.Add(new SnowStem(twig.At));
                Bare(twig, 2, 0.8);
                if (ShootGap > 0) SideShoots(twig);
                Needles(twig, BareTwig);
            }
            Needles(stem, BareStem);
            c.Unclip();
            return snow;
        }

        /// <summary>how far inside the cell a shoot's tip stays, for its needles to end at the margin</summary>
        double Reach => Margin + NeedleLen;

        /// <summary>a side twig from the stem at t, as long as the outline and the margin let it be; null: too short to draw</summary>
        Curve Twig(Curve stem, double t, int side)
        {
            var (bx, by) = stem.At(t);
            double half = Outline(t) * (Cell * 0.5 - Margin) - NeedleLen, lean = TwigAngle * (0.88 + 0.24 * r());
            double a = stem.AngleAt(t), dir = a + side * lean, len = half / Math.Max(0.35, Math.Sin(lean)) * (0.82 + 0.25 * r());
            double dx = Math.Cos(dir), dy = Math.Sin(dir) + TwigDroop * 0.4;
            // toward the tip the twigs draw in to a point, so the cell never ends in a straight edge
            len = Math.Min(len, Math.Min(Room(bx, dx + Point * Math.Abs(dy)), Room(by, dy)));
            if (len < 6) return null;
            double ex = bx + dx * len, ey = by + dy * len;
            return new Curve(bx, by, (bx + ex) / 2 + Math.Cos(a) * len * 0.12, (by + ey) / 2, ex, ey);
        }

        /// <summary>how far from a coordinate a line going d a px can run before it leaves the reach</summary>
        double Room(double from, double d) =>
            d > 0 ? (Cell - Reach - from) / d : d < 0 ? (Reach - from) / d : double.MaxValue;

        void Bare(Curve k, double from, double to)
        {
            const int steps = 12;
            var s = new Strokes();
            for (int i = 0; i < steps; i++)
                Line(s, k.At((double)i / steps), k.At((i + 1.0) / steps), Wood, KitParts.Lerp(from, to, (double)i / steps));
            s.Flush(canvas);
        }

        void Line(Strokes s, (double x, double y) a, (double x, double y) b, double grey, double width) =>
            s.Line(ox + a.x, oy + a.y, ox + b.x, oy + b.y, grey, width);

        /// <summary>the short shoots down both sides of a twig, a flat herringbone shortening to its tip</summary>
        void SideShoots(Curve twig)
        {
            double Inside(double v) => Math.Max(Reach, Math.Min(Cell - Reach, v));
            int n = (int)(twig.Length / ShootGap);
            for (int i = 0; i < n; i++)
                foreach (int side in new[] { -1, 1 })
                {
                    double t = 0.03 + 0.89 * (i + 0.5 * r() + (side > 0 ? 0.5 : 0)) / n, a = twig.AngleAt(t) + side * (0.65 + 0.3 * r());
                    double len = ShootLen * (1 - 0.9 * t) * (0.7 + 0.5 * r());
                    var (x, y) = twig.At(t);
                    double ex = Inside(x + Math.Cos(a) * len), ey = Inside(y + Math.Sin(a) * len);
                    Needles(new Curve(x, y, (x + ex) / 2, (y + ey) / 2, ex, ey), 0);
                }
        }

        /// <summary>one shoot's needles from t = bare to its tip: the dark core, then the needles leaning forward over it</summary>
        void Needles(Curve k, double bare)
        {
            const int steps = 5;
            var core = new Strokes();
            // a shoot is lit as one: its needles vary round its own grey
            double grey = 122 + 12 * r(), lit = 0.1 + 0.55 * r();
            for (int i = 0; i < steps; i++)
            {
                double at = (double)i / steps, full = Math.Sin(Math.PI * Math.Min(1, at + 0.15)) * (1 - Taper * at);
                Line(core, k.At(KitParts.Lerp(bare, 1, at)), k.At(KitParts.Lerp(bare, 1, at + 1.0 / steps)), grey,
                    Core * NeedleLen * (0.75 + 0.4 * full));
            }
            core.Flush(canvas);
            var s = new Strokes();
            int n = (int)Math.Max(2, k.Length * (1 - bare) * Density + 0.5);
            for (int i = 0; i < n; i++)
            {
                // a pine's bundles leave all round the shoot in no order: in order, they would paint a leaf's ribs
                double at = Pairs ? r() : (i + r()) / n, t = KitParts.Lerp(bare, 1, at), a = k.AngleAt(t);
                var from = k.At(t);
                foreach (int side in new[] { -1, 1 })
                {
                    double lean = side * KitParts.Lerp(SpreadFrom, SpreadTo, r()), l = NeedleLen * (0.65 + 0.35 * r()) * (1 - Taper * at);
                    for (int p = 0; p < (Pairs ? 2 : 1); p++, lean += side * 0.2)
                        Line(s, from, (from.x + Math.Cos(a + lean) * l, from.y + Math.Sin(a + lean) * l),
                            KitParts.Lerp(Lo, Hi, lit + (Pairs ? 0.8 : 0.45) * (r() - 0.4)), NeedleWidth * (0.8 + 0.4 * r()));
                }
            }
            s.Flush(canvas);
        }
    }
}

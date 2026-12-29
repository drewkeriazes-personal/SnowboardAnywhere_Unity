using System;
using System.Collections.Generic;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>
    /// The 2D map's base image on the CPU, as TS ResortMap draws its offscreen canvas: a flat #dfe7f2, or the hillshade once
    /// its height set is in, then water, roads, buildings, runs by difficulty, the lifts (red, a dot at each end) and the
    /// landmarks' gold diamonds (their names are labels over the image). With <c>mogulStrokes</c> (-debug) the runs that
    /// score as mogul fields get an orange under-stroke. Port of game/src/ui/ResortMap.ts (the base canvas).
    /// </summary>
    public sealed class BaseMap
    {
        static readonly Rgba LiftRed = Rgba.Hex(0xd7263d), Paper = Rgba.Hex(0xdfe7f2);
        static readonly Rgba Water = Rgba.Hex(0x7fb3e6), Building = Rgba.Hex(0x6b5e4f);
        static readonly Rgba Road = new Rgba(90, 90, 100, 140), Unrated = Rgba.Hex(0x888888);
        static readonly Rgba LandmarkGold = Rgba.Hex(0xe8b931), LandmarkEdge = Rgba.Hex(0x3a2b20);
        static readonly Rgba MogulOrange = Rgba.Hex(0xf97316);
        /// <summary>the least mogul score a run needs for the under-stroke</summary>
        public const double MogulStrokeFrom = 0.3;
        /// <summary>a landmark diamond's half diagonal and its edge, base px</summary>
        const double DiamondHalf = 5, DiamondEdge = 1.5;
        static readonly Dictionary<string, Rgba> RunColors = new Dictionary<string, Rgba>
        {
            { "novice", Rgba.Hex(0x22c55e) }, { "easy", Rgba.Hex(0x22c55e) }, { "intermediate", Rgba.Hex(0x3b82f6) },
            { "advanced", Rgba.Hex(0x111111) }, { "expert", Rgba.Hex(0x111111) }, { "extreme", Rgba.Hex(0xf97316) },
            { "freeride", Rgba.Hex(0xf97316) },
        };

        public MapCanvas Canvas { get; }
        public MapGrid Grid => Canvas.Grid;
        public bool Shaded { get; private set; }

        readonly Features _features;
        readonly IReadOnlyList<(double X, double Y)> _landmarks;
        readonly bool _mogulStrokes;

        /// <param name="landmarks">the landmarks' points, pack metres (each a diamond)</param>
        /// <param name="mogulStrokes">under-stroke the mogul runs in orange, wider for a higher score (a dev view)</param>
        public BaseMap(Box bounds, Features features, IReadOnlyList<(double X, double Y)> landmarks, bool mogulStrokes = false)
        {
            _features = features;
            _landmarks = landmarks;
            _mogulStrokes = mogulStrokes;
            Canvas = new MapCanvas(MapGrid.Over(bounds));
            Canvas.Clear(Paper);
            DrawFeatures();
        }

        /// <summary>
        /// The hillshade from <paramref name="set"/> (light from the north-west, a snow tint warmer high up between
        /// <paramref name="zMin"/> and <paramref name="zMax"/>), with the features over it, once <paramref name="ready"/>
        /// says the set's tiles over the resort are in. True once drawn; it draws once.
        /// </summary>
        public bool TryShade(HeightSet set, double zMin, double zMax, Func<HeightSet, bool> ready)
        {
            if (Shaded) return true;
            if (set == null || !ready(set)) return false;
            var g = Grid;
            double res = g.Scale, lx = -0.5, ly = 0.6, lz = 0.62;
            for (int j = 0; j < g.Height; j++)
            {
                double y = g.MaxY - (j + 0.5) * res;
                for (int i = 0; i < g.Width; i++)
                {
                    double x = g.MinX + (i + 0.5) * res;
                    double hl = set.Sample(x - res, y), hr = set.Sample(x + res, y);
                    double hd = set.Sample(x, y - res), hu = set.Sample(x, y + res);
                    double h = set.Sample(x, y);
                    double shade = 0.6;
                    if (!double.IsNaN(hl + hr + hd + hu))
                    {
                        double nx = -(hr - hl) / (2 * res), ny = -(hu - hd) / (2 * res);
                        shade = Math.Max(0, (nx * lx + ny * ly + lz) / Math.Sqrt(nx * nx + ny * ny + 1));
                    }
                    double t = double.IsNaN(h) ? 0.5 : Math.Min(1, Math.Max(0, (h - zMin) / (zMax - zMin)));
                    double v = 0.45 + 0.55 * shade;
                    Canvas[i, j] = new Rgba(
                        Channel(255 * v * (0.86 + 0.1 * t)), Channel(255 * v * (0.9 + 0.06 * t)), Channel(255 * v), 255);
                }
            }
            DrawFeatures();
            Shaded = true;
            return true;
        }

        /// <summary>truncates where TS's Uint8ClampedArray rounds: within one step</summary>
        static byte Channel(double v) => (byte)Math.Max(0, Math.Min(255, (int)v));

        void DrawFeatures()
        {
            var f = _features;
            foreach (var w in f.Water) Canvas.Fill(w.Points, Water);
            foreach (var r in f.Roads) Canvas.Stroke(r.Points, 1, Road);
            foreach (var b in f.Buildings) Canvas.Fill(b.Points, Building);
            if (_mogulStrokes)
                foreach (var r in f.Runs)
                {
                    double score = r.MogulScore ?? 0;
                    if (score >= MogulStrokeFrom) Canvas.Stroke(r.Points, RunWidth(r) + 2 + 3 * score, MogulOrange);
                }
            foreach (var r in f.Runs)
            {
                var c = RunColors.TryGetValue(r.Difficulty ?? "intermediate", out var k) ? k : Unrated;
                Canvas.Stroke(r.Points, RunWidth(r), c);
            }
            foreach (var l in f.Lifts)
            {
                if (l.Stations == null || l.Stations.Length < 2) continue;
                var line = LiftBends.Corners(l);
                Canvas.Stroke(line, 1.8, LiftRed);
                foreach (var s in new[] { line[0], line[line.Length - 1] })
                {
                    var (x, y) = Grid.ToPixel(s[0], s[1]);
                    Canvas.Disc(x, y, 2.5, LiftRed);
                }
            }
            foreach (var (x, y) in _landmarks) Diamond(x, y);
        }

        static double RunWidth(RunFeature r) => r.Difficulty == "advanced" || r.Difficulty == "expert" ? 1.6 : 2.2;

        void Diamond(double x, double y)
        {
            double d = DiamondHalf * Grid.Scale;
            var pts = new[] { new[] { x, y + d }, new[] { x + d, y }, new[] { x, y - d }, new[] { x - d, y }, new[] { x, y + d } };
            Canvas.Fill(pts, LandmarkGold);
            Canvas.Stroke(pts, DiamondEdge, LandmarkEdge);
        }
    }
}

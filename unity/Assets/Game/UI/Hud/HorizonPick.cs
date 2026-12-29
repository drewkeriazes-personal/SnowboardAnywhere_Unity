using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI
{
    public enum HorizonKind { Peak, Town }

    /// <summary>a peak or town that may be labelled (pack metres; a town's z is its ground)</summary>
    public sealed class HorizonItem
    {
        public string Name;
        public HorizonKind Kind;
        public double X, Y, Z;
        /// <summary>a peak's height (m), a town's size (city 3, town 2, village 1): higher wins a crowded spot</summary>
        public double Rank;
        /// <summary>where the label stands: on a summit, 30 m over a town</summary>
        public double AnchorZ => Kind == HorizonKind.Peak ? Z : Z + 30;
    }

    /// <summary>one label placed this pick: where on the HUD, how faded, its height text (peaks, "" for towns)</summary>
    public sealed class HorizonPlaced
    {
        public HorizonItem Item;
        public double Sx, Sy, Opacity;
        public string Height;
    }

    /// <summary>
    /// A pack point in normalised view coordinates (-1 .. 1, y up); false when it is behind the camera or past its far plane.
    /// </summary>
    public delegate bool ToView(double x, double y, double z, out double nx, out double ny);

    /// <summary>
    /// Which peak and town names show on the horizon (plain C#, so the rules test without Unity). Peaks show when the
    /// camera looks toward them and nothing higher blocks the sight line; nearer and taller ones win when labels
    /// collide. Towns show in view and under 60 km. Both fade with distance. Port of game/src/ui/Labels.ts.
    /// </summary>
    public static class HorizonPick
    {
        /// <summary>the most peaks named at once: TS's, on the full HUD, and the quiet one's</summary>
        public const int FullPeaks = 10, QuietPeaks = 5;
        const int MaxTowns = 4;
        /// <summary>the tallest peaks kept outside the resort, by rank, not over a height (3900 m dropped every peak in Ohio)</summary>
        const int OutsidePeaks = 120;
        const double PeakRange = 90000, TownRange = 60000, NearestM = 300;
        /// <summary>labels fade from these distances (m) to <see cref="FadeMost"/> lighter at their range's end</summary>
        const double PeakFadeFrom = 30000, TownFadeFrom = 15000, FadeMost = 0.6;
        /// <summary>a label a little off the view's edge still shows, as it slides out</summary>
        const double EdgeNdc = 1.05;

        /// <summary>the labels worth considering: the resort's named peaks, the 120 tallest outside, the towns, villages, cities</summary>
        public static List<HorizonItem> Keep(Features f, Box bounds, Func<double, double, double> ground)
        {
            bool InResort(PointFeature p) => p.X > bounds.MinX && p.X < bounds.MaxX && p.Y > bounds.MinY && p.Y < bounds.MaxY;
            var peaks = f.Peaks.Where(p => !string.IsNullOrEmpty(p.Name)).OrderByDescending(p => p.Z).ToList();
            var kept = peaks.Where(InResort).Concat(peaks.Where(p => !InResort(p)).Take(OutsidePeaks));
            var items = kept.Select(p => new HorizonItem { Name = p.Name, Kind = HorizonKind.Peak, X = p.X, Y = p.Y, Z = p.Z, Rank = p.Z })
                .ToList();
            foreach (var l in f.Labels)
            {
                double rank = l.Kind == "city" ? 3 : l.Kind == "town" ? 2 : l.Kind == "village" ? 1 : 0;
                if (string.IsNullOrEmpty(l.Name) || rank == 0) continue;
                double z = l.Z > 0 ? l.Z : ground(l.X, l.Y);
                items.Add(new HorizonItem { Name = l.Name, Kind = HorizonKind.Town, X = l.X, Y = l.Y, Z = z, Rank = rank });
            }
            return items;
        }

        /// <summary>
        /// The labels for an eye at (cx, cy, cz) on a <paramref name="w"/> by <paramref name="h"/> px HUD: in range, ranked
        /// (rank less 0.01 a metre), on screen, in sight (<paramref name="clear"/>), clear of the ones already placed, up to
        /// <paramref name="maxPeaks"/> peaks and 4 towns.
        /// </summary>
        public static List<HorizonPlaced> Pick(IReadOnlyList<HorizonItem> items, double cx, double cy, double cz, ToView view,
            double w, double h,
            Func<HorizonItem, bool> clear, bool metric, int maxPeaks = FullPeaks)
        {
            var placed = new List<HorizonPlaced>();
            var boxes = new List<(double x0, double y0, double x1, double y1)>();
            int peaks = 0, towns = 0;
            var cands = items.Select(it => (it, d: Math.Sqrt((it.X - cx) * (it.X - cx) + (it.Y - cy) * (it.Y - cy))))
                .Where(c => c.d > NearestM && c.d < (c.it.Kind == HorizonKind.Peak ? PeakRange : TownRange))
                .OrderByDescending(c => c.it.Rank - c.d * 0.01); // stable, as JS sort
            foreach (var (it, d) in cands)
            {
                bool peak = it.Kind == HorizonKind.Peak;
                if (peak ? peaks >= maxPeaks : towns >= MaxTowns) continue;
                if (!Screen(it, view, w, h, out double sx, out double sy) || !clear(it)) continue;
                string height = peak ? HeightText(it.Z, metric) : "";
                double bw = 20 + (it.Name.Length + height.Length) * 7, bh = 22;
                var box = (sx - bw / 2, sy - bh - 10, sx + bw / 2, sy + 4);
                if (boxes.Any(p => box.Item1 < p.x1 && box.Item3 > p.x0 && box.Item2 < p.y1 && box.Item4 > p.y0)) continue;
                boxes.Add(box);
                double from = peak ? PeakFadeFrom : TownFadeFrom, range = peak ? PeakRange : TownRange;
                double fade = 1 - Math.Max(0, (d - from) / (range - from)) * FadeMost;
                placed.Add(new HorizonPlaced { Item = it, Sx = sx, Sy = sy, Opacity = fade, Height = height });
                if (peak) peaks++; else towns++;
            }
            return placed;
        }

        /// <summary>a label's spot on the HUD this frame; false when it is behind the camera or off the view's edge</summary>
        public static bool Screen(HorizonItem it, ToView view, double w, double h, out double sx, out double sy)
        {
            sx = sy = 0;
            if (!view(it.X, it.Y, it.AnchorZ, out double nx, out double ny)) return false;
            if (Math.Abs(nx) > EdgeNdc || Math.Abs(ny) > EdgeNdc) return false;
            sx = (nx + 1) / 2 * w;
            sy = (1 - ny) / 2 * h;
            return true;
        }

        /// <summary>" 3500 m": a space, then whole metres or feet (JS toFixed)</summary>
        public static string HeightText(double z, bool metric) => metric ? $" {Units.F(z, 0)} m" : $" {Units.F(z * 3.28084, 0)} ft";
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The jumps of a pack's terrain parks (features.json `parks`, MapPacker DATA-018): every jump of every line, its run-in
    /// starting at the feature's x, y and facing its heading, built on the hill there (<see cref="JumpLine.At"/>). The pack
    /// says where and which size; the game owns the shape. Rails and boxes are not drawn yet.
    /// </summary>
    public sealed class PackParks
    {
        /// <summary>how far above a park's first jump its drop-in is (m back up the jump's heading)</summary>
        public const double DropInAbove = 40;

        public IReadOnlyList<JumpShape> Jumps => _jumps;
        /// <summary>each jump the hill would not take, and why</summary>
        public IReadOnlyList<string> Problems { get; }
        readonly ParksBlock _block;
        readonly List<JumpShape> _jumps;

        PackParks(ParksBlock block, List<JumpShape> jumps, List<string> problems)
        {
            _block = block; _jumps = jumps; Problems = problems;
        }

        /// <summary>the jumps of every park in `features` on `ground`; none when the pack has no parks</summary>
        public static PackParks Lay(Features features, IGround ground)
        {
            var jumps = new List<JumpShape>();
            var problems = new List<string>();
            var block = features.Parks;
            foreach (var park in block?.Parks ?? new List<Park>())
                foreach (var line in park.Lines)
                {
                    JumpShape above = null;
                    foreach (var f in line.Features)
                    {
                        if (f.Type != ParkFeatureType.Jump) continue;
                        if (!(Size(f.Size) is JumpSize size))
                        {
                            problems.Add($"{park.Name} / {line.Name}: a jump of no size the game builds");
                            continue;
                        }
                        var jump = JumpLine.At(ground, f.X, f.Y, f.Heading * Math.PI / 180, size, out double hill);
                        if (jump != null)
                        {
                            if (above != null) jump.JoinLane(above);
                            jumps.Add(jump);
                            above = jump;
                        }
                        else problems.Add(string.Format(CultureInfo.InvariantCulture,
                            "{0} / {1}: the hill at {2:F0} m down the run ({3:F1} deg) is too flat or too steep for a {4} jump",
                            park.Name, line.Name, f.At, hill, size));
                    }
                }
            return new PackParks(block, jumps, problems);
        }

        /// <summary>the pack's size as the game's jump, one to one; null for Unknown</summary>
        static JumpSize? Size(ParkSize s) => s switch
        {
            ParkSize.Small => JumpSize.Small,
            ParkSize.Medium => JumpSize.Medium,
            ParkSize.Large => JumpSize.Large,
            _ => (JumpSize?)null,
        };

        /// <summary>
        /// The drop-in (pack x, y and heading in radians) <see cref="DropInAbove"/> m above the first jump of the park named
        /// `name` (empty: the first park with jumps), or null when there is no such park or it has no jump the hill took
        /// </summary>
        public double[] DropIn(string name, out string parkName)
        {
            parkName = null;
            foreach (var park in _block?.Parks ?? new List<Park>())
            {
                if (name.Length > 0 && !string.Equals(park.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
                foreach (var line in park.Lines)
                    foreach (var f in line.Features)
                    {
                        if (f.Type != ParkFeatureType.Jump || !_jumps.Exists(j => j.X == f.X && j.Y == f.Y)) continue;
                        double h = f.Heading * Math.PI / 180;
                        parkName = park.Name;
                        return new[] { f.X - Math.Sin(h) * DropInAbove, f.Y - Math.Cos(h) * DropInAbove, h };
                    }
            }
            return null;
        }

        /// <summary>each park's jump count by size, for the console</summary>
        public string Text()
        {
            var c = CultureInfo.InvariantCulture;
            var parts = new List<string>();
            foreach (var park in _block?.Parks ?? new List<Park>())
            {
                int n = 0;
                foreach (var line in park.Lines)
                    foreach (var f in line.Features)
                        if (f.Type == ParkFeatureType.Jump) n++;
                parts.Add(string.Format(c, "{0} ({1} jumps in {2} lines)", park.Name, n, park.Lines.Count));
            }
            return string.Format(c, "Parks ({0}): {1} jump(s) built: {2}", _block?.Season ?? "no season", Jumps.Count, string.Join(", ", parts));
        }
    }
}

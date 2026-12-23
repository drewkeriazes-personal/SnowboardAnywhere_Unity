using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The features of a pack's terrain parks (features.json `parks`, MapPacker DATA-018). Every jump of every line has
    /// its run-in starting at the feature's x, y and facing its heading, built on the hill there (<see cref="JumpLine.At"/>).
    /// Every rail and box runs its length down the heading from the feature's x, y (<see cref="JibShape"/>). The pack says
    /// where, which size and which profile; the game owns the shape.
    /// </summary>
    public sealed class PackParks
    {
        /// <summary>how far above a line's first rail or box its drop-in is: a lock-on speed, not a jump's</summary>
        public const double JibDropInAbove = 15;
        /// <summary>the hill's grade under a jib is measured over its length and this much more (m)</summary>
        const double JibGradeExtra = 4;

        public IReadOnlyList<JumpShape> Jumps => _jumps;
        public IReadOnlyList<JibShape> Jibs => _jibs;
        /// <summary>each feature the hill would not take, or the game does not build, and why</summary>
        public IReadOnlyList<string> Problems => _problems;
        readonly ParksBlock _block;
        readonly List<JumpShape> _jumps = new List<JumpShape>();
        readonly List<JibShape> _jibs = new List<JibShape>();
        readonly List<string> _problems = new List<string>();
        /// <summary>the pack entries that were built, for the drop-in</summary>
        readonly HashSet<ParkFeature> _built = new HashSet<ParkFeature>();

        PackParks(ParksBlock block) { _block = block; }

        /// <summary>the jumps, rails and boxes of every park in `features` on `ground`; none when the pack has no parks</summary>
        public static PackParks Lay(Features features, IGround ground)
        {
            var parks = new PackParks(features.Parks);
            foreach (var park in features.Parks?.Parks ?? new List<Park>())
                foreach (var line in park.Lines)
                {
                    IParkFeature above = null; // a line is groomed end to end, its jumps, rails and boxes in one lane
                    JumpShape before = null; // the jump a rider brings his speed off
                    foreach (var f in line.Features)
                    {
                        string where = park.Name + " / " + line.Name;
                        IParkFeature built = f.Type == ParkFeatureType.Jump ? parks.LayJump(ground, f, where, before, Room(park, f))
                            : f.Type == ParkFeatureType.Rail || f.Type == ParkFeatureType.Box ? parks.LayJib(ground, f, where)
                            : null;
                        if (built == null) continue;
                        if (above != null) built.JoinLane(above);
                        above = built;
                        before = built as JumpShape ?? before;
                    }
                }
            foreach (var j in parks._jumps)
            {
                j.KeepMarkOff(parks._jumps);
                j.KeepMarkOff(parks._jibs);
            }
            return parks;
        }

        /// <summary>how far round a park the finest heights are loaded before its features are laid (m): a jump's reach and more</summary>
        const double GroundReach = 40;

        /// <summary>
        /// The finest height tiles under every park, now: they stream in round the rider, so without this the parks' snow,
        /// rails and signs would be seated on the coarse set at load and float or sink once the fine one arrives. The
        /// `moguls` come with them, since the jumps' speeds are worked out for the ground that is ridden.
        /// </summary>
        public static void LoadGround(HeightSet fine, ParksBlock block, MaskSet moguls = null)
        {
            if (fine == null || block == null) return;
            var missing = new HashSet<(int x, int y)>();
            foreach (var park in block.Parks)
            {
                double x0 = double.PositiveInfinity, y0 = x0, x1 = double.NegativeInfinity, y1 = x1;
                void Grow(double x, double y)
                {
                    x0 = Math.Min(x0, x - GroundReach); x1 = Math.Max(x1, x + GroundReach);
                    y0 = Math.Min(y0, y - GroundReach); y1 = Math.Max(y1, y + GroundReach);
                }
                foreach (var p in park.Outline) Grow(p[0], p[1]);
                foreach (var line in park.Lines)
                    foreach (var f in line.Features) Grow(f.X, f.Y);
                IEnumerable<(int x, int y)> Under(GridMeta m, double size)
                {
                    int Tile(double at, double min, int tiles) => (int)Math.Max(0, Math.Min(tiles - 1, Math.Floor((at - min) / size)));
                    if (!(x1 > m.MinX && x0 < m.MinX + m.TilesX * size && y1 > m.MinY && y0 < m.MinY + m.TilesY * size))
                        yield break; // no outline and nothing in it, or off the set
                    for (int ty = Tile(y0, m.MinY, m.TilesY); ty <= Tile(y1, m.MinY, m.TilesY); ty++)
                        for (int tx = Tile(x0, m.MinX, m.TilesX); tx <= Tile(x1, m.MinX, m.TilesX); tx++)
                            yield return (tx, ty);
                }
                foreach (var (tx, ty) in Under(fine.Meta, fine.Size))
                    if (!fine.IsLoaded(tx, ty) && File.Exists(fine.TilePath(tx, ty))) missing.Add((tx, ty));
                if (moguls == null) continue;
                foreach (var (tx, ty) in Under(moguls.Meta, moguls.Size))
                {
                    double midX = moguls.Meta.MinX + (tx + 0.5) * moguls.Size, midY = moguls.Meta.MinY + (ty + 0.5) * moguls.Size;
                    if (!moguls.Has(midX, midY)) moguls.LoadTile(tx, ty);
                }
            }
            // a tile takes 15 ms to decode and a park covers a dozen: decoded together, put in here
            float[] Read((int x, int y) t) => HeightSet.Decode(File.ReadAllBytes(fine.TilePath(t.x, t.y)), fine.Meta.TileSize);
            var tiles = missing.AsParallel().Select(t => (t, data: Read(t))).ToList();
            foreach (var (t, data) in tiles) fine.SetTile(t.x, t.y, data);
        }

        /// <summary>how far to the side a feature still lies in a jump's way, and the snow left before it (m)</summary>
        const double InTheWay = 10, Between = 5;

        /// <summary>how long the jump at `f` may be: up to the next of the park's features in its way (m)</summary>
        static double Room(Park park, ParkFeature f)
        {
            double h = f.Heading * Math.PI / 180, ux = Math.Sin(h), uy = Math.Cos(h), room = double.PositiveInfinity;
            foreach (var line in park.Lines)
                foreach (var next in line.Features)
                {
                    double dx = next.X - f.X, dy = next.Y - f.Y, ahead = dx * ux + dy * uy;
                    if (ahead > Between && Math.Abs(dx * uy - dy * ux) < InTheWay) room = Math.Min(room, ahead - Between);
                }
            return room;
        }

        /// <summary>the jump of `f` for a rider off the jump `before` it, or null when it does not build</summary>
        JumpShape LayJump(IGround ground, ParkFeature f, string where, JumpShape before, double room)
        {
            if (!(Size(f.Size) is JumpSize size))
            {
                _problems.Add($"{where}: a jump of no size the game builds");
                return null;
            }
            var jump = JumpLine.At(ground, f.X, f.Y, f.Heading * Math.PI / 180, size, out double hill, before, room);
            if (jump != null)
            {
                _jumps.Add(jump);
                _built.Add(f);
                return jump;
            }
            _problems.Add(string.Format(CultureInfo.InvariantCulture,
                "{0}: the hill at {1:F0} m down the run ({2:F1} deg) is too flat or too steep for a {3} jump, or too rough",
                where, f.At, hill, size));
            return null;
        }

        /// <summary>the rail or box of `f`, or null when the game does not build it</summary>
        JibShape LayJib(IGround ground, ParkFeature f, string where)
        {
            var type = f.Type == ParkFeatureType.Rail ? JibType.Rail : JibType.Box;
            if (!(Profile(f.Kind) is JibProfile profile))
            {
                _problems.Add($"{where}: a {type} of a kind the game does not build");
                return null;
            }
            double h = f.Heading * Math.PI / 180, ahead = Math.Max(0, f.Length) + JibGradeExtra;
            double z0 = ground.groundHeight(f.X, f.Y);
            double drop = z0 - ground.groundHeight(f.X + Math.Sin(h) * ahead, f.Y + Math.Cos(h) * ahead);
            double hill = Math.Atan2(drop, ahead) * 180 / Math.PI;
            var jib = JibShape.Build(type, profile, f.Length, f.X, f.Y, h, hill, z0);
            if (jib != null) { _jibs.Add(jib); _built.Add(f); return jib; }
            _problems.Add(string.Format(CultureInfo.InvariantCulture,
                "{0}: a {1} m {2} at {3:F0} m down the run on a {4:F1} deg hill does not build (no length, or a hill over 6 deg up or 30 deg down)",
                where, f.Length, type, f.At, hill));
            return null;
        }

        /// <summary>the pack's size as the game's jump, one to one; null for Unknown</summary>
        static JumpSize? Size(ParkSize s) => s switch
        {
            ParkSize.Small => JumpSize.Small,
            ParkSize.Medium => JumpSize.Medium,
            ParkSize.Large => JumpSize.Large,
            _ => (JumpSize?)null,
        };

        /// <summary>the pack's jib kind as the game's profile, one to one; null for Unknown</summary>
        static JibProfile? Profile(JibKind k) => k switch
        {
            JibKind.Flat => JibProfile.Flat,
            JibKind.Down => JibProfile.Down,
            JibKind.FlatDown => JibProfile.FlatDown,
            JibKind.DownFlatDown => JibProfile.DownFlatDown,
            JibKind.Kinked => JibProfile.Kinked,
            JibKind.Rainbow => JibProfile.Rainbow,
            _ => (JibProfile?)null,
        };

        /// <summary>
        /// The drop-in (pack x, y and heading in radians) above the first built feature of the park or line named `name`
        /// (a park's name first, then a line's, or "park/line"; empty: the first park with a built feature):
        /// <see cref="JumpLine.DropIn"/> m up a jump's heading, <see cref="JibDropInAbove"/> m up a rail's or box's. Null when
        /// there is no such park or line, or nothing in it built. `parkName` names what matched.
        /// </summary>
        public double[] DropIn(string name, out string parkName)
        {
            parkName = null;
            var parks = _block?.Parks ?? new List<Park>();
            string parkPart = name, linePart = null;
            int slash = name.IndexOf('/');
            if (slash >= 0) { parkPart = name.Substring(0, slash).Trim(); linePart = name.Substring(slash + 1).Trim(); }
            bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            bool byPark = name.Length == 0 || parks.Exists(p => Same(p.Name, parkPart));
            foreach (var park in parks)
            {
                if (byPark && name.Length > 0 && !Same(park.Name, parkPart)) continue;
                foreach (var line in park.Lines)
                {
                    if (linePart != null ? !Same(line.Name, linePart) : !byPark && !Same(line.Name, name)) continue;
                    foreach (var f in line.Features)
                    {
                        if (!_built.Contains(f)) continue;
                        double h = f.Heading * Math.PI / 180;
                        double back = f.Type == ParkFeatureType.Jump ? JumpLine.DropIn(Size(f.Size).Value) : JibDropInAbove;
                        parkName = byPark && linePart == null ? park.Name : park.Name + " / " + line.Name;
                        return new[] { f.X - Math.Sin(h) * back, f.Y - Math.Cos(h) * back, h };
                    }
                }
            }
            return null;
        }

        /// <summary>each park's feature counts, for the console</summary>
        public string Text()
        {
            var c = CultureInfo.InvariantCulture;
            var parts = new List<string>();
            foreach (var park in _block?.Parks ?? new List<Park>())
            {
                int jumps = 0, jibs = 0;
                foreach (var line in park.Lines)
                    foreach (var f in line.Features)
                        if (f.Type == ParkFeatureType.Jump) jumps++;
                        else if (f.Type == ParkFeatureType.Rail || f.Type == ParkFeatureType.Box) jibs++;
                parts.Add(string.Format(c, "{0} ({1} jumps, {2} rails and boxes in {3} lines)", park.Name, jumps, jibs, park.Lines.Count));
            }
            return string.Format(c, "Parks ({0}): {1} jump(s) and {2} rail(s) and box(es) built: {3}",
                _block?.Season ?? "no season", Jumps.Count, Jibs.Count, string.Join(", ", parts));
        }
    }
}

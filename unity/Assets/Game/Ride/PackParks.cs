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
    /// Every rail and box runs its length down the heading from the feature's x, y (<see cref="JibShape"/>). Every halfpipe runs
    /// from the top of its line (<see cref="PipeLine.At"/>). The pack says where, which size and which profile; the game owns
    /// the shape. All of it is laid on, and stands on, snow groomed smooth in its lanes (<see cref="SmoothSnow"/>).
    /// </summary>
    public sealed partial class PackParks
    {
        /// <summary>how far above a line's first rail or box its drop-in is: a lock-on speed, not a jump's</summary>
        public const double JibDropInAbove = 15;
        /// <summary>the hill's grade under a jib is measured over its length and this much more (m)</summary>
        const double JibGradeExtra = 4;

        public IReadOnlyList<JumpShape> Jumps => _jumps;
        public IReadOnlyList<JibShape> Jibs => _jibs;
        /// <summary>the jumps line by line, in the order they are ridden</summary>
        public IReadOnlyList<IReadOnlyList<JumpShape>> JumpLines => _jumpLines;
        /// <summary>each feature the hill would not take, or the game does not build, and why</summary>
        public IReadOnlyList<string> Problems => _problems.ConvertAll(p => p.Text);
        /// <summary><see cref="Problems"/> as data</summary>
        public IReadOnlyList<ParkProblem> ProblemList => _problems;
        readonly ParksBlock _block;
        /// <summary>the hill smoothed in the lanes of everything built</summary>
        LaneSnow _lanes;
        readonly List<JumpShape> _jumps = new List<JumpShape>();
        readonly List<JibShape> _jibs = new List<JibShape>();
        readonly List<ParkProblem> _problems = new List<ParkProblem>();
        readonly Dictionary<ParkFeature, IParkFeature> _built = new Dictionary<ParkFeature, IParkFeature>();

        /// <summary>what was built of a pack entry, or null</summary>
        public IParkFeature Built(ParkFeature f) => _built.TryGetValue(f, out var built) ? built : null;
        readonly List<IReadOnlyList<JumpShape>> _jumpLines = new List<IReadOnlyList<JumpShape>>();

        PackParks(ParksBlock block, IGround ground, string pipeKnobs)
        {
            _block = block;
            LayPipes(ground, pipeKnobs);
        }

        /// <summary>
        /// the pipes, jumps, rails and boxes of `features` on `ground`; none when the pack has no parks. `pipeKnobs`: -pipeTest's,
        /// over the pipes' own sizes
        /// </summary>
        public static PackParks Lay(Features features, IGround ground, string pipeKnobs = null)
        {
            var hill = ground;
            var snow = new SmoothSnow(hill);
            ground = snow;
            var parks = new PackParks(features.Parks, ground, pipeKnobs);
            foreach (var park in features.Parks?.Parks ?? new List<Park>())
                foreach (var line in park.Lines)
                {
                    IParkFeature above = null; // a line is groomed end to end, its jumps, rails and boxes in one lane
                    JumpShape before = null, rough = null; // the jump a rider brings his speed off; the same on the hill as it is
                    int first = parks._jumps.Count;
                    foreach (var f in line.Features)
                    {
                        string where = park.Name + " / " + line.Name;
                        double room = Room(park, f), lip = LipOn(hill, f, ref rough, room);
                        IParkFeature built = f.Type == ParkFeatureType.Jump ? parks.LayJump(ground, f, where, before, room, lip)
                            : f.Type == ParkFeatureType.Rail || f.Type == ParkFeatureType.Box ? parks.LayJib(ground, f, where)
                            : null;
                        if (built == null) continue;
                        if (above != null) built.JoinLane(above);
                        above = built;
                        before = built as JumpShape ?? before;
                    }
                    if (parks._jumps.Count > first) parks._jumpLines.Add(parks._jumps.GetRange(first, parks._jumps.Count - first));
                }
            foreach (var j in parks._jumps)
            {
                j.KeepMarkOff(parks._jumps);
                j.KeepMarkOff(parks._jibs);
                j.KeepMarkOff(parks._pipeSnow);
            }
            parks._lanes = snow.Groom(parks._pipeSnow.Concat<IParkFeature>(parks._jumps).Concat(parks._jibs));
            return parks;
        }

        /// <summary>how far round a park the finest heights are loaded before its features are laid (m): a jump's reach and more</summary>
        const double GroundReach = 40;
        /// <summary>how far above a line's first feature they are too (m): its lane and the speed a rider brings start up there</summary>
        const double GroundAbove = 100;

        /// <summary>
        /// The finest height tiles under every park and pipe, now: they stream in round the rider, so without this the parks'
        /// snow, rails and signs would be seated on the coarse set at load and float or sink once the fine one arrives. The
        /// `moguls` come with them: the jumps' speeds are worked out for the ground that is ridden, and a pipe levels its bumps.
        /// </summary>
        public static void LoadGround(HeightSet fine, ParksBlock block, MaskSet moguls = null)
        {
            if (fine == null || block == null) return;
            var boxes = block.Parks
                .Select(p => Around(p.Outline.Concat(p.Lines.SelectMany(l => l.Features).Select(f => new[] { f.X, f.Y }))
                    .Concat(p.Lines.Where(l => l.Features.Count > 0).Select(l => Above(l.Features[0])))))
                .Concat(block.Pipes.Where(p => SpecOf(p) != null).Select(p => Around(p.Line))).ToList();
            if (moguls != null)
                foreach (var (tx, ty) in boxes.SelectMany(b => Tiles(moguls.Meta, moguls.Size, b)))
                {
                    double midX = moguls.Meta.MinX + (tx + 0.5) * moguls.Size, midY = moguls.Meta.MinY + (ty + 0.5) * moguls.Size;
                    if (!moguls.Has(midX, midY)) moguls.LoadTile(tx, ty);
                }
            var missing = boxes.SelectMany(b => Tiles(fine.Meta, fine.Size, b)).Distinct()
                .Where(at => !fine.IsLoaded(at.x, at.y) && File.Exists(fine.TilePath(at.x, at.y)));
            // a tile takes 15 ms to decode and a park covers a dozen: decoded together, put in here
            float[] Read((int x, int y) t) => HeightSet.Decode(File.ReadAllBytes(fine.TilePath(t.x, t.y)), fine.Meta.TileSize);
            var tiles = missing.AsParallel().Select(t => (t, data: Read(t))).ToList();
            foreach (var (t, data) in tiles) fine.SetTile(t.x, t.y, data);
        }

        static double[] Above(ParkFeature f)
        {
            double h = f.Heading * Math.PI / 180;
            return new[] { f.X - Math.Sin(h) * GroundAbove, f.Y - Math.Cos(h) * GroundAbove };
        }

        /// <summary>the box round `points` with <see cref="GroundReach"/> to spare; inside out when there are none</summary>
        static (double x0, double y0, double x1, double y1) Around(IEnumerable<double[]> points)
        {
            double x0 = double.PositiveInfinity, y0 = x0, x1 = double.NegativeInfinity, y1 = x1;
            foreach (var p in points)
            {
                x0 = Math.Min(x0, p[0] - GroundReach); x1 = Math.Max(x1, p[0] + GroundReach);
                y0 = Math.Min(y0, p[1] - GroundReach); y1 = Math.Max(y1, p[1] + GroundReach);
            }
            return (x0, y0, x1, y1);
        }

        /// <summary>the tiles of a set under a box; none for a box off the set or with nothing in it</summary>
        static IEnumerable<(int x, int y)> Tiles(GridMeta m, double size, (double x0, double y0, double x1, double y1) b)
        {
            int Tile(double at, double min, int tiles) => (int)Math.Max(0, Math.Min(tiles - 1, Math.Floor((at - min) / size)));
            if (!(b.x1 > m.MinX && b.x0 < m.MinX + m.TilesX * size && b.y1 > m.MinY && b.y0 < m.MinY + m.TilesY * size)) yield break;
            for (int ty = Tile(b.y0, m.MinY, m.TilesY); ty <= Tile(b.y1, m.MinY, m.TilesY); ty++)
                for (int tx = Tile(b.x0, m.MinX, m.TilesX); tx <= Tile(b.x1, m.MinX, m.TilesX); tx++) yield return (tx, ty);
        }

        /// <summary>how far to the side a feature still lies in a jump's way, and the snow left before it (m)</summary>
        const double InTheWay = 10, Between = 5;

        /// <summary>how long the jump at `f` may be: up to the next of the park's features in its way (m)</summary>
        internal static double Room(Park park, ParkFeature f)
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

        /// <summary>
        /// How high (m) the lip of `f` stands fitted to the hill as it is, bumps and all; NaN where that builds none. Lips a metre
        /// apart can take the same speeds, so without it a few centimetres of grooming would swap one for another.
        /// </summary>
        static double LipOn(IGround hill, ParkFeature f, ref JumpShape before, double room)
        {
            var jump = f.Type == ParkFeatureType.Jump && Size(f.Size) is JumpSize size
                ? JumpLine.At(hill, f.X, f.Y, f.Heading * Math.PI / 180, size, out _, before, room) : null;
            before = jump ?? before;
            return jump?.LipHeight ?? double.NaN;
        }

        /// <summary>
        /// the jump of `f` for a rider off the jump `before` it, its lip near `lipHeight` m where there is a choice, or null when it
        /// does not build
        /// </summary>
        JumpShape LayJump(IGround ground, ParkFeature f, string where, JumpShape before, double room, double lipHeight)
        {
            if (!(Size(f.Size) is JumpSize size))
            {
                _problems.Add(new ParkProblem(ParkProblemReason.UnknownSize, $"{where}: a jump of no size the game builds", f));
                return null;
            }
            var jump = JumpLine.At(ground, f.X, f.Y, f.Heading * Math.PI / 180, size, out double hill, before, room, lipHeight);
            if (jump != null)
            {
                double half = jump.Spec.LandingWidth / 2;
                if (OnPipe(where, f, "jump", jump.EndS, half, jump.Point)) return null;
                _jumps.Add(jump);
                _built[f] = jump;
                return jump;
            }
            _problems.Add(new ParkProblem(ParkProblemReason.Hill, string.Format(CultureInfo.InvariantCulture,
                "{0}: the hill at {1:F0} m down the run ({2:F1} deg) is too flat or too steep for a {3} jump, or too rough",
                where, f.At, hill, size), f, hillDeg: hill));
            return null;
        }

        /// <summary>the rail or box of `f`, or null when the game does not build it</summary>
        JibShape LayJib(IGround ground, ParkFeature f, string where)
        {
            var type = f.Type == ParkFeatureType.Rail ? JibType.Rail : JibType.Box;
            if (!(Profile(f.Kind) is JibProfile profile))
            {
                _problems.Add(new ParkProblem(ParkProblemReason.UnknownKind, $"{where}: a {type} of a kind the game does not build", f));
                return null;
            }
            double h = f.Heading * Math.PI / 180, ahead = Math.Max(0, f.Length) + JibGradeExtra;
            double z0 = ground.groundHeight(f.X, f.Y);
            double drop = z0 - ground.groundHeight(f.X + Math.Sin(h) * ahead, f.Y + Math.Cos(h) * ahead);
            double hill = Math.Atan2(drop, ahead) * 180 / Math.PI;
            var jib = JibShape.Build(type, profile, f.Length, f.X, f.Y, h, hill, z0, f.Width ?? 0, Top(f.Shape));
            if (jib != null)
            {
                if (OnPipe(where, f, type.ToString(), jib.PlanLength, JibShape.LaneHalf, jib.Point)) return null;
                _jibs.Add(jib);
                _built[f] = jib;
                return jib;
            }
            _problems.Add(new ParkProblem(ParkProblemReason.Hill, string.Format(CultureInfo.InvariantCulture,
                "{0}: a {1} m {2} at {3:F0} m down the run on a {4:F1} deg hill does not build (no length, or a hill over 6 deg up or 30 deg down)",
                where, f.Length, type, f.At, hill), f, hillDeg: hill));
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
            JibKind.UpDown => JibProfile.UpDown,
            JibKind.UpFlatDown => JibProfile.UpFlatDown,
            _ => (JibProfile?)null,
        };

        /// <summary>the pack's rail make as the game's; the plain round one for Unknown</summary>
        static RailTop Top(RailShape s) => s switch
        {
            RailShape.FlatBar => RailTop.FlatBar,
            RailShape.Double => RailTop.Double,
            RailShape.Tube => RailTop.Tube,
            _ => RailTop.Round,
        };

        /// <summary>
        /// The drop-in (pack x, y and heading in radians) above the built `f`: <see cref="JumpLine.DropIn"/> m up a jump's heading,
        /// <see cref="JibDropInAbove"/> m up a rail's or box's, on a pipe's flat where that is in a pipe (<see cref="OffWalls"/>).
        /// </summary>
        public double[] DropIn(ParkFeature f)
        {
            double h = f.Heading * Math.PI / 180;
            double back = f.Type == ParkFeatureType.Jump ? JumpLine.DropIn(Size(f.Size).Value) : JibDropInAbove;
            return OffWalls(f, new[] { f.X - Math.Sin(h) * back, f.Y - Math.Cos(h) * back, h });
        }

        /// <summary>
        /// The <see cref="DropIn(ParkFeature)"/> above the first built feature of the park or line named `name`
        /// (a park's name first, then a line's, or "park/line"; empty: the first park with a built feature):
        /// Null when there is no such park or line, or nothing in it built. `parkName` names what matched.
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
                        if (!_built.ContainsKey(f)) continue;
                        parkName = byPark && linePart == null ? park.Name : park.Name + " / " + line.Name;
                        return DropIn(f);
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
            return string.Format(c, "Parks ({0}): {1} jump(s), {2} rail(s) and box(es) and {3} pipe(s) built: {4}",
                _block?.Season ?? "no season", Jumps.Count, Jibs.Count, Pipes.Count, string.Join(", ", parts.Concat(_pipeText)));
        }
    }
}

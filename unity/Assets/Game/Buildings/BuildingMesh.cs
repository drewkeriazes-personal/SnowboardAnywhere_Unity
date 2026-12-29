using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>a 1 km square's buildings as one mesh about its middle</summary>
    public readonly struct BuildingCell
    {
        public readonly (int x, int y) Key;
        public readonly (double x, double y, double z) Origin;
        public readonly BuiltMesh Mesh;
        /// <summary>the triangle indices before the chimneys, dormers and balconies, which Low leaves out</summary>
        public readonly int Plain;
        /// <summary>the triangle indices before the balconies' railings, which come last: only they have gaps to see through</summary>
        public readonly int Solid;

        public BuildingCell((int, int) key, (double, double, double) origin, BuiltMesh mesh, int plain, int solid)
        {
            Key = key; Origin = origin; Mesh = mesh; Plain = plain; Solid = solid;
        }
    }

    /// <summary>
    /// Every building of a pack: how each stands (<see cref="BuildingPlan"/>), and their meshes as 1 km cells and as the near
    /// tiles that add the woodwork close by. Port of game/src/world/Buildings.ts; the look is this game's own.
    /// </summary>
    public sealed class BuildingMesh
    {
        /// <summary>buildings this far above the lowest building in the pack count as on the mountain (m)</summary>
        const double MountainAbove = 180;
        public const double CellSize = 1000, TileSize = 62.5;

        static readonly HashSet<string> Homes = new HashSet<string>
        {
            "residential", "house", "detached", "semidetached_house", "terrace", "cabin", "apartments",
        };
        static readonly HashSet<string> UtilityKinds = new HashSet<string> { "industrial", "warehouse", "garage", "garages", "parking" };
        /// <summary>the kinds anyone may walk into</summary>
        internal static readonly HashSet<string> ShopKinds = new HashSet<string> { "retail", "commercial", "hotel", "restaurant", "supermarket" };

        /// <summary>the lowest building base in the pack (the village floor)</summary>
        readonly double _valleyFloor;
        readonly Dictionary<BuildingFeature, Shelter> _shelters;
        /// <summary>the contract's big lodge, for packs with no zMax</summary>
        readonly BigLodgeRule _bigLodge;
        readonly BuildingRegion _region;

        /// <summary>in the pack's order; one with under three corners is left out</summary>
        public readonly List<BuildingPlan> Plans = new List<BuildingPlan>();
        public readonly List<Patio> Patios = new List<Patio>();

        public BuildingMesh(IReadOnlyList<BuildingFeature> all, Dictionary<BuildingFeature, Shelter> shelters, BigLodgeRule bigLodge,
            BuildingRegion region, IReadOnlyList<PatioFeature> patios = null)
        {
            double floor = double.PositiveInfinity;
            foreach (var b in all) if (!double.IsNaN(b.ZBase) && !double.IsInfinity(b.ZBase)) floor = Math.Min(floor, b.ZBase);
            _valleyFloor = double.IsInfinity(floor) ? 0 : floor;
            (_shelters, _bigLodge, _region) = (shelters, bigLodge, region);
            foreach (var b in all) if (Plan(b) is BuildingPlan p) Plans.Add(p);
            foreach (var f in patios ?? Array.Empty<PatioFeature>()) if (f.Points.Length >= 3) Patios.Add(new Patio(f, Plans));
        }

        /// <summary>every cell with a building or a patio in it, each binned by its first corner</summary>
        public List<BuildingCell> Cells()
        {
            var cells = new List<BuildingCell>();
            var bins = Binned(CellSize);
            foreach (var p in Patios)
                if (!bins.Exists(b => b.key == Square(p.Points[0], CellSize))) bins.Add((Square(p.Points[0], CellSize), new List<BuildingPlan>()));
            foreach (var (key, plans) in bins)
            {
                var origin = Middle(key, CellSize);
                BuiltMesh mesh = new BuiltMesh(), shapes = new BuiltMesh();
                foreach (var p in plans) new BuildingKit(p, mesh, origin).Whole(shapes);
                foreach (var p in Patios) if (Square(p.Points[0], CellSize) == key) p.Draw(mesh, origin);
                int plain = mesh.Tri.Count;
                mesh.Append(shapes);
                cells.Add(new BuildingCell(key, origin, mesh, plain, RailingsLast(mesh)));
            }
            return cells;
        }

        /// <summary>moves the railings' triangles to the end; how many indices come before them</summary>
        static int RailingsLast(BuiltMesh m)
        {
            var railings = new List<int>();
            int kept = 0;
            for (int t = 0; t < m.Tri.Count; t += 3)
            {
                int v = m.Tri[t];
                bool railing = v < m.Walls.Count && m.Walls[v].Kind == FacadeKind.Railing;
                for (int i = t; i < t + 3; i++)
                    if (railing) railings.Add(m.Tri[i]); else m.Tri[kept++] = m.Tri[i];
            }
            for (int i = 0; i < railings.Count; i++) m.Tri[kept + i] = railings[i];
            return kept;
        }

        /// <summary>the buildings by square of this size, in the order the squares are met</summary>
        public List<((int x, int y) key, List<BuildingPlan> plans)> Binned(double size)
        {
            var bins = new List<((int, int), List<BuildingPlan>)>();
            var at = new Dictionary<(int, int), List<BuildingPlan>>();
            foreach (var p in Plans)
            {
                var k = Square(p.Corner, size);
                if (!at.TryGetValue(k, out var bin)) { at[k] = bin = new List<BuildingPlan>(); bins.Add((k, bin)); }
                bin.Add(p);
            }
            return bins;
        }

        static (int x, int y) Square(double[] at, double size) => ((int)Math.Floor(at[0] / size), (int)Math.Floor(at[1] / size));

        public (double x, double y, double z) Middle((int x, int y) key, double size) =>
            ((key.x + 0.5) * size, (key.y + 0.5) * size, _valleyFloor);

        /// <summary>the woodwork of these buildings: what stands on the walls their cell draws. Safe on a worker</summary>
        public static BuiltMesh Near(IReadOnlyList<BuildingPlan> plans, (double x, double y, double z) origin)
        {
            var mesh = new BuiltMesh();
            foreach (var p in plans) new BuildingKit(p, mesh, origin).Near();
            return mesh;
        }

        /// <summary>how a building stands and what it wears; null for a footprint with under three corners</summary>
        BuildingPlan Plan(BuildingFeature b)
        {
            var pts = new List<double[]>(b.Points);
            if (pts.Count > 3 && pts[0][0] == pts[pts.Count - 1][0] && pts[0][1] == pts[pts.Count - 1][1]) pts.RemoveAt(pts.Count - 1);
            if (pts.Count < 3) return null;
            double doubled = Shelters.SignedArea2(pts), area = Math.Abs(doubled) / 2;
            string kind = b.Kind ?? "yes";
            bool named = !string.IsNullOrEmpty(b.Name);
            var style = StyleOf(b, kind, named, area);
            // a missing (0 or NaN) height falls back to 5 m
            double height = Math.Max(3, b.Height != 0 && !double.IsNaN(b.Height) ? b.Height : 5);
            // older packs: a big named lodge with only the 5.5 m default is 3 to 4 storeys (Eagle's Nest); packs with zMax
            // already apply this in MapPacker's build_pack.py
            if (b.ZMax == null && named && height <= 5.5 && area > _bigLodge.MinArea) height = _bigLodge.Height;
            // the pipeline's untagged default becomes a height by class and size
            if (b.HeightDefault) height = ClassHeight(style, kind, area, named);
            if (doubled < 0) pts.Reverse(); // counter-clockwise so wall normals face out
            _shelters.TryGetValue(b, out var shelter);
            int seed = BuildingDress.SeedAt(b.Points[0][0], b.Points[0][1]);
            var dress = new BuildingDress(_region, style, area, named || ShopKinds.Contains(kind), seed);
            // the roof goes above the highest ground, or a big footprint on a slope is buried uphill
            return new BuildingPlan(pts, b.Points[0], area, b.ZBase, b.ZMax ?? b.ZBase, height, style, dress, named,
                kind, shelter, b.HeightDefault, b.RoofHeight);
        }

        BuildingStyle StyleOf(BuildingFeature b, string kind, bool named, double area)
        {
            if (!named && area < 60) return BuildingStyle.Hut;
            if (Homes.Contains(kind) && kind != "apartments") return BuildingStyle.Residential;
            if (b.ZBase > _valleyFloor + MountainAbove) return BuildingStyle.Mountain;
            if (!named && UtilityKinds.Contains(kind)) return BuildingStyle.Utility;
            return BuildingStyle.Village;
        }

        /// <summary>height for a building with only the pipeline's default: by class, size and name (m, eave height)</summary>
        static double ClassHeight(BuildingStyle style, string kind, double area, bool named)
        {
            if (style == BuildingStyle.Hut) return 3;
            if (style == BuildingStyle.Residential) return area > 250 ? 7 : 6.4;
            if (kind == "hotel" || kind == "apartments") return area > 1500 ? 16 : 13;
            if (style == BuildingStyle.Mountain) return named && area > 1000 ? 12 : area > 300 ? 7 : 4.5;
            if (style == BuildingStyle.Utility) return 6;
            return area > 1200 ? 12 : area > 300 ? 9.6 : 6.4; // village: 2 to 4 storeys
        }
    }
}

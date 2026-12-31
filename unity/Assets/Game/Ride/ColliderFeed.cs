using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// U-29: the one Collider the rider asks, and the door the world modules feed it through as they stream (TS passes
    /// the Collider to each render module, which adds on load and removes on unload). Cylinders and brush belong to an
    /// owner (a tree cell, a rock cell, a sign) so a module drops exactly its own (BUG-082); walls and footprints stay for
    /// the session, as in TS, and lift walls switch with SetWall.
    ///
    /// Who calls what (TS module, call):
    /// - Vegetation: Cylinder per tree, r = max(0.15, 0.02 h), kind 0. Wired: TreeColliders, and Game.Trees.StemColliders
    ///   for the generated stand stems (solid within 150 m), a tree cell the owner.
    /// - Rocks: Cylinder per rock over 0.9 m, kind 1 (rideable) or 0, with its snow height (rockCollider's fit of the
    ///   drawn mesh, BUG-149). Wired: Game.Trees.Rocks, a cell the owner.
    /// - Shrubs: Brush per shrub (crown * 0.85, drag by species) and a Cylinder per young-tree trunk. Wired:
    ///   Game.Trees.Shrubs, a cell the owner; the entries switch off and on in place as the snowpack buries them.
    /// - Buildings: Footprint per building, or Cylinder posts for an open deck. Hook only.
    /// - Bridges: Wall per railing span. LiftLines: Wall per rope span, switched with SetWall. Hook only.
    /// - SlowSigns, Landmarks, StaticPeople: Cylinder posts. TreeWells: ground height (IGround), not the Collider.
    /// </summary>
    public sealed class ColliderFeed
    {
        public Collider Collider { get; } = new Collider();
        readonly Dictionary<object, List<float[]>> _cylinders = new Dictionary<object, List<float[]>>();
        readonly Dictionary<object, List<float[]>> _brush = new Dictionary<object, List<float[]>>();

        readonly Dictionary<object, List<float[]>> _posts = new Dictionary<object, List<float[]>>();
        readonly List<(double[][] points, double top)> _blocks = new List<(double[][], double)>();

        /// <summary>the posts and standing people in now, not trunks or rocks: live entries their owner may still move</summary>
        public IEnumerable<float[]> Posts => _posts.Values.SelectMany(p => p);
        /// <summary>the buildings' walls and their tops (pack z)</summary>
        public IReadOnlyList<(double[][] points, double top)> Blocks => _blocks;
        /// <summary>up by one each time a post or a building comes or goes</summary>
        public int BuiltChanges { get; private set; }

        /// <summary>a trunk's least radius (m), and its share of the tree's height</summary>
        public const double LeastTrunk = 0.15, TrunkShare = 0.02;

        static List<float[]> Of(Dictionary<object, List<float[]>> map, object owner)
        {
            if (!map.TryGetValue(owner, out var l)) map[owner] = l = new List<float[]>();
            return l;
        }

        /// <summary>a trunk, post or rock (TS Collider.add); kind 1 is a rideable rock with its snow height `ground`</summary>
        public float[] Cylinder(object owner, double x, double y, double radius, double zBase, double zTop, int kind = 0,
            double ground = double.NaN, bool tapers = false)
        {
            var e = Collider.add(x, y, radius, zBase, zTop, kind, ground, tapers);
            Of(_cylinders, owner).Add(e);
            if (kind == 0 && !tapers && double.IsNaN(ground))
            {
                Of(_posts, owner).Add(e);
                BuiltChanges++;
            }
            return e;
        }

        /// <summary>a tree's trunk from its record's base z and height h (TS Vegetation): radius max(0.15, 0.02 h), z - 1 to z + h,
        /// tapering for a rider in the air</summary>
        public float[] Trunk(object owner, double x, double y, double z, double h, double minRadius = LeastTrunk) =>
            Cylinder(owner, x, y, System.Math.Max(minRadius, h * TrunkShare), z - 1, z + h, tapers: true);

        /// <summary>brush the board slows through (TS Collider.addBrush)</summary>
        public float[] Brush(object owner, double x, double y, double radius, double zTop, double drag)
        {
            var e = Collider.addBrush(x, y, radius, zTop, drag);
            Of(_brush, owner).Add(e);
            return e;
        }

        /// <summary>a railing or rope span for the session; switch it with SetWall</summary>
        public float[] Wall(double x1, double y1, double x2, double y2, double zBase, double zTop) => Collider.addWall(x1, y1, x2, y2, zBase, zTop);

        public void SetWall(float[] wall, bool on) => Collider.setWallActive(wall, on);

        /// <summary>a building, counter-clockwise, for the session</summary>
        public void Footprint(double[][] pts, double zBase, double zTop)
        {
            Collider.addFootprint(pts, zBase, zTop);
            _blocks.Add((pts, zTop));
            BuiltChanges++;
        }

        /// <summary>take out everything `owner` added, and only that</summary>
        public void Drop(object owner)
        {
            if (_cylinders.TryGetValue(owner, out var c)) { Collider.removeAll(c); _cylinders.Remove(owner); }
            if (_posts.Remove(owner)) BuiltChanges++;
            if (_brush.TryGetValue(owner, out var b)) { foreach (var e in b) Collider.removeBrush(e); _brush.Remove(owner); }
        }
    }
}

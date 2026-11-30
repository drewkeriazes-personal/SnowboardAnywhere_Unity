using System.Collections.Generic;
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
    /// - Vegetation: Cylinder per tree, r = max(0.15, 0.02 h), kind 0. Wired: TreeColliders. Generated stand stems
    ///   (FEAT-074, solid within 150 m) are not: they need the stems port.
    /// - Rocks: Cylinder per rock over 0.9 m, kind 1 (rideable) or 0, with its snow height (rockCollider's fit of the
    ///   drawn mesh, BUG-149). Hook only: the fit needs the rock mesh from the rocks render port.
    /// - Shrubs: Brush per shrub (crown * 0.85, drag by species) and a Cylinder per young-tree trunk. Hook only.
    /// - Buildings: Footprint per building, or Cylinder posts for an open deck. Hook only.
    /// - Bridges: Wall per railing span. LiftLines: Wall per rope span, switched with SetWall. Hook only.
    /// - SlowSigns, Landmarks, StaticPeople: Cylinder posts. TreeWells: ground height (IGround), not the Collider.
    /// </summary>
    public sealed class ColliderFeed
    {
        public readonly Collider collider = new Collider();
        readonly Dictionary<object, List<float[]>> cylinders = new Dictionary<object, List<float[]>>();
        readonly Dictionary<object, List<float[]>> brush = new Dictionary<object, List<float[]>>();

        static List<float[]> Of(Dictionary<object, List<float[]>> map, object owner)
        {
            if (!map.TryGetValue(owner, out var l)) map[owner] = l = new List<float[]>();
            return l;
        }

        /// <summary>a trunk, post or rock (TS Collider.add); kind 1 is a rideable rock with its snow height `ground`</summary>
        public float[] Cylinder(object owner, double x, double y, double radius, double zBase, double zTop, int kind = 0, double ground = double.NaN)
        {
            var e = collider.add(x, y, radius, zBase, zTop, kind, ground);
            Of(cylinders, owner).Add(e);
            return e;
        }

        /// <summary>brush the board slows through (TS Collider.addBrush)</summary>
        public float[] Brush(object owner, double x, double y, double radius, double zTop, double drag)
        {
            var e = collider.addBrush(x, y, radius, zTop, drag);
            Of(brush, owner).Add(e);
            return e;
        }

        /// <summary>a railing or rope span for the session; switch it with SetWall</summary>
        public float[] Wall(double x1, double y1, double x2, double y2, double zBase, double zTop) => collider.addWall(x1, y1, x2, y2, zBase, zTop);

        public void SetWall(float[] wall, bool on) => collider.setWallActive(wall, on);

        /// <summary>a building, counter-clockwise, for the session</summary>
        public void Footprint(double[][] pts, double zBase, double zTop) => collider.addFootprint(pts, zBase, zTop);

        public bool Holds(object owner) => cylinders.ContainsKey(owner) || brush.ContainsKey(owner);

        /// <summary>take out everything `owner` added, and only that</summary>
        public void Drop(object owner)
        {
            if (cylinders.TryGetValue(owner, out var c)) { collider.removeAll(c); cylinders.Remove(owner); }
            if (brush.TryGetValue(owner, out var b)) { foreach (var e in b) collider.removeBrush(e); brush.Remove(owner); }
        }
    }
}

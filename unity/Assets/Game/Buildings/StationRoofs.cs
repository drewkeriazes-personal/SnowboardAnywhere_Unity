using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SimBuildings = SnowboardAnywhere.Sim.Buildings;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>
    /// How low the lift station shelters' roofs hang and where their posts stand, for the lifts' own stations to stay under and
    /// clear of. Read off the posts a shelter gives the rider to hit, which reach its roof.
    /// </summary>
    public sealed class StationRoofs
    {
        /// <summary>the eaves and the board under them hang this far under the top of the posts (m)</summary>
        const double Eaves = 1.2;
        /// <summary>a roof reaches this far past its footprint, and how finely a box is searched for one (m)</summary>
        const double Overhang = 1.2, Step = 1;
        /// <summary>a shelter with no room for a post off the line: the least a roof is over the ground (m)</summary>
        const double LeastHeight = 3, LeastLeanTo = 0.5;

        sealed class PostList : IBuildingColliders
        {
            public readonly List<(double x, double y)> At = new List<(double, double)>();
            public double Top = double.PositiveInfinity;

            public void Post(double x, double y, double radius, double zBase, double zTop)
            {
                At.Add((x, y));
                Top = Math.Min(Top, zTop);
            }

            public void Footprint(double[][] pts, double zBase, double zTop) { }
        }

        readonly List<(double[][] outline, double under, List<(double x, double y)> posts)> _roofs =
            new List<(double[][], double, List<(double, double)>)>();

        public StationRoofs(Features features, BigLodgeRule bigLodge)
        {
            var shelters = Shelters.Find(features.Buildings, Shelters.Stations(features.Lifts));
            foreach (var (building, shelter) in shelters.Select(s => (s.Key, s.Value)))
            {
                var posts = new PostList();
                new BuildingMesh(features.Buildings, shelters, posts, bigLodge).Extrude(building, new MeshBuf());
                double top = posts.At.Count > 0 ? posts.Top
                    : (building.ZMax ?? building.ZBase) + (shelter.LeanTo ? LeastLeanTo : LeastHeight);
                _roofs.Add((building.Points, top - Eaves, posts.At));
            }
        }

        /// <summary>
        /// the lowest roof over a box about (x, y), `length` along the unit (alongX, alongY), and the posts of every roof over it
        /// </summary>
        public (double under, IReadOnlyList<(double x, double y)> posts) Over(double x, double y, double alongX, double alongY,
            double length, double width)
        {
            double under = double.PositiveInfinity;
            var posts = new List<(double, double)>();
            foreach (var r in _roofs)
            {
                if (Math.Abs(r.outline[0][0] - x) + Math.Abs(r.outline[0][1] - y) > 300) continue;
                if (!Meets(r.outline, x, y, alongX, alongY, length / 2, width / 2)) continue;
                under = Math.Min(under, r.under);
                posts.AddRange(r.posts);
            }
            return (under, posts);
        }

        static bool Meets(double[][] outline, double x, double y, double ax, double ay, double half, double side)
        {
            for (double u = -half; u <= half; u += Step)
                for (double v = -side; v <= side; v += Step)
                    if (SimBuildings.polyDist(outline, x + ax * u + ay * v, y + ay * u - ax * v) <= Overhang) return true;
            return false;
        }
    }
}

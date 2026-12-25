using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Pack;
using SimBuildings = SnowboardAnywhere.Sim.Buildings;

namespace SnowboardAnywhere.Game.Buildings
{
    /// <summary>
    /// How low the lift station shelters' roofs hang and where their posts stand, for the lifts' own stations to stay under and
    /// clear of. Read off the posts of its plan, which reach its roof.
    /// </summary>
    public sealed class StationRoofs
    {
        /// <summary>the eaves and the board under them hang this far under the top of the posts (m)</summary>
        const double Eaves = 1.2;
        /// <summary>a roof reaches this far past its footprint, and how finely a box is searched for one (m)</summary>
        const double Overhang = 1.2, Step = 1;
        /// <summary>a shelter with no room for a post off the line: the least a roof is over the ground (m)</summary>
        const double LeastHeight = 3, LeastLeanTo = 0.5;

        readonly List<(double[][] outline, double under, List<(double x, double y)> posts)> _roofs =
            new List<(double[][], double, List<(double, double)>)>();

        public StationRoofs(Features features, BigLodgeRule bigLodge)
        {
            var shelters = Shelters.Find(features.Buildings, Shelters.Stations(features.Lifts));
            // the region only dresses a building; how it stands is the same in all
            var plans = new BuildingMesh(features.Buildings, shelters, bigLodge, BuildingRegion.Mixed).Plans;
            var under = new HashSet<double[]>(shelters.Keys.Select(b => b.Points[0]));
            foreach (var p in plans.Where(p => under.Contains(p.Corner)))
            {
                double top = p.Posts.Count > 0 ? p.Posts.Min(q => q.top) : p.Ground + (p.LeanTo ? LeastLeanTo : LeastHeight);
                _roofs.Add((p.Points.ToArray(), top - Eaves, p.Posts.Select(q => (q.x, q.y)).ToList()));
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

using System.Collections.Generic;

namespace SnowboardAnywhere.Pack
{
    // features.json (TS game/src/pack/types.ts Features). Points are [x, y, z] (or [x, y]) in pack metres.

    public sealed class RunFeature
    {
        public string Name, Difficulty;
        /// <summary>the OSM way id as JS prints it (a number or a string in the pack), or null (U-55: the SLOW sign hash key)</summary>
        public string OsmId;
        public bool Groomed, Gladed, Area, Bridge;
        public double? GroomNights, MogulScore;
        public double[][] Points;
    }

    public sealed class LiftFeature
    {
        public string Name, Type;
        public double? Capacity;
        public double[][] Stations, Cable;
        /// <summary>x, y, zGround, height</summary>
        public double[][] Towers;
    }

    public sealed class BuildingFeature
    {
        public string Name, Kind;
        public double[][] Points;
        public double ZBase, Height;
        public double? ZMax;
        public bool HeightDefault;
    }

    public sealed class RoadFeature
    {
        public string Name, Kind;
        public double[][] Points;
        public double Width;
        public bool Bridge;
    }

    public sealed class WaterFeature { public string Name; public double[][] Points; public double Z; }
    public sealed class PointFeature { public string Name, Kind; public double X, Y, Z; }
    public sealed class BoundaryFeature { public string Name; public double[][] Points; }

    public sealed class Features
    {
        public readonly List<LiftFeature> Lifts = new List<LiftFeature>();
        public readonly List<RunFeature> Runs = new List<RunFeature>();
        public readonly List<BuildingFeature> Buildings = new List<BuildingFeature>();
        public readonly List<RoadFeature> Roads = new List<RoadFeature>();
        public readonly List<WaterFeature> Water = new List<WaterFeature>();
        public readonly List<PointFeature> Peaks = new List<PointFeature>();
        public readonly List<PointFeature> Labels = new List<PointFeature>();
        /// <summary>FEAT-305: the ski area's rings; empty when the pack has none</summary>
        public readonly List<BoundaryFeature> Boundary = new List<BoundaryFeature>();

        static IEnumerable<Dictionary<string, object>> Each(Dictionary<string, object> o, string k)
        {
            var a = o.Arr(k);
            if (a == null) yield break;
            foreach (var v in a) yield return (Dictionary<string, object>)v;
        }

        /// <summary>a value as JS String() prints it; "R" matches JS for integers below 1e21 (every OSM id), not past
        /// 1e21 or under 1e-6, where .NET writes 1E+21 and 1E-07 for JS 1e+21 and 1e-7</summary>
        static string JsText(Dictionary<string, object> o, string k) =>
            !o.TryGetValue(k, out var v) || v == null ? null : v is double d ? d.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : v.ToString();

        public static Features Parse(string json)
        {
            var o = (Dictionary<string, object>)Json.Parse(json);
            var f = new Features();
            foreach (var r in Each(o, "runs"))
                f.Runs.Add(new RunFeature
                {
                    Name = r.Text("name"), Difficulty = r.Text("difficulty"), OsmId = JsText(r, "osmId"), Groomed = r.Flag("groomed"), Gladed = r.Flag("gladed"),
                    Area = r.Flag("area"), Bridge = r.Flag("bridge"), GroomNights = r.NumOrNull("groomNights"),
                    MogulScore = r.NumOrNull("mogulScore"), Points = r.Points("points"),
                });
            foreach (var l in Each(o, "lifts"))
                f.Lifts.Add(new LiftFeature
                {
                    Name = l.Text("name"), Type = l.Text("type"), Capacity = l.NumOrNull("capacity"),
                    Stations = l.Points("stations"), Towers = l.Points("towers"), Cable = l.Points("cable"),
                });
            foreach (var b in Each(o, "buildings"))
                f.Buildings.Add(new BuildingFeature
                {
                    Name = b.Text("name"), Kind = b.Text("kind"), Points = b.Points("points"), ZBase = b.Num("zBase"),
                    ZMax = b.NumOrNull("zMax"), Height = b.Num("height"), HeightDefault = b.Flag("heightDefault"),
                });
            foreach (var r in Each(o, "roads"))
                f.Roads.Add(new RoadFeature { Name = r.Text("name"), Kind = r.Text("kind"), Points = r.Points("points"), Width = r.Num("width"), Bridge = r.Flag("bridge") });
            foreach (var w in Each(o, "water"))
                f.Water.Add(new WaterFeature { Name = w.Text("name"), Points = w.Points("points"), Z = w.Num("z") });
            foreach (var p in Each(o, "peaks"))
                f.Peaks.Add(new PointFeature { Name = p.Text("name"), X = p.Num("x"), Y = p.Num("y"), Z = p.Num("z") });
            foreach (var p in Each(o, "labels"))
                f.Labels.Add(new PointFeature { Name = p.Text("name"), Kind = p.Text("kind"), X = p.Num("x"), Y = p.Num("y"), Z = p.Num("z") });
            foreach (var b in Each(o, "boundary"))
                f.Boundary.Add(new BoundaryFeature { Name = b.Text("name"), Points = b.Points("points") });
            return f;
        }
    }
}

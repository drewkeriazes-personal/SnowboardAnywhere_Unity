using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The ride scene's park: the jumps, rails, boxes and halfpipes of the pack's terrain parks (features.json `parks`) built
    /// into the terrain and the ridden ground, the rails and boxes drawn and grindable, the pipes drawn and ridden,
    /// or, in a pack without parks, the -parkTest jump line (S, M, L down a run).
    /// </summary>
    public sealed partial class RideScene
    {
        /// <summary>the jumps in the snow, for the HUD's gauge on the way to one</summary>
        public IReadOnlyList<JumpShape> ParkJumps { get; private set; } = System.Array.Empty<JumpShape>();
        /// <summary>the same line by line, the parks as laid, and what stands round them (null: none), for the other riders</summary>
        public IReadOnlyList<IReadOnlyList<JumpShape>> ParkLines { get; private set; } = System.Array.Empty<IReadOnlyList<JumpShape>>();
        public PackParks Parks { get; private set; }
        public ParkFurniture Furniture => _furniture;
        ParkFurniture _furniture;

        /// <summary>the drop-in above what -parkTest, -pipeTest or -pumpTest names (pack x, y, heading in radians), or null</summary>
        public double[] ParkDropIn { get; private set; }

        /// <summary>
        /// the pack's park features, logged with any the hill would not take; -parkTest [park, line or park/line] drops in
        /// above its first built feature. A pack without parks takes -parkTest's line down the named
        /// run (bare: the longest with room) instead.
        /// </summary>
        void BuildParks(SnowboardAnywhere.Pack.PackReader pack)
        {
            PackParks.LoadGround(pack.Fine, pack.Features.Parks, pack.Moguls);
            var ground = Terrain.Moguls.Ground;
            var parks = PackParks.Lay(pack.Features, ground, _options.PipeTest);
            Parks = parks;
            foreach (var p in parks.Problems) Debug.LogWarning("Parks: " + p);
            if (pack.Features.Parks != null) Debug.Log(parks.Text());
            if (parks.Jumps.Count > 0 || parks.Jibs.Count > 0 || parks.Pipes.Count > 0)
            {
                Terrain.SetEdits(parks.Ridden(), parks.Drawn());
                BuildJibs(parks.Jibs);
                if (_options.ParkTest != null) FindDropIn(parks);
                BuildPipes(parks);
                Furnish(pack.Features, parks.JumpLines, parks.Jibs, parks);
                return;
            }
            if (_options.ParkTest == null) return;
            var line = ParkTestLine.Lay(pack.Features, pack.Meta.Bounds, ground, _options.ParkTest, Session.Surround);
            if (line.Problem != null) Debug.LogWarning("-parkTest: " + line.Problem);
            if (line.Jumps.Count == 0) return;
            SetEdits(line.Jumps);
            ParkDropIn = new[] { line.Line.X, line.Line.Y, line.Line.Heading };
            Debug.Log(line.DropInText()); // a line of its own, so it reads whole beside the other boot logs
            Debug.Log(line.JumpsText());
            Furnish(pack.Features, new[] { line.Jumps }, System.Array.Empty<JibShape>(), parks);
        }

        /// <summary>the signs, flags, fences and entrances, after everything the ride needs: without them the park still rides</summary>
        void Furnish(SnowboardAnywhere.Pack.Features features, IReadOnlyList<IReadOnlyList<JumpShape>> lines, IReadOnlyList<JibShape> jibs,
            PackParks parks)
        {
            ParkLines = lines;
            ParkJumps = lines.SelectMany(l => l).ToList();
            _furniture = new ParkFurniture(features, lines, jibs, parks.Pipes, parks.PipeSnows,
                (x, y) => Terrain.Moguls.Ground.groundHeight(x, y), _settings?.metric ?? false);
            _furniture.Root.transform.SetParent(transform, false);
        }

        void FindDropIn(PackParks parks)
        {
            ParkDropIn = parks.DropIn(_options.ParkTest, out string name);
            if (ParkDropIn == null) Debug.LogWarning($"-parkTest: no park or line named {_options.ParkTest} with a built feature");
            else Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "-parkTest: drop in above {0} with -x {1:F0} -y {2:F0} -h {3:F0}", name, ParkDropIn[0], ParkDropIn[1], ParkDropIn[2] * 180 / System.Math.PI));
        }

        void SetEdits(IEnumerable<JumpShape> jumps)
        {
            var edits = new TerrainEdits();
            foreach (var j in jumps) edits.Add(j);
            Terrain.SetEdits(edits);
        }

        /// <summary>the rails and boxes drawn, and handed to the rider to grind</summary>
        void BuildJibs(IReadOnlyList<JibShape> jibs)
        {
            if (jibs.Count == 0) return;
            Session.Rider.Jibs = jibs;
            new ParkJibs(jibs).root.transform.SetParent(transform, false);
        }
    }
}

using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The ride scene's park: the jumps of the pack's terrain parks (features.json `parks`) built into the terrain and the
    /// ridden ground, or, in a pack without parks, the -parkTest jump line (S, M, L down a run).
    /// </summary>
    public sealed partial class RideScene
    {
        /// <summary>-parkTest's drop-in above its jumps (pack metres x, y and heading in radians), or null without them</summary>
        public double[] ParkDropIn { get; private set; }

        /// <summary>
        /// the pack's park jumps, logged with any the hill would not take; -parkTest [park] drops in above the named park's
        /// first jump. A pack without parks takes -parkTest's line down the named run (bare: the longest) instead.
        /// </summary>
        void BuildParks(SnowboardAnywhere.Pack.PackReader pack)
        {
            var ground = Terrain.Moguls.Ground;
            var parks = PackParks.Lay(pack.Features, ground);
            foreach (var p in parks.Problems) Debug.LogWarning("Parks: " + p);
            if (pack.Features.Parks != null) Debug.Log(parks.Text());
            if (parks.Jumps.Count > 0)
            {
                SetEdits(parks.Jumps);
                if (_options.ParkTest == null) return;
                ParkDropIn = parks.DropIn(_options.ParkTest, out string name);
                if (ParkDropIn == null) Debug.LogWarning($"-parkTest: no park named {_options.ParkTest} with a jump");
                else Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "-parkTest: drop in above {0} with -x {1:F0} -y {2:F0} -h {3:F0}", name, ParkDropIn[0], ParkDropIn[1], ParkDropIn[2] * 180 / System.Math.PI));
                return;
            }
            if (_options.ParkTest == null) return;
            var line = ParkTestLine.Lay(pack.Features, pack.Meta.Bounds, ground, _options.ParkTest);
            if (line.Problem != null) Debug.LogWarning("-parkTest: " + line.Problem);
            if (line.Jumps.Count == 0) return;
            SetEdits(line.Jumps);
            ParkDropIn = new[] { line.Line.X, line.Line.Y, line.Line.Heading };
            Debug.Log(line.DropInText()); // a line of its own, so it reads whole beside the other boot logs
            Debug.Log(line.JumpsText());
        }

        void SetEdits(System.Collections.Generic.IEnumerable<JumpShape> jumps)
        {
            var edits = new TerrainEdits();
            foreach (var j in jumps) edits.Add(j);
            Terrain.SetEdits(edits);
        }
    }
}

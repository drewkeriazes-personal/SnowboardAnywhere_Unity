using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>
    /// The ride scene's park: for now the -parkTest jump line (S, M, L down a run) built into the terrain and the ridden
    /// ground. Real park placement waits for the packs to say where the parks are.
    /// </summary>
    public sealed partial class RideScene
    {
        /// <summary>-parkTest's drop-in above its jumps (pack metres x, y and heading in radians), or null without them</summary>
        public double[] ParkDropIn { get; private set; }

        /// <summary>-parkTest: the jump line down the named run (bare: the longest), logged with the drop-in above it</summary>
        void BuildParkTest(SnowboardAnywhere.Pack.PackReader pack)
        {
            if (_options.ParkTest == null) return;
            var park = ParkTestLine.Lay(pack.Features, pack.Meta.Bounds, Terrain.Moguls.Ground, _options.ParkTest);
            if (park.Problem != null) Debug.LogWarning("-parkTest: " + park.Problem);
            if (park.Jumps.Count == 0) return;
            var edits = new TerrainEdits();
            foreach (var j in park.Jumps) edits.Add(j);
            Terrain.SetEdits(edits);
            ParkDropIn = new[] { park.Line.X, park.Line.Y, park.Line.Heading };
            Debug.Log(park.DropInText()); // a line of its own, so it reads whole beside the other boot logs
            Debug.Log(park.JumpsText());
        }
    }
}

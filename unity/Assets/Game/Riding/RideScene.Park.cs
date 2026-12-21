using System.Globalization;
using System.Linq;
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
        /// <summary>-parkTest: the jump line down the named run (bare: the longest), logged with the drop-in above it</summary>
        void BuildParkTest(SnowboardAnywhere.Pack.PackReader pack)
        {
            string name = _options.ParkTest;
            if (name == null) return;
            var run = name.Length > 0 ? RunStart.Find(pack.Features, name) : RunStart.Longest(pack.Features);
            if (run == null)
            {
                Debug.LogWarning($"-parkTest: {(name.Length > 0 ? "no run named " + name : "the pack has no named run")}");
                return;
            }
            var jumps = JumpLine.Along(Terrain.Moguls.Ground, run.Points, JumpSize.Small, JumpSize.Medium, JumpSize.Large);
            var edits = new TerrainEdits();
            foreach (var j in jumps) edits.Add(j);
            Terrain.SetEdits(edits);
            var c = CultureInfo.InvariantCulture;
            const string Each = "{0} at ({1:F0}, {2:F0}) on {3:F1} deg, lip {4:F1} m, clear at {5:F1} m/s";
            string where = string.Join("; ",
                jumps.Select(j => string.Format(c, Each, j.Size, j.X, j.Y, j.HillDeg, j.LipHeight, j.ClearSpeed)));
            Debug.Log(string.Format(c, "-parkTest: {0} jump(s) down {1}: {2}. Drop in with -x {3:F0} -y {4:F0} -h {5:F0}",
                jumps.Count, name.Length > 0 ? name : "the longest run", where, run.X, run.Y, run.Heading * 180 / System.Math.PI));
        }
    }
}

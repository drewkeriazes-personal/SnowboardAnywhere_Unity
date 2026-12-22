using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The ride scene's -pipeTest halfpipe: its snow in the ridden ground, its mesh, and the drop-in above it.</summary>
    public sealed partial class RideScene
    {
        void BuildPipe(SnowboardAnywhere.Pack.PackReader pack)
        {
            if (_options.PipeTest == null) return;
            var ground = Terrain.Moguls.Ground;
            var test = PipeTestLine.Lay(pack.Features, pack.Meta.Bounds, ground, _options.PipeTest, Session.Surround);
            if (test.Problem != null) Debug.LogWarning("-pipeTest: " + test.Problem);
            if (test.Pipe == null) return;
            // over whatever the park has built: the pipe's snow levels it
            TerrainEdits ridden = new TerrainEdits(), drawn = new TerrainEdits();
            if (ground.edits != null)
                foreach (var e in ground.edits.All) { ridden.Add(e); drawn.Add(e); }
            System.Func<double, double, double> natural = (x, y) => ground.groundHeight(x, y);
            ridden.Add(new PipeSnow(test.Pipe, natural));
            drawn.Add(new PipeSnow(test.Pipe, natural, drawn: true));
            Terrain.SetEdits(ridden, drawn);
            Session.Rider.Pipes = new[] { test.Pipe };
            PipeMesh.Build(test.Pipe).transform.SetParent(transform, false);
            ParkDropIn = test.DropIn();
            Debug.Log(test.Text());
        }
    }
}

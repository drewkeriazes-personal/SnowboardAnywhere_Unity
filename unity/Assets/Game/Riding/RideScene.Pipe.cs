using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The ride scene's halfpipes, ridden and drawn: the pack's or, in a pack without one, -pipeTest's.</summary>
    public sealed partial class RideScene
    {
        /// <summary>the pack's pipes, whose snow is in the ground already; -pipeTest drops in above the first</summary>
        void BuildPipes(PackParks parks)
        {
            if (parks.Pipes.Count == 0) return;
            Session.Rider.Pipes = parks.Pipes;
            for (int i = 0; i < parks.Pipes.Count; i++)
                PipeMesh.Build(parks.Pipes[i], parks.PipeSnows[i]).transform.SetParent(transform, false);
            if (_options.PipeTest == null) return;
            ParkDropIn = parks.PipeDropIn();
            Debug.Log(PipeTestLine.Text("the pack's pipe", parks.Pipes[0]));
        }

        /// <summary>-pipeTest's own pipe, for a pack that has none</summary>
        void BuildTestPipe(SnowboardAnywhere.Pack.PackReader pack)
        {
            if (_options.PipeTest == null || Session.Rider.Pipes != null) return;
            var ground = Terrain.Moguls.Ground;
            var test = PipeTestLine.Lay(pack.Features, pack.Meta.Bounds, ground, _options.PipeTest, Session.Surround);
            if (test.Problem != null) Debug.LogWarning("-pipeTest: " + test.Problem);
            if (test.Pipe == null) return;
            // over whatever the park has built: the pipe's snow levels it
            var lanes = ground.edits?.Lanes;
            TerrainEdits ridden = new TerrainEdits { Lanes = lanes }, drawn = new TerrainEdits { Lanes = lanes };
            if (ground.edits != null)
                foreach (var e in ground.edits.All) { ridden.Add(e); drawn.Add(e); }
            System.Func<double, double, double> natural = (x, y) => ground.groundHeight(x, y);
            var snow = new PipeSnow(test.Pipe, natural);
            ridden.Add(snow);
            drawn.Add(new PipeSnow(test.Pipe, natural, drawn: true));
            Terrain.SetEdits(ridden, drawn);
            Session.Rider.Pipes = new[] { test.Pipe };
            PipeMesh.Build(test.Pipe, snow).transform.SetParent(transform, false);
            ParkDropIn = PipeTestLine.DropIn(test.Pipe);
            Debug.Log(PipeTestLine.Text("a pipe on " + test.Run, test.Pipe));
        }
    }
}

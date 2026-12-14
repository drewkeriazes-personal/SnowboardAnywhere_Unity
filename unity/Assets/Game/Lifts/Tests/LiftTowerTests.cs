using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.Lifts.Tests
{
    /// <summary>
    /// The lift mazes' GameObjects follow the rules: a built maze draws a mesh under Root, and the setting hides Root. The
    /// rules themselves (ropes as collider walls, the gate, the 900 m reach) and the tower parity with TS are tested in
    /// dotnet (Lifts.Tests, EngineFree.Tests). Needs packs/synth (SBA_PACKS, else packs/ beside the checkout).
    /// </summary>
    public sealed class LiftTowerTests
    {
        [Test]
        public void TheMazesDrawAndHideWithTheSetting()
        {
            string dir = Path.Combine(PackStream.DefaultPacksDir(), "synth");
            if (!File.Exists(Path.Combine(dir, "meta.json"))) Assert.Ignore($"no pack at {dir}");
            var stream = new PackStream(PackReader.Load(dir));
            var lifts = new LiftNetwork(stream);
            var lines = new LiftLines(stream, lifts.All, null);
            try
            {
                var express = lifts.All.Single(l => l.feature.Name == "Synth Express");
                var t0 = System.DateTime.UtcNow;
                while (lines.Maintain(express.bottom[0], express.bottom[1]) && (System.DateTime.UtcNow - t0).TotalSeconds < 60)
                {
                    stream.Apply();
                    System.Threading.Thread.Sleep(2);
                }
                var maze = lines.Root.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f => f.name.StartsWith("lift line "));
                Assert.IsNotNull(maze, "the maze's mesh under Root");
                Assert.That(maze.sharedMesh.vertexCount, Is.GreaterThan(0));
                Assert.IsTrue(lines.Root.activeSelf);
                lines.SetEnabled(false);
                Assert.IsFalse(lines.Root.activeSelf, "the setting off hides the mazes");
                lines.SetEnabled(true);
                Assert.IsTrue(lines.Root.activeSelf);
            }
            finally { Object.DestroyImmediate(lines.Root); lifts.Dispose(); }
        }
    }
}

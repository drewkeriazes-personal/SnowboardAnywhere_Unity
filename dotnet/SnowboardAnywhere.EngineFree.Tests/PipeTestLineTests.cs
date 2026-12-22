using System.Collections.Concurrent;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>-pipeTest on synth: the pipe is inside the bounds on the hill's own pitch, and what cannot be built says so.</summary>
    public sealed class PipeTestLineTests
    {
        PackReader _pack;
        IGround _ground;

        [SetUp]
        public void Open()
        {
            _pack = PackReader.Load(Repo.PackDir("synth"));
            _ground = new RideSession(new PackStream(_pack, new ConcurrentQueue<string>().Enqueue)).Ground;
        }

        PipeTestLine Lay(string knobs) => PipeTestLine.Lay(_pack.Features, _pack.Meta.Bounds, _ground, knobs);

        [Test]
        public void ThePipeFitsInsideTheBounds()
        {
            var test = Lay("");
            Assert.That(test.Problem, Is.Null);
            TestContext.Out.WriteLine(test.Text());
            var b = _pack.Meta.Bounds;
            var p = test.Pipe;
            p.Point(p.Length, 0, 0, out double x, out double y, out double z);
            foreach (var (px, py) in new[] { (p.X, p.Y), (x, y), (test.DropIn()[0], test.DropIn()[1]) })
                Assert.That(px >= b.MinX && px <= b.MaxX && py >= b.MinY && py <= b.MaxY, $"({px:F0}, {py:F0}) is inside");
            Assert.That(z, Is.EqualTo(_ground.groundHeight(x, y)).Within(1), "the far end is at the hill's level");
        }

        [Test]
        public void BadKnobsRideTheSuperpipeAndSaySo()
        {
            var test = Lay("depth=5");
            Assert.That(test.Problem, Does.Contain("depth"));
            Assert.That(test.Pipe.Spec, Is.SameAs(PipeSpec.Superpipe));
        }

        [Test]
        public void ANoFitSaysSo()
        {
            var test = Lay("length=100000");
            Assert.That(test.Pipe, Is.Null);
            Assert.That(test.Problem, Does.Contain("fits"));
        }
    }
}

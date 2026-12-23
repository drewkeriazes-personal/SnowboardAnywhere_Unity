using System;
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
        RideSession _session;

        [SetUp]
        public void Open()
        {
            _pack = PackReader.Load(Repo.PackDir("synth"));
            _session = new RideSession(new PackStream(_pack, new ConcurrentQueue<string>().Enqueue));
            _ground = _session.Ground;
        }

        PipeTestLine Lay(string knobs) => PipeTestLine.Lay(_pack.Features, _pack.Meta.Bounds, _ground, knobs, _session.Surround);

        [Test]
        public void ThePipeFitsInsideTheBounds()
        {
            var test = Lay("");
            Assert.That(test.Problem, Is.Null);
            TestContext.Out.WriteLine(PipeTestLine.Text(test.Run, test.Pipe));
            var b = _pack.Meta.Bounds;
            var p = test.Pipe;
            p.Point(p.Length, 0, 0, out double x, out double y, out double z);
            foreach (var (px, py) in new[] { (p.X, p.Y), (x, y), (PipeTestLine.DropIn(p)[0], PipeTestLine.DropIn(p)[1]) })
                Assert.That(px >= b.MinX && px <= b.MaxX && py >= b.MinY && py <= b.MaxY, $"({px:F0}, {py:F0}) is inside");
            Assert.That(z, Is.EqualTo(_ground.groundHeight(x, y)).Within(1), "the far end is at the hill's level");
        }

        [Test]
        public void ItIsOnARealPipesPitchAndClearOfTheMogulsNotLoadedAtBoot()
        {
            var p = Lay("").Pipe;
            Assert.That(p.HillDeg, Is.EqualTo(PipeLine.BestHill).Within(1.5));
            var line = new double[1];
            for (double along = 0; along <= p.Length; along += 5)
                for (double across = -20; across <= 20; across += 5)
                {
                    p.FromPlan(along, across, out double dx, out double dy);
                    Assert.That(_ground.mogulAmp(p.X + dx, p.Y + dy, false, line), Is.LessThan(0.05),
                        $"{along:F0} m down, {across:F0} m across");
                }
        }

        /// <summary>the pack's ground with moguls over `Where` that are only there once it is loaded, as a pack's are</summary>
        sealed class LateMoguls : IGround
        {
            readonly IGround _ground;
            public PipeShape Where;
            public bool Loaded;
            public LateMoguls(IGround ground) { _ground = ground; }
            public double mogulAmp(double x, double y, bool render, double[] line)
            {
                if (!Loaded) return 0;
                Where.Plan(x, y, out double along, out double across);
                return along >= 0 && along <= Where.Length && Math.Abs(across) < Where.HalfWidth ? 1 : 0;
            }
            public double groundHeight(double x, double y, double z) => _ground.groundHeight(x, y, z);
            public double[] groundNormal(double x, double y, double[] o, double z) => _ground.groundNormal(x, y, o, z);
            public double wornAt(double x, double y) => _ground.wornAt(x, y);
            public double[] maskSample(double x, double y, double[] o) => _ground.maskSample(x, y, o);
            public double[] exposureAt(double x, double y, double[] o) => _ground.exposureAt(x, y, o);
            public int coarseFallbacks => _ground.coarseFallbacks;
            public bool physicsSampling { get => _ground.physicsSampling; set => _ground.physicsSampling = value; }
        }

        [Test]
        public void MogulsThatComeInWithTheRunMoveThePipe()
        {
            var late = new LateMoguls(_ground);
            void Load(double x, double y) { _session.Surround(x, y); late.Loaded = true; }
            late.Where = Lay("length=60").Pipe;
            var moved = PipeTestLine.Lay(_pack.Features, _pack.Meta.Bounds, late, "length=60", Load);
            late.Loaded = true; // whoever rides there brings it in
            Assert.That(moved.Pipe, Is.Not.Null);
            TestContext.Out.WriteLine(PipeTestLine.Text(moved.Run, moved.Pipe));
            var line = new double[1];
            for (double along = 0; along <= moved.Pipe.Length; along += 5)
            {
                moved.Pipe.FromPlan(along, 0, out double dx, out double dy);
                Assert.That(late.mogulAmp(moved.Pipe.X + dx, moved.Pipe.Y + dy, false, line), Is.Zero, $"{along:F0} m down");
            }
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

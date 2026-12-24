using System.Collections.Concurrent;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// -parkTest on synth, whose four runs all start at y -1400, 376 m south of its bounds (minY -1024): the jumps and the
    /// drop-in go on the part of the run inside them, on the ground the ride scene reads (a session's, every set but the
    /// fine one loaded, as at boot), and a run with no room says so.
    /// </summary>
    public sealed class ParkTestLineTests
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

        static bool Inside(Box b, double x, double y) => x >= b.MinX && x <= b.MaxX && y >= b.MinY && y <= b.MaxY;

        [TestCase("")]
        [TestCase("Fall Line")]
        [TestCase("Ridge Run")]
        [TestCase("Blue Streak")]
        [TestCase("Chute")]
        public void TheJumpsAndTheDropInAreInsideTheBounds(string name)
        {
            var b = _pack.Meta.Bounds;
            var whole = RunStart.Find(_pack.Features, name.Length > 0 ? name : "Fall Line");
            Assume.That(Inside(b, whole.Points[0][0], whole.Points[0][1]), Is.False, "the run starts outside the bounds");

            var park = ParkTestLine.Lay(_pack.Features, b, _ground, name, _session.Surround);
            TestContext.Out.WriteLine(park.DropInText() + "\n" + park.JumpsText()); // where a tester drops in, by run
            var sizes = new[] { JumpSize.Small, JumpSize.Medium, JumpSize.Large };
            Assert.That(park.Jumps.Select(j => j.Size), Is.EqualTo(sizes.Take(park.Jumps.Count)));
            // Fall Line and Chute have moguls most of the way down
            if (name == "Fall Line" || name == "Chute") Assert.That(park.Problem, Does.StartWith($"only {park.Jumps.Count} of 3 jumps fit"));
            else Assert.That((park.Problem, park.Jumps.Count), Is.EqualTo(((string)null, 3)));
            double inset = ParkTestLine.Inset;
            foreach (var j in park.Jumps)
            {
                Assert.That(Inside(b, j.MinX - inset / 2, j.MinY - inset / 2), $"{j.Size} at ({j.X:F0}, {j.Y:F0})");
                Assert.That(Inside(b, j.MaxX + inset / 2, j.MaxY + inset / 2), $"{j.Size} at ({j.X:F0}, {j.Y:F0})");
            }
            var mix = new double[1];
            foreach (var j in park.Jumps)
            {
                _session.Surround(j.X, j.Y); // whoever rides there brings its moguls in
                for (double s = 0; s <= j.EndS; s++)
                {
                    j.PointAt(s, out double x, out double y);
                    Assert.That(_ground.mogulAmp(x, y, false, mix), Is.LessThanOrEqualTo(0.05),
                        $"{name}: moguls {s:F0} m down the {j.Size}");
                }
            }
            var line = park.Line;
            Assert.That(Inside(b, line.X, line.Y), $"the drop-in at ({line.X:F0}, {line.Y:F0})");
            var first = park.Jumps[0];
            double toFirst = Geom2D.Length(first.X - line.X, first.Y - line.Y);
            if (park.Problem == null)
                Assert.That(toFirst, Is.InRange(JumpLine.FirstRunIn, JumpLine.FirstRunIn + 7 + 200),
                    "the drop-in is just above the first jump");
            Assert.That(park.DropInText(), Does.Contain($"-x {line.X:F0} -y {line.Y:F0}"));
        }

        [Test]
        public void ARunOutsideTheBoundsSaysSo()
        {
            var away = new Box { MinX = 5000, MinY = 5000, MaxX = 6000, MaxY = 6000 };
            var named = ParkTestLine.Lay(_pack.Features, away, _ground, "Fall Line", _session.Surround);
            Assert.That((named.Line, named.Jumps.Count), Is.EqualTo(((RunStart)null, 0)));
            Assert.That(named.Problem, Does.Contain("never comes inside"));
            var bare = ParkTestLine.Lay(_pack.Features, away, _ground, "", _session.Surround);
            Assert.That(bare.Problem, Does.Contain("no named run inside"));
            var none = ParkTestLine.Lay(_pack.Features, _pack.Meta.Bounds, _ground, "No Such Run", _session.Surround);
            Assert.That(none.Problem, Does.Contain("no run named"));
        }

        [Test]
        public void ARunWithRoomForFewerJumpsSaysHowMany()
        {
            var b = _pack.Meta.Bounds;
            // the bounds cut to the run's first 200 m or so inside them: room for the run-in and the Small, not all three
            var tight = new Box { MinX = b.MinX, MaxX = b.MaxX, MinY = b.MinY, MaxY = b.MinY + 260 };
            var park = ParkTestLine.Lay(_pack.Features, tight, _ground, "Fall Line", _session.Surround);
            Assert.That(park.Jumps.Count, Is.InRange(0, 2));
            Assert.That(park.Problem, Does.StartWith($"only {park.Jumps.Count} of 3 jumps fit"));
        }

        [Test]
        public void InsideEndsTheLineOnTheInsetEdge()
        {
            var b = _pack.Meta.Bounds;
            var cut = RunStart.Find(_pack.Features, "Fall Line").Inside(b, ParkTestLine.Inset);
            Assert.That(cut.Points[0][1], Is.EqualTo(b.MinY + ParkTestLine.Inset).Within(1e-3), "cut where it crosses in");
            Assert.That(cut.Points.All(p => Inside(b, p[0], p[1])));
            Assert.That(cut.Name, Is.EqualTo("Fall Line"));
            Assert.That(cut.Heading, Is.EqualTo(RunStart.Find(_pack.Features, "Fall Line").Heading).Within(0.5), "still facing down the run");
        }
    }
}

using System;
using System.Collections.Concurrent;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>-pumpTest on synth: the rollers are inside the bounds on a gentle hill, and a rider pumps them from the drop-in.</summary>
    public sealed class PumpTestLineTests
    {
        PackReader _pack;
        DemGround _ground;
        RideSession _session;

        [SetUp]
        public void Open()
        {
            _pack = PackReader.Load(Repo.PackDir("synth"));
            _session = new RideSession(new PackStream(_pack, new ConcurrentQueue<string>().Enqueue));
            _ground = _session.Ground;
        }

        PumpTestLine Lay(string run) => PumpTestLine.Lay(_pack.Features, _pack.Meta.Bounds, _ground, run, _session.Surround);

        [Test]
        public void TheRollersFitInsideTheBoundsAndPay()
        {
            var test = Lay("");
            Assert.That(test.Problem, Is.Null);
            TestContext.Out.WriteLine(test.Text());
            var b = _pack.Meta.Bounds;
            var rollers = test.Rollers;
            Assert.That(rollers.MinX > b.MinX && rollers.MaxX < b.MaxX && rollers.MinY > b.MinY && rollers.MaxY < b.MaxY);
            _ground.edits = new TerrainEdits();
            _ground.edits.Add(test.Rollers);
            double none = Down(test, PumpTune.Off, false), own = Down(test, PumpTune.Real, false), timed = Down(test, PumpTune.Real, true);
            TestContext.Out.WriteLine($"past them: {none:F2} m/s with no pump, {own:F2} his own, {timed:F2} timed");
            Assert.That(own, Is.GreaterThan(none + 0.05));
            Assert.That(timed, Is.GreaterThan(own + 0.05));
        }

        /// <summary>his speed past the rollers, kept on their line from the drop-in as an edge keeps him</summary>
        double Down(PumpTestLine test, PumpTune tune, bool timed)
        {
            var rollers = test.Rollers;
            double[] at = test.DropIn();
            double ux = Math.Sin(rollers.Heading), uy = Math.Cos(rollers.Heading);
            var r = new Rider(_ground, null) { PressMode = PressMode.Off, FallLine = 0, PumpTune = tune };
            r.Reset(at[0], at[1], at[2]);
            r.Z = _ground.groundHeight(at[0], at[1]);
            var pilot = new PumpPilot();
            var input = new Input();
            for (int i = 0; i < 60 / Tuning.Step; i++)
            {
                double s = (r.X - rollers.X) * ux + (r.Y - rollers.Y) * uy, off = (r.X - rollers.X) * uy - (r.Y - rollers.Y) * ux;
                if (s > rollers.Length + 5) return r.Speed;
                input.Tuck = s < -8;
                input.Steer = Math.Clamp(-0.15 * off - 2 * RiderMath.Wrap(r.Heading - rollers.Heading), -1, 1);
                input.Squat = timed && s > -8 && pilot.Squat(r, Tuning.Step);
                r.Update(Tuning.Step, input);
                Assert.That(r.Crashed, Is.LessThanOrEqualTo(0));
            }
            Assert.Fail("he never got there");
            return 0;
        }

        [Test]
        public void ARunThatIsNotThereSaysSo() => Assert.That(Lay("no such run").Problem, Does.Contain("no such run"));
    }
}

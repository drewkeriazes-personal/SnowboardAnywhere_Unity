using System;
using System.Collections.Concurrent;
using System.Globalization;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>
    /// A jump the test puts on a mogul run: its lane takes the moguls out. A real park may stand clear of every mogul, and
    /// then the same check on it (<see cref="ParkSmoothTests"/>) has nothing to take out.
    /// </summary>
    public sealed class ParkOnMogulsTests
    {
        [Test]
        public void ALaneTakesTheMogulsOut()
        {
            var pack = PackReader.Load(Repo.PackDir("synth"));
            var ground = new RideSession(new PackStream(pack, new ConcurrentQueue<string>().Enqueue)).Ground;
            var run = RunStart.Find(pack.Features, "Fall Line").Inside(pack.Meta.Bounds, ParkTestLine.Inset);
            new JumpLine.Path(run.Points).At(JumpLine.FirstRunIn, out double x, out double y, out double heading);
            var features = Features.Parse(string.Format(CultureInfo.InvariantCulture,
                "{{\"parks\":{{\"parks\":[{{\"line\":[],\"outline\":[],\"lines\":[{{\"features\":[{{\"type\":\"jump\",\"size\":\"small\","
                + "\"x\":{0},\"y\":{1},\"heading\":{2}}}]}}]}}]}}}}", x, y, (heading * 180 / Math.PI + 360) % 360));
            PackParks.LoadGround(pack.Fine, features.Parks, pack.Moguls);
            var parks = PackParks.Lay(features, ground);
            Assert.That(parks.Jumps, Has.Count.EqualTo(1), string.Join("; ", parks.Problems));
            ground.edits = parks.Ridden();
            int bumps = ParkSmoothTests.MogulsUnderLanes(ground, parks.Jumps);
            TestContext.Out.WriteLine($"{bumps} m of the jump's line on moguls");
            Assert.That(bumps, Is.GreaterThan(20), "the jump stands on moguls");
        }
    }
}

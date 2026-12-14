using System;
using NUnit.Framework;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The ride's core runs without Unity (the drawn pose is Unity's, RideSession.Pose.cs): place, frames, hold.</summary>
    public sealed class RideSessionTests
    {
        [Test]
        public void PlacesAndTicksWithoutUnity()
        {
            var reader = PackReader.Load(Repo.PackDir("synth"));
            var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
            var session = new RideSession(new PackStream(reader, log.Enqueue));
            var meta = reader.Meta;
            session.Place(meta.StartX, meta.StartY, meta.StartHeading, true);

            var f = reader.Fine;
            int tx = (int)Math.Floor((meta.StartX - f.Meta.MinX) / f.Size), ty = (int)Math.Floor((meta.StartY - f.Meta.MinY) / f.Size);
            Assert.True(f.IsLoaded(tx, ty), "the fine tile under the rider is read at once");
            Assert.AreEqual((meta.StartX, meta.StartY, false), (session.Rider.X, session.Rider.Y, session.OnLift), "placed, off any lift");

            for (int i = 0; i < 60; i++) session.Tick(1 / 60.0, new Input());
            Assert.False(session.OnLift, "no lift to ride");
            Assert.That(new[] { session.Rider.X, session.Rider.Y, session.Rider.Z }, Has.All.Matches<double>(v => !double.IsNaN(v)));
            session.Hold();
            Assert.False(session.OnLift);
            Assert.IsEmpty(log, "no tile failed");
        }
    }
}

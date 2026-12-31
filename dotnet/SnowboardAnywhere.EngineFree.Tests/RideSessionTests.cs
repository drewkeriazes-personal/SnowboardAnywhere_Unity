using System;
using System.Collections.Concurrent;
using System.Linq;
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
        readonly ConcurrentQueue<string> _log = new ConcurrentQueue<string>();

        RideSession Open(out PackReader reader)
        {
            reader = PackReader.Load(Repo.PackDir("synth"));
            return new RideSession(new PackStream(reader, _log.Enqueue));
        }

        static (int tx, int ty) TileUnder(HeightSet f, double x, double y) =>
            ((int)Math.Floor((x - f.Meta.MinX) / f.Size), (int)Math.Floor((y - f.Meta.MinY) / f.Size));

        [Test]
        public void PlacesAndTicksWithoutUnity()
        {
            var session = Open(out var reader);
            var f = reader.Fine;
            // inside the 1 m set: synth's own start lies south of it
            double x = f.Meta.MinX + f.Meta.TilesX * f.Size / 2 + 10, y = f.Meta.MinY + f.Meta.TilesY * f.Size / 2 + 10;
            session.Place(x, y, 0, true);

            var (tx, ty) = TileUnder(f, x, y);
            Assert.True(f.IsLoaded(tx, ty), "the fine tile under the rider is read at once");
            Assert.AreEqual((x, y, false), (session.Rider.X, session.Rider.Y, session.OnLift), "placed, off any lift");

            for (int i = 0; i < 60; i++) session.Tick(1 / 60.0, new Input());
            Assert.False(session.OnLift, "no lift to ride");
            Assert.That(new[] { session.Rider.X, session.Rider.Y, session.Rider.Z }, Has.All.Matches<double>(v => !double.IsNaN(v)));
            session.Hold(1 / 60.0);
            Assert.False(session.OnLift);
            Assert.IsEmpty(_log, "no tile failed");
        }

        /// <summary>synth's start is just south of its 1 m set: the 3 x 3 round the rider still reads the set's edge row now</summary>
        [Test]
        public void ARiderJustOffTheFineSetReadsItsEdgeAtOnce()
        {
            var session = Open(out var reader);
            var meta = reader.Meta;
            var f = reader.Fine;
            var (tx, ty) = TileUnder(f, meta.StartX, meta.StartY);
            Assume.That(ty, Is.EqualTo(-1), "synth's start lies one tile row south of the fine set");

            session.Place(meta.StartX, meta.StartY, meta.StartHeading, true);
            for (int i = tx - 1; i <= tx + 1; i++) Assert.True(f.IsLoaded(i, 0), $"fine tile {i}_0, in the 3 x 3 and in the grid");
            Assert.False(f.IsLoaded(tx, 1), "the row past the 3 x 3 waits for the stream");
            Assert.IsEmpty(_log);
        }

        /// <summary>a box far from the rider (a lift top) brings in its fine heights and its masks, through the stream</summary>
        [Test]
        public void ARequestedBoxStreamsInItsFineAndMaskTiles()
        {
            var session = Open(out var reader);
            var f = reader.Fine;
            var masks = new[] { reader.Mask, reader.Moguls }.Where(k => k != null).ToArray();
            Assume.That(masks, Is.Not.Empty, "synth has a mask set");
            double x = f.Meta.MinX + f.Size * 0.5, y = f.Meta.MinY + f.Size * 0.5;
            var (tx, ty) = TileUnder(f, x, y);
            Assume.That(f.IsLoaded(tx, ty), Is.False);

            session.Request(x - 1, y - 1, x + 1, y + 1);
            Assert.False(f.IsLoaded(tx, ty), "asked for, not read on the calling thread");
            Repo.Until(() => f.IsLoaded(tx, ty) && masks.All(k => k.Has(x, y)), () => session.Stream.Apply(), "the requested tiles");
            Assert.IsEmpty(_log);
        }
    }
}

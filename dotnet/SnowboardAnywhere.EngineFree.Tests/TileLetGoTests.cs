using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.EngineFree.Tests
{
    /// <summary>The tiles left far behind go, and come back when they are asked for again (<see cref="PackStream.LetGo"/>).</summary>
    public sealed class TileLetGoTests
    {
        /// <summary>in the synth pack's north-east corner, over 5 km from its south-west tile</summary>
        static readonly (double x, double y) Far = (2000, 2900);

        string _pack;
        PackStream _stream;
        HeightSet _fine;
        /// <summary>inside the south-west fine tile</summary>
        (double x, double y) _at;

        [SetUp]
        public void OneFineTile()
        {
            _pack = Repo.TempPack();
            var reader = PackReader.Load(_pack);
            _fine = reader.Fine;
            Directory.CreateDirectory(Path.GetDirectoryName(_fine.TilePath(0, 0)));
            File.Copy(Path.Combine(Repo.PackDir("synth"), "fine", "0_0.png"), _fine.TilePath(0, 0));
            _stream = new PackStream(reader, _ => { });
            _at = (_fine.Meta.MinX + 1, _fine.Meta.MinY + 1);
        }

        [TearDown]
        public void Clean()
        {
            if (_pack != null) Directory.Delete(_pack, true);
            _pack = null;
        }

        bool Ask() => _stream.Request(_fine, _at.x, _at.y, _at.x + 1, _at.y + 1);

        void Land() => Repo.Until(() => _stream.Pending == 0, () => _stream.Apply(), "the tile");

        /// <summary>frames enough for a tile last asked for before them to go; how many went</summary>
        int Leave(params (double x, double y)[] around) =>
            Enumerable.Range(0, PackStream.KeepAsked + 2 * PackStream.LetGoEvery).Sum(_ => _stream.LetGo(around));

        [Test]
        public void ATileFarBehindGoesAndIsReadAgainWhenAskedFor()
        {
            Ask();
            Land();
            Assert.True(Ask(), "in");
            Assert.AreEqual(1, Leave(Far));
            Assert.False(_fine.IsLoaded(0, 0), "gone");
            Assert.False(Ask(), "asked for again, it is not in");
            Land();
            Assert.True(Ask() && _fine.IsLoaded(0, 0), "back, with its heights");
        }

        [Test]
        public void ATileNearAnyPointStays()
        {
            Ask();
            Land();
            double middle = _fine.Size / 2, reach = PackStream.KeepWithin + _fine.Size;
            Assert.AreEqual(0, Leave(Far, (_fine.Meta.MinX + middle + reach - 1, _fine.Meta.MinY + middle)), "just inside the second's reach");
            Assert.AreEqual(1, Leave(Far, (_fine.Meta.MinX + middle + reach + 1, _fine.Meta.MinY + middle)), "just outside it");
        }

        [Test]
        public void ATileStillAskedForStaysHoweverFar()
        {
            Ask();
            Land();
            for (int i = 0; i < 3 * PackStream.KeepAsked; i++)
            {
                Assert.True(Ask(), "a lift line's whole ground is in while it is waited for");
                _stream.LetGo(Far);
            }
        }

        [Test]
        public void ATileOnItsWayLandsFirstAndIsReadOnce()
        {
            Ask();
            Leave(Far);
            Assert.False(Ask());
            Assert.AreEqual(1, _stream.Pending, "still the one read");
            Land();
            Assert.True(_fine.IsLoaded(0, 0), "landed");
            Assert.AreEqual(1, _stream.Tiles.Count);
            Assert.AreEqual(1, Leave(Far), "and goes like any other");
        }

        [Test]
        public void ABrokenTileStaysBroken()
        {
            File.WriteAllBytes(_fine.TilePath(0, 0), new byte[] { 1, 2, 3 });
            Ask();
            Land();
            Assert.AreEqual(0, Leave(Far));
            Assert.False(Ask());
            Assert.AreEqual((1, 0), (_stream.Failed, _stream.Pending), "not tried again");
        }

        [Test]
        public void ATileThePackDoesNotHaveStillCountsAsIn()
        {
            File.Delete(_fine.TilePath(0, 0));
            Ask();
            Land();
            Assert.AreEqual(0, Leave(Far), "there is nothing to drop");
            Assert.True(Ask());
        }

        [Test]
        public void ATileLoadedPastTheStreamGoesTooButTheWideSetsStay()
        {
            var coarse = _stream.Reader.Coarse;
            coarse.SetTile(0, 0, new float[1]);
            var mask = _stream.Reader.Mask;
            mask.SetTile(0, 0, new byte[1]);
            _fine.LoadTile(0, 0); // as the ride does under the rider
            Assert.AreEqual(2, Leave(Far), "the heights and the mask");
            Assert.False(_fine.IsLoaded(0, 0) || mask.IsLoaded(0, 0));
            Assert.True(coarse.IsLoaded(0, 0), "the physics falls back on the coarse set everywhere");
        }

        [Test]
        public void WithAPointThatIsNotANumberNothingGoes()
        {
            Ask();
            Land();
            Assert.AreEqual(0, Leave(Far, (double.NaN, double.NaN)));
        }
    }
}

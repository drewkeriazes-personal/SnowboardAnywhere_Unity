using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using NUnit.Framework;
using SnowboardAnywhere.Game.Terrain;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Terrain.Tests
{
    /// <summary>
    /// The busy groomers' afternoon bumps in the terrain: the drawn snow is the ridden snow at every step of the day, only the
    /// chunks with a busy groomer are rebuilt, and the morning's snow comes back exactly. On synth with a layer written beside
    /// its tiles: bumps east of the start, smooth to the west.
    /// </summary>
    public sealed class AfternoonBumpsTests
    {
        const int Side = 512;
        const double Cell = 4;

        readonly TestHost _host = new TestHost();
        string _dir;
        TerrainQuadtree _terrain;
        double _x, _y;

        [OneTimeSetUp]
        public void WriteThePack()
        {
            string synth = Terrains.PackDir("synth");
            _dir = Path.Combine(Path.GetTempPath(), "sba-afternoon-" + Guid.NewGuid().ToString("N"));
            foreach (string from in Directory.GetFiles(synth, "*", SearchOption.AllDirectories))
            {
                string to = Path.Combine(_dir, Path.GetRelativePath(synth, from));
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to);
            }
            var meta = PackReader.Load(synth).Meta;
            (_x, _y) = (meta.StartX, meta.StartY);
            double half = Side * Cell / 2, minX = Math.Round(_x) - half, minY = Math.Round(_y) - half;
            string path = Path.Combine(_dir, "meta.json"), json = File.ReadAllText(path);
            File.WriteAllText(path, FormattableString.Invariant(
                $"{{\"afternoonBumps\": {{\"res\": {Cell}, \"tileSize\": {Side}, \"minX\": {minX}, ")
                + FormattableString.Invariant($"\"minY\": {minY}, \"tilesX\": 1, \"tilesY\": 1}}, ")
                + json.Substring(json.IndexOf('{') + 1));
            Directory.CreateDirectory(Path.Combine(_dir, "afternoonBumps"));
            byte[] tile = Grey((i, j) => (byte)Math.Max(0, Math.Min(230, (i - Side / 2) * 40)));
            File.WriteAllBytes(Path.Combine(_dir, "afternoonBumps", "0_0.png"), tile);
        }

        [OneTimeTearDown]
        public void DeleteThePack()
        {
            if (_dir != null && Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        [SetUp]
        public void Open() => _terrain = Terrains.Open(_dir, _host, new ConcurrentQueue<string>());

        [TearDown]
        public void Close()
        {
            _terrain?.Close();
            _terrain = null;
            Assert.That(_host.Failures, Is.Empty);
        }

        [Test]
        public void TheyAreDrawnAsTheyAreRiddenAndGroomedOutAgain()
        {
            Settle();
            var morning = Heights();
            var before = new Dictionary<TerrainChunk, int>(_host.Uploads);
            foreach (double grown in new[] { 0.5, 1.0 })
            {
                _terrain.SetAfternoon(grown);
                Settle();
                double most = 0;
                foreach (var (at, h) in Heights())
                {
                    Assert.That(h, Is.EqualTo(_terrain.Moguls.Ground.groundHeight(at.x, at.y)).Within(2e-3), $"{at} at {grown}");
                    most = Math.Max(most, h - morning[at]);
                }
                Assert.That(most, Is.InRange(0.2 * grown, 0.45 * grown), "the tallest bump");
                var (worst, over, _) = _terrain.SeamCheck();
                Assert.That(over, Is.Zero, $"seams (worst {worst * 1000:F3} mm)");
            }
            int again = 0, left = 0;
            foreach (var c in _terrain.Shown)
            {
                if (!before.TryGetValue(c, out int n)) continue;
                bool bumpy = _terrain.Moguls.Grows(c.MinX, c.MinY, c.Size, c.Res);
                if (bumpy) again++; else left++;
                Assert.That(_host.Uploads[c] > n, Is.EqualTo(bumpy), $"{c.Res} m chunk at {c.MinX}, {c.MinY} rebuilt");
            }
            Assert.That(again > 0 && left > 0, Is.True, $"both kinds of chunk: {again} rebuilt, {left} left");

            _terrain.SetAfternoon(0);
            Settle();
            foreach (var (at, h) in Heights()) Assert.That(h, Is.EqualTo(morning[at]).Within(1e-6), $"smooth again at {at}");
        }

        [Test]
        public void TheDayMovesThemAStepAtATime()
        {
            var moguls = _terrain.Moguls;
            Assert.That(moguls.SetAfternoon(0.01), Is.False, "too little to rebuild for");
            Assert.That(moguls.Ground.Afternoon, Is.Zero, "nor ridden: the ride never leads the drawn snow");
            Assert.That(moguls.SetAfternoon(0.5), Is.True);
            Assert.That(moguls.SetAfternoon(0.51), Is.False);
            Assert.That(moguls.Ground.Afternoon, Is.EqualTo(0.5));
            Assert.That(moguls.SetAfternoon(double.NaN), Is.True, "no clock: smooth");
            Assert.That(moguls.Ground.Afternoon, Is.Zero);
        }

        [Test]
        public void TheShadersBytesHoldTheirSlope()
        {
            Settle();
            Assert.That(_terrain.Moguls.SoftSlope(_x + 60, _y, 1), Is.EqualTo(((byte)0, (byte)0)), "none before they grow");
            _terrain.SetAfternoon(1);
            Assert.That(_terrain.Moguls.SoftSlope(_x - 60, _y, 1), Is.EqualTo(((byte)128, (byte)128)), "level off the busy run");
            Assert.That(_terrain.Moguls.SoftSlope(_x + 60, _y, 4), Is.EqualTo(((byte)0, (byte)0)), "none on chunks too coarse for them");
            var g = _terrain.Moguls.Ground;
            double steepest = 0;
            for (double x = _x + 40; x < _x + 80; x += 1.7)
            {
                var (east, north) = _terrain.Moguls.SoftSlope(x, _y, 1);
                const double E = 0.01;
                Assert.That((east - 128) * 0.5 / 127, Is.EqualTo((g.bumpAt(x + E, _y) - g.bumpAt(x - E, _y)) / (2 * E)).Within(0.02));
                Assert.That((north - 128) * 0.5 / 127, Is.EqualTo((g.bumpAt(x, _y + E) - g.bumpAt(x, _y - E)) / (2 * E)).Within(0.02));
                steepest = Math.Max(steepest, Math.Abs(east - 128));
            }
            Assert.That(steepest, Is.GreaterThan(10), "a slope to see");
        }

        [Test]
        public void TheLegsFeelThemAndAParksLaneHasNone()
        {
            Settle();
            _terrain.SetAfternoon(1);
            var g = _terrain.Moguls.Ground;
            double x = _x + 60, amp = g.mogulAmp(x, _y, false, new double[1]);
            Assert.That(g.SoftBumps(x, _y), Is.EqualTo(230 / 255.0).Within(1e-9));
            Assert.That(new PackBumps(g).MogulAmp(x, _y) - amp, Is.GreaterThan(0.3), "a full field's work for the legs");
            Assert.That(g.mogulAmp(x, _y, false, new double[1]), Is.EqualTo(amp), "but no moguls: no catches, no mogul size on the HUD");

            var jump = JumpShape.Build(JumpSize.Small, x, _y, 0, 15);
            var edits = new TerrainEdits { Lanes = new SmoothSnow(g).Groom(new[] { jump }) };
            edits.Add(jump);
            _terrain.SetEdits(edits);
            Assert.That(edits.Lanes.Share(x, _y), Is.EqualTo(1).Within(1e-9), "in the lane");
            Assert.That(g.SoftBumps(x, _y), Is.Zero, "a park is groomed smooth");
        }

        [Test]
        public void APackWithoutTheLayerNeverChanges()
        {
            var t = Terrains.Open(Terrains.PackDir("synth"), new TestHost(), new ConcurrentQueue<string>());
            try
            {
                Terrains.Settle(t, _x, _y, 1.7, finishEachTick: true);
                double before = t.Moguls.Ground.groundHeight(_x + 60, _y);
                Assert.That(t.Moguls.SetAfternoon(1), Is.False);
                Assert.That(t.Moguls.Ground.groundHeight(_x + 60, _y), Is.EqualTo(before));
                Assert.That(t.Moguls.SoftSlope(_x + 60, _y, 1), Is.EqualTo(((byte)0, (byte)0)));
            }
            finally { t.Close(); }
        }

        void Settle() => Terrains.Settle(_terrain, _x, _y, 1.7, finishEachTick: true);

        /// <summary>every drawn vertex on the chunks fine enough for bumps</summary>
        Dictionary<(double x, double y, double res), double> Heights()
        {
            var o = new Dictionary<(double, double, double), double>();
            foreach (var c in _terrain.Shown)
            {
                if (c.Res > DemGround.MOGUL_MAX_RES) continue;
                for (int j = 0; j < ChunkMesh.GridSide; j++)
                    for (int i = 0; i < ChunkMesh.GridSide; i++)
                        o[(c.MinX + i * c.Res, c.MinY + j * c.Res, c.Res)] = c.built.Grid[j * ChunkMesh.GridSide + i];
            }
            return o;
        }

        /// <summary>an 8 bit grey PNG of <see cref="Side"/>, rows from the south as the packs' tiles are read</summary>
        static byte[] Grey(Func<int, int, byte> at)
        {
            using var png = new MemoryStream();
            png.Write(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a });
            Chunk("IHDR", new byte[] { 0, 0, Side >> 8, Side & 255, 0, 0, Side >> 8, Side & 255, 8, 0, 0, 0, 0 });
            using (var body = new MemoryStream())
            {
                using (var z = new ZLibStream(body, CompressionLevel.Fastest, true))
                    for (int j = 0; j < Side; j++)
                    {
                        z.WriteByte(0);
                        for (int i = 0; i < Side; i++) z.WriteByte(at(i, j));
                    }
                Chunk("IDAT", body.ToArray());
            }
            Chunk("IEND", new byte[0]);
            return png.ToArray();

            void Chunk(string name, byte[] data)
            {
                png.Write(BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder(data.Length)));
                var typed = new List<byte>(Encoding.ASCII.GetBytes(name));
                typed.AddRange(data);
                png.Write(typed.ToArray());
                uint crc = uint.MaxValue;
                foreach (byte b in typed)
                {
                    crc ^= b;
                    for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? crc >> 1 ^ 0xedb88320 : crc >> 1;
                }
                png.Write(BitConverter.GetBytes(System.Net.IPAddress.HostToNetworkOrder((int)~crc)));
            }
        }
    }
}

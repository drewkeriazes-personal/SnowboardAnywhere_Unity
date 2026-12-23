using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>The decoders on hand-made input, so CI checks them without the synth pack.</summary>
    public class DecodeTests
    {
        /// <summary>an 8-bit PNG of colour type `type`, each row with the filter in `filters` (0 none, 1 sub, 2 up)</summary>
        static byte[] MakePng(int w, int h, int type, int ch, byte[] px, int[] filters)
        {
            var raw = new MemoryStream();
            for (int y = 0; y < h; y++)
            {
                raw.WriteByte((byte)filters[y]);
                for (int i = 0; i < w * ch; i++)
                {
                    int v = px[y * w * ch + i];
                    if (filters[y] == 1 && i >= ch) v -= px[y * w * ch + i - ch];
                    if (filters[y] == 2 && y > 0) v -= px[(y - 1) * w * ch + i];
                    raw.WriteByte((byte)v);
                }
            }
            var z = new MemoryStream();
            using (var zs = new ZLibStream(z, CompressionLevel.Optimal, true)) raw.WriteTo(zs);
            var o = new MemoryStream();
            o.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            void Chunk(string kind, byte[] data)
            {
                o.Write(new[] { (byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length });
                o.Write(System.Text.Encoding.ASCII.GetBytes(kind));
                o.Write(data);
                o.Write(new byte[4]); // the CRC, which the decoder does not read
            }
            Chunk("IHDR", new byte[] { 0, 0, 0, (byte)w, 0, 0, 0, (byte)h, 8, (byte)type, 0, 0, 0 });
            Chunk("IDAT", z.ToArray());
            Chunk("IEND", new byte[0]);
            return o.ToArray();
        }

        [Test]
        public void TerrariumDecodesRgbToMetres()
        {
            // 2 x 2: 0 m, 2500.5 m, the no-data floor (0, 0, 0), and 3700.25 m; rows: no filter, then sub
            byte[] px = { 128, 0, 0, 137, 196, 128, 0, 0, 0, 142, 116, 64 };
            float[] h = HeightSet.Decode(MakePng(2, 2, 2, 3, px, new[] { 0, 1 }), 2);
            Assert.That(h[0], Is.EqualTo(0f));
            Assert.That(h[1], Is.EqualTo(2500.5f));
            Assert.That(float.IsNaN(h[2]));
            Assert.That(h[3], Is.EqualTo(3700.25f));
        }

        [Test]
        public void MaskKeepsRgbaBytesAndGreyKeepsItsChannel()
        {
            byte[] rgba = { 10, 20, 30, 0, 200, 100, 50, 255, 1, 2, 3, 4, 250, 240, 230, 0 };
            Assert.That(MaskSet.Decode(MakePng(2, 2, 6, 4, rgba, new[] { 1, 2 }), 2, false), Is.EqualTo(rgba));
            byte[] png = MakePng(2, 2, 0, 1, new byte[] { 0, 7, 255, 9 }, new[] { 1, 2 });
            Assert.That(MaskSet.Decode(png, 2, true), Is.EqualTo(new byte[] { 0, 7, 255, 9 }));
            Assert.That(Png.DecodeRgba(png, out _, out _)[4..8], Is.EqualTo(new byte[] { 7, 7, 7, 255 }));
        }

        [Test]
        public void MetaReadsTheStart()
        {
            var m = PackMeta.Parse("{\"zRange\": [0, 1], \"start\": {\"x\": -722.64, \"y\": 510.17, \"heading\": 2.8, " +
                "\"run\": \"Morningstar\", \"label\": \"Starts at The Legendary Back Bowls\", \"source\": \"landmark\"}}");
            Assert.That((m.StartX, m.StartY, m.StartHeading), Is.EqualTo((-722.64, 510.17, 2.8)));
            Assert.That((m.StartLabel, m.StartRun), Is.EqualTo(("Starts at The Legendary Back Bowls", "Morningstar")));
            Assert.True(m.HasStart);
            var bare = PackMeta.Parse("{\"zRange\": [0, 1], \"start\": {\"x\": 650, \"y\": -1300, \"heading\": 0}}");
            Assert.True(bare.HasStart, "x, y and heading are a start");
            Assert.That((bare.StartLabel, bare.StartRun), Is.EqualTo(((string)null, (string)null)), "label and run are optional");
            Assert.False(PackMeta.Parse("{\"zRange\": [0, 1]}").HasStart, "no start");
            Assert.False(PackMeta.Parse("{\"zRange\": [0, 1], \"start\": {\"x\": 1, \"heading\": 0}}").HasStart, "a start without y");
        }

        [Test]
        public void MetaReadsTheFarTreeRing()
        {
            var m = PackMeta.Parse("{\"zRange\": [0, 1], \"terrain\": {}, \"instances\": {\"treeRing\": 5, \"farTreeCount\": 7, " +
                "\"farTreeCells\": [\"-1_-2\"], \"farTreeBox\": [-10800, -10850, 10800, 10850]}}");
            Assert.That(m.Instances.TreeRing, Is.EqualTo(5));
            Assert.That(m.Instances.FarTreeCount, Is.EqualTo(7));
            Assert.That(m.Instances.FarTreeCells, Is.EqualTo(new[] { "-1_-2" }));
            Assert.That(m.Instances.FarTreeBox.MinY, Is.EqualTo(-10850));
            Assert.That(m.Instances.FarTreeBox.MaxX, Is.EqualTo(10800));
            Assert.That(m.Instances.CrownWidths, Is.Null);
            Assert.That(m.Cover, Is.Null);
        }

        /// <summary>
        /// MapPacker adds meta.json keys without a formatVersion bump (its build-order research adds buildStages, one entry
        /// per pipeline stage), so the reader must take a newer pack's meta as it takes the older one, whatever it parses with.
        /// </summary>
        [Test]
        public void MetaIgnoresKeysItDoesNotRead()
        {
            const string known = "\"version\": 13, \"formatVersion\": 1, \"build\": \"20261214T141220Z-7ca1f4\", " +
                "\"zRange\": [2400, 3600], \"terrain\": {\"fine\": {\"res\": 1, \"tileSize\": 256, \"minX\": -100, \"minY\": -200, \"maxX\": 156, \"maxY\": 56, " +
                "\"tilesX\": 1, \"tilesY\": 1%EXTRA%}}, " +
                "\"traffic\": {\"res\": 4, \"tileSize\": 256, \"minX\": -5800, \"minY\": -5850, \"tilesX\": 12, \"tilesY\": 12}, " +
                "\"treeLines\": {\"file\": \"treeLines.json\", \"lines\": 2383, \"km\": 319.3%EXTRA%}, " +
                "\"start\": {\"x\": -722.64, \"y\": 510.17, \"heading\": 2.8}, \"sun\": {\"azimuth\": 160, \"elevation\": 35}";
            const string stages = "\"buildStages\": [{\"name\": \"masks\", \"seconds\": 41.2, \"bytes\": 18350112}, " +
                "{\"name\": \"traffic\", \"seconds\": 6.1, \"bytes\": 0}], ";
            const string extra = ", \"buildStages\": {\"seconds\": 1.5}, \"later\": null, \"grid\": [[1, 2], []]";
            var plain = PackMeta.Parse("{" + known.Replace("%EXTRA%", "") + "}");
            var newer = PackMeta.Parse("{" + stages + known.Replace("%EXTRA%", extra) + ", \"later\": null, \"rows\": [[1], [\"a\", {}]]}");
            object Typed(PackMeta m) => (m.Version, m.FormatVersion, m.Build, m.ZMin, m.ZMax, m.Fine.Res, m.Fine.MinX, m.Fine.MaxY,
                m.Fine.TilesX, m.Traffic.Res, m.Traffic.TilesY, m.TreeLines.File, m.TreeLines.Lines, m.TreeLines.Km,
                m.StartX, m.StartY, m.StartHeading, m.HasStart, m.SunAzimuth, m.SunElevation);
            Assert.That(Typed(newer), Is.EqualTo(Typed(plain)));
            Assert.That(Typed(plain), Is.EqualTo((13, 1, "20261214T141220Z-7ca1f4", 2400.0, 3600.0, 1.0, -100.0, 56.0, 1, 4.0, 12,
                "treeLines.json", 2383, 319.3, -722.64, 510.17, 2.8, true, 160.0, 35.0)));
        }

        [Test]
        public void MetaReadsTheAfternoonBumpsWhenThePackHasThem()
        {
            const string start = "{\"version\": 13, \"formatVersion\": 1, \"zRange\": [2400, 3600], \"terrain\": {}";
            var g = PackMeta.Parse(start + ", \"afternoonBumps\": {\"res\": 4.0, \"tileSize\": 512, \"minX\": -5800, \"minY\": -5850, " +
                "\"tilesX\": 6, \"tilesY\": 7}}").AfternoonBumps;
            Assert.That((g.Res, g.TileSize, g.MinX, g.MinY, g.TilesX, g.TilesY), Is.EqualTo((4.0, 512, -5800.0, -5850.0, 6, 7)));
            Assert.That(PackMeta.Parse(start + "}").AfternoonBumps, Is.Null, "an older pack");
        }

        [Test]
        public void TreeLinesOfAnUnknownVersionReadNull()
        {
            Assert.That(BakedTreeLines.Parse("{\"version\": 2, \"lines\": []}"), Is.Null);
            var t = BakedTreeLines.Parse("{\"version\": 1, \"step\": 3, \"lines\": [{\"p\": [1, 2, 0.5, 1], \"open\": 12}]}");
            Assert.That(t.Lines.Single().P, Is.EqualTo(new[] { 1, 2, 0.5, 1 }));
            Assert.That(t.Lines.Single().Open, Is.EqualTo(12));
        }

        [Test]
        public void JsonReadsThePackShapes()
        {
            var o = (Dictionary<string, object>)Json.Parse("{\"a\": [1, -2.5e3, 0.1], \"s\": \"x\\\"\\u00e9\", \"t\": true, \"n\": null, \"e\": {}}");
            Assert.That((List<object>)o["a"], Is.EqualTo(new object[] { 1.0, -2500.0, 0.1 }));
            Assert.That(o["s"], Is.EqualTo("x\"\u00e9"));
            Assert.That(o["t"], Is.EqualTo(true));
            Assert.That(o["n"], Is.Null);
            Assert.That((Dictionary<string, object>)o["e"], Is.Empty);
        }
    }
}

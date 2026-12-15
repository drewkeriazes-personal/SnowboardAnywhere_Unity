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

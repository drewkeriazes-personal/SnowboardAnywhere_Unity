using System.IO;
using System.IO.Compression;

namespace SnowboardAnywhere.Pack.Tests
{
    /// <summary>Hand-made PNGs for the decoders, so CI needs no pack.</summary>
    static class TestPng
    {
        /// <summary>an 8-bit PNG of colour type `type`, each row with the filter in `filters` (0 none, 1 sub, 2 up; null: none)</summary>
        public static byte[] Make(int w, int h, int type, int ch, byte[] px, int[] filters = null)
        {
            var raw = new MemoryStream();
            for (int y = 0; y < h; y++)
            {
                int filter = filters?[y] ?? 0;
                raw.WriteByte((byte)filter);
                for (int i = 0; i < w * ch; i++)
                {
                    int v = px[y * w * ch + i];
                    if (filter == 1 && i >= ch) v -= px[y * w * ch + i - ch];
                    if (filter == 2 && y > 0) v -= px[(y - 1) * w * ch + i];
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
            Chunk("IHDR", new byte[] { 0, 0, (byte)(w >> 8), (byte)w, 0, 0, (byte)(h >> 8), (byte)h, 8, (byte)type, 0, 0, 0 });
            Chunk("IDAT", z.ToArray());
            Chunk("IEND", new byte[0]);
            return o.ToArray();
        }
    }
}

using System;
using System.IO;
using System.IO.Compression;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// PNG decoder for the pack tiles: 8-bit greyscale, RGB or RGBA, not interlaced, the only kinds the pipeline writes
    /// (the TS repo's game/tools/png.mjs). Returns RGBA bytes as a browser decodes them with no colour conversion and no
    /// premultiplying: grey copied into R, G and B, alpha 255 where the image has none. Pure, so it runs on any thread.
    /// </summary>
    public static class Png
    {
        public static byte[] DecodeRgba(byte[] buf, out int width, out int height)
        {
            width = BE(buf, 16); height = BE(buf, 20);
            int depth = buf[24], type = buf[25], laced = buf[28];
            int ch = type == 0 ? 1 : type == 2 ? 3 : type == 6 ? 4 : 0;
            if (depth != 8 || ch == 0 || laced != 0)
                throw new NotSupportedException($"unsupported PNG (bit depth {depth}, colour type {type}, interlace {laced})");
            var idat = new MemoryStream();
            for (int p = 8; p < buf.Length;)
            {
                int len = BE(buf, p);
                string kind = System.Text.Encoding.ASCII.GetString(buf, p + 4, 4);
                if (kind == "IDAT") idat.Write(buf, p + 8, len);
                if (kind == "IEND") break;
                p += 12 + len;
            }
            int stride = width * ch;
            var raw = new byte[height * (stride + 1)];
            idat.Position = 2; // the zlib header; DeflateStream reads the raw stream and stops before the adler32
            using (var z = new DeflateStream(idat, CompressionMode.Decompress))
            {
                for (int got = 0, n; got < raw.Length; got += n)
                    if ((n = z.Read(raw, got, raw.Length - got)) == 0) throw new InvalidDataException("PNG: image data ends early");
            }
            var px = new byte[height * stride];
            for (int y = 0; y < height; y++)
            {
                int f = raw[y * (stride + 1)], src = y * (stride + 1) + 1, row = y * stride, up = row - stride;
                for (int i = 0; i < stride; i++)
                {
                    int a = i >= ch ? px[row + i - ch] : 0, b = y > 0 ? px[up + i] : 0, c = i >= ch && y > 0 ? px[up + i - ch] : 0;
                    int v = raw[src + i];
                    if (f == 1) v += a;
                    else if (f == 2) v += b;
                    else if (f == 3) v += (a + b) >> 1;
                    else if (f == 4)
                    {
                        int pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
                        v += pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
                    }
                    px[row + i] = (byte)v;
                }
            }
            var data = new byte[width * height * 4];
            for (int i = 0, j = 0; i < width * height; i++, j += ch)
            {
                data[i * 4] = px[j];
                data[i * 4 + 1] = px[j + (ch >= 3 ? 1 : 0)];
                data[i * 4 + 2] = px[j + (ch >= 3 ? 2 : 0)];
                data[i * 4 + 3] = ch == 4 ? px[j + 3] : (byte)255;
            }
            return data;
        }

        static int BE(byte[] b, int p) => (b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3];
    }
}

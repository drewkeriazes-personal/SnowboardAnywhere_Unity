using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Packs.Tests
{
    /// <summary>answers by URL: bytes, a status, or a stream the test controls; records every URL asked for</summary>
    sealed class FakeHttp : HttpMessageHandler
    {
        public readonly Dictionary<string, Func<HttpResponseMessage>> routes = new Dictionary<string, Func<HttpResponseMessage>>();
        public readonly List<string> asked = new List<string>();

        public void Bytes(string url, byte[] b) => routes[url] = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) };
        public void Text(string url, string s) => Bytes(url, Encoding.UTF8.GetBytes(s));
        public void Status(string url, HttpStatusCode c) => routes[url] = () => new HttpResponseMessage(c) { Content = new StringContent("") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            string u = req.RequestUri.ToString();
            lock (asked) asked.Add(u);
            return Task.FromResult(routes.TryGetValue(u, out var f) ? f() : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") });
        }
    }

    /// <summary>a stream that gives `head` bytes, then waits until released (a slow download to cancel); `lingerMs`: it notices a cancel that late</summary>
    sealed class SlowStream : Stream
    {
        readonly byte[] data;
        readonly int head;
        public int lingerMs;
        int pos;
        public readonly TaskCompletionSource<bool> reached = new TaskCompletionSource<bool>(), release = new TaskCompletionSource<bool>();
        public SlowStream(byte[] data, int head) { this.data = data; this.head = head; }
        public override async Task<int> ReadAsync(byte[] buf, int off, int n, CancellationToken ct)
        {
            if (pos >= head && !release.Task.IsCompleted)
            {
                reached.TrySetResult(true);
                await Task.WhenAny(release.Task, Task.Delay(Timeout.Infinite, ct));
                if (ct.IsCancellationRequested) await Task.Delay(lingerMs);
                ct.ThrowIfCancellationRequested();
            }
            int k = Math.Min(n, data.Length - pos);
            if (pos < head) k = Math.Min(k, head - pos);
            Array.Copy(data, pos, buf, off, k);
            pos += k;
            return k;
        }
        public override int Read(byte[] b, int o, int n) => ReadAsync(b, o, n, default).Result;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int n) => throw new NotSupportedException();
    }

    static class FakePack
    {
        public const string URL = "https://example.test/releases/";
        /// <summary>the range the game ships (reads.json, copied beside this assembly)</summary>
        public static PackFormats Formats => PackFormats.Load(AppContext.BaseDirectory);

        /// <summary>a pack zip: meta.json and one tile</summary>
        public static byte[] Zip(string slug, int format = 1, string build = "20261121T100000Z-abc", string tile = "v1")
        {
            var ms = new MemoryStream();
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                Entry(z, "meta.json", $"{{\"slug\":\"{slug}\",\"name\":\"{Name(slug)}\",\"formatVersion\":{format},\"build\":\"{build}\"}}");
                Entry(z, "tiles/fine/0_0.bin", tile);
            }
            return ms.ToArray();
        }

        static void Entry(ZipArchive z, string name, string text)
        {
            using var w = new StreamWriter(z.CreateEntry(name).Open());
            w.Write(text);
        }

        public static string Name(string slug) => slug == "vail" ? "Vail" : slug == "breck" ? "Breckenridge" : slug;
        public static string Sha(byte[] b) => BitConverter.ToString(SHA256.Create().ComputeHash(b)).Replace("-", "").ToLowerInvariant();

        /// <summary>a catalog entry for `zip` (its sha256 and size), at `url` under URL</summary>
        public static string Entry(string slug, int version, byte[] zip, int format = 1, string build = "20261121T100000Z-abc", string status = "playable") =>
            $"{{\"slug\":\"{slug}\",\"name\":\"{Name(slug)}\",\"status\":\"{status}\",\"pack\":{{\"version\":{version},\"formatVersion\":{format},\"build\":\"{build}\",\"bytes\":{zip?.Length ?? 1000},\"sha256\":\"{(zip == null ? "x" : Sha(zip))}\",\"url\":\"{URL}{slug}/v{version}.zip\"}}}}";

        public static string Catalog(params string[] entries) => $"{{\"formatVersion\":1,\"resorts\":[{string.Join(",", entries)}],\"test\":[]}}";

        /// <summary>a pack folder as if built on this PC (no marker)</summary>
        public static void Built(string packs, string slug, int format, string build = "20261117T212451Z")
        {
            Directory.CreateDirectory(Path.Combine(packs, slug));
            File.WriteAllText(Path.Combine(packs, slug, "meta.json"), $"{{\"slug\":\"{slug}\",\"name\":\"{Name(slug)}\",\"formatVersion\":{format},\"build\":\"{build}\"}}");
        }

        public static string TempDir()
        {
            string d = Path.Combine(Path.GetTempPath(), "sba-packs-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(d);
            return d;
        }
    }
}

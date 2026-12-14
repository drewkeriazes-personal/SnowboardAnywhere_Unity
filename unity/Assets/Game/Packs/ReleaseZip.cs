using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>
    /// What a release zip install needs, for packs (<see cref="PackInstall"/>) and the music bundle (<see cref="MusicBundle"/>):
    /// a streamed download checked against its sha256 that fails after <see cref="StallMs"/> with no data, an unzip that
    /// refuses paths outside its folder, and a swap of the new folder in for the old one, which comes back if it fails.
    /// </summary>
    public static class ReleaseZip
    {
        public static int StallMs = 60000;
        /// <summary>BUG-095: waits between tries of a rename Windows refuses for a held file (virus scan)</summary>
        public static int[] RenameWaits = { 500, 1000, 2000, 3000, 3500 };

        /// <summary>
        /// `url` (http(s), else a file path) into `zip`; progress(download, received, total) about every 250 ms; throws when
        /// the bytes' sha256 is not `sha256`
        /// </summary>
        public static async Task Download(string url, string sha256, long total, string zip, HttpClient http,
            Action<Phase, long, long> progress, CancellationToken cancel)
        {
            long received = 0;
            string sha;
            using (var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            using (var hash = SHA256.Create())
            {
                stall.CancelAfter(StallMs);
                try
                {
                    using var src = await Open(url, http, stall.Token).ConfigureAwait(false);
                    using var file = File.Create(zip);
                    var buf = new byte[1 << 16];
                    var last = DateTime.UtcNow;
                    for (int n; (n = await src.ReadAsync(buf, 0, buf.Length, stall.Token).ConfigureAwait(false)) > 0;)
                    {
                        stall.CancelAfter(StallMs);
                        hash.TransformBlock(buf, 0, n, null, 0);
                        await file.WriteAsync(buf, 0, n, stall.Token).ConfigureAwait(false);
                        received += n;
                        if ((DateTime.UtcNow - last).TotalMilliseconds > 250) { last = DateTime.UtcNow; progress(Phase.download, received, total); }
                    }
                }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                {
                    throw new TimeoutException($"download: no data for {StallMs / 1000} s");
                }
                hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                sha = BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant();
            }
            progress(Phase.download, received, total);
            if (sha != sha256) throw new InvalidDataException($"download: sha256 {sha} does not match the expected {sha256}");
        }

        static async Task<Stream> Open(string url, HttpClient http, CancellationToken ct)
        {
            if (!(url.StartsWith("https://") || url.StartsWith("http://"))) return File.OpenRead(url);
            var r = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!r.IsSuccessStatusCode) { r.Dispose(); throw new HttpRequestException($"download: HTTP {(int)r.StatusCode} from {url}"); }
            return await r.Content.ReadAsStreamAsync().ConfigureAwait(false);
        }

        /// <summary>unpack a zip into dir, refusing any entry that would land outside it</summary>
        public static void Unzip(string zipFile, string dir, CancellationToken cancel = default)
        {
            string root = Path.GetFullPath(dir);
            Directory.CreateDirectory(root);
            try
            {
                using var z = ZipFile.OpenRead(zipFile);
                foreach (var en in z.Entries)
                {
                    cancel.ThrowIfCancellationRequested();
                    string out_ = Path.GetFullPath(Path.Combine(root, en.FullName));
                    if (en.FullName.Contains("\\") || Path.IsPathRooted(en.FullName) || (out_ != root && !out_.StartsWith(root + Path.DirectorySeparatorChar)))
                        throw new InvalidDataException($"unsafe path in zip: {en.FullName}");
                    if (en.FullName.EndsWith("/")) { Directory.CreateDirectory(out_); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(out_));
                    en.ExtractToFile(out_, true);
                }
            }
            catch (InvalidDataException e) when (!e.Message.StartsWith("unsafe")) { throw new InvalidDataException($"not a readable zip: {e.Message}", e); }
        }

        /// <summary>dest to old, incoming to dest (old back on failure), old removed; each rename tried again while Windows holds a file</summary>
        public static async Task SwapIn(string incoming, string dest, string old)
        {
            if (Directory.Exists(dest)) await Rename(dest, old).ConfigureAwait(false);
            try { await Rename(incoming, dest).ConfigureAwait(false); }
            catch
            {
                if (Directory.Exists(old)) await Rename(old, dest).ConfigureAwait(false);
                throw;
            }
            try { Directory.Delete(old, true); } catch (DirectoryNotFoundException) { } catch (IOException) { }
        }

        static async Task Rename(string a, string b)
        {
            for (int i = 0; ; i++)
            {
                try { Directory.Move(a, b); return; }
                catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && !(ex is DirectoryNotFoundException) && i < RenameWaits.Length)
                {
                    await Task.Delay(RenameWaits[i]).ConfigureAwait(false);
                }
            }
        }
    }
}

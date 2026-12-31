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
        const int StallMs = 60000;
        /// <summary>BUG-095: waits between tries of a rename Windows refuses for a held file (virus scan)</summary>
        static readonly int[] RenameWaits = { 500, 1000, 2000, 3000, 3500 };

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

        /// <summary>
        /// unpack a zip into dir, refusing any entry that would land outside it; with `top`, every entry must be in that one
        /// folder, which is left out of the path
        /// </summary>
        public static void Unzip(string zipFile, string dir, CancellationToken cancel = default, string top = null)
        {
            string root = Path.GetFullPath(dir);
            Directory.CreateDirectory(root);
            try
            {
                using var z = ZipFile.OpenRead(zipFile);
                foreach (var en in z.Entries)
                {
                    cancel.ThrowIfCancellationRequested();
                    string out_ = Target(root, en, top);
                    if (en.FullName.EndsWith("/")) { Directory.CreateDirectory(out_); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(out_));
                    en.ExtractToFile(out_, true);
                }
            }
            catch (InvalidDataException e) when (!e.Message.StartsWith("unsafe")) { throw new InvalidDataException($"not a readable zip: {e.Message}", e); }
        }

        const int UnixTypeMask = 0xF000, UnixSymlink = 0xA000;

        /// <summary>where an entry lands under `root`; throws for one that is a link, outside `top` or would land outside</summary>
        internal static string Target(string root, ZipArchiveEntry entry, string top)
        {
            string name = entry.FullName;
            bool inTop = top == null || name.StartsWith(top + "/", StringComparison.Ordinal);
            bool link = ((entry.ExternalAttributes >> 16) & UnixTypeMask) == UnixSymlink;
            if (inTop && !link && !name.Contains("\\") && !Path.IsPathRooted(name))
            {
                string relative = top == null ? name : name.Substring(top.Length + 1);
                string path = Path.GetFullPath(Path.Combine(root, relative));
                // ordinal: a culture's comparison skips zero-width characters
                if (path == root || (!Path.IsPathRooted(relative)
                    && path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))) return path;
            }
            throw new InvalidDataException($"unsafe path in zip: {name}");
        }

        /// <summary>
        /// dest to old, incoming to dest (old back on failure), old removed; each rename tried again while Windows holds a
        /// file. A lock that never clears says how many tries it took and what was left. `move` and `waits` (ms) are for
        /// tests: Directory.Move and <see cref="RenameWaits"/> otherwise.
        /// </summary>
        public static async Task SwapIn(string incoming, string dest, string old, Action<string, string> move = null, int[] waits = null)
        {
            move ??= Directory.Move;
            waits ??= RenameWaits;
            string tries = $"still locked after {waits.Length + 1} tries";
            if (Directory.Exists(dest))
            {
                try { await Rename(dest, old, move, waits).ConfigureAwait(false); }
                catch (Exception e) when (Locked(e))
                {
                    throw new IOException($"{e.Message}: {tries}, nothing was changed; try again in a minute", e);
                }
            }
            try { await Rename(incoming, dest, move, waits).ConfigureAwait(false); }
            catch (Exception e)
            {
                if (Directory.Exists(old)) await Rename(old, dest, move, waits).ConfigureAwait(false);
                if (Locked(e)) throw new IOException($"{e.Message}: {tries}, the old pack is back in place; try again in a minute", e);
                throw;
            }
            try { Directory.Delete(old, true); } catch (DirectoryNotFoundException) { } catch (IOException) { }
        }

        /// <summary>what Windows says while another program holds a file in the folder (TS EPERM, EBUSY, EACCES)</summary>
        static bool Locked(Exception e) => (e is IOException || e is UnauthorizedAccessException) && !(e is DirectoryNotFoundException);

        static async Task Rename(string a, string b, Action<string, string> move, int[] waits)
        {
            for (int i = 0; ; i++)
            {
                try { move(a, b); return; }
                catch (Exception e) when (Locked(e) && i < waits.Length)
                {
                    await Task.Delay(waits[i]).ConfigureAwait(false);
                }
            }
        }
    }
}

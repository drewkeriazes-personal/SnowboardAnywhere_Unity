using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>a pack on disk (TS get_pack localPacks): its meta.json, and the catalog marker when this game installed it</summary>
    public sealed class LocalPack
    {
        public string slug, name, build, dir;
        public int formatVersion;
        /// <summary>the release it came from (the marker's); null for a pack built on this PC or copied in</summary>
        public int? version;
        /// <summary>the catalog's status at download ('preview', 'playable'); null without a marker</summary>
        public string status;
        /// <summary>a TS `get --from` copy (BUG-175)</summary>
        public bool copy;
    }

    /// <summary>BUG-140: a pack this game did not install is in the way (local: "built" or "copy"); Replace (force) deletes it</summary>
    public sealed class LocalPackException : Exception
    {
        public readonly string local;
        public LocalPackException(string local, string message) : base(message) { this.local = local; }
    }

    public enum Phase { download, unzip, done }

    /// <summary>
    /// FEAT-457 (U-74): TS tools/get_pack.mjs getPack in C#. Download a catalog pack's release zip, check its sha256, unzip it
    /// next to the pack folder, check its meta.json (slug and the game's format), write the `.catalog.json` marker and swap
    /// it in for the old pack, which comes back if the swap fails. A pack with no marker (built here, or a TS `--from`
    /// copy) is replaced only with `force`. Runs on the calling thread pool task; `cancel` stops it at any point before the
    /// swap and leaves the old pack as it was.
    /// </summary>
    public static class PackInstall
    {
        public const string MARKER = ".catalog.json", FROM_MARKER = ".from.json";
        public static int StallMs = 60000;
        /// <summary>BUG-095: waits between tries of a rename Windows refuses for a held file (virus scan)</summary>
        public static int[] RenameWaits = { 500, 1000, 2000, 3000, 3500 };

        /// <summary>every pack folder with a meta.json in `dirs`, the first dir winning a slug held twice</summary>
        public static Dictionary<string, LocalPack> Scan(IEnumerable<string> dirs)
        {
            var out_ = new Dictionary<string, LocalPack>();
            foreach (var root in dirs)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                var subs = Directory.GetDirectories(root);
                Array.Sort(subs, StringComparer.Ordinal);
                foreach (var d in subs)
                {
                    string n = Path.GetFileName(d);
                    if (n.StartsWith(".") || out_.ContainsKey(n)) continue;
                    var p = Read(d);
                    if (p != null) out_[n] = p;
                }
            }
            return out_;
        }

        /// <summary>the pack in `dir`, or null when it has no readable meta.json</summary>
        public static LocalPack Read(string dir)
        {
            var meta = JsonText.ReadFile(Path.Combine(dir, "meta.json"));
            if (meta == null) return null;
            var mark = JsonText.ReadFile(Path.Combine(dir, MARKER));
            string slug = Path.GetFileName(dir);
            return new LocalPack
            {
                slug = slug, dir = dir, name = JsonText.Str(meta, "name") ?? slug, build = JsonText.Str(meta, "build"),
                formatVersion = (int)JsonText.Num(meta, "formatVersion"),
                version = mark != null ? (int?)JsonText.Num(mark, "version") : null, status = JsonText.Str(mark, "status"),
                copy = File.Exists(Path.Combine(dir, FROM_MARKER)),
            };
        }

        /// <summary>install `e` into packsDir/&lt;slug&gt;; progress(phase, received, total); true when that release was there already</summary>
        public static async Task<bool> Install(CatalogEntry e, string packsDir, HttpClient http, bool force, Action<Phase, long, long> progress, CancellationToken cancel)
        {
            string slug = e.slug;
            if (slug == null || !Catalog.SLUG.IsMatch(slug)) throw new ArgumentException($"not a resort slug: {slug}");
            string problem = Catalog.FormatProblem(e);
            if (problem != null) throw new InvalidOperationException(problem);
            string dest = Path.Combine(packsDir, slug), old = Path.Combine(packsDir, $".{slug}.old");
            // a run killed between the swap's two renames left the pack only as .<slug>.old
            if (Directory.Exists(old) && !Directory.Exists(dest)) Directory.Move(old, dest);
            if (Directory.Exists(dest))
            {
                var mark = JsonText.ReadFile(Path.Combine(dest, MARKER));
                if (mark != null && JsonText.Str(mark, "sha256") == e.pack.sha256 && File.Exists(Path.Combine(dest, "meta.json")))
                {
                    progress(Phase.done, 0, 0);
                    return true;
                }
                if (!force && File.Exists(Path.Combine(dest, FROM_MARKER))) throw new LocalPackException("copy", $"your {slug} pack is a copy of a MapPacker build: Replace deletes it");
                if (!force && mark == null) throw new LocalPackException("built", $"your {slug} pack was built on this PC, not downloaded: Replace deletes it");
            }

            Directory.CreateDirectory(packsDir);
            string zip = Path.Combine(packsDir, $".{slug}.download.zip"), incoming = Path.Combine(packsDir, $".{slug}.incoming");
            foreach (var p in new[] { incoming, old }) if (Directory.Exists(p)) Directory.Delete(p, true);
            try
            {
                long total = e.pack.bytes, received = 0;
                string sha;
                using (var stall = CancellationTokenSource.CreateLinkedTokenSource(cancel))
                using (var hash = SHA256.Create())
                {
                    stall.CancelAfter(StallMs);
                    try
                    {
                        using var src = await Open(e.pack.url, http, stall.Token).ConfigureAwait(false);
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
                if (sha != e.pack.sha256) throw new InvalidDataException($"download: sha256 {sha} does not match the catalog's {e.pack.sha256}");

                progress(Phase.unzip, received, total);
                Unzip(zip, incoming, cancel);
                var meta = JsonText.ReadFile(Path.Combine(incoming, "meta.json")) ?? throw new InvalidDataException("the zip has no meta.json");
                string metaSlug = JsonText.Str(meta, "slug");
                if (metaSlug != slug) throw new InvalidDataException($"the zip is the {metaSlug} pack, not {slug}");
                int f = (int)JsonText.Num(meta, "formatVersion");
                if (f != Catalog.Format) throw new InvalidDataException($"the zip's meta.json is format {f}, this game reads {Catalog.Format}");
                File.WriteAllText(Path.Combine(incoming, MARKER), JsonText.Obj(
                    ("version", JsonText.Int(e.pack.version)), ("sha256", JsonText.Quote(sha)), ("build", JsonText.Quote(JsonText.Str(meta, "build"))),
                    ("url", JsonText.Quote(e.pack.url)), ("installed", JsonText.Quote(DateTime.UtcNow.ToString("o"))), ("status", JsonText.Quote(e.status))));
                cancel.ThrowIfCancellationRequested();
                await SwapIn(incoming, dest, old).ConfigureAwait(false);
                progress(Phase.done, received, total);
                return false;
            }
            finally
            {
                try { File.Delete(zip); } catch (IOException) { }
                try { if (Directory.Exists(incoming)) Directory.Delete(incoming, true); } catch (IOException) { }
            }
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
        static async Task SwapIn(string incoming, string dest, string old)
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

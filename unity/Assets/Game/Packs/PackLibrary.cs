using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>one download (TS pack_routes' job): read from any thread, written by the download's task</summary>
    public sealed class PackJob
    {
        public readonly string slug;
        public volatile string phase = "download";
        public long received, total;
        /// <summary>why it failed (phase "error"), else null</summary>
        public volatile string error;
        /// <summary>BUG-140: "built" or "copy" when a pack this game did not install is in the way</summary>
        public volatile string local;
        /// <summary>the catalog could not be read, or does not list the slug yet (a release toast asks again later)</summary>
        public volatile bool waitCatalog;
        public Task task;
        internal readonly CancellationTokenSource cancel = new CancellationTokenSource();
        public PackJob(string slug) { this.slug = slug; }
        /// <summary>an install's progress callback: the phase and bytes, from the thread pool</summary>
        internal void Report(Phase p, long received, long total)
        {
            Interlocked.Exchange(ref this.received, received);
            Interlocked.Exchange(ref this.total, total);
            phase = p.ToString();
        }
        public bool running => phase == "download" || phase == "unzip" || phase == "wait";

        /// <summary>the row's or toast's line while it runs, as TS: Downloading 42%, Unpacking...</summary>
        public string Line() => phase == "wait" ? "Ready. It loads when you are back on the menu."
            : phase == "unzip" ? "Unpacking..." : Interlocked.Read(ref total) > 0
            ? $"Downloading {Math.Floor(Interlocked.Read(ref received) * 100.0 / Interlocked.Read(ref total))}%" : "Downloading...";
    }

    /// <summary>
    /// FEAT-457 (U-74): the game's packs. They install per user, outside the game's own folder, in `installDir`
    /// (`Application.persistentDataPath/packs`); `devDirs` (SBA_PACKS, the packs/ beside a checkout) are read, never
    /// written. A slug in both is the installed one. Downloads run off the main thread, one per slug, each reading the
    /// catalog afresh (BUG-096) so it installs what was just published; cancel stops one and leaves the old pack.
    /// </summary>
    public sealed class PackLibrary
    {
        public readonly string installDir;
        public readonly string[] dirs;
        /// <summary>the pack formats this game reads (the game's ShippedContract.Formats)</summary>
        public readonly PackFormats formats;
        readonly HttpClient http;
        readonly string catalogSrc;
        readonly ConcurrentDictionary<string, PackJob> jobs = new ConcurrentDictionary<string, PackJob>();
        /// <summary>cancelled installs by pack folder, still running until their next check; across libraries, since a scene reload makes a new one</summary>
        static readonly ConcurrentDictionary<string, Task> stopping = new ConcurrentDictionary<string, Task>();

        /// <summary>the resort being ridden, null on the menu: an update of it waits to go in until the ride is over</summary>
        public volatile string riding;

        /// <summary>the last catalog read (null before one, or when every read failed)</summary>
        public Catalog catalog { get; private set; }

        /// <summary>`catalogSrc`: a catalog URL instead of the releases repo's (SBA_CATALOG, tests)</summary>
        public PackLibrary(string installDir, IEnumerable<string> devDirs, HttpClient http, PackFormats formats, string catalogSrc = null)
        {
            this.formats = formats;
            this.installDir = installDir;
            dirs = new[] { installDir }.Concat(devDirs.Where(d => !string.IsNullOrEmpty(d))).Distinct().ToArray();
            this.http = http;
            this.catalogSrc = catalogSrc;
        }

        public Dictionary<string, LocalPack> Local() => PackInstall.Scan(dirs);

        /// <summary>the folder holding packs/&lt;slug&gt;, or null</summary>
        public string Find(string slug) => dirs.FirstOrDefault(d => File.Exists(Path.Combine(d, slug, "meta.json")));

        /// <summary>the catalog now; null offline (the list is then the packs on disk)</summary>
        public async Task<Catalog> ReadCatalog(CancellationToken ct = default)
        {
            try { return catalog = await Catalog.Read(http, catalogSrc, ct).ConfigureAwait(false); }
            catch (Exception) when (!ct.IsCancellationRequested) { return null; }
        }

        /// <summary>the slug's download, running or finished, or null</summary>
        public PackJob Job(string slug) => jobs.TryGetValue(slug, out var j) ? j : null;

        /// <summary>start downloading `slug` (the running one if any); `replace` deletes a pack this game did not install (BUG-140)</summary>
        public PackJob Download(string slug, bool replace = false)
        {
            var j = Job(slug);
            if (j != null && j.running) return j;
            j = new PackJob(slug);
            jobs[slug] = j;
            // a cancelled install of this slug may still be using its temp folders: start once it has stopped
            var prev = stopping.TryGetValue(Stopping(slug), out var t) ? t : Task.CompletedTask;
            j.task = Task.Run(async () => { await prev.ConfigureAwait(false); await Run(j, replace).ConfigureAwait(false); });
            return j;
        }

        /// <summary>stop a download; its job goes</summary>
        public void Cancel(string slug)
        {
            if (!jobs.TryRemove(slug, out var j)) return;
            j.cancel.Cancel();
            stopping[Stopping(slug)] = j.task;
        }

        /// <summary>stop every download (the scene is going)</summary>
        public void CancelAll()
        {
            foreach (var slug in jobs.Keys.ToList()) Cancel(slug);
        }

        string Stopping(string slug) => Path.GetFullPath(Path.Combine(installDir, slug));

        async Task Run(PackJob j, bool replace)
        {
            try
            {
                Catalog cat;
                try { catalog = cat = await Catalog.Read(http, catalogSrc, j.cancel.Token).ConfigureAwait(false); }
                catch (Exception e) when (!j.cancel.IsCancellationRequested) { j.waitCatalog = true; throw new IOException($"catalog: {e.Message}", e); }
                CatalogEntry entry;
                try { entry = cat.Find(j.slug, formats); }
                catch (KeyNotFoundException) { j.waitCatalog = true; throw; }
                await PackInstall.Install(entry, installDir, http, formats, replace, j.Report, j.cancel.Token,
                    () => riding == j.slug).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (j.cancel.IsCancellationRequested) { j.phase = "cancelled"; }
            catch (Exception e)
            {
                j.local = (e as LocalPackException)?.local;
                j.error = e.Message;
                j.phase = "error";
            }
        }
    }
}

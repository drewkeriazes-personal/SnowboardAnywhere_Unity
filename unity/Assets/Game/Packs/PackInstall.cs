using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using SnowboardAnywhere.Pack;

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

    /// <summary>what an install leaves beside the files (a pack's .catalog.json, the music's .bundle.json): the release they came from</summary>
    [JsonObject(NamingStrategyType = typeof(CamelCaseNamingStrategy), ItemNullValueHandling = NullValueHandling.Include)]
    sealed class InstallMark
    {
        public int Version { get; set; }
        public string Sha256 { get; set; }
        public string Build { get; set; }
        public string Url { get; set; }
        public string Installed { get; set; }
        public string Status { get; set; }
    }

    /// <summary>the head of a pack's meta.json; <see cref="PackMeta"/> refuses a format this game does not read, which a scan must list</summary>
    sealed class MetaHead
    {
        public string Slug { get; set; }
        public string Name { get; set; }
        public string Build { get; set; }
        public int FormatVersion { get; set; }
    }

    /// <summary>BUG-140: a pack this game did not install is in the way (local: "built" or "copy"); Replace (force) deletes it</summary>
    public sealed class LocalPackException : Exception
    {
        public readonly string local;
        public LocalPackException(string local, string message) : base(message) { this.local = local; }
    }

    /// <summary>wait: unpacked, and held while the pack it replaces is being ridden</summary>
    public enum Phase { download, unzip, wait, done }

    /// <summary>
    /// FEAT-457 (U-74): TS tools/get_pack.mjs getPack in C#. Download a catalog pack's release zip, check its sha256, unzip it
    /// next to the pack folder, check its meta.json (slug and the game's format), write the `.catalog.json` marker and swap
    /// it in for the old pack, which comes back if the swap fails. A pack with no marker (built here, or a TS `--from`
    /// copy) is replaced only with `force`. `cancel` stops it at any point before the swap and leaves the old pack as it was.
    /// </summary>
    public static class PackInstall
    {
        public const string MARKER = ".catalog.json", FROM_MARKER = ".from.json";
        const int HoldPollMs = 200;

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
            var meta = GameJson.ReadFile<MetaHead>(Path.Combine(dir, "meta.json"));
            if (meta == null) return null;
            var mark = GameJson.ReadFile<InstallMark>(Path.Combine(dir, MARKER));
            string slug = Path.GetFileName(dir);
            return new LocalPack
            {
                slug = slug, dir = dir, name = meta.Name ?? slug, build = meta.Build, formatVersion = meta.FormatVersion,
                version = mark?.Version, status = mark?.Status,
                copy = File.Exists(Path.Combine(dir, FROM_MARKER)),
            };
        }

        /// <summary>
        /// install `e` into packsDir/&lt;slug&gt; if this game reads its format; progress(phase, received, total); true when
        /// that release was there already. While `held` says so the unpacked pack waits beside the old one, whose files the
        /// ride is still reading.
        /// </summary>
        public static async Task<bool> Install(CatalogEntry e, string packsDir, HttpClient http, PackFormats formats, bool force,
            Action<Phase, long, long> progress, CancellationToken cancel, Func<bool> held = null)
        {
            string slug = e.slug;
            if (slug == null || !Catalog.SLUG.IsMatch(slug)) throw new ArgumentException($"not a resort slug: {slug}");
            string problem = Catalog.FormatProblem(e, formats);
            if (problem != null) throw new InvalidOperationException(problem);
            string dest = Path.Combine(packsDir, slug), old = Path.Combine(packsDir, $".{slug}.old");
            // a run killed between the swap's two renames left the pack only as .<slug>.old
            if (Directory.Exists(old) && !Directory.Exists(dest)) Directory.Move(old, dest);
            if (Directory.Exists(dest))
            {
                var mark = GameJson.ReadFile<InstallMark>(Path.Combine(dest, MARKER));
                if (mark != null && mark.Sha256 == e.pack.sha256 && File.Exists(Path.Combine(dest, "meta.json")))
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
                long total = e.pack.bytes;
                await ReleaseZip.Download(e.pack.url, e.pack.sha256, total, zip, http, progress, cancel).ConfigureAwait(false);
                long received = new FileInfo(zip).Length;
                progress(Phase.unzip, received, total);
                ReleaseZip.Unzip(zip, incoming, cancel);
                var meta = GameJson.ReadFile<MetaHead>(Path.Combine(incoming, "meta.json")) ?? throw new InvalidDataException("the zip has no meta.json");
                if (meta.Slug != slug) throw new InvalidDataException($"the zip is the {meta.Slug} pack, not {slug}");
                int f = meta.FormatVersion;
                if (!formats.Reads(f)) throw new InvalidDataException($"the zip's meta.json is format {f}, this game reads {formats}");
                File.WriteAllText(Path.Combine(incoming, MARKER), GameJson.Write(new InstallMark
                {
                    Version = e.pack.version, Sha256 = e.pack.sha256, Build = meta.Build, Url = e.pack.url,
                    Installed = DateTime.UtcNow.ToString("o"), Status = e.status,
                }));
                while (held != null && held())
                {
                    progress(Phase.wait, received, total);
                    await Task.Delay(HoldPollMs, cancel).ConfigureAwait(false);
                }
                cancel.ThrowIfCancellationRequested();
                await ReleaseZip.SwapIn(incoming, dest, old).ConfigureAwait(false);
                progress(Phase.done, received, total);
                return false;
            }
            finally
            {
                try { File.Delete(zip); } catch (IOException) { }
                try { if (Directory.Exists(incoming)) Directory.Delete(incoming, true); } catch (IOException) { }
            }
        }
    }
}

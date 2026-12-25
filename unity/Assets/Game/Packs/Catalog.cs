using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>one published pack (catalog.json resorts[].pack, MapPacker pipeline/publish_pack.py catalog_entry)</summary>
    public sealed class CatalogPack
    {
        public int version, formatVersion;
        public long bytes;
        public string build, sha256, url;
    }

    public sealed class CatalogEntry
    {
        public string slug, name, status;
        public CatalogPack pack;
    }

    /// <summary>
    /// FEAT-457 (U-74): the published packs' catalog.json, as TS tools/get_pack.mjs reads it. `resorts` is what the picker lists;
    /// `test` holds the test packs (synth), one entry per pack format, which the picker never shows (FEAT-241).
    /// </summary>
    public sealed class Catalog
    {
        /// <summary>
        /// the public releases repo: MapPacker mirrors every published pack and the catalog there, so the game keeps its
        /// resorts if MapPacker goes private
        /// </summary>
        public const string RESORTS_REPO = "drewkeriazes/releases";
        /// <summary>the catalog's path in <see cref="RESORTS_REPO"/>, which holds other apps' downloads too</summary>
        public const string CATALOG_PATH = "snowboardanywhere/catalog.json";
        /// <summary>the raw file on main: the fallback (GitHub's CDN caches it for 5 minutes)</summary>
        public const string RAW_URL = "https://raw.githubusercontent.com/" + RESORTS_REPO + "/main/" + CATALOG_PATH;
        /// <summary>BUG-096: the same file through the contents API, which reads main as it is now</summary>
        public const string API_URL = "https://api.github.com/repos/" + RESORTS_REPO + "/contents/" + CATALOG_PATH;
        public static readonly Regex SLUG = new Regex("^[a-z0-9][a-z0-9_-]*$");
        public int formatVersion;
        public readonly List<CatalogEntry> resorts = new List<CatalogEntry>(), test = new List<CatalogEntry>();

        public static Catalog Parse(string json)
        {
            var o = Json.Parse(json) as Dictionary<string, object> ?? throw new FormatException("catalog: not a JSON object");
            if (!(o.TryGetValue("resorts", out var rs) && rs is List<object>)) throw new FormatException("catalog: no resorts list");
            var c = new Catalog { formatVersion = (int)JsonText.Num(o, "formatVersion") };
            Entries(rs, c.resorts);
            if (o.TryGetValue("test", out var ts)) Entries(ts, c.test);
            return c;
        }

        static void Entries(object list, List<CatalogEntry> into)
        {
            if (!(list is List<object> a)) return;
            foreach (var x in a)
            {
                if (!(x is Dictionary<string, object> e)) continue;
                var p = e.TryGetValue("pack", out var po) ? po as Dictionary<string, object> : null;
                into.Add(new CatalogEntry
                {
                    slug = JsonText.Str(e, "slug"), name = JsonText.Str(e, "name"), status = JsonText.Str(e, "status"),
                    pack = p == null ? null : new CatalogPack
                    {
                        version = (int)JsonText.Num(p, "version"), formatVersion = (int)JsonText.Num(p, "formatVersion"),
                        bytes = (long)JsonText.Num(p, "bytes"), build = JsonText.Str(p, "build"), sha256 = JsonText.Str(p, "sha256"), url = JsonText.Str(p, "url"),
                    },
                });
            }
        }

        /// <summary>the published packs of `slug`: a resort's, then a test pack's</summary>
        public List<CatalogEntry> Of(string slug) => resorts.Concat(test).Where(e => e.slug == slug && e.pack != null).ToList();

        /// <summary>
        /// The entry for `slug`: a resort, else a test pack. Of several, the newest format this game reads, else the first
        /// (which <see cref="FormatProblem"/> then explains). Throws when the catalog has none.
        /// </summary>
        public CatalogEntry Find(string slug, PackFormats formats)
        {
            var all = Of(slug);
            string published = string.Join(", ", resorts.ConvertAll(r => r.slug));
            return Newest(all, formats) ?? all.FirstOrDefault()
                ?? throw new KeyNotFoundException($"{slug} is not in the catalog (published: {published})");
        }

        /// <summary>of <paramref name="entries"/>, the one in the newest format this game reads (the first of equals), or null</summary>
        public static CatalogEntry Newest(IEnumerable<CatalogEntry> entries, PackFormats formats) => entries
            .Where(e => e.pack != null && formats.Reads(e.pack.formatVersion))
            .OrderByDescending(e => e.pack.formatVersion) // stable: the first of equals stays first
            .FirstOrDefault();

        /// <summary>why this game can't install the entry, or null</summary>
        public static string FormatProblem(CatalogEntry e, PackFormats formats)
        {
            int f = e.pack?.formatVersion ?? 0;
            if (f < formats.Lowest)
                return $"the published {e.slug} pack is format {f}, this game reads {formats}: it needs a rebuild and a new release";
            if (f > formats.Newest) return $"the published {e.slug} pack is format {f}, newer than this game's {formats}: update the game";
            return null;
        }

        /// <summary>
        /// catalog.json through the contents API (BUG-096: a pack published a minute ago is in it), else the raw URL;
        /// `src` (a URL) instead when given. 10 s per read.
        /// </summary>
        public static async Task<Catalog> Read(HttpClient http, string src = null, CancellationToken ct = default)
        {
            async Task<Catalog> read(string url, bool api)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(10000);
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", "SnowboardAnywhere-unity");
                if (api)
                {
                    req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github.raw");
                    req.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
                }
                using var r = await http.SendAsync(req, cts.Token).ConfigureAwait(false);
                if (!r.IsSuccessStatusCode) throw new HttpRequestException($"catalog: HTTP {(int)r.StatusCode} from {url}");
                return Parse(await r.Content.ReadAsStringAsync().ConfigureAwait(false));
            }
            if (!string.IsNullOrEmpty(src)) return await read(src, false).ConfigureAwait(false);
            try { return await read(API_URL, true).ConfigureAwait(false); }
            catch (Exception) when (!ct.IsCancellationRequested) { return await read(RAW_URL, false).ConfigureAwait(false); }
        }
    }
}

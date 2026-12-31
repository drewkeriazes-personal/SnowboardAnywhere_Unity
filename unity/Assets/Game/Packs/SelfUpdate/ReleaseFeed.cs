using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>a release newer than the installed game, and this platform's zip in it</summary>
    public sealed class NewRelease
    {
        public string Version { get; }
        /// <summary>the zip's name, and with no ending the one folder inside it</summary>
        public string ZipName => Top + ".zip";
        public string Top { get; }
        public long Bytes { get; }

        public NewRelease(string version, string top, long bytes)
        {
            Version = version;
            Top = top;
            Bytes = bytes;
        }
    }

    /// <summary>
    /// The game's own releases on GitHub. The answer gives only a version and a size: every address asked is built here,
    /// from the version. A copy already installed asks these addresses for good, so moving the releases needs a release
    /// that asks the new place first.
    /// </summary>
    public sealed class ReleaseFeed
    {
        const string Repo = "drewkeriazes-personal/SnowboardAnywhere_Unity";
        const string SumsName = "SHA256SUMS.txt";
        static readonly Regex VersionForm = new Regex(@"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z");
        static readonly Regex Sum = new Regex(@"\A([0-9a-f]{64}) [ *](.+)\z");

        readonly string _latest, _downloads, _platform;
        readonly HttpClient _http;

        ReleaseFeed(string latest, string downloads, string platform, HttpMessageHandler inner, Func<Uri, bool> trusted)
        {
            _latest = latest;
            _downloads = downloads;
            _platform = platform;
            _http = new HttpClient(new TrustedRedirects(inner, trusted));
            // GitHub's API refuses a request without one
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "SnowboardAnywhere-unity");
        }

        /// <summary><paramref name="platform"/>: win or mac, as the zips are named</summary>
        public static ReleaseFeed GitHub(string platform, HttpMessageHandler inner = null) => new ReleaseFeed(
            $"https://api.github.com/repos/{Repo}/releases/latest", $"https://github.com/{Repo}/releases/download/", platform,
            inner ?? NoRedirects(), OnGitHub);

        /// <summary>a stand-in on this PC, for a build made to test the updater (tools/release/update_e2e.mjs)</summary>
        public static ReleaseFeed Local(string platform, int port) => new ReleaseFeed(
            $"http://127.0.0.1:{port}/latest", $"http://127.0.0.1:{port}/download/", platform,
            NoRedirects(), u => u.Host == "127.0.0.1" && u.Port == port);

        static HttpMessageHandler NoRedirects() => new HttpClientHandler { AllowAutoRedirect = false };

        static bool OnGitHub(Uri u) => u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort
            && (u.Host == "github.com" || u.Host == "api.github.com"
                || u.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal));

        sealed class Latest
        {
            [JsonProperty("tag_name")] public string TagName { get; set; }
            public List<Asset> Assets { get; set; }
        }

        sealed class Asset
        {
            public string Name { get; set; }
            public long Size { get; set; }
        }

        /// <summary>
        /// The latest release when it is newer than <paramref name="installed"/> and holds this platform's zip, else null.
        /// Throws after <paramref name="capMs"/> in all, a name lookup that ignores its cancel included.
        /// </summary>
        public async Task<NewRelease> Newer(string installed, int capMs)
        {
            using var stop = new CancellationTokenSource();
            var asked = Task.Run(() => Text(_latest, stop.Token));
            if (await Task.WhenAny(asked, Task.Delay(capMs)).ConfigureAwait(false) != asked)
            {
                stop.Cancel();
                _ = asked.ContinueWith(t => t.Exception, TaskScheduler.Default); // seen, so it is never an unobserved one
                throw new TimeoutException($"no answer in {capMs} ms");
            }
            var latest = GameJson.Read<Latest>(await asked.ConfigureAwait(false));
            if (!IsNewer(latest?.TagName, installed)) return null;
            string top = $"SnowboardAnywhere-Unity-{latest.TagName}-{_platform}";
            var zip = latest.Assets?.FirstOrDefault(a => a.Name == top + ".zip");
            return zip == null ? null : new NewRelease(latest.TagName, top, zip.Size);
        }

        /// <summary>X.Y.Z above X.Y.Z by number; false when either is anything else</summary>
        public static bool IsNewer(string tag, string installed) => VersionForm.IsMatch(tag ?? "") && VersionForm.IsMatch(installed ?? "")
            && Version.Parse(tag) > Version.Parse(installed);

        /// <summary>
        /// The release's zip in <paramref name="dir"/>, its sha256 the one in the release's sums. One already there from a
        /// swap that failed is used again when it matches; a download that fails leaves no file.
        /// </summary>
        public async Task<string> Download(NewRelease release, string dir, Action<long> received, CancellationToken cancel)
        {
            string from = _downloads + release.Version + "/", zip = Path.Combine(dir, release.ZipName);
            string sha = SumOf(await Text(from + SumsName, cancel).ConfigureAwait(false), release.ZipName);
            try
            {
                if (File.Exists(zip))
                {
                    try
                    {
                        await ReleaseZip.Download(zip, sha, release.Bytes, zip + ".kept", _http, (p, got, all) => { }, cancel)
                            .ConfigureAwait(false);
                        return zip;
                    }
                    catch (InvalidDataException) { }
                    finally { File.Delete(zip + ".kept"); }
                }
                await ReleaseZip.Download(from + release.ZipName, sha, release.Bytes, zip, _http, (p, got, all) => received(got), cancel)
                    .ConfigureAwait(false);
                return zip;
            }
            catch
            {
                File.Delete(zip);
                throw;
            }
        }

        static string SumOf(string sums, string name)
        {
            foreach (string line in sums.Split('\n'))
                if (Sum.Match(line.TrimEnd('\r')) is { Success: true } m && m.Groups[2].Value == name) return m.Groups[1].Value;
            throw new InvalidDataException($"{SumsName} has no line for {name}");
        }

        async Task<string> Text(string url, CancellationToken cancel)
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            stop.CancelAfter(15000);
            using var answer = await _http.GetAsync(url, stop.Token).ConfigureAwait(false);
            if (!answer.IsSuccessStatusCode) throw new HttpRequestException($"HTTP {(int)answer.StatusCode} from {url}");
            return await answer.Content.ReadAsStringAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Follows redirects itself, so that every hop, not only the first address, is one of the trusted ones.</summary>
    sealed class TrustedRedirects : DelegatingHandler
    {
        const int MaxHops = 5;
        readonly Func<Uri, bool> _trusted;

        public TrustedRedirects(HttpMessageHandler inner, Func<Uri, bool> trusted) : base(inner) { _trusted = trusted; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var ask = request;
            for (int hop = 0; hop < MaxHops; hop++)
            {
                if (!_trusted(ask.RequestUri))
                    throw new HttpRequestException($"not a release address: {ask.RequestUri.GetLeftPart(UriPartial.Path)}");
                var answer = await base.SendAsync(ask, cancel).ConfigureAwait(false);
                var next = answer.Headers.Location;
                if (!IsRedirect(answer.StatusCode) || next == null) return answer;
                answer.Dispose();
                ask = new HttpRequestMessage(HttpMethod.Get, new Uri(ask.RequestUri, next));
                foreach (var header in request.Headers) ask.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
            throw new HttpRequestException($"more than {MaxHops} redirects");
        }

        static bool IsRedirect(HttpStatusCode code) => code == HttpStatusCode.MovedPermanently || code == HttpStatusCode.Found
            || code == HttpStatusCode.SeeOther || code == HttpStatusCode.TemporaryRedirect || (int)code == 308;
    }
}

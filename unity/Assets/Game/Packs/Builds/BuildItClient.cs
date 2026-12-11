using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Game.Accounts;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>One ski area found by MapPacker's <c>resort.py search --json</c>.</summary>
    public sealed class SearchMatch
    {
        [JsonProperty("slug")] public string Slug { get; set; }
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("osm_id")] public string OsmId { get; set; }
        [JsonProperty("region")] public string Region { get; set; }
        [JsonProperty("country")] public string Country { get; set; }
        [JsonProperty("runs")] public int Runs { get; set; }
        [JsonProperty("lifts")] public int Lifts { get; set; }
    }

    /// <summary>Every answer of the service carries <c>error</c> when it refuses or fails.</summary>
    public class ServiceAnswer
    {
        [JsonProperty("error")] public string Error { get; set; }
    }

    public sealed class SearchAnswer : ServiceAnswer
    {
        [JsonProperty("matches")] public List<SearchMatch> Matches { get; set; }
        /// <summary>How many matches the search left out as unbuildable.</summary>
        [JsonProperty("skipped")] public double? Skipped { get; set; }
        [JsonProperty("closest")] public List<string> Closest { get; set; }
    }

    public sealed class BuildsAnswer : ServiceAnswer
    {
        [JsonProperty("builds")] public List<JToken> Raw { get; set; }

        /// <summary>The entries that read as builds; one the game can't read is left out, not a failed answer.</summary>
        public List<BuildInfo> Builds() => Raw?.Select(Read).Where(b => b != null && b.HasWebLinks).ToList();

        static BuildInfo Read(JToken token)
        {
            try { return token.ToObject<BuildInfo>(); }
            catch (JsonException) { return null; }
        }
    }

    /// <summary>
    /// The game's side of the Build it companion service (dotnet/SnowboardAnywhere.BuildIt): the maintainer's resort
    /// search, Build it and the builds list, each with the account's ID token as the Bearer token.
    /// </summary>
    public sealed class BuildItClient
    {
        /// <summary>Where the service listens unless <c>SBA_BUILDIT_URL</c> names another address.</summary>
        public const string DefaultUrl = "http://127.0.0.1:5246/";

        readonly HttpClient _http;
        readonly Uri _base;

        public BuildItClient(HttpClient http, string url = null)
        {
            _http = http;
            _base = new Uri(string.IsNullOrWhiteSpace(url) ? DefaultUrl : url.Trim().TrimEnd('/') + "/");
        }

        public Task<RestReply<BuildsAnswer>> Builds(string token) => Send<BuildsAnswer>(HttpMethod.Get, "builds", token);

        public Task<RestReply<SearchAnswer>> Search(string token, string query) =>
            Send<SearchAnswer>(HttpMethod.Get, "search?q=" + Uri.EscapeDataString(query), token);

        /// <summary>Starts MapPacker's build-pack workflow for the match: 202 started, 409 started a moment ago.</summary>
        public Task<RestReply<ServiceAnswer>> Build(string token, SearchMatch match) =>
            Send<ServiceAnswer>(HttpMethod.Post, "build", token,
                Rest.Json(new { slug = match.Slug, name = match.Name, osm_id = match.OsmId }));

        Task<RestReply<T>> Send<T>(HttpMethod method, string route, string token, HttpContent body = null) where T : class
        {
            var request = new HttpRequestMessage(method, new Uri(_base, "api/resorts/" + route)) { Content = body };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return Rest.Send<T>(_http, request);
        }
    }
}

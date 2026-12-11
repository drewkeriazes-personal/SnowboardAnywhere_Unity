using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Game.Accounts
{
    /// <summary>An HTTP answer. Status 0 means no answer came (offline, refused, timed out) and Error says why;
    /// Body is null when the text is not T's JSON.</summary>
    public sealed class RestReply<T> where T : class
    {
        public int Status { get; }
        public T Body { get; }
        public string Error { get; }
        public bool Ok => Status >= 200 && Status < 300 && Body != null;

        public RestReply(int status, T body, string error = "")
        {
            Status = status;
            Body = body;
            Error = error;
        }
    }

    /// <summary>JSON over HTTP into typed classes, shared by Firebase, GitHub and the Build it service.</summary>
    public static class Rest
    {
        /// <summary>Dates stay the strings the server sent, and unset fields are left out of what is written.</summary>
        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            DateParseHandling = DateParseHandling.None,
            NullValueHandling = NullValueHandling.Ignore,
        };

        /// <summary>The text as T, or null when it is not T's JSON (empty, malformed, another shape).</summary>
        public static T Parse<T>(string text) where T : class
        {
            try { return JsonConvert.DeserializeObject<T>(text ?? "", Settings); }
            catch (JsonException) { return null; }
        }

        public static string Write(object value) => JsonConvert.SerializeObject(value, Settings);

        public static StringContent Json(object value) => new StringContent(Write(value), Encoding.UTF8, "application/json");

        /// <summary>Sends the request and reads the answer as T. Never throws for a connection that failed.</summary>
        public static async Task<RestReply<T>> Send<T>(HttpClient http, HttpRequestMessage request) where T : class
        {
            request.Headers.Accept.ParseAdd("application/json");
            try
            {
                using (var response = await http.SendAsync(request))
                {
                    string text = await response.Content.ReadAsStringAsync();
                    return new RestReply<T>((int)response.StatusCode, Parse<T>(text));
                }
            }
            catch (HttpRequestException e) { return new RestReply<T>(0, null, e.Message); }
            // HttpClient's timeout
            catch (TaskCanceledException e) { return new RestReply<T>(0, null, e.Message); }
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Tests
{
    /// <summary>
    /// A fixture as plain objects to compare with: Dictionary&lt;string, object&gt;, List&lt;object&gt;, double, string, bool, null.
    /// The dotnet tests' own is dotnet/SnowboardAnywhere.Pack.Tests/FixtureJson.cs.
    /// </summary>
    public static class FixtureJson
    {
        /// <summary>the JSON object in the file</summary>
        public static Dictionary<string, object> File(string path) =>
            Plain(GameJson.Parse(System.IO.File.ReadAllText(path))) as Dictionary<string, object>
            ?? throw new InvalidDataException($"{path}: not a JSON object");

        static object Plain(JToken token) => token switch
        {
            JObject o => o.Properties().ToDictionary(p => p.Name, p => Plain(p.Value)),
            JArray a => a.Select(Plain).ToList(),
            _ => GameJson.Num(token) ?? (token as JValue)?.Value,
        };
    }
}

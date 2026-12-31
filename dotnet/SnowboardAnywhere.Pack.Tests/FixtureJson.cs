using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SnowboardAnywhere.Tests
{
    /// <summary>
    /// A fixture as plain objects to compare with: Dictionary&lt;string, object&gt;, List&lt;object&gt;, double, string, bool, null.
    /// System.Text.Json and not Newtonsoft, which drops the sign of the -0 the mogul traces hold. The Unity tests' own is
    /// unity/Assets/Game/Tests/FixtureJson.cs.
    /// </summary>
    public static class FixtureJson
    {
        public static object Parse(string text)
        {
            using var doc = JsonDocument.Parse(text);
            return Plain(doc.RootElement);
        }

        /// <summary>the JSON object in the file</summary>
        public static Dictionary<string, object> File(string path) => (Dictionary<string, object>)Parse(System.IO.File.ReadAllText(path));

        static object Plain(JsonElement e) => e.ValueKind switch
        {
            JsonValueKind.Object => Fields(e),
            JsonValueKind.Array => e.EnumerateArray().Select(Plain).ToList(),
            JsonValueKind.Number => e.GetDouble(),
            JsonValueKind.String => Text(e),
            JsonValueKind.Null => null,
            _ => e.GetBoolean(),
        };

        /// <summary>GetString refuses half of a surrogate pair, which the string hash fixtures hold as JavaScript does</summary>
        static string Text(JsonElement e)
        {
            string raw = e.GetRawText();
            return raw.Contains("\\u") ? Regex.Unescape(raw.Substring(1, raw.Length - 2)) : e.GetString();
        }

        static Dictionary<string, object> Fields(JsonElement e)
        {
            var fields = new Dictionary<string, object>();
            foreach (var p in e.EnumerateObject()) fields[p.Name] = Plain(p.Value);
            return fields;
        }
    }
}

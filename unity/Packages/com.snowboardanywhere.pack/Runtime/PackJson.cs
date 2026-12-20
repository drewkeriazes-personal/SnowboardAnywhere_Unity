using System;
using System.Globalization;
using Newtonsoft.Json;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// How the pack's JSON files (meta.json, features.json, treeLines.json) read into their typed classes. Keys a class
    /// does not name are ignored, so a newer pack's extra keys (FEAT-389's `buildStages`) read as before.
    /// </summary>
    static class PackJson
    {
        internal static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            // an explicit null keeps the member's default (0, an empty list), as a missing key does
            NullValueHandling = NullValueHandling.Ignore,
            // a string read as a token (the landmarks) would otherwise turn into a date when it looks like one
            DateParseHandling = DateParseHandling.None,
            Converters = { new WholeNumber() },
        };

        /// <summary>the text as T; throws a JsonException naming the path for JSON that is malformed or of another shape</summary>
        internal static T Read<T>(string json) where T : class =>
            JsonConvert.DeserializeObject<T>(json, Settings) ?? throw new JsonSerializationException($"{typeof(T).Name}: no JSON value");

        /// <summary>
        /// An int member read from any JSON number, truncated toward zero. The pipeline is Python, which writes 16.0 for a
        /// float-typed count, and Newtonsoft refuses that for an int.
        /// </summary>
        sealed class WholeNumber : JsonConverter
        {
            public override bool CanConvert(Type objectType) => objectType == typeof(int) || objectType == typeof(int?);
            public override bool CanWrite => false;

            public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
            {
                if (reader.TokenType == JsonToken.Null) return objectType == typeof(int?) ? null : (object)0;
                return (int)Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture);
            }

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();
        }
    }
}

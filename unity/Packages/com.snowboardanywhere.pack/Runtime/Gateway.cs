using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// FEAT-243: one well-formed gateway from meta.landmarks (MapPacker pipeline/pack_content.py, from
    /// resorts/&lt;slug&gt;/landmarks.json): a timber arch riders pass under. Port of game/src/world/Landmarks.ts packLandmarks.
    /// </summary>
    public sealed class Gateway
    {
        public string Id, Name, Text, Source;
        /// <summary>pack metres of the arch's centre; the direction riders pass through it (degrees clockwise from north)</summary>
        public double X, Y, Heading;
        /// <summary>distance between the post centres, and the lower rail's underside above the snow (m)</summary>
        public double Span, Clearance;
        /// <summary>the small two-line block at the board's right end, or null; an item that is not a string is null</summary>
        public string[] Sub;
        /// <summary>the resort's default start is just uphill of it (the pipeline resolves it into meta.start)</summary>
        public bool Start;

        /// <summary>
        /// The gateways TS keeps: an object with kind "gateway", a string name and text, and finite numbers for x, y,
        /// heading, span and clearance. Anything else in the list is skipped, never a failed pack, and a list that is
        /// not an array is none. The other fields are only typed: a bad sub or start never drops a gateway.
        /// </summary>
        internal static Gateway From(JToken t)
        {
            if (!(t is JObject o) || Str(o, "kind") != "gateway") return null;
            string name = Str(o, "name"), text = Str(o, "text");
            double? x = Finite(o, "x"), y = Finite(o, "y"), heading = Finite(o, "heading"), span = Finite(o, "span"),
                clearance = Finite(o, "clearance");
            if (name == null || text == null || x == null || y == null || heading == null || span == null || clearance == null) return null;
            return new Gateway
            {
                Id = Str(o, "id"), Name = name, Text = text, Source = Str(o, "source"),
                X = x.Value, Y = y.Value, Heading = heading.Value, Span = span.Value, Clearance = clearance.Value,
                Sub = o["sub"] is JArray sub ? sub.Select(s => s.Type == JTokenType.String ? (string)s : null).ToArray() : null,
                Start = o["start"]?.Type == JTokenType.Boolean && (bool)o["start"],
            };
        }

        // TS typeof v === 'string', and typeof v === 'number' && Number.isFinite(v): a numeric string is not a number
        static string Str(JObject o, string key) => o[key]?.Type == JTokenType.String ? (string)o[key] : null;

        static double? Finite(JObject o, string key)
        {
            var t = o[key];
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return null;
            double v = (double)t;
            return double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : v;
        }

        /// <summary>meta.landmarks as its well-formed gateways</summary>
        internal sealed class ListConverter : JsonConverter
        {
            public override bool CanConvert(Type objectType) => objectType == typeof(IReadOnlyList<Gateway>);
            public override bool CanWrite => false;

            public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer) =>
                JToken.ReadFrom(reader) is JArray a ? a.Select(From).Where(g => g != null).ToArray() : new Gateway[0];

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();
        }
    }
}

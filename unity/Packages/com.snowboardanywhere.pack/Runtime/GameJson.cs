using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// How the game's own JSON (settings, saves, the catalog, the menu's shots, pose lists) reads and writes. These files
    /// come from a browser, another version or a hand edit, so a value of the wrong kind is left out and its member keeps
    /// its default, and text is written as JavaScript's JSON.stringify writes it. A pack's files read through
    /// <see cref="PackJson"/>, where a wrong kind is an error.
    /// </summary>
    public static class GameJson
    {
        static readonly JsonSerializer Serializer = Create();

        static JsonSerializer Create()
        {
            var s = JsonSerializer.Create(new JsonSerializerSettings
            {
                NullValueHandling = NullValueHandling.Ignore, // a null keeps the member's default, as a missing key does
                ObjectCreationHandling = ObjectCreationHandling.Replace, // a saved list replaces the default one, never adds to it
                DateParseHandling = DateParseHandling.None,
                Converters = { new SameKind() },
            });
            // only shapes fail here: Parse has already refused text that is not JSON
            s.Error += (_, e) => e.ErrorContext.Handled = true;
            return s;
        }

        /// <summary>the text's JSON, or null for none: no text, not JSON (cut short included) or a JSON null</summary>
        public static JToken Parse(string text)
        {
            if (text == null) return null;
            try
            {
                using var reader = new JsonTextReader(new StringReader(text)) { DateParseHandling = DateParseHandling.None };
                var token = JToken.ReadFrom(reader);
                while (reader.Read())
                    if (reader.TokenType != JsonToken.Comment) return null;
                return token.Type == JTokenType.Null ? null : token;
            }
            catch (JsonException) { return null; }
        }

        /// <summary>the text as T, or null when it is not JSON or not of T's shape</summary>
        public static T Read<T>(string text) where T : class => To<T>(Parse(text));

        /// <summary>the file as T, or null when it is missing, unreadable, not JSON or not of T's shape</summary>
        public static T ReadFile<T>(string path) where T : class
        {
            try { return File.Exists(path) ? Read<T>(File.ReadAllText(path)) : null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        /// <summary>the value as T, or null when it is not of T's shape</summary>
        public static T To<T>(JToken token) where T : class => token?.ToObject<T>(Serializer);

        /// <summary>what <paramref name="from"/> has over what <paramref name="onto"/> holds (TS's { ...defaults, ...raw })</summary>
        public static void Fill(JObject from, object onto)
        {
            using var reader = from.CreateReader();
            Serializer.Populate(reader, onto);
        }

        /// <summary>the value when it is a JSON number, else null</summary>
        public static double? Num(JToken token) => token is JValue v && IsNumber(v.Value) ? ToDouble(v.Value) : (double?)null;

        /// <summary>the value when it is a JSON string, else null</summary>
        public static string Str(JToken token) => (token as JValue)?.Value as string;

        /// <summary>JSON.stringify of a typed object or a token, each number to <paramref name="places"/> decimals when given</summary>
        public static string Write(object value, int? places = null)
        {
            var text = new StringWriter(CultureInfo.InvariantCulture);
            using (var writer = new JsWriter(text, places)) Serializer.Serialize(writer, value);
            return text.ToString();
        }

        /// <summary>the contract the names of <paramref name="type"/>'s saved members come from</summary>
        public static JsonObjectContract Contract(Type type) =>
            (JsonObjectContract)Serializer.ContractResolver.ResolveContract(type);

        static bool IsNumber(object v) => v is double || v is long || v is int || v is BigInteger;

        /// <summary>a whole number past long reads as a BigInteger, which Convert refuses and a cast rounds down</summary>
        static double ToDouble(object v) => v is BigInteger big
            ? double.Parse(big.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)
            : Convert.ToDouble(v, CultureInfo.InvariantCulture);

        /// <summary>a number as JavaScript writes it (ECMAScript Number::toString), "null" when it is not finite</summary>
        public static string Number(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "null";
            if (v == 0) return "0";
            // the shortest digits that read back the same (R gives them), placed by JavaScript's rules
            string r = Math.Abs(v).ToString("R", CultureInfo.InvariantCulture);
            int e = r.IndexOf('E');
            string mantissa = e < 0 ? r : r.Substring(0, e);
            int exponent = e < 0 ? 0 : int.Parse(r.Substring(e + 1), CultureInfo.InvariantCulture);
            int dot = mantissa.IndexOf('.');
            string all = dot < 0 ? mantissa : mantissa.Remove(dot, 1), digits = all.TrimStart('0');
            int n = (dot < 0 ? mantissa.Length : dot) + exponent - (all.Length - digits.Length); // the decimal point sits after n digits
            digits = digits.TrimEnd('0');
            int k = digits.Length;
            string sign = v < 0 ? "-" : "";
            if (k <= n && n <= 21) return sign + digits + new string('0', n - k);
            if (0 < n && n <= 21) return sign + digits.Substring(0, n) + "." + digits.Substring(n);
            if (-6 < n && n <= 0) return sign + "0." + new string('0', -n) + digits;
            string m = k == 1 ? digits : digits.Substring(0, 1) + "." + digits.Substring(1);
            return sign + m + "e" + (n - 1 < 0 ? "-" : "+") + Math.Abs(n - 1).ToString(CultureInfo.InvariantCulture);
        }

        sealed class JsWriter : JsonTextWriter
        {
            readonly int? _places;

            public JsWriter(TextWriter to, int? places) : base(to) => _places = places;

            public override void WriteValue(double value) =>
                WriteRawValue(Number(_places is int p ? Math.Round(value, p, MidpointRounding.AwayFromZero) : value));

            public override void WriteValue(double? value)
            {
                if (value is double v) WriteValue(v);
                else WriteNull();
            }
        }

        /// <summary>
        /// A plain member takes only a value of its own kind: Newtonsoft alone reads "12" as 12 and 1 as true. An int takes
        /// any number, cut toward zero; an object member takes a string or a number (as double).
        /// </summary>
        sealed class SameKind : JsonConverter
        {
            public override bool CanWrite => false;

            public override bool CanConvert(Type type)
            {
                type = Nullable.GetUnderlyingType(type) ?? type;
                return type == typeof(double) || type == typeof(int) || type == typeof(long) || type == typeof(bool)
                    || type == typeof(string) || type == typeof(object);
            }

            public override object ReadJson(JsonReader reader, Type type, object existing, JsonSerializer serializer)
            {
                type = Nullable.GetUnderlyingType(type) ?? type;
                object v = reader.Value;
                bool any = type == typeof(object);
                if (IsNumber(v) && (any || type == typeof(double))) return ToDouble(v);
                if (IsNumber(v) && type == typeof(int)) return (int)ToDouble(v);
                if (IsNumber(v) && type == typeof(long)) return (long)ToDouble(v);
                if (v is bool && type == typeof(bool) || v is string && (any || type == typeof(string))) return v;
                throw new JsonSerializationException($"{reader.Path}: a {reader.TokenType}, not a {type.Name}");
            }

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => throw new NotSupportedException();
        }
    }
}

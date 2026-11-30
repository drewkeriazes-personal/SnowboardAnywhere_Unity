using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// U-27: where the gameplay sims keep their saves, in place of TS localStorage: the same keys (`ghost:&lt;slug&gt;:&lt;course&gt;:&lt;mode&gt;`,
    /// `outrun:&lt;slug&gt;:&lt;difficulty&gt;:&lt;escape&gt;`, `session-day`, `run-pbs`) holding the same JSON, so a TS save export reads
    /// straight in. U-28 implements it with files; the tests use MemorySaveStore. A null store keeps nothing, like
    /// localStorage blocked in private mode.
    /// </summary>
    public interface ISaveStore
    {
        /// <summary>the value, or null when the key has none</summary>
        string getItem(string key);
        void setItem(string key, string value);
        void removeItem(string key);
    }

    public sealed class MemorySaveStore : ISaveStore
    {
        public readonly Dictionary<string, string> items = new Dictionary<string, string>();
        public string getItem(string key) => items.TryGetValue(key, out var v) ? v : null;
        public void setItem(string key, string value) => items[key] = value;
        public void removeItem(string key) => items.Remove(key);
    }

    /// <summary>JSON.stringify for the saves: numbers as JS writes them (Number::toString), non-finite as null.</summary>
    public static class JsonOut
    {
        public static string num(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "null";
            if (v == 0) return "0";
            // ECMAScript Number::toString: the shortest round-trip digits (R gives them), placed by JS's rules
            string r = Math.Abs(v).ToString("R", CultureInfo.InvariantCulture);
            int e = r.IndexOf('E');
            string mant = e < 0 ? r : r.Substring(0, e);
            int exp = e < 0 ? 0 : int.Parse(r.Substring(e + 1), CultureInfo.InvariantCulture);
            int dot = mant.IndexOf('.');
            string all = dot < 0 ? mant : mant.Remove(dot, 1), digits = all.TrimStart('0');
            int n = (dot < 0 ? mant.Length : dot) + exp - (all.Length - digits.Length); // the decimal point sits after n digits
            digits = digits.TrimEnd('0');
            int k = digits.Length;
            string sign = v < 0 ? "-" : "";
            if (k <= n && n <= 21) return sign + digits + new string('0', n - k);
            if (0 < n && n <= 21) return sign + digits.Substring(0, n) + "." + digits.Substring(n);
            if (-6 < n && n <= 0) return sign + "0." + new string('0', -n) + digits;
            string m = k == 1 ? digits : digits.Substring(0, 1) + "." + digits.Substring(1);
            return sign + m + "e" + (n - 1 < 0 ? "-" : "+") + Math.Abs(n - 1).ToString(CultureInfo.InvariantCulture);
        }

        public static string str(string v)
        {
            if (v == null) return "null";
            var sb = new StringBuilder("\"");
            foreach (char c in v)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        /// <summary>{"k":v,...} from already written values</summary>
        public static string obj(params (string k, string v)[] fields)
        {
            var sb = new StringBuilder("{");
            for (int i = 0; i < fields.Length; i++) sb.Append(i > 0 ? "," : "").Append(str(fields[i].k)).Append(':').Append(fields[i].v);
            return sb.Append('}').ToString();
        }

        public static string arr(IEnumerable<string> items) => "[" + string.Join(",", items) + "]";

        /// <summary>U-28: JSON.stringify of a value as Pack.Json.Parse returns it (objects, lists, doubles, strings, bools, null)</summary>
        public static string value(object v)
        {
            switch (v)
            {
                case null: return "null";
                case bool b: return b ? "true" : "false";
                case double d: return num(d);
                case string s: return str(s);
                case List<object> a: return arr(a.Select(value));
                case Dictionary<string, object> o: return obj(o.Select(kv => (kv.Key, value(kv.Value))).ToArray());
                default: throw new ArgumentException($"not a JSON value: {v.GetType().Name}");
            }
        }

        /// <summary>the parsed JSON at `key`, or null when it is missing or not JSON</summary>
        public static object read(ISaveStore store, string key) => parse(store?.getItem(key));

        /// <summary>the parsed JSON, or null when `raw` is null or not JSON (cut short included)</summary>
        public static object parse(string raw)
        {
            if (raw == null) return null;
            try { return Pack.Json.Parse(raw); }
            catch (Exception e) when (e is FormatException || e is IndexOutOfRangeException) { return null; }
        }

        public static double numOr(Dictionary<string, object> o, string k, double fallback) =>
            o != null && o.TryGetValue(k, out var v) && v is double d ? d : fallback;
    }
}

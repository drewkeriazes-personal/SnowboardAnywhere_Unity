using System;
using System.Collections.Generic;
using System.Globalization;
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

    /// <summary>JSON.stringify for the saves: numbers as JS writes them, non-finite as null.</summary>
    static class JsonOut
    {
        public static string num(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "null";
            if (v == 0) return "0";
            string s = v.ToString("R", CultureInfo.InvariantCulture);
            int e = s.IndexOf('E');
            if (e < 0) return s;
            // JS: 1e+21, 1.5e-7 (no exponent padding, always a sign)
            int exp = int.Parse(s.Substring(e + 1), CultureInfo.InvariantCulture);
            return s.Substring(0, e) + "e" + (exp < 0 ? "-" : "+") + Math.Abs(exp).ToString(CultureInfo.InvariantCulture);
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

        /// <summary>the parsed JSON at `key`, or null when it is missing or not JSON</summary>
        public static object read(ISaveStore store, string key)
        {
            string raw = store?.getItem(key);
            if (raw == null) return null;
            try { return Pack.Json.Parse(raw); } catch (FormatException) { return null; }
        }

        public static double numOr(Dictionary<string, object> o, string k, double fallback) =>
            o != null && o.TryGetValue(k, out var v) && v is double d ? d : fallback;
    }
}

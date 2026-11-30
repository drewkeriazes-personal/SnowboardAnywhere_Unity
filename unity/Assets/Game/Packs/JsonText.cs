using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Packs
{
    /// <summary>reads fields of a <see cref="Json.Parse"/> object, and writes the few small files this folder keeps</summary>
    static class JsonText
    {
        public static string Str(Dictionary<string, object> o, string k) => o != null && o.TryGetValue(k, out var v) ? v as string : null;
        public static double Num(Dictionary<string, object> o, string k, double fallback = 0) => o != null && o.TryGetValue(k, out var v) && v is double d ? d : fallback;

        /// <summary>the file's JSON object, or null (missing, unreadable, not an object)</summary>
        public static Dictionary<string, object> ReadFile(string path)
        {
            try { return File.Exists(path) ? Json.Parse(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object> : null; }
            catch { return null; }
        }

        public static string Quote(string s)
        {
            if (s == null) return "null";
            var b = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') b.Append('\\').Append(c);
                else if (c < ' ') b.Append("\\u").Append(((int)c).ToString("x4"));
                else b.Append(c);
            }
            return b.Append('"').ToString();
        }

        /// <summary>an object of already written values (Quote, a number, "null")</summary>
        public static string Obj(params (string k, string v)[] fields) => "{" + string.Join(",", fields.Select(f => Quote(f.k) + ":" + f.v)) + "}";
        public static string Int(long v) => v.ToString(CultureInfo.InvariantCulture);
        public static string Arr(IEnumerable<string> quoted) => "[" + string.Join(",", quoted) + "]";
    }
}

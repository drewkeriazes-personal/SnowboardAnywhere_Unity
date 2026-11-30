using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SnowboardAnywhere.Pack
{
    /// <summary>
    /// A minimal JSON reader for meta.json and features.json: objects become Dictionary&lt;string, object&gt;, arrays
    /// List&lt;object&gt;, numbers double, plus string, bool and null. No dependency, so it compiles in Unity and .NET alike.
    /// </summary>
    public static class Json
    {
        public static object Parse(string text)
        {
            int i = 0;
            object v = Value(text, ref i);
            Space(text, ref i);
            if (i != text.Length) throw Error(text, i, "trailing characters");
            return v;
        }

        static object Value(string s, ref int i)
        {
            Space(s, ref i);
            if (i >= s.Length) throw Error(s, i, "unexpected end");
            char c = s[i];
            if (c == '{')
            {
                var o = new Dictionary<string, object>();
                i++; Space(s, ref i);
                if (s[i] == '}') { i++; return o; }
                for (;;)
                {
                    Space(s, ref i);
                    if (s[i] != '"') throw Error(s, i, "expected a key");
                    string k = Str(s, ref i);
                    Space(s, ref i);
                    if (s[i++] != ':') throw Error(s, i - 1, "expected ':'");
                    o[k] = Value(s, ref i);
                    Space(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i++] == '}') return o;
                    throw Error(s, i - 1, "expected ',' or '}'");
                }
            }
            if (c == '[')
            {
                var a = new List<object>();
                i++; Space(s, ref i);
                if (s[i] == ']') { i++; return a; }
                for (;;)
                {
                    a.Add(Value(s, ref i));
                    Space(s, ref i);
                    if (s[i] == ',') { i++; continue; }
                    if (s[i++] == ']') return a;
                    throw Error(s, i - 1, "expected ',' or ']'");
                }
            }
            if (c == '"') return Str(s, ref i);
            if (Word(s, ref i, "true")) return true;
            if (Word(s, ref i, "false")) return false;
            if (Word(s, ref i, "null")) return null;
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == start) throw Error(s, i, "unexpected character");
            return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static string Str(string s, ref int i)
        {
            var sb = new StringBuilder();
            for (i++; s[i] != '"'; i++)
            {
                char c = s[i];
                if (c != '\\') { sb.Append(c); continue; }
                c = s[++i];
                switch (c)
                {
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u': sb.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber)); i += 4; break;
                    default: sb.Append(c); break; // \" \\ \/
                }
            }
            i++;
            return sb.ToString();
        }

        static bool Word(string s, ref int i, string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) return false;
            i += w.Length;
            return true;
        }

        static void Space(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\n' || s[i] == '\r' || s[i] == '\t')) i++;
        }

        static FormatException Error(string s, int i, string what) => new FormatException($"JSON: {what} at {i}");

        // typed reads over the parsed tree, for the meta and feature classes
        internal static Dictionary<string, object> Obj(this Dictionary<string, object> o, string k) =>
            o.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null;
        internal static List<object> Arr(this Dictionary<string, object> o, string k) =>
            o.TryGetValue(k, out var v) ? v as List<object> : null;
        internal static double Num(this Dictionary<string, object> o, string k, double fallback = 0) =>
            o.TryGetValue(k, out var v) && v is double d ? d : fallback;
        internal static double? NumOrNull(this Dictionary<string, object> o, string k) =>
            o.TryGetValue(k, out var v) && v is double d ? d : (double?)null;
        internal static string Text(this Dictionary<string, object> o, string k) =>
            o.TryGetValue(k, out var v) ? v as string : null;
        internal static bool Flag(this Dictionary<string, object> o, string k) =>
            o.TryGetValue(k, out var v) && v is bool b && b;

        internal static double[] Nums(object v)
        {
            var a = (List<object>)v;
            var r = new double[a.Count];
            for (int i = 0; i < r.Length; i++) r[i] = (double)a[i];
            return r;
        }

        internal static double[] NumsOrNull(this Dictionary<string, object> o, string k)
        {
            var a = o.Arr(k);
            return a == null ? null : Nums(a);
        }

        /// <summary>an array of number arrays (points), empty when absent</summary>
        internal static double[][] Points(this Dictionary<string, object> o, string k)
        {
            var a = o.Arr(k);
            if (a == null) return new double[0][];
            var r = new double[a.Count][];
            for (int i = 0; i < r.Length; i++) r[i] = Nums(a[i]);
            return r;
        }

        internal static string[] Texts(this Dictionary<string, object> o, string k)
        {
            var a = o.Arr(k);
            if (a == null) return null;
            var r = new string[a.Count];
            for (int i = 0; i < r.Length; i++) r[i] = (string)a[i];
            return r;
        }
    }
}

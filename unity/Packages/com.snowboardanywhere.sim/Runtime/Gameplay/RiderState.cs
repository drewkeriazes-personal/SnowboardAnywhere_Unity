using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Newtonsoft.Json.Linq;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// All a rider carries from one step to the next, read from his fields by name, so a field added to him is kept with no
    /// edit here. Not kept: the ground, the collider and what listens to him, which are the ride's own; what only a drawn
    /// frame writes; and the day's snow and the boost, which a run's log keeps step by step.
    /// </summary>
    public static class RiderState
    {
        static readonly HashSet<string> Left = new HashSet<string>
        {
            "_prev", "_stash", "_alpha", "_posed", "_lastWarn", nameof(Rider.LastHit), nameof(Rider.HitSpeed), nameof(Rider.SnowWorld),
            nameof(Rider.Boost),
        };

        public static JObject Of(Rider r)
        {
            var state = (JObject)Save(r, r);
            // left out, as in a run from before boards had their own ride
            if (r.Board == null) state.Remove(nameof(Rider.Board));
            return state;
        }

        /// <summary>puts `state` on `r`, which stands on the same ground with the same rails and pipes; a field it lacks stays, but for
        /// the board, which is then the plain one</summary>
        public static void Put(JObject state, Rider r)
        {
            if (state[nameof(Rider.Board)] == null) r.Board = null;
            Fill(r, state, r);
        }

        /// <summary>the names of the fields two states differ in</summary>
        public static List<string> Differences(JObject a, JObject b)
        {
            var found = new List<string>();
            Compare(a, b, "", found);
            return found;
        }

        static void Compare(JToken a, JToken b, string at, List<string> found)
        {
            if (JToken.DeepEquals(a, b)) return;
            if (!(a is JObject x) || !(b is JObject y)) { found.Add(at); return; }
            foreach (var p in x) Compare(p.Value, y[p.Key], at == "" ? p.Key : at + "." + p.Key, found);
            foreach (var p in y) if (x[p.Key] == null) found.Add(at == "" ? p.Key : at + "." + p.Key);
        }

        static IEnumerable<FieldInfo> Fields(Type t)
        {
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var type = f.FieldType;
                if (type.IsInterface || typeof(Delegate).IsAssignableFrom(type) || type == typeof(TreeLines)) continue;
                if (t == typeof(Rider) && Left.Contains(f.Name)) continue;
                yield return f;
            }
        }

        static JToken Save(object v, Rider r)
        {
            switch (v)
            {
                case null: return JValue.CreateNull();
                // a double's bits: its text is not promised to read back as the same number
                case double d: return BitConverter.DoubleToInt64Bits(d);
                case bool b: return b;
                case string s: return s;
                case int i: return i;
                case uint u: return u;
                case Enum e: return Convert.ToInt32(e);
                case JibShape jib: return IndexIn(r.Jibs, jib);
                case PipeShape pipe: return IndexIn(r.Pipes, pipe);
                case double[] all:
                    var list = new JArray();
                    foreach (double d in all) list.Add(BitConverter.DoubleToInt64Bits(d));
                    return list;
            }
            var type = v.GetType();
            if (type.Assembly != typeof(Rider).Assembly) throw new NotSupportedException($"a rider's state holds a {type}");
            var o = new JObject();
            foreach (var f in Fields(type)) o[f.Name] = Save(f.GetValue(v), r);
            return o;
        }

        static int IndexIn<T>(IReadOnlyList<T> shapes, T shape) where T : class
        {
            for (int i = 0; shapes != null && i < shapes.Count; i++) if (ReferenceEquals(shapes[i], shape)) return i;
            return -1;
        }

        static T At<T>(IReadOnlyList<T> shapes, JToken at) where T : class
        {
            int i = at.Type == JTokenType.Integer ? (int)at : -1;
            return shapes != null && i >= 0 && i < shapes.Count ? shapes[i] : null;
        }

        static void Fill(object target, JObject saved, Rider r)
        {
            foreach (var f in Fields(target.GetType()))
                if (saved[f.Name] is JToken v) f.SetValue(target, Load(f, v, f.GetValue(target), r));
        }

        static object Load(FieldInfo f, JToken v, object now, Rider r)
        {
            var type = f.FieldType;
            if (type == typeof(double)) return BitConverter.Int64BitsToDouble((long)v);
            if (type == typeof(bool)) return (bool)v;
            if (type == typeof(string)) return (string)v;
            if (type == typeof(int)) return (int)v;
            if (type == typeof(uint)) return (uint)v;
            if (type.IsEnum) return Enum.ToObject(type, (int)v);
            if (type == typeof(JibShape)) return At(r.Jibs, v);
            if (type == typeof(PipeShape)) return At(r.Pipes, v);
            if (v.Type == JTokenType.Null) return null;
            if (type == typeof(double[]))
            {
                var list = (JArray)v;
                // his own arrays are held by others too, so they are filled, not swapped
                var all = now is double[] his && his.Length == list.Count ? his : new double[list.Count];
                for (int i = 0; i < all.Length; i++) all[i] = BitConverter.Int64BitsToDouble((long)list[i]);
                return all;
            }
            // what he may swap for another (a set of feel numbers) is shared between riders: never written into
            object o = type == typeof(Feel) ? Tuning.FeelBoard.Copy() // a number the saved board lacks is the plain one's
                : now != null && (f.IsInitOnly || type.IsValueType) ? now : FormatterServices.GetUninitializedObject(type);
            Fill(o, (JObject)v, r);
            return o;
        }
    }
}

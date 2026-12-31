using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Sim
{
    /// <summary>
    /// A saved object whose fields are also reached by their saved names, as the settings rows do. The typed members carry
    /// [JsonProperty]; every other field rides along in the order it was saved, so a save from a newer build, or one with
    /// a field TS never had, writes back as it was. The text is the typed members in order, then the rest.
    /// </summary>
    [JsonObject(MemberSerialization.OptIn)]
    public abstract class SavedFields
    {
        /// <summary>the values are never changed in place, so a copy shares them</summary>
        [JsonExtensionData] Dictionary<string, JToken> _others = new Dictionary<string, JToken>();

        JsonProperty Member(string name)
        {
            var all = GameJson.Contract(GetType()).Properties;
            return all.Contains(name) && !all[name].Ignored ? all[name] : null;
        }

        /// <summary>
        /// A field's value: a bool, a double or a string, the member itself for a typed object or map, a JSON token for any
        /// other list or object, null for none. A value of another kind set on a typed member reads as none on a plain one and
        /// leaves an object as it was.
        /// </summary>
        public object this[string name]
        {
            get
            {
                if (Member(name) is JsonProperty p) return p.ValueProvider.GetValue(this);
                if (!_others.TryGetValue(name, out var token)) return null;
                return token is JValue v ? GameJson.Num(v) ?? v.Value : token;
            }
            set
            {
                if (Member(name) is JsonProperty p)
                {
                    var type = p.PropertyType;
                    if (type.IsInstanceOfType(value)) p.ValueProvider.SetValue(this, value);
                    else if (type.IsValueType) p.ValueProvider.SetValue(this, Activator.CreateInstance(type));
                    else if (type == typeof(string) || type == typeof(object)) p.ValueProvider.SetValue(this, null);
                }
                else _others[name] = value == null ? JValue.CreateNull() : JToken.FromObject(value);
            }
        }

        public double Num(string name) => this[name] is double d ? d : 0;
        public bool On(string name) => this[name] is bool b && b;
        public string Str(string name) => this[name] as string;

        /// <summary>the names of the fields that hold something, in the order they are written</summary>
        public IEnumerable<string> Names => GameJson.Contract(GetType()).Properties
            .Where(p => !p.Ignored && p.ValueProvider.GetValue(this) != null).Select(p => p.PropertyName).Concat(_others.Keys);

        public bool Has(string name) => Member(name) is JsonProperty p ? p.ValueProvider.GetValue(this) != null : _others.ContainsKey(name);

        /// <summary>takes out a field that is no typed member</summary>
        public void Remove(string name) => _others.Remove(name);

        /// <summary>a copy with other fields of its own; the caller copies its typed objects</summary>
        protected SavedFields ShallowCopy()
        {
            var copy = (SavedFields)MemberwiseClone();
            copy._others = new Dictionary<string, JToken>(_others);
            return copy;
        }
    }
}

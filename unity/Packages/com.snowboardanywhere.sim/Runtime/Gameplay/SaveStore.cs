using System.Collections.Generic;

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
}

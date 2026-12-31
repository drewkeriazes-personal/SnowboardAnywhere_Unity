using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>Words as one Windows command line, read back as the same words (CommandLineToArgvW's rules).</summary>
    public static class ProcessArgs
    {
        public static string Join(IEnumerable<string> words) => string.Join(" ", words.Select(Quote));

        static string Quote(string word)
        {
            if (word.Length > 0 && word.IndexOfAny(new[] { ' ', '\t', '\n', '"' }) < 0) return word;
            var line = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in word)
            {
                // backslashes are doubled only before a quote
                if (c == '"') line.Append('\\', slashes + 1);
                slashes = c == '\\' ? slashes + 1 : 0;
                line.Append(c);
            }
            return line.Append('\\', slashes).Append('"').ToString();
        }
    }
}

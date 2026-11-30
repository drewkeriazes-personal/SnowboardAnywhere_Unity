using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SnowboardAnywhere.Game.Options
{
    /// <summary>
    /// FEAT-463 (U-80): what the dev console does with a line, apart from Unity so `dotnet test` covers it. A line is
    /// command-line words with or without the first dash (`weather storm`, `-time 16 -debug moguls`), or one of:
    /// `help` (the live options), `show` (the options set now), `reset &lt;name&gt;` (back to the default).
    /// Options read only at boot are refused with a line saying so.
    /// </summary>
    public static class OptionConsole
    {
        /// <summary>the reply to one line, set against <paramref name="o"/></summary>
        public static string Run(GameOptions o, string line)
        {
            var words = Split(line);
            if (words.Count == 0) return "";
            switch (words[0].ToLowerInvariant())
            {
                case "help":
                case "?":
                    return "Live options (the rest are read at boot):\n" + string.Join("\n",
                        GameOptions.Specs.Where(s => s.Live).Select(s => $"  {s.Name}{Usage(s)}  {s.Help}")) +
                        "\nshow: the options set now; reset <name>: back to the default";
                case "show":
                    string now = o.ToString();
                    return now == "" ? "(no options set)" : now;
                case "reset":
                    if (words.Count < 2) return "reset <name>";
                    return string.Join("\n", words.Skip(1).Select(n => o.Reset(n) ? $"-{n.TrimStart('-')} reset" : $"-{n.TrimStart('-')} was not set"));
            }
            if (words[0][0] != '-') words[0] = "-" + words[0];
            var said = o.Apply(words, true);
            return said.Count > 0 ? string.Join("\n", said) : o.ToString();
        }

        static string Usage(OptionSpec s)
        {
            switch (s.Kind)
            {
                case OptionKind.Flag: return "";
                case OptionKind.Number: return " <number>";
                default:
                    string words = s.Choices == null ? "<value>" : string.Join("|", s.Choices.Where(c => c != ""));
                    return s.Kind == OptionKind.FlagOrText ? $" [{words}]" : $" {words}";
            }
        }

        /// <summary>words split on spaces; "double quotes" keep a word with spaces (a path)</summary>
        static List<string> Split(string line)
        {
            var words = new List<string>();
            var w = new StringBuilder();
            bool quoted = false, any = false;
            foreach (char c in line ?? "")
            {
                if (c == '"') { quoted = !quoted; any = true; }
                else if (char.IsWhiteSpace(c) && !quoted) { if (any) words.Add(w.ToString()); w.Clear(); any = false; }
                else { w.Append(c); any = true; }
            }
            if (any) words.Add(w.ToString());
            return words;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;

namespace SnowboardAnywhere.Game.Options
{
    /// <summary>
    /// A tool's own command-line words (`-out dir`, `-size 1280x720`, `-notrees`), read by name. Editor tools and
    /// benches take options <see cref="GameOptions"/> doesn't know, so they read them here. Numbers are invariant.
    /// </summary>
    public sealed class CommandArgs
    {
        readonly IReadOnlyList<string> _words;

        public CommandArgs(IReadOnlyList<string> words) { _words = words; }

        /// <summary>This process's command line.</summary>
        public static CommandArgs Current { get; } = new CommandArgs(Environment.GetCommandLineArgs());

        public bool Has(string name) => IndexOf(name) >= 0;

        /// <summary>The word after <paramref name="name"/>, or null when the name is absent or last.</summary>
        public string Get(string name)
        {
            int i = IndexOf(name);
            return i >= 0 && i + 1 < _words.Count ? _words[i + 1] : null;
        }

        /// <summary>The number after <paramref name="name"/>, or <paramref name="fallback"/> when absent.</summary>
        public double Number(string name, double fallback) => Get(name) is string s ? Parse(name, s) : fallback;

        /// <summary>The number after <paramref name="name"/>; throws when absent.</summary>
        public double Number(string name) =>
            Get(name) is string s ? Parse(name, s) : throw new ArgumentException($"{name} is required");

        /// <summary>`-size WxH` in pixels, or the fallback when absent.</summary>
        public (int Width, int Height) Size(int width, int height)
        {
            string s = Get("-size");
            if (s == null) return (width, height);
            string[] wh = s.Split('x');
            if (wh.Length != 2
                || !int.TryParse(wh[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out width)
                || !int.TryParse(wh[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out height)
                || width <= 0 || height <= 0)
                throw new ArgumentException($"-size wants WxH in pixels, not {s}");
            return (width, height);
        }

        int IndexOf(string name)
        {
            for (int i = 0; i < _words.Count; i++)
                if (_words[i] == name) return i;
            return -1;
        }

        static double Parse(string name, string s) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                ? v
                : throw new ArgumentException($"{name} wants a number, not {s}");
    }
}

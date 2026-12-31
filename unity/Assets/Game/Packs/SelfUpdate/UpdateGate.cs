using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowboardAnywhere.Game.Packs.SelfUpdate
{
    /// <summary>
    /// Whether this start of the game may look for an update: only a release a player opened the ordinary way. The command
    /// line is an allow list, so a new measure, still or tuning option keeps its run from updating without being named here.
    /// </summary>
    public static class UpdateGate
    {
        static readonly string[] Allowed = { "pack", "packs", "mute", "monitor", "popupwindow", "window-mode" };
        static readonly string[] AllowedPrefixes = { "screen-", "force-" };

        /// <param name="args">the command line after the program</param>
        /// <param name="release">built for a release, not by a developer</param>
        /// <param name="driven">the Editor, a test or batchmode</param>
        /// <param name="userDir">SBA_USER_DIR: a tool gave the run its own player folder</param>
        public static bool Allows(IEnumerable<string> args, bool release, bool driven, string userDir) =>
            release && !driven && string.IsNullOrEmpty(userDir) && args.Where(IsOption).All(IsOrdinary);

        // '-' then a letter: "-9.6" is a value
        static bool IsOption(string word) =>
            word.TrimStart('-') is var name && name.Length > 0 && name.Length < word.Length && char.IsLetter(name[0]);

        static bool IsOrdinary(string word)
        {
            string name = word.TrimStart('-').Split('=')[0];
            return Allowed.Contains(name, StringComparer.OrdinalIgnoreCase)
                || AllowedPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        }
    }
}

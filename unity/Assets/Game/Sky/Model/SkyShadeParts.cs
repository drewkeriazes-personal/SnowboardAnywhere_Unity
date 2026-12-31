using System;

namespace SnowboardAnywhere.Game.Sky
{
    /// <summary>what hides the sky from the snow, each switched on its own for before and after stills and its cost</summary>
    [Flags]
    public enum SkyShadePart
    {
        None = 0,
        Rider = 1,
        Trees = 2,
        /// <summary>the parks' rails and boxes</summary>
        Rails = 4,
        /// <summary>lift towers, posts, standing people and buildings</summary>
        Built = 8,
        All = Rider | Trees | Rails | Built,
    }

    public static class SkyShadeParts
    {
        /// <summary>
        /// The parts left on by -noskyshade: all of them with it absent (null), none with it bare, else all but the ones it lists
        /// (rider, trees, rails, built, comma between). <paramref name="unknown"/> is the first word it does not know, or null.
        /// </summary>
        public static SkyShadePart On(string off, out string unknown)
        {
            unknown = null;
            if (off == null) return SkyShadePart.All;
            if (off.Trim().Length == 0) return SkyShadePart.None;
            var on = SkyShadePart.All;
            foreach (string word in off.Split(','))
                switch (word.Trim().ToLowerInvariant())
                {
                    case "rider": on &= ~SkyShadePart.Rider; break;
                    case "trees": on &= ~SkyShadePart.Trees; break;
                    case "rails": on &= ~SkyShadePart.Rails; break;
                    case "built": on &= ~SkyShadePart.Built; break;
                    default: unknown ??= word.Trim(); break;
                }
            return on;
        }
    }
}

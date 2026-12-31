using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// Which named runs of a resort are terrain parks: those the pack tags or lists as one, and those that say so in their name, as
    /// not every park is tagged. "Park", "jump" and "rail" alone say nothing: Gorky Park, Buffalo Jump and Rail Trail are plain runs.
    /// </summary>
    public sealed class ParkRuns
    {
        public static readonly ParkRuns None = new ParkRuns(Enumerable.Empty<string>());

        static readonly Regex Says = new Regex(@"terrain park|half ?pipe|super ?pipe|freestyle", RegexOptions.IgnoreCase);
        /// <summary>a way in or out of a park, or a gully shaped like a pipe</summary>
        static readonly Regex Not = new Regex(@"\b(exit|access)$|\bnatural\b", RegexOptions.IgnoreCase);

        readonly HashSet<string> _names;

        ParkRuns(IEnumerable<string> names) { _names = new HashSet<string>(names); }

        public static ParkRuns Of(Features features) => new ParkRuns(features.Runs.Where(IsPark).Select(r => r.Name)
            .Concat(features.Parks?.Parks.Select(p => p.Name) ?? Enumerable.Empty<string>())
            .Where(name => !string.IsNullOrWhiteSpace(name)));

        static bool IsPark(RunFeature run) =>
            run.PisteType == "snow_park" || (run.Name != null && Says.IsMatch(run.Name) && !Not.IsMatch(run.Name));

        /// <summary>a run that is a park on only some of its pieces is one</summary>
        public bool Has(TrailPanel panel) => panel.Kind == TrailPanelKind.Run && panel.Name != null && _names.Contains(panel.Name);
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.Props
{
    /// <summary>
    /// Which runs of a resort are terrain parks, for the signs, the people and the other riders alike: those the pack tags or lists as
    /// one, and those that say so in their name, as not every park is tagged. "Park", "jump" and "rail" alone say nothing: Gorky Park,
    /// Buffalo Jump and Rail Trail are plain runs. A park laid on part of a run with a name of its own leaves the run a plain one.
    /// </summary>
    public sealed class ParkRuns
    {
        public static readonly ParkRuns None = new ParkRuns(new Features());

        static readonly Regex Says = new Regex(@"terrain park|half ?pipe|super ?pipe|freestyle", RegexOptions.IgnoreCase);
        /// <summary>a way in or out of a park, or a gully shaped like a pipe</summary>
        static readonly Regex Not = new Regex(@"\b(exit|access)$|\bnatural\b", RegexOptions.IgnoreCase);

        readonly HashSet<string> _listed, _names;

        ParkRuns(Features features)
        {
            _listed = Named(features.Parks?.Parks.Select(p => p.Name) ?? Enumerable.Empty<string>());
            _names = Named(features.Runs.Where(Is).Select(r => r.Name).Concat(_listed));
        }

        static HashSet<string> Named(IEnumerable<string> names) => new HashSet<string>(names.Where(n => !string.IsNullOrWhiteSpace(n)));

        public static ParkRuns Of(Features features) => new ParkRuns(features);

        /// <summary>whether this piece of a run is a park; another piece of the same name may not be</summary>
        public bool Is(RunFeature run) => run.PisteType == "snow_park"
            || (run.Name != null && (_listed.Contains(run.Name) || (Says.IsMatch(run.Name) && !Not.IsMatch(run.Name))));

        /// <summary>a sign knows only the name: a run that is a park on only some of its pieces is one</summary>
        public bool Has(TrailPanel panel) => panel.Kind == TrailPanelKind.Run && panel.Name != null && _names.Contains(panel.Name);
    }
}

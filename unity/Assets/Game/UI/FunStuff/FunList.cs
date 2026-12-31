using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>What a card's one button does.</summary>
    public enum FunDoes
    {
        /// <summary>nothing to switch and nowhere to go: the card only says it is there</summary>
        Nothing,
        Switch, Park, Pipe, Lamps, Gear, Trial, Replay,
    }

    /// <summary>
    /// One change a release brought, as its news file has it (news/README.md): a card with what its button does, or a small
    /// change that is only its words.
    /// </summary>
    public sealed class FunEntry
    {
        /// <summary>saved once it is tried, so it never changes</summary>
        public string Id { get; set; }
        public string Title { get; set; }
        public string Line { get; set; }
        /// <summary>the day of the release it came in, null while none has it</summary>
        public DateTime? Day { get; internal set; }
        /// <summary>null for a small change, which is no card</summary>
        public FunDoes? Does { get; set; }

        /// <summary>a switch's settings row, and the row's value when it is on and when it is off</summary>
        public string Row { get; set; }
        public object On { get; set; } = true;
        public object Off { get; set; } = false;
        /// <summary>another of the row's values that is on too, or null</summary>
        public object AlsoOn { get; set; }
        /// <summary>a second row it needs on; switching this off leaves that one alone</summary>
        public string Needs { get; set; }
        /// <summary>on before the player ever chose it: there is nothing to try, so having seen the card is enough</summary>
        public bool OnAtFirst { get; set; }
        /// <summary>a move Arcade does not have: the card says so there, with no tag and no tip</summary>
        public bool RealisticOnly { get; set; }
        /// <summary>done by swinging the board with the triggers, which Classic does not do</summary>
        public bool NeedsSwing { get; set; }
        /// <summary>where turning a switch on also takes the player, <see cref="FunDoes.Nothing"/> to stay on the page</summary>
        public FunDoes Then { get; set; }

        /// <summary>a resort whose pack has one, named where this resort has none; null for none checked</summary>
        public string FoundAt { get; set; }

        /// <summary>the actions whose keys the card names, and the words round them ({0}, {1})</summary>
        public IReadOnlyList<string> Actions { get; set; } = Array.Empty<string>();
        public string KeyWords { get; set; } = "";
    }

    /// <summary>A release and what it brought.</summary>
    public sealed class FunRelease
    {
        /// <summary>null for what no release has yet</summary>
        public readonly string Version;
        public readonly DateTime? Day;
        /// <summary>what there is to try or to know, then the small changes; each the best or the newest first</summary>
        public readonly IReadOnlyList<FunEntry> Cards, Small;

        internal FunRelease(string version, DateTime? day, IReadOnlyList<FunEntry> news)
        {
            (Version, Day) = (version, day);
            foreach (var e in news) e.Day = day;
            Cards = news.Where(e => e.Does != null).ToList();
            Small = news.Where(e => e.Does == null).ToList();
        }

        public string Heading => Version == null ? "COMING IN THE NEXT VERSION"
            : Day is DateTime day ? $"{Version}  ·  {day.ToString("MMM d", CultureInfo.InvariantCulture).ToUpperInvariant()}" : Version;
    }

    /// <summary>
    /// What every release brought, newest first. Nobody edits it: tools/release/whats_new.mjs writes the file it is read from,
    /// out of the news files and the release tags. A new kind of button is a <see cref="FunDoes"/> that
    /// <see cref="FunState"/> describes and the app's FunFlow carries out.
    /// </summary>
    public sealed class FunList
    {
        /// <summary>the file in StreamingAssets</summary>
        public const string File = "whats-new.json";
        const string DayFormat = "yyyy-MM-dd";

        public readonly IReadOnlyList<FunRelease> Releases;
        /// <summary>every release's cards, newest first</summary>
        public readonly IReadOnlyList<FunEntry> Cards;

        FunList(Page page)
        {
            Releases = (page?.Releases ?? new List<Release>())
                .Select(r => new FunRelease(r.Version, ReadDay(r.Day), r.News ?? new List<FunEntry>())).ToList();
            Cards = Releases.SelectMany(r => r.Cards).ToList();
        }

        /// <summary>the page's data, empty when it is not JSON</summary>
        public static FunList Read(string json) => new FunList(GameJson.Read<Page>(json));

        /// <summary>the page's data, empty when there is no such file</summary>
        public static FunList ReadFile(string path) => new FunList(GameJson.ReadFile<Page>(path));

        public static DateTime? ReadDay(string day) =>
            DateTime.TryParseExact(day, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var read)
                ? read : (DateTime?)null;

        public static string WriteDay(DateTime day) => day.ToString(DayFormat, CultureInfo.InvariantCulture);

        /// <summary>named only: there is nothing to press yet</summary>
        public static readonly IReadOnlyList<string> ComingSoon = new[]
        {
            "Ride with friends", "Judged park runs", "A trick book", "Outrun for two, one of you the yeti",
        };

        sealed class Page
        {
            public List<Release> Releases { get; set; }
        }

        sealed class Release
        {
            public string Version { get; set; }
            public string Day { get; set; }
            public List<FunEntry> News { get; set; }
        }
    }
}

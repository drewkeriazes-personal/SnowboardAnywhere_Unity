using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>What a card's one button does.</summary>
    public enum FunDoes
    {
        /// <summary>nothing to switch and nowhere to go: the card only says it is there</summary>
        Nothing,
        Switch, Park, Pipe, Lamps, Gear, Trial, Replay,
    }

    /// <summary>One card of the What's new page: what it is, when it came out and what its button does.</summary>
    public sealed class FunEntry
    {
        /// <summary>saved once it is tried, so it never changes</summary>
        public readonly string Id;
        public readonly string Title, Line;
        /// <summary>the day of the release it came in, or <see cref="FunList.Next"/></summary>
        public readonly DateTime? Day;
        public readonly FunDoes Does;

        /// <summary>a switch's settings row, and the row's value when it is on and when it is off</summary>
        public string Row { get; internal set; }
        public object On { get; internal set; } = true;
        public object Off { get; internal set; } = false;
        /// <summary>another of the row's values that is on too, or null</summary>
        public object AlsoOn { get; internal set; }
        /// <summary>a second row it needs on; switching this off leaves that one alone</summary>
        public string Needs { get; internal set; }
        /// <summary>on before the player ever chose it: there is nothing to try, so having seen the card is enough</summary>
        public bool OnAtFirst { get; internal set; }
        /// <summary>a move Arcade does not have: the card says so there, with no tag and no tip</summary>
        public bool RealisticOnly { get; internal set; }
        /// <summary>done by swinging the board with the triggers, which Classic does not do</summary>
        public bool NeedsSwing { get; internal set; }
        /// <summary>where turning a switch on also takes the player, <see cref="FunDoes.Nothing"/> to stay on the page</summary>
        public FunDoes Then { get; internal set; }

        /// <summary>a resort whose pack has one, named where this resort has none; null for none checked</summary>
        public string FoundAt { get; internal set; }

        /// <summary>the actions whose keys the card names, and the words round them ({0}, {1})</summary>
        public IReadOnlyList<string> Actions { get; internal set; } = Array.Empty<string>();
        public string KeyWords { get; internal set; } = "";

        public FunEntry(string id, string title, string line, DateTime? day, FunDoes does)
        {
            (Id, Title, Line, Day, Does) = (id, title, line, day, does);
        }
    }

    /// <summary>
    /// What came out lately that a player could miss, newest first and the best first within a release: a pick, not every change,
    /// and nothing the main menu already shows (the modes, skis, the map, the resorts). To add one, put it at the top with
    /// <see cref="Next"/> for its day; the release it ships in dates it. A new kind of button is a <see cref="FunDoes"/>
    /// that <see cref="FunState"/> describes and the app's FunFlow carries out.
    /// </summary>
    public static class FunList
    {
        /// <summary>not released yet; tools/release/package.mjs warns while a card still says so</summary>
        public static readonly DateTime? Next = null;
        /// <summary>how long before the newest release a card moves down to the ones the player may have missed</summary>
        const int LateDays = 8;
        static DateTime On(int year, int month, int day) => new DateTime(year, month, day);

        public static readonly IReadOnlyList<FunEntry> All = new[]
        {
            new FunEntry("rail-turns", "Turn on rails",
                "Turn your board all the way round on a rail or box. Let go and it stays where it is.",
                On(2026, 12, 31), FunDoes.Nothing)
            {
                OnAtFirst = true, RealisticOnly = true,
                KeyWords = "{0} or {1} on a rail", Actions = new[] { "acrossLeft", "acrossRight" },
            },
            new FunEntry("snow-spins", "Spin on the snow",
                "Spin your board as you slide. Pull back to stay on your edge: flat or forward, it catches.",
                On(2026, 12, 31), FunDoes.Nothing)
            {
                OnAtFirst = true, RealisticOnly = true, NeedsSwing = true,
                KeyWords = "{0} with {1} or {2}", Actions = new[] { "skate", "acrossLeft", "acrossRight" },
            },
            new FunEntry("park-riders", "Riders in the park",
                "Some other riders now hit the jumps, and the rest share your runs and lifts.",
                On(2026, 12, 31), FunDoes.Switch) { Row = "otherRiders" },
            new FunEntry("line-assist", "Line assist",
                "Now on by default: your rider holds the good line in the trees and checks speed before a tight turn.",
                On(2026, 12, 31), FunDoes.Switch) { Row = "lineAssist", OnAtFirst = true },
            new FunEntry("challenge-ghosts", "Challenge ghosts",
                "Set a time, then race its ghost. Its trail is fast ice, or fire that slows you down.",
                On(2026, 12, 30), FunDoes.Switch)
            {
                Row = "ghostAbilities", Needs = "timeTrials", Then = FunDoes.Trial,
                KeyWords = "{0} goes to the nearest course", Actions = new[] { "trial" },
            },
            new FunEntry("landings", "Soak up a landing", "Hold grab until you touch down and your legs take the hit from a bigger drop.",
                On(2026, 12, 30), FunDoes.Nothing)
                { OnAtFirst = true, RealisticOnly = true, KeyWords = "{0} in the air", Actions = new[] { "grab" } },
            new FunEntry("trail-signs", "Trail signs", "Posts before each split name the runs and point the way, at every resort.",
                On(2026, 12, 30), FunDoes.Nothing) { OnAtFirst = true },
            new FunEntry("night-lights", "Night lights", "Ride lit runs and parks after dark.", On(2026, 12, 30), FunDoes.Lamps),
            new FunEntry("pumping", "Pump for speed", "Squat over the top of a roller and let go in the dip to come out faster.",
                On(2026, 12, 28), FunDoes.Nothing)
                { OnAtFirst = true, RealisticOnly = true, KeyWords = "{0} to squat", Actions = new[] { "grab" } },
            new FunEntry("mountain-sounds", "New sounds", "Recorded snow, lifts, birds and lodges.", On(2026, 12, 28), FunDoes.Nothing)
                { OnAtFirst = true },
            new FunEntry("superpipe", "Superpipe", "Ride wall to wall, air over the lip.", On(2026, 12, 23), FunDoes.Pipe)
                { FoundAt = "Breckenridge" },
            new FunEntry("terrain-parks", "Terrain parks", "Jumps, rails and boxes, built into the snow.", On(2026, 12, 23), FunDoes.Park)
                { FoundAt = "Breckenridge" },
            new FunEntry("snow-triggers", "Swing and dig", "Swing the board round or dig it in, by feel.", On(2026, 12, 23), FunDoes.Switch)
            {
                Row = "snowTriggers", On = "dig", AlsoOn = "swing", Off = "classic", OnAtFirst = true,
                KeyWords = "{0} and {1} on snow", Actions = new[] { "acrossLeft", "acrossRight" },
            },
            new FunEntry("butters", "Butters", "Press onto the nose or tail, then squeeze a trigger to swing the board round.",
                On(2026, 12, 23), FunDoes.Nothing)
            {
                OnAtFirst = true, RealisticOnly = true, NeedsSwing = true,
                KeyWords = "{0} or {1}, then {2} or {3}", Actions = new[] { "pressNose", "pressTail", "acrossLeft", "acrossRight" },
            },
            new FunEntry("gear-room", "Rider and outfits",
                "Outfits, boards and boots, by the stove. Mind the yeti.", On(2026, 12, 23), FunDoes.Gear),
            new FunEntry("replays", "Replays", "Watch your last run from any camera.", On(2026, 12, 13), FunDoes.Replay)
                { KeyWords = "{0} opens it while you ride", Actions = new[] { "replay" } },
            new FunEntry("helmet-cam", "Helmet cam", "See the run from your head.", On(2026, 12, 1), FunDoes.Switch)
                { Row = "camera", On = "helmet", Off = "chase", KeyWords = "{0} changes the camera", Actions = new[] { "camera" } },
        };

        /// <summary>the heading a card stands under</summary>
        public static string Heading(FunEntry e)
        {
            if (e.Day == null) return "JUST ADDED";
            return e.Day < All.Max(x => x.Day).Value.AddDays(-LateDays) ? "YOU MAY HAVE MISSED"
                : e.Day.Value.ToString("MMM d", CultureInfo.InvariantCulture).ToUpperInvariant();
        }

        /// <summary>named only: there is nothing to press yet</summary>
        public static readonly IReadOnlyList<string> ComingSoon = new[]
        {
            "Ride with friends", "Judged park runs", "A trick book", "Outrun for two, one of you the yeti",
        };
    }
}

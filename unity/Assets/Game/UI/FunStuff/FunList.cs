using System;
using System.Collections.Generic;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>What a card's one button does.</summary>
    public enum FunDoes
    {
        /// <summary>nothing to switch and nowhere to go: the card only says it is there</summary>
        Nothing,
        Switch, Park, Pipe, Lamps, Gear, Outrun, Trial, Replay, Map, Resorts,
    }

    /// <summary>One card of the Fun stuff page: what it is, when it came out and what its button does.</summary>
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
    /// The fun things in the game, newest first. To add one, put it at the top with <see cref="Next"/> for its day; the release
    /// it ships in dates it. A new kind of button is a <see cref="FunDoes"/> that <see cref="FunState"/> describes and the
    /// app's FunFlow carries out.
    /// </summary>
    public static class FunList
    {
        /// <summary>not released yet; tools/release/package.mjs warns while a card still says so</summary>
        public static readonly DateTime? Next = null;
        static DateTime Dec(int day) => new DateTime(2026, 12, day);

        public static readonly IReadOnlyList<FunEntry> All = new[]
        {
            new FunEntry("line-assist", "Line assist", "Your rider holds the good line in the trees and checks speed before a tight turn.",
                Next, FunDoes.Switch) { Row = "lineAssist", OnAtFirst = true },
            new FunEntry("challenge-ghosts", "Challenge ghosts", "Set a time, then race its ghost: the trail it leaves changes your ride.",
                Dec(30), FunDoes.Switch)
            {
                Row = "ghostAbilities", Needs = "timeTrials", Then = FunDoes.Trial,
                KeyWords = "{0} goes to the nearest course", Actions = new[] { "trial" },
            },
            new FunEntry("night-lights", "Night lights", "Ride lit runs and parks after dark.", Dec(30), FunDoes.Lamps),
            new FunEntry("mountain-sounds", "New sounds", "Recorded snow, lifts, birds and lodges.", Dec(28), FunDoes.Nothing),
            new FunEntry("superpipe", "Superpipe", "Ride wall to wall, air over the lip.", Dec(23), FunDoes.Pipe)
                { FoundAt = "Breckenridge" },
            new FunEntry("terrain-parks", "Terrain parks", "Jumps, rails and boxes, built into the snow.", Dec(23), FunDoes.Park)
                { FoundAt = "Breckenridge" },
            new FunEntry("snow-triggers", "Swing and dig", "Swing the board round or dig it in, by feel.", Dec(23), FunDoes.Switch)
            {
                Row = "snowTriggers", On = "dig", AlsoOn = "swing", Off = "classic", OnAtFirst = true,
                KeyWords = "{0} and {1} on snow", Actions = new[] { "acrossLeft", "acrossRight" },
            },
            new FunEntry("gear-room", "Rider and outfits", "Dress your rider by the stove. Mind the yeti.", Dec(23), FunDoes.Gear),
            new FunEntry("other-riders", "Other riders", "Share the runs and the chairs with a crowd.", Dec(21), FunDoes.Switch)
                { Row = "otherRiders" },
            new FunEntry("replays", "Replays", "Watch your last run from any camera.", Dec(13), FunDoes.Replay)
                { KeyWords = "{0} opens it while you ride", Actions = new[] { "replay" } },
            new FunEntry("skis", "Skis", "Two planks and poles instead of a board.", Dec(13), FunDoes.Switch)
                { Row = "discipline", On = "ski", Off = "board" },
            new FunEntry("time-trials", "Time trials", "Race the ghost of your best run, gate to gate.", Dec(11), FunDoes.Trial),
            new FunEntry("outrun", "Outrun", "A snow monster chases you down the mountain.", Dec(1), FunDoes.Outrun)
                { KeyWords = "{0} boosts", Actions = new[] { "boost" } },
            new FunEntry("map-drop", "Drop in anywhere", "Pick a spot on the 3D mountain and ride from it.", Dec(1), FunDoes.Map)
                { KeyWords = "{0} opens it while you ride", Actions = new[] { "map" } },
            new FunEntry("helmet-cam", "Helmet cam", "See the run from your head.", Dec(1), FunDoes.Switch)
                { Row = "camera", On = "helmet", Off = "chase", KeyWords = "{0} changes the camera", Actions = new[] { "camera" } },
            new FunEntry("more-resorts", "More resorts", "Real mountains to download and ride.", Dec(1), FunDoes.Resorts),
        };

        /// <summary>named only: there is nothing to press yet</summary>
        public static readonly IReadOnlyList<string> ComingSoon = new[]
        {
            "Ride with friends", "Judged park runs", "A trick book", "Outrun for two, one of you the yeti",
        };
    }
}

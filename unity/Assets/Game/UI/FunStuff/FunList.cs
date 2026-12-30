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
        /// <summary>the day of the release it came in</summary>
        public readonly DateTime Day;
        public readonly FunDoes Does;

        /// <summary>a switch's settings row, and the row's value when it is on and when it is off</summary>
        public string Row { get; private set; }
        public object On { get; private set; }
        public object Off { get; private set; }
        /// <summary>a second row it needs on; switching this off leaves that one alone</summary>
        public string Needs { get; private set; }
        /// <summary>on before the player ever chose it, so being on does not mean it was tried</summary>
        public bool OnAtFirst { get; private set; }

        /// <summary>the actions whose keys the card names, and the words round them ({0}, {1})</summary>
        public IReadOnlyList<string> Actions { get; private set; } = Array.Empty<string>();
        public string KeyWords { get; private set; } = "";

        public FunEntry(string id, string title, string line, DateTime day, FunDoes does)
        {
            (Id, Title, Line, Day, Does) = (id, title, line, day, does);
        }

        internal static FunEntry Switch(string id, string title, string line, DateTime day, string row, object on, object off,
            string needs = null, bool onAtFirst = false) =>
            new FunEntry(id, title, line, day, FunDoes.Switch) { Row = row, On = on, Off = off, Needs = needs, OnAtFirst = onAtFirst };

        internal FunEntry Keys(string words, params string[] actions)
        {
            (KeyWords, Actions) = (words, actions);
            return this;
        }
    }

    /// <summary>
    /// The fun things in the game, newest first. To add one, put it at the top with the day of the release it ships in; a new
    /// kind of button is a <see cref="FunDoes"/> that <see cref="FunState"/> describes and the app's FunFlow carries out.
    /// </summary>
    public static class FunList
    {
        static DateTime Dec(int day) => new DateTime(2026, 12, day);

        public static readonly IReadOnlyList<FunEntry> All = new[]
        {
            FunEntry.Switch("challenge-ghosts", "Challenge ghosts", "Race a ghost that fights back.", Dec(30),
                "ghostAbilities", true, false, needs: "timeTrials").Keys("{0} goes to the nearest course", "trial"),
            new FunEntry("night-lights", "Night lights", "Ride lit runs and parks after dark.", Dec(30), FunDoes.Lamps),
            new FunEntry("mountain-sounds", "New sounds", "Recorded snow, lifts, birds and lodges.", Dec(28), FunDoes.Nothing),
            new FunEntry("superpipe", "Superpipe", "Ride wall to wall, air over the lip.", Dec(23), FunDoes.Pipe),
            new FunEntry("terrain-parks", "Terrain parks", "Jumps, rails and boxes, built into the snow.", Dec(23), FunDoes.Park),
            FunEntry.Switch("snow-triggers", "Swing and dig", "Swing the board round or dig it in, by feel.", Dec(23),
                "snowTriggers", "dig", "classic", onAtFirst: true).Keys("{0} and {1} on snow", "acrossLeft", "acrossRight"),
            new FunEntry("gear-room", "Rider and outfits", "Dress your rider by the stove. Mind the yeti.", Dec(23), FunDoes.Gear),
            FunEntry.Switch("other-riders", "Other riders", "Share the runs and the chairs with a crowd.", Dec(21),
                "otherRiders", true, false),
            new FunEntry("replays", "Replays", "Watch your last run from any camera.", Dec(13), FunDoes.Replay)
                .Keys("{0} opens it while you ride", "replay"),
            FunEntry.Switch("skis", "Skis", "Two planks and poles instead of a board.", Dec(13), "discipline", "ski", "board"),
            new FunEntry("time-trials", "Time trials", "Race the ghost of your best run, gate to gate.", Dec(11), FunDoes.Trial),
            new FunEntry("outrun", "Outrun", "A snow monster chases you down the mountain.", Dec(1), FunDoes.Outrun)
                .Keys("{0} boosts", "boost"),
            new FunEntry("map-drop", "Drop in anywhere", "Pick a spot on the 3D mountain and ride from it.", Dec(1), FunDoes.Map)
                .Keys("{0} opens it while you ride", "map"),
            FunEntry.Switch("helmet-cam", "Helmet cam", "See the run from his head.", Dec(1), "camera", "helmet", "chase")
                .Keys("{0} changes the camera", "camera"),
            new FunEntry("more-resorts", "More resorts", "Real mountains to download and ride.", Dec(1), FunDoes.Resorts),
        };

        /// <summary>named only: there is nothing to press yet</summary>
        public static readonly IReadOnlyList<string> ComingSoon = new[]
        {
            "Ride with friends", "Judged park runs", "A trick book", "Outrun for two, one of you the yeti",
        };
    }
}

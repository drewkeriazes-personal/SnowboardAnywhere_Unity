using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>What pressing a card's button does now.</summary>
    public enum FunPress
    {
        /// <summary>no button</summary>
        None,
        /// <summary>switch its setting the other way</summary>
        Switch,
        /// <summary>take the player to it</summary>
        Go,
        /// <summary>this resort has none: open the resort picker</summary>
        OtherResort,
    }

    /// <summary>What the resort has and what the player is doing, as the cards read it.</summary>
    public struct FunWorld
    {
        public string Resort;
        /// <summary>the main menu before its resort has loaded</summary>
        public bool Loading;
        /// <summary>opened over a paused ride, not from the main menu</summary>
        public bool Riding;
        /// <summary>built in this resort's snow, not only listed in its pack</summary>
        public bool Parks, Pipe;
        public bool Lamps, Courses;
        /// <summary>why the replay cannot open, or null</summary>
        public string ReplayBlocked;
        /// <summary>the card whose button leaves a paused ride and waits for its second press, or null</summary>
        public string Sure;
    }

    /// <summary>A card as drawn.</summary>
    public readonly struct FunCard
    {
        public readonly bool New;
        public readonly string Status, Button;
        /// <summary>the line naming its key, "" for none</summary>
        public readonly string Key;
        public readonly FunPress Press;
        /// <summary>false leaves it off the page: the lamps where there are none, as no other resort is known to have them</summary>
        public readonly bool Shown;

        public FunCard(bool isNew, string status, string button, string key, FunPress press, bool shown) =>
            (New, Status, Button, Key, Press, Shown) = (isNew, status, button, key, press, shown);
    }

    /// <summary>
    /// The What's new page's rules without Unity: which entries were tried (saved apart from the settings, so Reset all does
    /// not bring the tags back), what each card says, what its button does, and which one a lift ride names.
    /// </summary>
    public sealed class FunState
    {
        /// <summary>the newest release the first time this PC had the page: what came out before it was never news here</summary>
        public const string SinceKey = "funSince";
        const string DayFormat = "yyyy-MM-dd";

        readonly ISaveStore _store;
        readonly Settings _settings;

        public FunState(ISaveStore store, Settings settings)
        {
            (_store, _settings) = (store, settings);
            Since(); // from the first launch, not from the first time the page opens
        }

        // ---------------------------------------------------------------- tried and new

        /// <summary>read on each ask: an import replaces it under a running game</summary>
        List<string> Tried() =>
            (JsonOut.read(_store, SaveImport.FunTried) as List<object>)?.OfType<string>().ToList() ?? new List<string>();

        DateTime Since()
        {
            if (DateTime.TryParseExact(JsonOut.read(_store, SinceKey) as string, DayFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var since)) return since;
            since = FunList.All.Max(e => e.Day).Value;
            _store.setItem(SinceKey, JsonOut.str(since.ToString(DayFormat, CultureInfo.InvariantCulture)));
            return since;
        }

        /// <summary>what has not been tried and can be, at this resort and in this jump mode</summary>
        List<FunEntry> Untried(FunWorld w)
        {
            var tried = Tried();
            return FunList.All.Where(e => !tried.Contains(e.Id) && CanDoHere(e, w)).ToList();
        }

        /// <summary>the resort has it, whatever the player is doing right now</summary>
        bool CanDoHere(FunEntry e, FunWorld w)
        {
            if (e.Does == FunDoes.Nothing) return true;
            (w.Loading, w.Riding, w.ReplayBlocked) = (false, true, null);
            var press = Press(e, w);
            return press != FunPress.None && press != FunPress.OtherResort;
        }

        /// <summary>the cards tagged NEW: untried, and in the release this player first had the page with, or later</summary>
        List<FunEntry> News(FunWorld w)
        {
            var since = Since();
            return Untried(w).Where(e => !(e.Day < since)).ToList();
        }

        public int NewCount(FunWorld w) => News(w).Count;

        /// <summary>the names on the main menu's link: the first of the new ones, or of the page once they are all tried</summary>
        public string Headline(FunWorld w)
        {
            var news = News(w);
            return string.Join("  ·  ", (news.Count > 0 ? news : FunList.All.Where(e => Shown(e, w))).Take(HeadlineCards).Select(e => e.Title));
        }

        const int HeadlineCards = 3;

        static bool Shown(FunEntry e, FunWorld w) => e.Does != FunDoes.Lamps || w.Lamps;

        /// <summary>these are tried; ids of another build stay in the save</summary>
        void Try(IEnumerable<FunEntry> entries)
        {
            var tried = Tried();
            var more = entries.Select(e => e.Id).Except(tried).ToList();
            if (more.Count == 0) return;
            _store.setItem(SaveImport.FunTried, JsonOut.arr(tried.Concat(more).Select(JsonOut.str)));
        }

        public void Try(FunEntry e) => Try(new[] { e });

        /// <summary>done from anywhere in the game, which counts as much as from the page</summary>
        public void Did(FunDoes what) => Try(FunList.All.Where(e => e.Does == what));

        /// <summary>what the player switched on elsewhere is tried too</summary>
        public void CountSwitchedOn() => Try(FunList.All.Where(e => !e.OnAtFirst && IsOn(e)));

        /// <summary>the page was read: what is on without being chosen has no more to try</summary>
        public void Seen(FunWorld w) => Try(FunList.All.Where(e => e.OnAtFirst && CanDoHere(e, w)));

        // ---------------------------------------------------------------- switches

        public bool IsOn(FunEntry e)
        {
            if (e.Does != FunDoes.Switch) return false;
            object now = SettingsRows.ById(e.Row).get(_settings);
            return (Equals(now, e.On) || Equals(now, e.AlsoOn))
                && (e.Needs == null || Equals(SettingsRows.ById(e.Needs).get(_settings), true));
        }

        /// <summary>why another setting has the last word on a switch (Arcade rides its own way), or null</summary>
        string Held(FunEntry e) => SettingsRows.ById(e.Row).note?.Invoke(_settings);

        /// <summary>switched the other way; the settings to apply, in order</summary>
        public IReadOnlyList<string> Flip(FunEntry e)
        {
            bool on = !IsOn(e);
            var changed = new List<string>();
            if (on && e.Needs != null) Set(e.Needs, true, changed);
            Set(e.Row, on ? e.On : e.Off, changed);
            return changed;
        }

        void Set(string row, object value, List<string> changed)
        {
            var r = SettingsRows.ById(row);
            if (Equals(r.get(_settings), value)) return;
            r.set(_settings, value);
            changed.Add(r.What);
        }

        // ---------------------------------------------------------------- the cards

        /// <summary>every card of <see cref="FunList.All"/> as it stands, in its order</summary>
        public IReadOnlyList<FunCard> Cards(FunWorld w, KeyLabels keys)
        {
            var news = News(w);
            return FunList.All.Select(e =>
            {
                var (status, button, press) = Now(e, w);
                return new FunCard(news.Contains(e), status, button, KeyLine(e, keys), press, Shown(e, w));
            }).ToList();
        }

        /// <summary>what the card's button does now</summary>
        public FunPress Press(FunEntry e, FunWorld w) => Now(e, w).press;

        (string status, string button, FunPress press) Now(FunEntry e, FunWorld w)
        {
            switch (e.Does)
            {
                case FunDoes.Nothing: return ("Always on", "", FunPress.None);
                case FunDoes.Switch: return Switch(e, w);
            }
            if (w.Loading) return NotLoaded;
            switch (e.Does)
            {
                case FunDoes.Park: return Place(e, w, w.Parks, "park");
                case FunDoes.Pipe: return Place(e, w, w.Pipe, "pipe");
                case FunDoes.Lamps: return Place(e, w, w.Lamps, "lit runs");
                case FunDoes.Replay:
                    if (!w.Riding) return ("Ride first, then watch it back", "", FunPress.None);
                    return w.ReplayBlocked != null ? (w.ReplayBlocked, "", FunPress.None) : ("", "Watch", FunPress.Go);
                case FunDoes.Gear: return ("", "Open", FunPress.Go);
                default: throw new ArgumentOutOfRangeException(nameof(e), e.Does, "a card with no words");
            }
        }

        static readonly (string, string, FunPress) NotLoaded = ("Once the resort has loaded", "", FunPress.None);

        static (string, string, FunPress) Place(FunEntry e, FunWorld w, bool here, string what)
        {
            if (here) return ($"At {w.Resort}", "Take me there", FunPress.Go);
            string other = e.FoundAt == null || e.FoundAt == w.Resort ? "" : $". {e.FoundAt} has one.";
            return ($"No {what} at {w.Resort}{other}", ResortButton(e, w), FunPress.OtherResort);
        }

        static string ResortButton(FunEntry e, FunWorld w) => w.Sure == e.Id ? "Press again to leave" : "Change resort";

        (string, string, FunPress) Switch(FunEntry e, FunWorld w)
        {
            if (Held(e) is string held) return (held, "", FunPress.None);
            if (IsOn(e)) return ("On", "Turn off", FunPress.Switch);
            if (e.Then != FunDoes.Trial) return ("Off", "Turn on", FunPress.Switch);
            return w.Loading ? NotLoaded : w.Courses ? ("Off", "Turn on and race", FunPress.Switch) : Place(e, w, false, "courses");
        }

        /// <summary>the card's keys on the device in hand, "" while it is off or when one of its actions has none there</summary>
        string KeyLine(FunEntry e, KeyLabels keys)
        {
            if (e.Actions.Count == 0 || e.Does == FunDoes.Switch && (!IsOn(e) || Held(e) != null)) return "";
            var bound = e.Actions.Select(keys.InHand).ToArray();
            return bound.Any(string.IsNullOrEmpty) ? "" : string.Format(e.KeyWords, bound);
        }

        /// <summary>the count beside the page's button, "" with nothing new</summary>
        public static string CountText(int n) => n > 0 ? $"{n} new" : "";

        // ---------------------------------------------------------------- the lift tip

        /// <summary>
        /// The line for tip number <paramref name="n"/>: the untried things this resort has, old or new, round and round; null
        /// with none left or the tips switched off.
        /// </summary>
        public string Tip(FunWorld w, int n)
        {
            if (!_settings.LiftTips) return null;
            var left = Untried(w);
            if (left.Count == 0) return null;
            var e = left[n % left.Count];
            return $"{e.Title}: {char.ToLowerInvariant(e.Line[0])}{e.Line.Substring(1)} Pause > What's new";
        }
    }
}

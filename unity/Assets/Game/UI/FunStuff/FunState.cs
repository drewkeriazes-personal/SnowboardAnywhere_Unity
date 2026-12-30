using System;
using System.Collections.Generic;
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
        /// <summary>it was on all along: only put the tag away</summary>
        Seen,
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
        public bool Lamps, Courses, OutrunRunning;
        /// <summary>why the replay cannot open, or null</summary>
        public string ReplayBlocked;
    }

    /// <summary>A card as drawn.</summary>
    public readonly struct FunCard
    {
        public readonly bool New;
        public readonly string Status, Button;
        public readonly FunPress Press;

        public FunCard(bool isNew, string status, string button, FunPress press) =>
            (New, Status, Button, Press) = (isNew, status, button, press);
    }

    /// <summary>
    /// The Fun stuff page's rules without Unity: which entries were tried (saved apart from the settings, so Reset all does
    /// not bring the tags back), what each card says, what its button does, and which one a lift ride names.
    /// </summary>
    public sealed class FunState
    {
        readonly ISaveStore _store;
        readonly Settings _settings;

        public FunState(ISaveStore store, Settings settings) => (_store, _settings) = (store, settings);

        // ---------------------------------------------------------------- tried

        /// <summary>read on each ask: an import replaces it under a running game</summary>
        List<string> Tried() =>
            (JsonOut.read(_store, SaveImport.FunTried) as List<object>)?.OfType<string>().ToList() ?? new List<string>();

        static bool CanTry(FunEntry e) => e.Does != FunDoes.Nothing;

        public bool IsNew(FunEntry e) => CanTry(e) && !Tried().Contains(e.Id);

        public int NewCount
        {
            get
            {
                var tried = Tried();
                return FunList.All.Count(e => CanTry(e) && !tried.Contains(e.Id));
            }
        }

        /// <summary>these are tried; ids of another build stay in the save</summary>
        void Try(IEnumerable<FunEntry> entries)
        {
            var tried = Tried();
            var more = entries.Where(CanTry).Select(e => e.Id).Except(tried).ToList();
            if (more.Count == 0) return;
            _store.setItem(SaveImport.FunTried, JsonOut.arr(tried.Concat(more).Select(JsonOut.str)));
        }

        public void Try(FunEntry e) => Try(new[] { e });

        /// <summary>done from anywhere in the game, which counts as much as from the page</summary>
        public void Did(FunDoes what) => Try(FunList.All.Where(e => e.Does == what && what != FunDoes.Switch));

        /// <summary>what the player switched on elsewhere is tried too</summary>
        public void CountSwitchedOn() => Try(FunList.All.Where(e => e.Does == FunDoes.Switch && !e.OnAtFirst && IsOn(e)));

        // ---------------------------------------------------------------- switches

        public bool IsOn(FunEntry e) => e.Does == FunDoes.Switch
            && Equals(SettingsRows.ById(e.Row).get(_settings), e.On)
            && (e.Needs == null || Equals(SettingsRows.ById(e.Needs).get(_settings), true));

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

        public FunCard Card(FunEntry e, in FunWorld w)
        {
            bool isNew = IsNew(e);
            var (status, button, press) = Now(e, w, isNew);
            return new FunCard(isNew, status, button, press);
        }

        (string status, string button, FunPress press) Now(FunEntry e, in FunWorld w, bool isNew)
        {
            switch (e.Does)
            {
                case FunDoes.Nothing: return ("Always on", "", FunPress.None);
                case FunDoes.Switch: return Switch(e, isNew);
                case FunDoes.Resorts: return ($"You are at {w.Resort}", "Change resort", FunPress.Go);
            }
            if (w.Loading) return ("Once the resort has loaded", "", FunPress.None);
            switch (e.Does)
            {
                case FunDoes.Park: return Place(w.Parks, "park", w.Resort);
                case FunDoes.Pipe: return Place(w.Pipe, "pipe", w.Resort);
                case FunDoes.Trial: return Place(w.Courses, "courses", w.Resort);
                // no button for another resort: no published pack has lamps
                case FunDoes.Lamps: return w.Lamps ? Place(true, "", w.Resort) : ($"No lit runs at {w.Resort}", "", FunPress.None);
                case FunDoes.Outrun:
                    return w.OutrunRunning ? ("Running now", "Start again", FunPress.Go) : ("", "Start the chase", FunPress.Go);
                case FunDoes.Replay:
                    if (!w.Riding) return ("Ride first, then watch it back", "", FunPress.None);
                    return w.ReplayBlocked != null ? (w.ReplayBlocked, "", FunPress.None) : ("", "Watch", FunPress.Go);
                case FunDoes.Gear: return ("", "Open", FunPress.Go);
                case FunDoes.Map: return ("", "Open the map", FunPress.Go);
                default: throw new ArgumentOutOfRangeException(nameof(e), e.Does, "a card with no words");
            }
        }

        static (string, string, FunPress) Place(bool here, string what, string resort) => here
            ? ($"At {resort}", "Take me there", FunPress.Go)
            : ($"No {what} at {resort}", "Change resort", FunPress.OtherResort);

        (string, string, FunPress) Switch(FunEntry e, bool isNew)
        {
            if (!IsOn(e)) return ("Off", "Turn on", FunPress.Switch);
            // on, but the setting says something else holds it back (Arcade has no swing or dig)
            string status = SettingsRows.ById(e.Row).note?.Invoke(_settings) ?? "On";
            return isNew && e.OnAtFirst ? (status, "Got it", FunPress.Seen) : (status, "Turn off", FunPress.Switch);
        }

        /// <summary>the card's key in the words for it, "" when it has none or one of its actions is not bound</summary>
        public static string KeyLine(FunEntry e, IKeyLabels keys)
        {
            var bound = e.Actions.Select(keys.K).ToArray();
            return bound.Length == 0 || bound.Any(string.IsNullOrEmpty) ? "" : string.Format(e.KeyWords, bound);
        }

        /// <summary>the count beside the page's button, "" with nothing new</summary>
        public static string CountText(int n) => n > 0 ? $"{n} new" : "";

        // ---------------------------------------------------------------- the lift tip

        /// <summary>
        /// The line for the <paramref name="n"/>th tip: the untried things this resort can show, round and round; null with
        /// none left or the tips switched off.
        /// </summary>
        public string Tip(FunWorld w, int n)
        {
            if (!_settings.LiftTips) return null;
            (w.Loading, w.Riding, w.ReplayBlocked) = (false, true, null); // he is on a lift now, not when he tries it
            var left = FunList.All.Where(e => Card(e, w) is var c && c.New && c.Press != FunPress.None && c.Press != FunPress.OtherResort)
                .ToList();
            if (left.Count == 0) return null;
            var e = left[n % left.Count];
            return $"{e.Title}: {char.ToLowerInvariant(e.Line[0])}{e.Line.Substring(1)} Pause > Fun stuff";
        }
    }
}

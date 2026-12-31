using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>one music track in Settings > Credits (TS Credit)</summary>
    public sealed class Credit
    {
        public string Title { get; set; }
        public string Artist { get; set; }
        public string License { get; set; }
        public string Url { get; set; }
        public string Playlist { get; set; }
    }

    /// <summary>
    /// FEAT-455 (U-72): the settings screen's key and controller slots (TS SettingsOverlay drawKeys, listenKey,
    /// listenPad; FEAT-124, FEAT-137), the fixed-buttons line and Credits. Two slots per action; a slot in red shares its
    /// key with another action. Select a slot, then press a key (or the right mouse button): Esc cancels, Delete clears.
    /// A controller slot waits for every button to be let go, then takes the next press (Esc or 6 s cancels, Delete or
    /// Backspace clears; the pause buttons are never taken). The menus ignore input while a slot waits.
    /// </summary>
    public sealed partial class SettingsScreen
    {
        /// <summary>a slot button's action, slot index and whether it is a controller slot</summary>
        sealed class Slot { public string action; public int i; public bool pad; }

        Slot listening;
        int listenFrame;
        float listenT;
        bool padArmed;

        void DrawSlots()
        {
            CancelListen();
            string kind = MenuNav.padKind;
            var keysHost = el.Q("mount-keys");
            keysHost.Clear();
            var owner = new Dictionary<string, List<string>>();
            foreach (var a in s.KeyMap.Keys.Union(Settings.OWN_ACTIONS.Select(o => o.action)))
                foreach (var c in s.keys(a)) { if (!owner.TryGetValue(c, out var l)) owner[c] = l = new List<string>(); l.Add(a); }
            foreach (var (g, list) in Settings.KEY_GROUPS.Concat(Settings.OWN_GROUPS))
            {
                Text(keysHost, "sub", g.ToUpperInvariant());
                foreach (var (act, label) in list)
                {
                    var ctl = KeyRow(keysHost, label, act, false, string.Join(" / ", editor.DefaultKeys(act).Select(Settings.KeyName)));
                    var codes = s.keys(act);
                    for (int i = 0; i < 2; i++)
                    {
                        string c = i < codes.Count ? codes[i] : "";
                        bool clash = c != "" && owner[c].Count > 1;
                        SlotBtn(ctl, Settings.KeyName(c), clash, new Slot { action = act, i = i });
                    }
                }
            }
            el.Q("mount-pad-help").Clear();
            Text(el.Q("mount-pad-help"), "txt", $"L stick steers and leans (up / down: {(Swings ? "point downhill and sit back; in the air R1 flips you forward and L1 back" : "tuck and brake")}), R stick looks, {MenuNav.PadGlyph(kind, Settings.PAD.START)} or {MenuNav.PadGlyph(kind, Settings.PAD.HOME)} pauses. "
                + $"In menus: the D-pad or L stick move, {MenuNav.PadGlyph(kind, 0)} picks, {MenuNav.PadGlyph(kind, 1)} goes back, {MenuNav.PadGlyph(kind, 4)} {MenuNav.PadGlyph(kind, 5)} switch category, hold {MenuNav.PadGlyph(kind, 3)} to peek, {MenuNav.PadGlyph(kind, 2)} resets.");
            var padHost = el.Q("mount-padkeys");
            padHost.Clear();
            var powner = new Dictionary<int, List<string>>();
            // a rail action shares its trigger with the tuck or the brake on purpose, so it is no clash
            foreach (var a in s.PadMap.Keys.Except(Settings.OWN_ACTIONS.Select(o => o.action)))
                foreach (var b in s.padKeys(a)) { if (!powner.TryGetValue(b, out var l)) powner[b] = l = new List<string>(); l.Add(a); }
            foreach (var (g, list) in Settings.PAD_GROUPS.Concat(Settings.OWN_GROUPS))
            {
                Text(padHost, "sub", g.ToUpperInvariant());
                foreach (var (act, label) in list)
                {
                    var ctl = KeyRow(padHost, label, act, true, string.Join(" / ", editor.DefaultPadKeys(act).Select(b => MenuNav.PadGlyph(kind, b))));
                    var bs = s.padKeys(act);
                    bool Clash(int b) => powner.TryGetValue(b, out var own) && own.Contains(act) && own.Count > 1;
                    for (int i = 0; i < 2; i++)
                        SlotBtn(ctl, i < bs.Count ? MenuNav.PadGlyph(kind, bs[i]) : "-", i < bs.Count && Clash(bs[i]), new Slot { action = act, i = i, pad = true });
                }
            }
            DrawCredits();
            if (Filtering) ApplySearch();
            if (o != null) screen.Refresh();
        }

        /// <summary>TS drawCredits: the loaded playlists' tracks (title, artist, licence, source, playlist), textures, fonts</summary>
        void DrawCredits()
        {
            var host = el.Q("mount-credits");
            host.Clear();
            var tracks = o?.credits?.Invoke().ToList() ?? new List<Credit>();
            if (tracks.Count > 0)
            {
                Text(host, "sub", "MUSIC");
                foreach (var t in tracks)
                {
                    var row = Add(host, "credit-row");
                    Text(row, "credit", t.Title + (string.IsNullOrEmpty(t.Artist) ? "" : $" by {t.Artist}"));
                    if (!string.IsNullOrEmpty(t.License)) Text(row, "credit-dim", $"({t.License})");
                    if (!string.IsNullOrEmpty(t.Url)) { var url = t.Url; Btn(row, "credit-link", "source", () => Application.OpenURL(url)); }
                    if (!string.IsNullOrEmpty(t.Playlist)) Text(row, "credit-dim", t.Playlist);
                }
                Text(host, "credit", "Playlists without tracks play the built-in jukebox (procedural, no samples).").AddToClassList("credit-dim");
            }
            else
                Text(host, "credit", "No music installed: the built-in jukebox plays procedural music in each playlist's style. "
                    + "Download the stations' tracks in Audio > Music download, or put your own in the music folder (see the README).")
                    .AddToClassList("credit-dim");
            Text(host, "sub", "TEXTURES");
            Text(host, "credit", "Rock and talus: Rock030, Gravel040 by ambientCG.com (CC0)");
            Text(host, "sub", "FONTS");
            Text(host, "credit", "Barlow and Barlow Condensed by The Barlow Project Authors (SIL Open Font License)");
        }

        /// <summary>the triggers swing the board on the snow (Settings > Feature flags)</summary>
        bool Swings => s.str("snowTriggers") != "classic" && s.str("jumpMode") != "arcade";

        VisualElement KeyRow(VisualElement host, string label, string action, bool pad, string dflt)
        {
            var row = Add(host, "keyrow");
            row.userData = label.ToLowerInvariant();
            var names = Add(row, "names");
            Text(names, "lbl", label);
            DefaultBtn(names, () => PutBackSlot(new Slot { action = action, pad = pad }));
            bool changed = editor.IsSlotChanged(action, pad);
            FillDefault(row, changed, SettingsEditor.DefaultLine(changed, dflt == "" ? "none" : dflt));
            var ctl = Add(row, "ctl");
            ctl.AddToClassList("keys");
            return ctl;
        }

        void SlotBtn(VisualElement ctl, string text, bool clash, Slot slot)
        {
            Button b = null;
            b = Btn(ctl, "key", text, () => Listen(b));
            b.AddToClassList("nav");
            b.EnableInClassList("clash", clash);
            b.EnableInClassList("pad", slot.pad);
            b.EnableInClassList(NavScreen.PadSkip, !slot.pad); // a controller can't press a keyboard key
            b.userData = slot;
        }

        Button SlotButton(Slot slot) => el.Query<Button>(className: "key").Where(b => b.userData is Slot x && x.action == slot.action && x.i == slot.i && x.pad == slot.pad).First();

        void Listen(Button b)
        {
            var slot = (Slot)b.userData;
            CancelListen();
            b = SlotButton(slot);
            screen.Focus(b, false);
            b.text = "...";
            b.AddToClassList("listening");
            listening = slot;
            listenFrame = Time.frameCount;
            listenT = 0;
            padArmed = false;
            MenuNav.suspended = true;
        }

        void CancelListen()
        {
            if (listening == null) return;
            listening = null;
            MenuNav.suspended = false;
            DrawSlots();
        }

        void SetKey(Slot slot, string code)
        {
            s.KeyMap[slot.action] = Rebound(s.keys(slot.action), slot.i, code == null ? new string[0] : new[] { code });
            Commit("keys");
        }

        void SetButton(Slot slot, params int[] button)
        {
            s.PadMap[slot.action] = Rebound(s.padKeys(slot.action), slot.i, button);
            Commit("padKeys");
        }

        /// <summary>an action's bindings with slot i's (if it has one) out and the given one (none: cleared) in its place</summary>
        static List<T> Rebound<T>(List<T> bound, int i, T[] with)
        {
            i = Mathf.Min(i, bound.Count);
            if (i < bound.Count) bound.RemoveAt(i);
            bound.InsertRange(i, with);
            return bound.Take(2).ToList();
        }

        void Done(Slot slot)
        {
            listening = null;
            MenuNav.suspended = false;
            DrawSlots();
            screen.Focus(SlotButton(slot), false);
            screen.Refresh(); // the Changed list drops an action set back to its defaults
        }

        void TickListen()
        {
            var slot = listening;
            if (slot == null || Time.frameCount == listenFrame) return; // the Enter or Cross that opened the slot
            var kb = Keyboard.current;
            if (!slot.pad)
            {
                string code = Bindings.PressedKey();
                if (code == null) return;
                if (code != "Escape") SetKey(slot, code == "Delete" ? null : code);
                Done(slot);
                return;
            }
            listenT += Time.unscaledDeltaTime;
            if (kb != null && (kb.deleteKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame)) { SetButton(slot); Done(slot); return; }
            if (kb != null && kb.anyKey.wasPressedThisFrame || listenT > 6) { Done(slot); return; }
            int down = Bindings.DownButton(Gamepad.current);
            if (!padArmed) { if (down < 0) padArmed = true; }
            else if (down >= 0) { if (!Settings.PAUSE_BUTTONS.Contains(down)) SetButton(slot, down); Done(slot); }
        }
    }
}

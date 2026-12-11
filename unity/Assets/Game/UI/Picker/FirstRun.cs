using System;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Sim;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Picker
{
    /// <summary>
    /// FEAT-487: the screen the game opens on when it has no resort to load (TS BUG-105, ui/FirstRun.ts): no pack on disk,
    /// or a picked resort whose pack is not there or does not load (`error`, shown as is). It holds the resort picker over
    /// the plain menu background, every row a Download (or Ride for a pack on disk); a finished download goes to the resort
    /// through `go` (App.SwitchResort). Vail's row takes the focus when listed, as the TS launcher fetches Vail first. Offline
    /// the list is empty and the screen says so, with Retry. `get` (the -get option) picks that resort's row by itself once
    /// the list is in, so a test can take a player with no packs to the menu.
    /// </summary>
    public sealed class FirstRun
    {
        public const string Suggested = "vail";
        public readonly VisualElement el;
        public readonly ResortPicker picker;
        public readonly Label note;
        public readonly Button retry;
        string _get;

        public FirstRun(PackLibrary lib, ISaveStore store, Action<string> go, string error = null, ResortBuilds builds = null,
            string get = null)
        {
            _get = get;
            el = new VisualElement { name = "menu" };
            el.AddToClassList("first-run");
            var title = Add(el, "title");
            Text(title, "region", "SNOWBOARD ANYWHERE");
            Text(title, "h1", error != null ? "RESORT NOT FOUND" : "NO RESORTS YET");
            Text(title, "facts", error ?? "Download a resort to ride. It is saved in your user folder, so each one downloads once.");

            // current "" so every row loads or downloads; Esc has nothing to go back to
            picker = new ResortPicker(lib, store, "", go, pinned: true, builds: builds);
            picker.el.Q<Label>("ph").text = error != null ? "PICK A RESORT" : "GET A RESORT";
            note = Text(picker.el, "fr-note", "");
            retry = new Button(Load) { name = "retry", text = "RETRY", focusable = false };
            retry.AddToClassList("link");
            retry.AddToClassList("nav");
            picker.el.Add(retry);
            el.Add(picker.el);

            Add(el, "spacer");
            var hints = Add(Add(el, "foot"), "hintbar");
            foreach (var (k, what) in new[] { ("Enter / Space", "Select"), ("↑↓", "Move") })
            {
                var h = Add(hints, "hint");
                Text(h, "kbd", k);
                Text(h, "hint-text", what);
            }
        }

        /// <summary>list the resorts (again, on Retry): the catalog's, or the offline note and Retry</summary>
        public async void Load()
        {
            note.text = "Looking for resorts to download...";
            retry.style.display = DisplayStyle.None;
            var cat = await picker.Open();
            bool online = cat != null;
            note.text = online ? "Pick one: it downloads and opens when it is ready."
                : "Could not reach the resort list. Check your internet connection, then Retry.";
            retry.style.display = online ? DisplayStyle.None : DisplayStyle.Flex;
            if (!online) picker.nav.Focus(retry);
            else picker.Focus(Suggested);
            if (!online || _get == null) return;
            // once: picking a row whose download runs cancels it
            if (!picker.Pick(_get)) UnityEngine.Debug.LogError($"FirstRun: -get {_get} is not a resort in the list");
            _get = null;
        }

        static VisualElement Add(VisualElement parent, string cls)
        {
            var e = new VisualElement();
            e.AddToClassList(cls);
            parent.Add(e);
            return e;
        }

        static Label Text(VisualElement parent, string cls, string text)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            parent.Add(l);
            return l;
        }
    }
}

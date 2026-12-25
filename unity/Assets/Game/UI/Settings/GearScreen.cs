using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The gear room's screen: a panel down the left with the stops (Rider, Outfit, Goggles) and the stop's rows, the room
    /// itself clear to its right, where a drag turns the rider. It writes the settings as Settings > Rider does and tells
    /// the room what moved; the room (App's GearRoom) draws it. Keys and pad through <see cref="MenuNav"/>.
    /// </summary>
    public sealed class GearScreen
    {
        public readonly VisualElement el = new VisualElement { name = "gear" };
        /// <summary>a setting changed: "save", then the row's `what` (as the pause menu's quick rows)</summary>
        public Action<string> onChange;
        /// <summary>a colour is being picked: the settings hold it, unsaved, for the rider to wear</summary>
        public Action previewed;
        /// <summary>a row changed the gear, stepped left (-1) or right (1)</summary>
        public Action<string, int> changed;
        /// <summary>the camera should look at this stop, and there at this part</summary>
        public Action<GearStop, GearPart> looked;
        /// <summary>the rider turned by a drag, in panel widths (+ to the right)</summary>
        public Action<float> dragged;
        /// <summary>a click on the room, not a drag: where, 0..1 across and up the screen</summary>
        public Action<Vector2> pointed;
        public Action done;
        public readonly NavScreen nav;
        public GearStop stop { get; private set; }
        public ColourSheet Colours { get; } = new ColourSheet();
        public OutfitSheet Outfits { get; } = new OutfitSheet();

        static readonly string[] StopLabel = { "RIDER", "OUTFIT", "GOGGLES" };

        readonly Settings settings;
        readonly VisualElement panel, tabs, hintBar, black, turn;
        readonly VisualElement[] pages = new VisualElement[StopLabel.Length];
        readonly Label placeEl, descEl;
        /// <summary>how far a press moves and is still a click (px)</summary>
        const float ClickWithin = 6;
        float dragX;
        Vector2 pressedAt;
        bool moved;

        public GearScreen(Settings settings)
        {
            this.settings = settings;
            el.styleSheets.Add(UnityEngine.Resources.Load<StyleSheet>("SnowboardAnywhere/Gear"));
            turn = SettingsScreen.Add(el, "turn");
            turn.RegisterCallback<PointerDownEvent>(e =>
            {
                (dragX, pressedAt, moved) = (e.position.x, e.position, false);
                turn.CapturePointer(e.pointerId);
            });
            turn.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!turn.HasPointerCapture(e.pointerId)) return;
                moved |= Vector2.Distance(e.position, pressedAt) > ClickWithin;
                if (!moved) return;
                float wide = Mathf.Max(1, el.layout.width);
                dragged?.Invoke((e.position.x - dragX) / wide);
                dragX = e.position.x;
            });
            turn.RegisterCallback<PointerUpEvent>(e =>
            {
                if (!turn.HasPointerCapture(e.pointerId)) return;
                turn.ReleasePointer(e.pointerId);
                var room = el.worldBound;
                if (!moved && room.width > 0 && room.height > 0)
                    pointed?.Invoke(new Vector2((e.position.x - room.x) / room.width, 1 - (e.position.y - room.y) / room.height));
            });

            panel = SettingsScreen.Add(el, "panel");
            placeEl = SettingsScreen.Text(panel, "eyebrow", "");
            SettingsScreen.Text(panel, "title", "GEAR");
            tabs = SettingsScreen.Add(panel, "tabs");
            for (int i = 0; i < StopLabel.Length; i++)
            {
                var to = (GearStop)i;
                SettingsScreen.Btn(tabs, "tab", StopLabel[i], () => Go(to)).name = "tab-" + to;
                pages[i] = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden };
                pages[i].AddToClassList("page");
                panel.Add(pages[i]);
                pages[i].name = "page-" + to;
                foreach (string id in GearRows.Ids(to)) BuildRow(pages[i], id);
            }
            descEl = SettingsScreen.Text(panel, "desc", "");
            SettingsScreen.Add(panel, "spacer");
            var finish = SettingsScreen.Btn(panel, "done", "DONE", () => done?.Invoke());
            finish.name = "gear-done";
            finish.AddToClassList("nav");
            FocusRing.Add(finish, FocusLook.Gap);
            hintBar = SettingsScreen.Add(panel, "hintbar");
            black = SettingsScreen.Add(el, "black");
            black.pickingMode = PickingMode.Ignore;

            nav = new NavScreen(panel)
            {
                primary = () => pages[(int)stop].Query(className: "row").Where(NavScreen.Shown).First(),
                onBack = () => done?.Invoke(),
                onIntent = Intend,
                onFocus = _ => Look(),
                onInputKind = Hints,
            };
            el.style.display = DisplayStyle.None;
        }

        void BuildRow(VisualElement page, string id)
        {
            var row = SettingsScreen.Add(page, "row");
            row.name = "g-" + id;
            row.userData = id;
            row.AddToClassList("nav");
            SettingsScreen.Text(row, "lbl", GearRows.Label(id));
            var ctl = SettingsScreen.Add(row, "ctl");
            void Step(int d) { nav.Focus(row, false); Change(id, d); }
            bool steps = id != SettingsRows.MyOutfits;
            if (steps) SettingsScreen.Btn(ctl, "arr", "‹", () => Step(-1));
            SettingsScreen.Add(ctl, "chip");
            SettingsScreen.Text(ctl, "val", "");
            if (steps) SettingsScreen.Btn(ctl, "arr", "›", () => Step(1));
            row.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target is Button) return;
                nav.Focus(row, false);
                if (GearRows.Opens(id)) OpenSheet(id);
            });
        }

        /// <summary>the colour wheel or the player's outfits, in the panel's place</summary>
        public void OpenSheet(string id)
        {
            panel.style.visibility = Visibility.Hidden;
            void Back()
            {
                panel.style.visibility = Visibility.Visible;
                Fill();
            }
            if (id == SettingsRows.MyOutfits)
            {
                Outfits.Open(el, false, settings, worn =>
                {
                    onChange?.Invoke("save");
                    if (!worn) return;
                    onChange?.Invoke("outfit");
                    changed?.Invoke(id, 1);
                }, Back);
                return;
            }
            var row = SettingsRows.ById(id);
            Colours.Open(el, false, settings, row, GearRows.Label(id), () => previewed?.Invoke(), kept =>
            {
                Back();
                if (kept) Took(row, 1);
            });
        }

        bool Intend(Intent i, bool down)
        {
            if (!down) return false;
            if (i == Intent.prevCat || i == Intent.nextCat)
            {
                int n = StopLabel.Length;
                Go((GearStop)(((int)stop + (i == Intent.nextCat ? 1 : -1) + n) % n));
                return true;
            }
            if (!(nav.focused?.userData is string id)) return false;
            if (i == Intent.left || i == Intent.right) Change(id, i == Intent.left ? -1 : 1);
            else if (i == Intent.select && GearRows.Opens(id)) OpenSheet(id);
            else if (i == Intent.select) Change(id, 1);
            else return false;
            return true;
        }

        /// <summary>a row one step on, saved and applied as Settings applies it</summary>
        public void Change(string id, int d)
        {
            if (!GearRows.TryStep(settings, id, d, out var next)) return;
            var row = SettingsRows.ById(id);
            row.set(settings, next);
            Took(row, d);
        }

        /// <summary>a piece taken off the wall: its row set to `value`, and shown with the focus on it</summary>
        public void Pick(string id, object value)
        {
            if (stop != GearStop.Rider) Go(GearStop.Rider);
            nav.Focus(pages[(int)stop].Q("g-" + id), false);
            var row = SettingsRows.ById(id);
            row.set(settings, value);
            Took(row, 1);
        }

        void Took(Row row, int d)
        {
            onChange?.Invoke("save");
            onChange?.Invoke(row.What);
            Fill();
            changed?.Invoke(row.id, d);
        }

        /// <summary>the next stop: its rows up, the camera told</summary>
        public void Go(GearStop to)
        {
            stop = to;
            Fill();
            nav.FocusPrimary();
            Look();
        }

        void Look()
        {
            string id = nav.focused?.userData as string;
            Describe(id);
            Hints();
            looked?.Invoke(stop, id == null ? GearPart.Whole : GearRows.Part(id));
        }

        void Describe(string id) =>
            descEl.text = id == null ? "" : GearRows.Off(settings, id) ?? SettingsRows.ById(id).desc(settings);

        void Fill()
        {
            for (int i = 0; i < pages.Length; i++)
            {
                bool on = i == (int)stop;
                tabs[i].EnableInClassList("on", on);
                pages[i].style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            }
            foreach (var row in pages[(int)stop].Children())
            {
                string id = (string)row.userData, hex = GearRows.Hex(settings, id);
                row.style.display = GearRows.Shown(settings, id) ? DisplayStyle.Flex : DisplayStyle.None;
                row.EnableInClassList("off", GearRows.Off(settings, id) != null);
                row.Q<Label>(className: "val").text = GearRows.Value(settings, id);
                var chip = row.Q(className: "chip");
                chip.style.display = hex != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (hex != null && ColorUtility.TryParseHtmlString(hex, out var c)) chip.style.backgroundColor = c;
            }
            nav.Refresh();
            if (nav.focused?.userData is string at) Describe(at);
        }

        void Hints()
        {
            string id = nav?.focused?.userData as string;
            var open = id == null || !GearRows.Opens(id) ? ("", "") : ("select", id == SettingsRows.MyOutfits ? "Open" : "Colour wheel");
            MenuNav.Hints(hintBar, ("move", "Move"), ("adjust", "Change"), open, ("cat", "Rider / Outfit / Goggles"), ("back", "Done"));
            SettingsScreen.Text(hintBar, "hint-text", MenuNav.lastWasPad ? "Right stick turns the rider" : "Drag to turn the rider");
        }

        /// <summary>up at the Rider stop with the panel away, taking the keys (the room opens under black)</summary>
        public void Show(string place)
        {
            placeEl.text = place.ToUpperInvariant();
            el.style.display = DisplayStyle.Flex;
            Panel(false);
            stop = GearStop.Rider;
            Fill();
            MenuNav.Push(nav);
            Hints();
        }

        /// <summary>the panel and the drag area shown, once there is a room behind them</summary>
        public void Panel(bool on)
        {
            panel.style.visibility = on ? Visibility.Visible : Visibility.Hidden;
            turn.style.visibility = panel.style.visibility;
        }

        /// <summary>how black the screen is, 0..1</summary>
        public void Black(float k) => black.style.opacity = k;

        /// <summary>the keys back to the screen under this one; the black stays until <see cref="Hide"/></summary>
        public void Release()
        {
            Colours.Cancel();
            Outfits.Close();
            Panel(false);
            MenuNav.Pop(nav);
        }

        public void Hide() => el.style.display = DisplayStyle.None;
    }
}

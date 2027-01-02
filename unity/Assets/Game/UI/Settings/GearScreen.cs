using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The gear room's screen: a panel down the left with the stops (Rider, Board, Outfit, Goggles) and the stop's rows, the
    /// room itself clear to its right, where a drag turns the rider or the board, whose card is on the far side. It writes the settings
    /// as Settings > Rider does and tells
    /// the room what moved; the room (App's GearRoom) draws it. Keys and pad through <see cref="MenuNav"/>.
    /// </summary>
    public sealed class GearScreen
    {
        public readonly VisualElement el = new VisualElement { name = "gear" };
        /// <summary>a setting changed: "save", then the row's `what` (as the pause menu's quick rows)</summary>
        public Action<string> onChange;
        /// <summary>a colour or an outfit is being tried: the settings hold it, unsaved, for the rider to wear</summary>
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
        /// <summary>
        /// the player did something, a press (true) or only a move of the mouse, before it does anything here; true when it only
        /// woke the menu and is to do no more
        /// </summary>
        public Func<bool, bool> touched;
        public readonly NavScreen nav;
        public GearStop stop { get; private set; }
        public ColourSheet Colours { get; } = new ColourSheet();
        public OutfitSheet Outfits { get; } = new OutfitSheet();

        static readonly string[] StopLabel = { "RIDER", "BOARD", "OUTFIT", "GOGGLES" };

        readonly Settings settings;
        readonly VisualElement panel, tabs, hintBar, black, turn, cardAt;
        readonly BoardCard card = new BoardCard();
        readonly VisualElement[] pages = new VisualElement[StopLabel.Length];
        readonly Label placeEl, descEl;
        /// <summary>how far a press moves and is still a click (px)</summary>
        const float ClickWithin = 6;
        /// <summary>the left stick this far over, squared, is the player's hand and not its rest</summary>
        const float StickUsed = 0.1f;
        float dragX;
        Vector2 pressedAt, mouseAt;
        bool moved, swallow;

        public GearScreen(Settings settings)
        {
            this.settings = settings;
            el.styleSheets.Add(UnityEngine.Resources.Load<StyleSheet>("SnowboardAnywhere/Gear"));
            el.RegisterCallback<PointerDownEvent>(e => Waking(e, true), TrickleDown.TrickleDown);
            el.RegisterCallback<WheelEvent>(e => Waking(e, true), TrickleDown.TrickleDown);
            el.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (Vector2.Distance(e.position, mouseAt) < ClickWithin) return; // a knock of the desk
                mouseAt = e.position;
                Waking(e, false);
            }, TrickleDown.TrickleDown);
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
                // a piece picked under a sheet would save what is only being tried
                if (!moved && !SheetOpen && room.width > 0 && room.height > 0)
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
            cardAt = SettingsScreen.Add(el, "card");
            cardAt.pickingMode = PickingMode.Ignore;
            cardAt.Add(card.Root);
            black = SettingsScreen.Add(el, "black");
            black.pickingMode = PickingMode.Ignore;

            nav = new NavScreen(panel)
            {
                primary = () => pages[(int)stop].Query(className: "row").Where(NavScreen.Shown).First(),
                onBack = () => done?.Invoke(),
                onIntent = Intend,
                onFocus = _ => Look(),
                onInputKind = Hints,
                onFrame = (d, _) => Devices(d),
            };
            el.style.display = DisplayStyle.None;
        }

        void Waking(EventBase e, bool press)
        {
            if (touched != null && touched(press)) e.StopImmediatePropagation();
        }

        /// <summary>a key or button that only wakes the menu is kept from it, and a direction held waits to be let go</summary>
        void Devices(in DeviceSnapshot d)
        {
            bool press = d.AnyKeyPressed || d.DpadMoved || d.StickX * d.StickX + d.StickY * d.StickY > StickUsed;
            for (int i = 0; i < Settings.PAD.BUTTONS; i++) press |= d.PadPressed(i);
            swallow = press && touched != null && touched(true);
            if (swallow) MenuNav.Settle();
        }

        void BuildRow(VisualElement page, string id)
        {
            var row = SettingsScreen.Add(page, "row");
            row.name = "g-" + id;
            row.userData = id;
            row.AddToClassList("nav");
            if (SettingsRows.ById(id).kind == RowKind.color) BuildSwatches(row, id);
            else BuildStepper(row, id);
            row.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target is Button) return;
                nav.Focus(row, false);
                if (GearRows.Opens(id)) OpenSheet(id);
            });
        }

        void BuildStepper(VisualElement row, string id)
        {
            SettingsScreen.Text(row, "lbl", GearRows.Label(id));
            var ctl = SettingsScreen.Add(row, "ctl");
            void Step(int d) { nav.Focus(row, false); Change(id, d); }
            SettingsScreen.Btn(ctl, "arr", "‹", () => Step(-1));
            SettingsScreen.Text(ctl, "val", "");
            SettingsScreen.Btn(ctl, "arr", "›", () => Step(1));
            if (!GearRows.Opens(id)) return;
            var all = Opener(row, ctl, id);
            for (int i = 0; i < 4; i++) SettingsScreen.Add(all, "cell").pickingMode = PickingMode.Ignore;
        }

        /// <summary>a colour's choices under its name: the player's own first while worn, the presets', then the wheel</summary>
        void BuildSwatches(VisualElement row, string id)
        {
            row.AddToClassList("colours");
            var head = SettingsScreen.Add(row, "head");
            SettingsScreen.Text(head, "lbl", GearRows.Label(id));
            SettingsScreen.Text(head, "val", "");
            var strip = SettingsScreen.Add(row, "strip");
            Swatch("");
            foreach (var (_, hex) in GearRows.Colours(id)) Swatch(hex);
            var wheel = new ColourWheel((_, __) => { }) { pickingMode = PickingMode.Ignore };
            Opener(row, strip, id).Add(wheel);

            void Swatch(string hex)
            {
                var b = SettingsScreen.Btn(strip, "sw", "", () =>
                {
                    nav.Focus(row, false);
                    if (hex != "" && hex != GearRows.Hex(settings, id)) Set(id, hex);
                });
                b.userData = hex;
                var ink = SettingsScreen.Add(b, "ink");
                ink.pickingMode = PickingMode.Ignore;
                if (hex != "") ink.style.backgroundColor = SideSheet.Colour(hex);
            }
        }

        /// <summary>the mouse's way to a row's sheet, as select is the keys'</summary>
        Button Opener(VisualElement row, VisualElement parent, string id) => SettingsScreen.Btn(parent, "open", "", () =>
        {
            nav.Focus(row, false);
            OpenSheet(id);
        });

        /// <summary>the colour wheel or the outfits, in the panel's place</summary>
        public void OpenSheet(string id)
        {
            panel.style.visibility = Visibility.Hidden;
            void Back()
            {
                panel.style.visibility = Visibility.Visible;
                Fill();
            }
            if (id == SettingsRows.Outfit)
            {
                Outfits.Open(el, false, settings, () => previewed?.Invoke(), worn =>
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
            if (swallow) return true;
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
            if (GearRows.TryStep(settings, id, d, out var next)) Set(id, next, d);
        }

        void Set(string id, object value, int d = 1)
        {
            var row = SettingsRows.ById(id);
            row.set(settings, value);
            Took(row, d);
        }

        /// <summary>a piece taken off the wall: its row set to `value`, and shown with the focus on it</summary>
        public void Pick(string id, object value)
        {
            if (stop != GearRows.StopOf(id)) Go(GearRows.StopOf(id));
            nav.Focus(pages[(int)stop].Q("g-" + id), false);
            Set(id, value);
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
                if (hex != null) FillSwatches(row, id, hex);
            }
            cardAt.style.display = stop == GearStop.Board ? StyleKeyword.Null : new StyleEnum<DisplayStyle>(DisplayStyle.None);
            if (stop == GearStop.Board) card.Show(settings);
            nav.Refresh();
            if (nav.focused?.userData is string at) Describe(at);
        }

        static void FillSwatches(VisualElement row, string id, string hex)
        {
            bool own = Array.TrueForAll(GearRows.Colours(id), c => c.hex != hex);
            row.Query<Button>(className: "sw").ForEach(b =>
            {
                string its = (string)b.userData;
                b.EnableInClassList("on", its == "" ? own : its == hex);
                if (its != "") return;
                b.style.display = own ? DisplayStyle.Flex : DisplayStyle.None;
                b.Q(className: "ink").style.backgroundColor = SideSheet.Colour(hex);
            });
        }

        void Hints()
        {
            string id = nav?.focused?.userData as string;
            var open = id == null || !GearRows.Opens(id) ? ("", "")
                : ("select", id == SettingsRows.Outfit ? "All outfits" : "Colour wheel");
            MenuNav.Hints(hintBar, ("move", "Move"), ("adjust", "Change"), open, ("cat", "Rider / Board / Outfit / Goggles"), ("back",
                "Done"));
            SettingsScreen.Text(hintBar, "hint-text", (MenuNav.lastWasPad ? "Right stick turns the " : "Drag to turn the ")
                + (stop == GearStop.Board && settings.str("discipline") != "ski" ? "board" : "rider"));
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
            turn.style.visibility = cardAt.style.visibility = panel.style.visibility;
        }

        /// <summary>the colour wheel or the outfits are open</summary>
        public bool SheetOpen => Colours.IsOpen || Outfits.IsOpen;

        /// <summary>how much of the panel and the card is there, 0..1: they fade while nobody is at them</summary>
        public void Menu(float k) => panel.style.opacity = cardAt.style.opacity = k;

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

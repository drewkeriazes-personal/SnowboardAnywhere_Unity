using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.XInput;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// FEAT-455 (U-72): a menu screen's focus, TS ui/MenuNav.ts Screen. Its items are the elements under `root` with the
    /// class `nav` that are shown; the focused one carries `nav-focus`. The arrows and the D-pad move to the nearest item in
    /// that direction (TS move: distance along the axis plus twice the distance across, and left / right keep to the row);
    /// Tab steps in order; select presses the focused button; back calls onBack. onIntent sees every intent first and
    /// returns true when it took it. The elements stay out of UI Toolkit's own focus (focusable false), so only this moves it.
    /// </summary>
    public sealed class NavScreen
    {
        public readonly VisualElement root;
        public Func<VisualElement> primary;
        public Action onBack;
        public Func<Intent, bool, bool> onIntent;
        public Action<VisualElement> onFocus;
        public Action onInputKind;
        /// <summary>each frame it is on top, with the raw devices, before the intents</summary>
        public Action<DeviceSnapshot, float> onFrame;
        /// <summary>the left stick is the screen's own (in <see cref="onFrame"/>): it gives no directions here</summary>
        public bool takesStick;
        public VisualElement focused { get; private set; }

        public NavScreen(VisualElement root) { this.root = root; }

        public static bool Shown(VisualElement e)
        {
            for (; e != null; e = e.hierarchy.parent)
                if (e.style.display == DisplayStyle.None || e.ClassListContains("gone") || e.ClassListContains("miss")) return false;
            return true;
        }

        /// <summary>
        /// the shown items; on the controller, not the ones it can't use (class `pad-skip`: the keyboard key slots and the
        /// boxes to type in), as TS's PAD_SKIP
        /// </summary>
        public List<VisualElement> Items()
        {
            bool pad = MenuNav.lastWasPad;
            return root.Query(className: "nav").Where(e => Shown(e) && !(pad && e.ClassListContains(PadSkip))).ToList();
        }

        /// <summary>the class on items the controller's focus walks past</summary>
        public const string PadSkip = "pad-skip";

        public void Focus(VisualElement e, bool scroll = true)
        {
            if (focused == e) return;
            focused?.RemoveFromClassList("nav-focus");
            focused = e;
            if (e == null) return;
            e.AddToClassList("nav-focus");
            if (scroll) e.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(e);
            onFocus?.Invoke(e);
        }

        public void FocusPrimary() => Focus(primary?.Invoke() ?? Items().FirstOrDefault());

        /// <summary>the items changed: keep the focus if it is still shown, else the primary</summary>
        public void Refresh() { if (focused == null || !Shown(focused) || !root.Contains(focused)) { focused?.RemoveFromClassList("nav-focus"); focused = null; FocusPrimary(); } }

        public void Handle(Intent i, bool down)
        {
            if (onIntent != null && onIntent(i, down)) return;
            if (!down) return;
            switch (i)
            {
                case Intent.up: case Intent.down: case Intent.left: case Intent.right: Move(i); break;
                case Intent.next: case Intent.prev: Step(i == Intent.next ? 1 : -1); break;
                case Intent.select: if (focused != null) Press(focused); break;
                case Intent.back: onBack?.Invoke(); break;
            }
        }

        /// <summary>Enter / Cross on a button: the submit a keyboard or pad sends</summary>
        public static void Press(VisualElement b)
        {
            using (var e = NavigationSubmitEvent.GetPooled()) { e.target = b; b.SendEvent(e); }
        }

        void Step(int d)
        {
            var items = Items();
            if (items.Count == 0) return;
            int i = focused == null ? -1 : items.IndexOf(focused);
            Focus(items[((i + d) % items.Count + items.Count) % items.Count]);
        }

        void Move(Intent dir)
        {
            if (focused == null || !Shown(focused)) { FocusPrimary(); return; }
            var others = Items().Where(el => el != focused).ToList();
            int best = NavFocus.Best(Box(focused), others.Select(Box).ToList(), dir);
            if (best >= 0) Focus(others[best]);
        }

        static NavRect Box(VisualElement e)
        {
            Rect r = e.worldBound;
            return new NavRect(r.center.x, r.center.y, r.yMin, r.yMax);
        }
    }

    /// <summary>
    /// The menus' screen stack: each frame reads the devices once into a <see cref="DeviceSnapshot"/> and sends
    /// <see cref="MenuIntents"/>' intents to the screen on top (the fixed menu keys, never the riding keymap, so a rebind
    /// can never lock you out). One per app; `Frame` runs it.
    /// </summary>
    public static partial class MenuNav
    {
        static readonly List<NavScreen> stack = new List<NavScreen>();
        static readonly MenuIntents intents = new MenuIntents();
        static readonly List<(Intent intent, bool down)> frameIntents = new List<(Intent, bool)>();
        /// <summary>a key or button slot is waiting for its key: the menus ignore input</summary>
        public static bool suspended;
        /// <summary>a text field (the settings search) takes the keys</summary>
        public static TextField typing;
        public static bool lastWasPad => intents.LastWasPad;

        public static NavScreen top => stack.Count > 0 ? stack[stack.Count - 1] : null;
        public static bool Open(NavScreen s) => s != null && stack.Contains(s);

        public static void Push(NavScreen s)
        {
            stack.Remove(s);
            stack.Add(s);
            intents.Settle();
            s.FocusPrimary();
        }

        public static void Pop(NavScreen s)
        {
            stack.Remove(s);
            intents.Settle();
        }

        /// <summary>a direction held now waits for its release before it moves anything</summary>
        public static void Settle() => intents.Settle();

        /// <summary>which kind of controller the glyphs show (TS PadKind; 'ps' with none, as TS)</summary>
        public static string padKind => Gamepad.current is XInputController ? "xbox" : Gamepad.current == null || Gamepad.current is DualShockGamepad ? "ps" : "generic";

        public static void Frame(float dt)
        {
            // a screen whose panel went with its scene (a reload, a test's scene) never takes the keys again
            while (top != null && top.root.panel == null) stack.RemoveAt(stack.Count - 1);
            var s = top;
            var devices = Bindings.ReadDevices(Keyboard.current, Gamepad.current);
            if (intents.TrackKind(devices)) s?.onInputKind?.Invoke();
            if (s == null || suspended) return;
            s.onFrame?.Invoke(devices, dt);
            if (s.takesStick) devices.StickX = devices.StickY = 0;
            bool text = typing != null && typing.focusController?.focusedElement == typing;
            intents.Read(devices, dt, text, frameIntents);
            foreach (var (intent, down) in frameIntents) s.Handle(intent, down);
        }

        // ---------------------------------------------------------------- the hint bar (TS HintBar.ts, PadGlyphs.ts)

        /// <summary>a hint: an intent or move / adjust / cat, with its label (TS Hint)</summary>
        public static void Hints(VisualElement bar, params (string what, string label)[] items)
        {
            bar.Clear();
            bool pad = lastWasPad;
            string k = padKind;
            foreach (var (what, label) in items)
            {
                string chip = pad ? PadChip(k, what) : KeyChip(what);
                if (chip == "") continue;
                var h = new VisualElement();
                h.AddToClassList("hint");
                var kbd = new Label(chip);
                kbd.AddToClassList("kbd");
                if (pad) kbd.AddToClassList("pad");
                h.Add(kbd);
                var t = new Label(label);
                t.AddToClassList("hint-text");
                h.Add(t);
                bar.Add(h);
            }
        }
    }
}

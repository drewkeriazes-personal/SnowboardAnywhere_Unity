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
    /// <summary>TS MenuKeys NavIntent</summary>
    public enum Intent { up, down, left, right, select, back, next, prev, prevCat, nextCat, peek, reset, discipline }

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
        public VisualElement focused { get; private set; }

        public NavScreen(VisualElement root) { this.root = root; }

        public static bool Shown(VisualElement e)
        {
            for (; e != null; e = e.hierarchy.parent)
                if (e.style.display == DisplayStyle.None || e.ClassListContains("gone") || e.ClassListContains("miss")) return false;
            return true;
        }

        public List<VisualElement> Items() => root.Query(className: "nav").Where(Shown).ToList();

        public void Focus(VisualElement e, bool scroll = true)
        {
            if (focused == e) { if (scroll && e != null) ScrollInto(e); return; }
            focused?.RemoveFromClassList("nav-focus");
            focused = e;
            if (e == null) return;
            e.AddToClassList("nav-focus");
            if (scroll) ScrollInto(e);
            onFocus?.Invoke(e);
        }

        /// <summary>
        /// The focused item into its list's view (TS scrollIntoView, block nearest). Again after the next layout: an item
        /// focused as its page is first drawn has no layout yet, and ScrollTo reads it.
        /// </summary>
        static void ScrollInto(VisualElement e)
        {
            var list = e.GetFirstAncestorOfType<ScrollView>();
            if (list == null) return;
            list.ScrollTo(e);
            list.schedule.Execute(() => { if (list.Contains(e)) list.ScrollTo(e); });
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
            Rect a = focused.worldBound;
            VisualElement best = null;
            float bestScore = float.PositiveInfinity;
            foreach (var el in Items())
            {
                if (el == focused) continue;
                Rect b = el.worldBound;
                float dx = b.center.x - a.center.x, dy = b.center.y - a.center.y;
                float along = dir == Intent.up ? -dy : dir == Intent.down ? dy : dir == Intent.left ? -dx : dx;
                if (along <= 1) continue;
                float score;
                if (dir == Intent.up || dir == Intent.down) score = along + 2 * Mathf.Abs(dx);
                else
                {
                    float gap = Mathf.Max(0, Mathf.Max(a.yMin, b.yMin) - Mathf.Min(a.yMax, b.yMax));
                    score = along + 2 * Mathf.Abs(dy) + (gap > 0 ? 400 : 0);
                }
                if (score < bestScore) { bestScore = score; best = el; }
            }
            if (best != null) Focus(best);
        }
    }

    /// <summary>
    /// FEAT-455 (U-72): the menus' input, TS ui/MenuNav.ts and ui/PadNav.ts: the fixed menu keys (TS MenuKeys, never the
    /// riding keymap, so a rebind can never lock you out) and the pad's buttons as intents, sent to the screen on top of
    /// the stack. Directions repeat while held (0.35 s, then every 0.11 s, as PadNav). While a text field has the focus
    /// only the arrows up and down, Tab, Enter and Esc are menu keys. One per app; `Frame` runs it.
    /// </summary>
    public static class MenuNav
    {
        const float REPEAT_DELAY = 0.35f, REPEAT_RATE = 0.11f;
        static readonly List<NavScreen> stack = new List<NavScreen>();
        static Intent? held;
        static float heldT;
        static bool dirWait, peekDown;
        /// <summary>a key or button slot is waiting for its key: the menus ignore input</summary>
        public static bool suspended;
        /// <summary>a text field (the settings search) takes the keys</summary>
        public static TextField typing;
        public static bool lastWasPad { get; private set; }

        public static NavScreen top => stack.Count > 0 ? stack[stack.Count - 1] : null;
        public static bool Open(NavScreen s) => s != null && stack.Contains(s);

        public static void Push(NavScreen s)
        {
            stack.Remove(s);
            stack.Add(s);
            held = null; dirWait = true;
            s.FocusPrimary();
        }

        public static void Pop(NavScreen s)
        {
            stack.Remove(s);
            held = null; dirWait = true;
        }

        /// <summary>which kind of controller the glyphs show (TS PadKind; 'ps' with none, as TS)</summary>
        public static string padKind => Gamepad.current is XInputController ? "xbox" : Gamepad.current == null || Gamepad.current is DualShockGamepad ? "ps" : "generic";

        public static void Frame(float dt)
        {
            var s = top;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool wasPad = lastWasPad;
            if (kb != null && kb.anyKey.wasPressedThisFrame) lastWasPad = false;
            if (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame
                || pad.dpad.ReadValue() != Vector2.zero || pad.leftStick.ReadValue().sqrMagnitude > 0.36f || pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame)) lastWasPad = true;
            if (wasPad != lastWasPad) s?.onInputKind?.Invoke();
            if (s == null || suspended) return;
            bool text = typing != null && typing.focusController?.focusedElement == typing;

            // directions, with repeat
            Intent? dir = null;
            if (kb != null) dir = kb.upArrowKey.isPressed ? Intent.up : kb.downArrowKey.isPressed ? Intent.down : !text && kb.leftArrowKey.isPressed ? Intent.left : !text && kb.rightArrowKey.isPressed ? Intent.right : (Intent?)null;
            if (dir == null && pad != null)
            {
                var st = pad.leftStick.ReadValue();
                dir = pad.dpad.up.isPressed || st.y > 0.6f ? Intent.up : pad.dpad.down.isPressed || st.y < -0.6f ? Intent.down
                    : pad.dpad.left.isPressed || st.x < -0.6f ? Intent.left : pad.dpad.right.isPressed || st.x > 0.6f ? Intent.right : (Intent?)null;
            }
            Intent? step = null;
            if (dirWait) { if (dir == null) dirWait = false; }
            else if (dir != null)
            {
                if (held != dir) { held = dir; heldT = -REPEAT_DELAY; step = dir; }
                else { heldT += dt; if (heldT >= REPEAT_RATE) { heldT = 0; step = dir; } }
            }
            else held = null;
            if (step != null) s.Handle(step.Value, true);

            if (kb != null)
            {
                bool shift = kb.shiftKey.isPressed;
                if (kb.tabKey.wasPressedThisFrame) s.Handle(shift ? Intent.prev : Intent.next, true);
                if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || !text && kb.spaceKey.wasPressedThisFrame) s.Handle(Intent.select, true);
                if (kb.escapeKey.wasPressedThisFrame) s.Handle(Intent.back, true);
                if (!text)
                {
                    if (kb.qKey.wasPressedThisFrame) s.Handle(Intent.prevCat, true);
                    if (kb.eKey.wasPressedThisFrame) s.Handle(Intent.nextCat, true);
                    if (kb.rKey.wasPressedThisFrame) s.Handle(Intent.reset, true);
                    if (kb.bKey.wasPressedThisFrame) s.Handle(Intent.discipline, true);
                }
            }
            if (pad != null)
            {
                if (pad.buttonSouth.wasPressedThisFrame) s.Handle(Intent.select, true);
                if (pad.buttonEast.wasPressedThisFrame) s.Handle(Intent.back, true);
                if (pad.leftShoulder.wasPressedThisFrame) s.Handle(Intent.prevCat, true);
                if (pad.rightShoulder.wasPressedThisFrame) s.Handle(Intent.nextCat, true);
                if (pad.buttonWest.wasPressedThisFrame) { s.Handle(Intent.reset, true); s.Handle(Intent.discipline, true); }
            }
            // Peek is held: V or Triangle / Y
            bool peek = kb != null && !text && kb.vKey.isPressed || pad != null && pad.buttonNorth.isPressed;
            if (peek != peekDown) { peekDown = peek; s.Handle(Intent.peek, peek); }
        }

        // ---------------------------------------------------------------- the hint bar (TS HintBar.ts, PadGlyphs.ts)

        /// <summary>TS padButtonName / padGlyph as text: PlayStation shapes on a DualSense, else letters</summary>
        public static string PadGlyph(string kind, int b)
        {
            if (kind == "ps")
                switch (b)
                {
                    case 0: return "✕"; case 1: return "○"; case 2: return "□"; case 3: return "△";
                    case 4: return "L1"; case 5: return "R1"; case 6: return "L2"; case 7: return "R2"; case 8: return "Create"; case 9: return "Options"; case 16: return "PS"; case 17: return "Touchpad";
                }
            else
                switch (b)
                {
                    case 0: return "A"; case 1: return "B"; case 2: return "X"; case 3: return "Y";
                    case 4: return "LB"; case 5: return "RB"; case 6: return "LT"; case 7: return "RT"; case 8: return kind == "xbox" ? "View" : "Select"; case 9: return kind == "xbox" ? "Menu" : "Start"; case 16: return kind == "xbox" ? "Guide" : "Home"; case 17: return "Touchpad";
                }
            switch (b) { case 10: return "L3"; case 11: return "R3"; case 12: return "D-pad ↑"; case 13: return "D-pad ↓"; case 14: return "D-pad ←"; case 15: return "D-pad →"; }
            return "";
        }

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

        static string KeyChip(string i)
        {
            switch (i)
            {
                case "move": return "↑↓";
                case "adjust": return "←→";
                case "cat": return "Q E";
                case "select": return "Enter / Space";
                case "back": return "Esc";
                case "peek": return "V";
                case "reset": return "R";
                case "discipline": return "B";
                default: return "";
            }
        }

        static string PadChip(string k, string i)
        {
            switch (i)
            {
                case "move": return PadGlyph(k, 12) + " " + PadGlyph(k, 13);
                case "adjust": return PadGlyph(k, 14) + " " + PadGlyph(k, 15);
                case "cat": return PadGlyph(k, 4) + " " + PadGlyph(k, 5);
                case "select": return PadGlyph(k, 0);
                case "back": return PadGlyph(k, 1);
                case "peek": return PadGlyph(k, 3);
                case "reset": case "discipline": return PadGlyph(k, 2);
                default: return "";
            }
        }
    }
}

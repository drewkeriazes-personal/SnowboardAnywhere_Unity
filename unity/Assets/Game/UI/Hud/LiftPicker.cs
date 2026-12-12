using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>one lift in the picker's list: its name, its kind ("chairlift") and how far its loading point is</summary>
    public struct LiftChoice
    {
        public string Name, Kind, Dist;
    }

    /// <summary>
    /// The lift picker (TS ui/LiftPicker.ts, FEAT-323). Standing in the boarding zones of two or more lifts, E opens this
    /// list in the prompt's place, nearest lift first and focused. Up / down (arrows, D-pad, stick) move; E, Enter, Cross,
    /// Triangle or a click board the focused lift; Esc or Circle closes it. So E twice boards the nearest, as with one
    /// lift. The keys go through MenuNav, which keeps them from the riding controls while it is open.
    /// </summary>
    public sealed class LiftPicker
    {
        /// <summary>a lift's kind in the list (TS KIND)</summary>
        public static string KindName(Sim.LiftKind k) => k switch
        {
            Sim.LiftKind.gondola => "gondola",
            Sim.LiftKind.surface => "surface lift",
            Sim.LiftKind.carpet => "carpet",
            _ => "chairlift",
        };

        public readonly VisualElement Root = new VisualElement { name = "lift-pick" };
        readonly VisualElement list = new VisualElement();
        readonly Label hint = new Label { name = "hint", enableRichText = true };
        readonly NavScreen screen;
        readonly List<Button> buttons = new List<Button>();
        /// <summary>the index of the lift picked in the list Show was given</summary>
        public Action<int> OnPick;
        /// <summary>closed without a pick</summary>
        public Action OnClose;
        public bool IsOpen { get; private set; }
        /// <summary>the interact key as the hint shows it (its keyboard key, TS k('lift'))</summary>
        public string LiftKey = "E";

        public LiftPicker()
        {
            Root.Add(new Label("Which lift?") { name = "title" });
            Root.Add(list);
            Root.Add(hint);
            Root.style.display = DisplayStyle.None;
            screen = new NavScreen(Root)
            {
                onBack = Close,
                // E (the menus' next-category key) and Triangle / Y (peek) board the focused lift too; peek's release is ours as well
                onIntent = (i, down) =>
                {
                    if (!down || (i != Intent.nextCat && i != Intent.peek)) return i == Intent.peek;
                    PickFocused();
                    return true;
                },
                onInputKind = Hints,
            };
        }

        /// <summary>open with the lifts in range, nearest first</summary>
        public void Show(IReadOnlyList<LiftChoice> lifts)
        {
            list.Clear();
            buttons.Clear();
            for (int i = 0; i < lifts.Count; i++)
            {
                int at = i;
                var b = new Button(() => Pick(at)) { focusable = false };
                b.AddToClassList("nav");
                b.Add(new Label(lifts[i].Name ?? "Lift"));
                var kind = new Label($"{lifts[i].Kind} · {lifts[i].Dist}");
                kind.AddToClassList("lk");
                b.Add(kind);
                list.Add(b);
                buttons.Add(b);
            }
            Root.style.display = DisplayStyle.Flex;
            IsOpen = true;
            Hints();
            MenuNav.Push(screen);
        }

        public void Close()
        {
            if (!IsOpen) return;
            Hide();
            OnClose?.Invoke();
        }

        /// <summary>take it down without a pick or a close (the ride is leaving)</summary>
        public void Hide()
        {
            if (!IsOpen) return;
            IsOpen = false;
            MenuNav.Pop(screen);
            Root.style.display = DisplayStyle.None;
        }

        /// <summary>board the focused lift (the nearest when nothing has focus)</summary>
        public void PickFocused()
        {
            int i = screen.focused is Button b ? buttons.IndexOf(b) : -1;
            Pick(i < 0 ? 0 : i);
        }

        void Pick(int i)
        {
            if (!IsOpen || i < 0 || i >= buttons.Count) return;
            Hide();
            OnPick?.Invoke(i);
        }

        void Hints()
        {
            if (MenuNav.lastWasPad)
            {
                string k = MenuNav.padKind;
                string G(int b) => MenuNav.PadGlyph(k, b);
                hint.text = $"{G(3)} {G(0)} board   {G(12)} {G(13)} choose   {G(1)} close";
            }
            else hint.text = $"{LiftKey}  Enter board   ↑ ↓ choose   Esc close";
        }
    }
}

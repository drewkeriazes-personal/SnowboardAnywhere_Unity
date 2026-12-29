using System;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The settings screen's two questions: leaving with graphics changes waiting, and keeping a full screen choice.</summary>
    public sealed partial class SettingsScreen
    {
        VisualElement leave, keep;
        NavScreen leaveScreen, keepScreen;
        Label keepText;
        DisplayState shownDisplay;

        void BuildPrompts()
        {
            leave = Prompt("leave", "GRAPHICS CHANGES WAITING",
                "Apply them now (a short loading screen while the renderer rebuilds), or discard them and keep the graphics as they are?",
                Leave, ("apply", "Apply"), ("discard", "Discard"), ("stay", "Keep editing"));
            leaveScreen = new NavScreen(leave) { primary = () => leave.Q("leave-apply"), onBack = CloseLeave };
            keep = Prompt("keep", "KEEP THIS DISPLAY?", "", Keep, ("yes", "Keep"), ("no", "Go back"));
            keepText = keep.Q<Label>(className: "p");
            keepScreen = new NavScreen(keep) { primary = () => keep.Q("keep-yes"), onBack = () => Keep("no") };
        }

        /// <summary>a box over the screen, hidden; its first button is the primary one, each named by the prompt and its answer</summary>
        VisualElement Prompt(string name, string title, string text, Action<string> answer, params (string k, string label)[] buttons)
        {
            var over = Add(el, "leave");
            over.style.display = DisplayStyle.None;
            var box = Add(over, "box");
            Text(box, "h3", title);
            Text(box, "p", text);
            var btns = Add(box, "btns");
            foreach (var (k, label) in buttons)
            {
                var b = Btn(btns, "act", label, () => answer(k));
                b.name = $"{name}-{k}";
                b.AddToClassList("nav");
                if (k == buttons[0].k) b.AddToClassList("primary");
            }
            return over;
        }

        void CloseLeave()
        {
            leave.style.display = DisplayStyle.None;
            MenuNav.Pop(leaveScreen);
        }

        void Leave(string how)
        {
            if (how == "stay") { CloseLeave(); return; }
            if (how == "apply") Apply(); else Discard();
            CloseLeave();
            Close();
        }

        void Keep(string answer)
        {
            if (answer == "yes") s.Display.Keep(); else s.Display.Revert();
            TickDisplay();
        }

        /// <summary>the question up while a full screen choice waits, and the rows on what the window is, dragged or switched</summary>
        void TickDisplay()
        {
            var d = s.Display;
            bool asking = d.KeepLeft > 0, up = MenuNav.Open(keepScreen);
            if (asking) keepText.text = $"It goes back by itself in {Math.Ceiling(d.KeepLeft)} s.";
            if (asking != up)
            {
                keep.style.display = asking ? DisplayStyle.Flex : DisplayStyle.None;
                if (asking) MenuNav.Push(keepScreen); else MenuNav.Pop(keepScreen);
            }
            if (d.Now.Equals(shownDisplay)) return;
            shownDisplay = d.Now;
            FillAll();
        }
    }
}

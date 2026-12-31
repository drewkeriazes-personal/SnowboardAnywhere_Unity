using System;
using SnowboardAnywhere.Game.Packs;
using SnowboardAnywhere.Game.Packs.SelfUpdate;
using UnityEngine;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Picker
{
    /// <summary>A newer release on its way in: which one, how far it is, and PLAY NOW to ride the installed version instead.</summary>
    public sealed class UpdateScreen
    {
        public VisualElement Root { get; }
        public NavScreen Nav { get; }
        readonly VisualElement _fill;
        readonly Label _line;
        readonly Button _playNow;

        public UpdateScreen(string version, Action playNow)
        {
            Root = new VisualElement { name = "menu" };
            Root.AddToClassList("updating");
            Root.styleSheets.Add(Resources.Load<StyleSheet>("SnowboardAnywhere/Picker"));
            var title = Add(Root, "title");
            Text(title, "region", "SNOWBOARD ANYWHERE");
            Text(title, "h1", $"UPDATING TO {version}");
            Text(title, "facts", "The game opens by itself when it is done. Your resorts, settings and best times stay.");
            var bar = Add(Root, "loadbar");
            _fill = Add(Add(bar, "track"), "fill");
            _line = Text(bar, "label", "");
            _playNow = new Button(playNow) { name = "play-now", text = "PLAY NOW, UPDATE LATER", focusable = false };
            _playNow.AddToClassList("link");
            _playNow.AddToClassList("nav");
            Root.Add(_playNow);
            Nav = new NavScreen(Root);
        }

        public void Show(UpdateStep step, long received, long total)
        {
            double part = total > 0 ? Math.Min(1, received / (double)total) : 0;
            _fill.style.width = Length.Percent(step == UpdateStep.Downloading ? (float)part * 100 : 100);
            _line.text = step == UpdateStep.Downloading
                ? $"Downloading {Math.Floor(part * 100)}% of {ResortRows.Mb(total)}"
                : step == UpdateStep.Unpacking ? "Unpacking..." : "Restarting...";
            _playNow.style.display = step == UpdateStep.Ready ? DisplayStyle.None : DisplayStyle.Flex;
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

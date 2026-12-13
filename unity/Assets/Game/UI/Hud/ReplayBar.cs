using SnowboardAnywhere.Sim;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The replay viewer's bar at the bottom of the HUD (TS #replay, hud.css): the head, the scrub line and the keys.</summary>
    public sealed class ReplayBar
    {
        public readonly VisualElement el = new VisualElement { name = "replay", pickingMode = PickingMode.Ignore };
        readonly Label _head = Text(), _time = Text(), _keys = Text("keys");
        readonly VisualElement _fill = new VisualElement { pickingMode = PickingMode.Ignore };

        public ReplayBar()
        {
            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            head.AddToClassList("head");
            head.Add(_head);
            head.Add(_time);
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("track");
            track.Add(_fill);
            el.Add(head);
            el.Add(track);
            el.Add(_keys);
            Hide();
        }

        static Label Text(string cls = null)
        {
            var l = new Label { pickingMode = PickingMode.Ignore, enableRichText = true };
            if (cls != null) l.AddToClassList(cls);
            return l;
        }

        public bool Visible => el.style.display == DisplayStyle.Flex;
        public string KeysText => _keys.text;
        public string HeadText => _head.text;

        public void Hide() => el.style.display = DisplayStyle.None;

        /// <summary>the bar for the viewer's state, `at` seconds into a recording `span` long; hidden in the clean view</summary>
        public void Draw(ReplayViewer v, double at, double span, IKeyLabels keys, bool usingPad)
        {
            el.style.display = v.Clean ? DisplayStyle.None : DisplayStyle.Flex;
            _head.text = ReplayBarText.Head(v.Playing, v.Speed);
            _time.text = ReplayBarText.Time(at, span);
            _fill.style.width = Length.Percent((float)(ReplayBarText.Fill(at, span) * 100));
            _keys.text = ReplayBarText.Keys(keys, usingPad, v.Camera, v.Hour);
        }
    }
}

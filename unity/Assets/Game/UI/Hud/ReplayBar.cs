using SnowboardAnywhere.Sim;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>The replay viewer's bar at the bottom of the HUD (TS #replay, hud.css): the head, the scrub line and the keys.</summary>
    public sealed class ReplayBar
    {
        public readonly VisualElement el = new VisualElement { name = "replay", pickingMode = PickingMode.Ignore };
        readonly Label _head = Text(), _time = Text(), _keys = Text("keys"), _take = Text("keys");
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
            el.Add(_take);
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
        /// <summary>the take line, null when it is not shown</summary>
        public string TakeText => _take.style.display == DisplayStyle.None ? null : _take.text;

        public void Hide() => el.style.display = DisplayStyle.None;

        /// <summary>
        /// the bar for the viewer's state, `at` seconds into a recording `span` long that starts at `start`; hidden in the clean
        /// view. With `takeKeys` (-debug) a line for the menu take's marks;
        /// `landing`: what was wrong with the one just seen, if anything
        /// </summary>
        public void Draw(ReplayViewer v, double at, double span, double start, IKeyLabels keys, bool usingPad, bool takeKeys,
            string landing = null)
        {
            el.style.display = v.Clean ? DisplayStyle.None : DisplayStyle.Flex;
            _head.text = ReplayBarText.Head(v.Playing, v.Speed, landing);
            _time.text = ReplayBarText.Time(at, span);
            _fill.style.width = Length.Percent((float)(ReplayBarText.Fill(at, span) * 100));
            _keys.text = ReplayBarText.Keys(keys, usingPad, v.Camera, v.Hour);
            _take.style.display = takeKeys ? DisplayStyle.Flex : DisplayStyle.None;
            if (takeKeys) _take.text = ReplayBarText.Take(v.TakeIn - start, v.TakeOut - start);
        }
    }
}

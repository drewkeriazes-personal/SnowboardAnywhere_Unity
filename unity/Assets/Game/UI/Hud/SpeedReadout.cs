using SnowboardAnywhere.Sim;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The rider's speed, big at the bottom middle of the screen under the snow he is looking at, each digit in a box of its own so
    /// none moves when another changes (the two move over once, for a third at 100). On the way to a park jump
    /// a slim gauge stands over it: a green middle for the speeds that
    /// land, between their numbers, a marker at the speed he will have at the lip, and SHORT, GOOD or LONG. The word and the
    /// marker's side say it without the colour. What it shows is <see cref="SpeedReadoutState"/>; the looks are in Hud.uss.
    /// </summary>
    public sealed class SpeedReadout
    {
        /// <summary>the gauge's width (px), as in Hud.uss</summary>
        const float Track = 260;
        static readonly string[] Digit = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

        public readonly VisualElement el = Part("speed");
        readonly SpeedReadoutState _state = new SpeedReadoutState();
        readonly Label[] _digits = { Words("digit"), Words("digit"), Words("digit") }; // hundreds, tens, ones
        readonly Label _unit = Words("unit"), _word = Words("word"), _from = Words("end"), _to = Words("end");
        readonly VisualElement _gauge = Part("gauge"), _marker = Part("marker");
        int _speed = -1;
        LipSpeed _verdict;
        bool _on;

        public SpeedReadout()
        {
            var words = Part("words");
            words.Add(_from); words.Add(_word); words.Add(_to);
            VisualElement track = Part("track"), lands = Part("lands");
            lands.style.left = Length.Percent((float)SpeedReadoutState.LandsFrom * 100);
            lands.style.right = Length.Percent((1 - (float)SpeedReadoutState.LandsTo) * 100);
            track.Add(lands); track.Add(_marker);
            _gauge.Add(words); _gauge.Add(track);
            el.Add(_gauge);
            var dial = Part("dial");
            foreach (var d in _digits) dial.Add(d);
            dial.Add(_unit);
            el.Add(dial);
            Hide();
        }

        static Label Words(string name) => new Label { name = name, pickingMode = PickingMode.Ignore, enableRichText = false };
        static VisualElement Part(string name) => new VisualElement { name = name, pickingMode = PickingMode.Ignore };

        public SpeedReadoutState State => _state;

        /// <summary>`speed` in m/s; `ahead`: the jump he is riding at, null for no gauge</summary>
        public void Update(double dt, double speed, bool metric, JumpAhead ahead)
        {
            _state.Update(dt, speed, metric, ahead);
            el.style.display = DisplayStyle.Flex;
            if (_state.Speed != _speed)
            {
                _speed = _state.Speed;
                _digits[0].style.display = _speed >= 100 ? DisplayStyle.Flex : DisplayStyle.None;
                _digits[0].text = Digit[_speed / 100];
                _digits[1].text = _speed >= 10 ? Digit[_speed / 10 % 10] : "";
                _digits[2].text = Digit[_speed % 10];
            }
            Set(_unit, _state.Unit);
            if (_state.Gauge != _on)
            {
                _on = _state.Gauge;
                _gauge.EnableInClassList("show", _on);
            }
            if (!_on) return;
            Set(_from, _state.From);
            Set(_to, _state.To);
            _marker.style.translate = new Translate((float)_state.Marker * Track, 0);
            if (_state.Verdict == _verdict) return;
            _verdict = _state.Verdict;
            _word.text = _state.Word;
            _gauge.EnableInClassList("good", _verdict == LipSpeed.Good);
        }

        static void Set(Label l, string s) { if (!ReferenceEquals(l.text, s)) l.text = s; }

        public void Hide()
        {
            el.style.display = DisplayStyle.None;
            _on = false;
            _gauge.RemoveFromClassList("show");
        }
    }
}

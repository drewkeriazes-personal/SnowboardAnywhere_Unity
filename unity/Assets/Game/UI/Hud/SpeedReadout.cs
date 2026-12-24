using SnowboardAnywhere.Sim;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The rider's speed, at the bottom middle of the screen under the snow he is looking at, each digit in a box of its own so
    /// none moves when another changes (the two move over once, for a third at 100). While he rides <see cref="RideGauge"/> is
    /// round it, always in the same place. The digits' state is
    /// <see cref="SpeedReadoutState"/>, the gauge's <see cref="RideGaugeState"/>; the looks are in Hud.uss.
    /// </summary>
    public sealed class SpeedReadout
    {
        static readonly string[] Digit = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

        public readonly VisualElement el = Part("speed");
        readonly SpeedReadoutState _state = new SpeedReadoutState();
        readonly Label[] _digits = { Words("digit"), Words("digit"), Words("digit") }; // hundreds, tens, ones
        readonly Label _unit = Words("unit");
        readonly RideGauge _gauge = new RideGauge();
        int _speed = -1;
        bool _on, _up;

        public SpeedReadout()
        {
            el.Add(_gauge.el);
            var dial = Part("dial");
            foreach (var d in _digits) dial.Add(d);
            dial.Add(_unit);
            el.Add(dial);
            Hide();
        }

        internal static Label Words(string name) => new Label { name = name, pickingMode = PickingMode.Ignore, enableRichText = false };
        internal static VisualElement Part(string name) => new VisualElement { name = name, pickingMode = PickingMode.Ignore };

        public SpeedReadoutState State => _state;
        /// <summary>the moment the gauge shows now</summary>
        public Moment Moment => _gauge.State.Moment;

        /// <summary>
        /// `speed` in m/s; `ahead`: the jump he is riding at, null for none; `now`: what the gauge may show, not riding for none of it
        /// </summary>
        public void Update(double dt, double speed, bool metric, JumpAhead ahead, in RideReading now)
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
            _gauge.Update(dt, now, _state);
            if (_on != _gauge.State.Shown) el.EnableInClassList("gauge", _on = !_on);
            if (_up != (Moment != Moment.None)) el.EnableInClassList("moment", _up = !_up);
        }

        internal static void Set(Label l, string s) { if (!ReferenceEquals(l.text, s)) l.text = s; }

        public void Hide()
        {
            el.style.display = DisplayStyle.None;
            _gauge.State.Clear();
            _on = _up = false;
            el.RemoveFromClassList("gauge");
            el.RemoveFromClassList("moment");
        }
    }
}

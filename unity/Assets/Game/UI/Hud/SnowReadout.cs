using SnowboardAnywhere.Sim;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// The snow under the board, in the bottom left corner in the speed's lettering (<see cref="SpeedReadout"/>): its kind and what
    /// it is doing, over its depth, the slope and the altitude. What it says is
    /// <see cref="SnowReadoutState"/>'s; the looks are in Hud.uss (`#snow`).
    /// </summary>
    public sealed class SnowReadout
    {
        public readonly VisualElement El = SpeedReadout.Part("snow");
        readonly Label _name = SpeedReadout.Words("name"), _doing = SpeedReadout.Words("doing");
        readonly Label _depth = SpeedReadout.Words("depth"), _unit = SpeedReadout.Words("unit");
        readonly Label _slope = SpeedReadout.Words("slope"), _altitude = SpeedReadout.Words("altitude");
        int _shown = -1, _slopeShown = -1;

        public SnowReadout()
        {
            var words = SpeedReadout.Part("words");
            words.Add(_name); words.Add(_doing);
            var dial = SpeedReadout.Part("dial");
            dial.Add(_depth); dial.Add(_unit); dial.Add(_slope); dial.Add(_altitude);
            El.Add(words);
            El.Add(dial);
            Hide();
        }

        public SnowReadoutState State { get; } = new SnowReadoutState();
        public bool Shown { get; private set; }

        public void Update(double dt, Rider r, bool metric)
        {
            State.Update(dt, r, metric);
            Shown = State.Name != "";
            El.style.display = Shown ? DisplayStyle.Flex : DisplayStyle.None;
            SpeedReadout.Set(_name, State.Name);
            SpeedReadout.Set(_doing, State.Doing);
            SpeedReadout.Set(_unit, State.Unit);
            SpeedReadout.Set(_altitude, State.Altitude);
            if (_slopeShown != State.Slope) _slope.text = $"{_slopeShown = State.Slope}°";
            if (_shown != State.Depth) _depth.text = (_shown = State.Depth).ToString();
        }

        public void Hide()
        {
            Shown = false;
            El.style.display = DisplayStyle.None;
            State.Clear();
        }
    }
}

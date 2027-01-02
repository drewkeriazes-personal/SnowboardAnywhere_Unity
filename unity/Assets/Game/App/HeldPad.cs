using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// A game pad in the two hands of one sat at the gear room's television: he leans with his turns and taps its buttons.
    /// </summary>
    sealed class HeldPad
    {
        /// <summary>deg he leans and turns the pad in a full turn</summary>
        const float Lean = 5, PadRoll = 16;
        /// <summary>rad a second of his good runs coming round, and how long a tap of a button is (s)</summary>
        const float GoodRuns = 0.43f, Tap = 0.14f;

        readonly LocalView _view;
        readonly Transform _pad;
        readonly Vector3 _rest;
        readonly System.Random _random;
        float _tap, _nextTap;
        bool _leftTaps;

        public HeldPad(LocalView view, Transform pad, int seed)
        {
            (_view, _pad, _random) = (view, pad, new System.Random(seed));
            _rest = (view.RestGrip(true) + view.RestGrip(false)) / 2;
            Time = seed % 40; // two at it are out of step
        }

        /// <summary>s of play</summary>
        public float Time { get; private set; }
        /// <summary>the turn he asks for, -1 left to 1 right</summary>
        public float Turn { get; private set; }
        /// <summary>0..1, how well it goes</summary>
        public float Pleased => Mathf.Max(0, Mathf.Sin(Time * GoodRuns));

        public void Show(bool on) => _pad.gameObject.SetActive(on);

        /// <param name="still">Reduce motion: his game waits</param>
        public void Hold(float dt, bool still)
        {
            if (!still) Time += dt;
            Turn = 0.65f * Mathf.Sin(Time * 1.1f) + 0.35f * Mathf.Sin(Time * 2.3f + 1);
            _view.Turn("Spine", 0, 0, -Lean * Turn);
            _view.Turn("Spine1", 0, 0, -0.5f * Lean * Turn);
            // the pad first, both hands to it
            var roll = Quaternion.Euler(0, 0, -PadRoll * Turn);
            var middle = _rest + new Vector3(0.012f * Turn, 0, 0);
            foreach (bool left in new[] { true, false })
                _view.Reach(left, _view.Root.TransformPoint(middle + roll * (_view.RestGrip(left) - _rest)), roll);
            _pad.SetPositionAndRotation(_view.Root.TransformPoint(middle), _view.Root.rotation * roll * GearRoomShell.PadTilt);
            if (!still) Taps(dt);
        }

        /// <summary>a forefinger on a button now and then</summary>
        void Taps(float dt)
        {
            _tap = Mathf.Max(0, _tap - dt / Tap);
            _nextTap -= dt;
            if (_nextTap <= 0)
            {
                _tap = 1;
                _leftTaps = !_leftTaps;
                _nextTap = 0.3f + 1.4f * (float)_random.NextDouble();
            }
            if (_tap > 0) _view.Press(_leftTaps, "Index", 12 * Mathf.Sin(Mathf.PI * _tap));
        }
    }
}

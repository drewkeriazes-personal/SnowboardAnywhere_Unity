using System;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// When the gear room's camera does what, without UnityEngine: the way in from a detail of the room to the first stop, the
    /// stops while you choose, and after a while with no input a tour of composed shots, the menu faded away. Input cuts the way
    /// in short and ends the tour at once.
    /// </summary>
    public sealed class GearDirector
    {
        /// <summary>s: the way in, and without input before the tour starts</summary>
        public const float WayIn = 2.5f, Idle = 15;
        /// <summary>s the menu takes to fade away, and the picture to go dark or come back at each end of a shot</summary>
        public const float FadesAway = 1, Dip = 0.45f;

        readonly float[] _takes;
        readonly int _cued;
        float _in = -1, _idle, _t, _end;
        int _next;
        bool _wasCue;

        /// <param name="takes">s each shot of the tour lasts, in order</param>
        /// <param name="cued">the shot to cut to when its moment comes (-1: none waits for one)</param>
        public GearDirector(float[] takes, int cued = -1) => (_takes, _cued) = (takes, cued);

        /// <summary>on the way in to the first stop, and how far along, 0..1, slow at both ends</summary>
        public bool Arriving => _in >= 0;
        public float Arrived
        {
            get
            {
                if (_in < 0) return 1;
                float k = Math.Min(1, _in / WayIn);
                return k * k * k * (k * (6 * k - 15) + 10);
            }
        }

        /// <summary>the menu is away: input only brings it back</summary>
        public bool Away { get; private set; }
        /// <summary>the tour's shot (-1: at the stop), and how far through it, 0..1</summary>
        public int Take { get; private set; } = -1;
        public float Along => Take < 0 ? 0 : Math.Min(1, _t / _takes[Take]);
        /// <summary>how much of the menu is there, and how dark the picture is, 0..1</summary>
        public float Menu => !Away ? 1 : Take >= 0 ? 0 : Math.Max(0, 1 - _t / FadesAway);
        public float Dark => !Away ? 0 : Clamp(Math.Max(Take < 0 ? 0 : 1 - _t / Dip, 1 - (_end - _t) / Dip));

        /// <summary>from the detail this visit starts on</summary>
        public void Arrive() => _in = 0;

        /// <summary>
        /// Input of any kind. Moving the mouse does not hurry the way in, which starts with the mouse still on its way from the
        /// button; a press does.
        /// </summary>
        /// <returns>it only woke the menu and should do nothing else</returns>
        public bool Touch(bool press)
        {
            _idle = 0;
            if (press) _in = -1;
            bool woke = Away;
            Away = false;
            Take = -1;
            return woke;
        }

        /// <param name="hold">no tour now: a sheet is open, the room is shutting, or Reduce motion is on</param>
        /// <param name="cue">the moment the cued shot waits for is on</param>
        public void Frame(float dt, bool hold, bool cue = false)
        {
            bool now = cue && !_wasCue;
            _wasCue = cue;
            if (hold) Touch(false);
            if (Arriving)
            {
                _in += dt;
                if (_in >= WayIn) _in = -1;
                return;
            }
            if (hold || _takes.Length == 0) return;
            if (!Away)
            {
                _idle += dt;
                if (_idle < Idle) return;
                (Away, _t, _end, _next) = (true, 0, FadesAway, 0);
                return;
            }
            _t += dt;
            if (now && _cued >= 0 && Take != _cued)
            {
                _next = _cued;
                _end = Math.Min(_end, _t + Dip);
            }
            if (_t < _end) return;
            (Take, _t) = (_next, 0);
            _end = _takes[Take];
            _next = (Take + 1) % _takes.Length;
        }

        static float Clamp(float v) => Math.Min(1, Math.Max(0, v));
    }
}

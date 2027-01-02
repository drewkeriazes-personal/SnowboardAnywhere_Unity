using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// One of the local's friends, stood at the bar with a beer in every one of its scenes: he nods to the music, watches the
    /// room, drinks, looks over when you change something, and lifts his mug to a toast. A lighter model than the local's, on
    /// the same bones.
    /// </summary>
    sealed class GearFriend
    {
        /// <summary>rad a second of an easy beat, 92 a minute, and the seconds he takes to fall in with it</summary>
        const float Beat = 2 * Mathf.PI * 92 / 60, NodsIn = 1.2f;
        /// <summary>rad a second of what amuses him coming round</summary>
        const float Amused = 0.37f;

        readonly Transform _room;
        readonly LocalView _view;
        readonly LocalManners _manners;
        readonly HeldMug _mug;
        float _nods;
        float _time; // starts out of step with the others

        public GearFriend(Transform room, Transform mug, int seed)
        {
            _room = room;
            _time = seed % 40;
            _view = new LocalView(room, LocalModel.Friend);
            var spot = LocalSpot.Friend;
            _view.Root.name = "local friend";
            _view.Root.localPosition = spot.At;
            _view.Root.localRotation = spot.Turn;
            _manners = new LocalManners(LocalScene.Cheers, seed);
            _mug = new HeldMug(_view, mug);
        }

        /// <summary>he is in the room, his mug with him: not while you ride as him</summary>
        public bool Here { set => _view.Visible = value; }

        public void Notice() => _manners.Notice();

        /// <param name="still">Reduce motion: he only breathes</param>
        /// <param name="rider">the rider's head (world)</param>
        /// <param name="toast">the others' toast, or null</param>
        /// <param name="music">there is some to nod to</param>
        public void Frame(float dt, bool still, Vector3 rider, GearLocal local, Toast toast, bool music)
        {
            _time += dt;
            if (!still)
            {
                _manners.Held = toast != null && toast.On;
                _manners.Pleased = Mathf.Max(toast?.Raise ?? 0, 0.45f + 0.45f * Mathf.Sin(_time * Amused));
                _manners.Frame(dt);
            }
            float sip = Mathf.Max(_manners.Sip, toast?.Sip ?? 0), raise = toast?.Raise ?? 0, breath = Mathf.Sin(_time * 1.3f);
            _view.Rest();
            _view.Turn("Spine1", -0.5f * breath, 0, 0);
            _nods = Mathf.MoveTowards(_nods, music && !still ? 1 - Mathf.Max(sip, raise) : 0, dt / NodsIn);
            float beat = Mathf.Cos(_time * Beat);
            _view.Turn("Spine", 0.9f * _nods * beat, 0, 1.6f * _nods * Mathf.Sin(_time * Beat / 2));
            _view.Turn("Neck", 2.2f * _nods * beat, 0, 0);
            _view.Turn("Head", 3.5f * _nods * beat - 9 * sip, 0, 0);
            var fire = _room.TransformPoint(GearRoomShell.Fire);
            var to = Vector3.Lerp(local.Head, fire, still ? 0 : 0.5f + 0.5f * Mathf.Sin(_time * 0.19f));
            _view.LookAt(Vector3.Lerp(Vector3.Lerp(to, local.Head, raise), rider, _manners.Glance), Mathf.Max(0.6f * (1 - 0.8f * sip),
                _manners.Glance));
            _view.Face(_manners.Smile, _manners.Brows, _manners.Blink);
            _mug.Hold(_view.Root.TransformPoint(-0.10f, 1.42f, 0.46f), raise, sip);
        }

        public void Destroy() => _view.Destroy();
    }
}

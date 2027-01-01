using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The local's friend, stood at the back of the gear room with a beer in every one of its scenes: he looks about, drinks, looks
    /// over when you change something, and lifts his mug to a toast. A lighter model than the local's, on the same bones.
    /// </summary>
    sealed class GearFriend
    {
        readonly Transform _room;
        readonly LocalView _view;
        readonly LocalManners _manners;
        readonly HeldMug _mug;
        float _time = 7; // out of step with the local

        public GearFriend(Transform room, LocalScene scene, Transform mug, int seed)
        {
            _room = room;
            _view = new LocalView(room, LocalModel.Friend);
            _view.Root.name = "local friend";
            var spot = LocalSpot.Friend(scene);
            _view.Root.localPosition = spot.At;
            _view.Root.localRotation = spot.Turn;
            _manners = new LocalManners(LocalScene.Cheers, seed);
            _mug = new HeldMug(_view, mug);
        }

        /// <summary>his eyes (world)</summary>
        public Vector3 Head => _view.Eyes;
        /// <summary>drawn: off only to measure what he costs</summary>
        public bool Visible { set => _view.Visible = value; }

        public void Notice() => _manners.Notice();

        /// <param name="still">Reduce motion: he only breathes</param>
        /// <param name="rider">the rider's head (world)</param>
        /// <param name="toast">the others' toast, or null</param>
        public void Frame(float dt, bool still, Vector3 rider, GearLocal local, Toast toast)
        {
            _time += dt;
            if (!still)
            {
                _manners.Held = toast != null && toast.On;
                _manners.Frame(dt);
            }
            float sip = Mathf.Max(_manners.Sip, toast?.Sip ?? 0), raise = toast?.Raise ?? 0, breath = Mathf.Sin(_time * 1.3f);
            _view.Rest();
            _view.Turn("Spine1", -0.5f * breath, 0, 0);
            _view.Turn("Head", -9 * sip, 0, 0);
            var fire = _room.TransformPoint(GearRoomShell.Fire);
            var to = Vector3.Lerp(local.Head, fire, still ? 0 : 0.5f + 0.5f * Mathf.Sin(_time * 0.19f));
            _view.LookAt(Vector3.Lerp(Vector3.Lerp(to, local.Head, raise), rider, _manners.Glance), Mathf.Max(0.6f * (1 - 0.8f * sip),
                _manners.Glance));
            _mug.Hold(_view.Root.TransformPoint(-0.10f, 1.42f, 0.46f), raise, sip);
        }

        public void Destroy() => _view.Destroy();
    }
}

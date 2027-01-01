using System.Collections.Generic;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Monster;
using SnowboardAnywhere.Game.Props;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The yeti by the gear room's stove with his beer, minding his own business. He is made with the room and goes with it;
    /// his model and its textures are the ride's own, already loaded.
    /// </summary>
    sealed class GearYeti
    {
        /// <summary>he is 3.4 m standing, which fills the hut and hides the stove behind him: sat smaller, you find him second</summary>
        public const float Size = 0.72f;
        /// <summary>the way he faces, between the rider and you (deg)</summary>
        const float Facing = 194;
        /// <summary>the furthest his head turns to look at the rider, and how deep he nods (deg)</summary>
        const float MostTurn = 40, MostToFriend = 62, NodDeep = 13;
        const int Seed = 4;

        readonly Dictionary<string, Material> _mats = MonsterView.Materials();
        readonly LodgeManners _manners = new LodgeManners(Seed);
        readonly MonsterView _view;

        /// <param name="mug">the room's mug, put in his hand</param>
        /// <param name="viewer">the camera that picks which of his distances is drawn</param>
        public GearYeti(Transform room, Transform mug, Camera viewer)
        {
            _view = new MonsterView(room, _mats, Seed) { Viewer = viewer };
            mug.SetParent(_view.MugHand, false);
        }

        /// <summary>0..1, his mug from his knee to his mouth</summary>
        public float Sip { get; private set; }
        /// <summary>neither drinking, looking over nor nodding</summary>
        public bool Free => _manners.Free;
        /// <summary>his head (world)</summary>
        public Vector3 Head => _view[MonsterView.MB.Head].position;
        /// <summary>the middle of his mug (world)</summary>
        public Vector3 Mug => _view.MugHand.position;
        /// <summary>drawn: off only to measure what he costs</summary>
        public bool Visible { set => _view.visible = value; }

        /// <summary>the rider changed something: he looks over</summary>
        public void Notice() => _manners.Notice();
        /// <summary>the camera went to another stop: he nods</summary>
        public void Pass() => _manners.Pass();

        /// <param name="still">Reduce motion: he only breathes</param>
        /// <param name="rider">the rider's head (world)</param>
        /// <param name="toast">the toast he shares with the local, or null</param>
        /// <param name="meet">where the middle of his mug is as they touch (world)</param>
        /// <param name="friend">the local's head (world)</param>
        public void Frame(float dt, bool still, Vector3 rider, Toast toast = null, Vector3 meet = default, Vector3 friend = default)
        {
            _manners.Held = toast != null && toast.On;
            if (!still) _manners.Frame(dt);
            float raise = toast?.Raise ?? 0;
            Sip = Mathf.Max(_manners.Sip, toast?.Sip ?? 0);
            // posed whole and shrunk after: the limbs' solver measures their bones unscaled
            _view.root.localScale = Vector3.one;
            var seat = _view.root.parent.TransformPoint(GearRoomShell.Seat);
            _view.Lodge(LodgePose.Seated, seat, Quaternion.Euler(0, Facing, 0), dt, Sip, GearRoomShell.SeatHeight / Size,
                raise, seat + (meet - seat) / Size);
            _view.root.localScale = Vector3.one * Size;

            var head = _view[MonsterView.MB.Head];
            var rest = head.rotation;
            // turned about the room's up, so his head never rolls
            float To(Vector3 who, float most) =>
                Mathf.Clamp(Vector3.SignedAngle(Flat(rest * Vector3.forward), Flat(who - head.position), Vector3.up), -most, most);
            float turn = To(rider, MostTurn) * _manners.Glance + (toast != null ? To(friend, MostToFriend) * toast.Look : 0);
            head.rotation = Quaternion.AngleAxis(turn, Vector3.up) * rest
                * Quaternion.Euler(NodDeep * _manners.Nod, 0, 0);
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0, v.z);

        public void Destroy()
        {
            _view.Destroy();
            foreach (var m in _mats.Values) Object.Destroy(m);
        }
    }
}

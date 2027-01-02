using System.Collections.Generic;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// Draws the three who are out: a full rider's body each, posed from his own sim as the player's is, made when he first comes and
    /// kept. Further off he is posed less often, and with nothing swinging.
    /// </summary>
    public sealed class MateView
    {
        /// <summary>posed every frame within Near m of the camera, else every FarEvery-th; the clothes swing within ClothM</summary>
        const float Near = 90, ClothM = 15;
        const int FarEvery = 3;

        sealed class Drawn
        {
            public RiderView View;
            public float Late;
            public bool Shown;
        }

        readonly Transform _root;
        readonly DemGround _ground;
        readonly Drawn[] _drawn = new Drawn[MateStyle.All.Count];
        int _frame;

        public MateView(DemGround ground)
        {
            _ground = ground;
            _root = new GameObject("Mates").transform;
        }

        /// <summary>how many are shown, for the log and the tests</summary>
        public int Count { get; private set; }

        /// <summary>the body drawn for him, null until he has been out</summary>
        public RiderView Body(Mate who) => _drawn[(int)who]?.View;

        public void Draw(IReadOnlyList<MateRider> mates, Vector3 eye, float dt)
        {
            _frame++;
            Count = mates.Count;
            foreach (var d in _drawn) if (d != null) d.Shown = false;
            for (int i = 0; i < mates.Count; i++) Draw(mates[i], eye, dt);
            foreach (var d in _drawn)
                if (d != null && d.View.Group.gameObject.activeSelf != d.Shown) d.View.Group.gameObject.SetActive(d.Shown);
        }

        void Draw(MateRider m, Vector3 eye, float dt)
        {
            int who = (int)m.Style.Who;
            var d = _drawn[who] ??= new Drawn { View = Make(m.Style.Who) };
            bool was = d.View.Group.gameObject.activeSelf;
            d.Shown = true;
            d.Late += dt;
            var b = m.Body;
            float away = (WorldFrame.ToUnity(b.X, b.Y, b.Z) - eye).magnitude;
            if (was && away > Near && (_frame + who) % FarEvery != 0) return;
            d.View.Cloth = away < ClothM;
            b.ApplyRenderPose();
            try { d.View.Update(b, d.Late, m.Held.Tuck, m.Held.Grab); }
            finally { b.RestoreSimPose(); }
            d.Late = 0;
        }

        RiderView Make(Mate who)
        {
            var view = MateLooks.Make(who, _root);
            view.Group.name = "Mate " + who;
            view.Bumps = new PackBumps(_ground);
            view.Group.gameObject.SetActive(false);
            return view;
        }

        /// <summary>nobody shown (the replay viewer, switched off)</summary>
        public void Hide()
        {
            Count = 0;
            foreach (var d in _drawn) if (d != null && d.View.Group.gameObject.activeSelf) d.View.Group.gameObject.SetActive(false);
        }

        public void Destroy()
        {
            foreach (var d in _drawn) d?.View.Destroy();
            RiderRig.Gone(_root.gameObject);
        }
    }
}

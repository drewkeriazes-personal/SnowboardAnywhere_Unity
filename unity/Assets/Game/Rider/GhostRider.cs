using SnowboardAnywhere.Sim;
using UnityEngine;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The time trial's ghost: the rider's body in see-through blue, posed from the best run's samples. A private sim
    /// rider carries each sample to the body, which reads only the fields set here. Port of the ghost half of
    /// game/src/world/TrialWorld.ts.
    /// </summary>
    public sealed class GhostRider
    {
        const float Opacity = 0.38f, TintShare = 0.6f;
        const string Tint = "#9fd8ff", Glow = "#2a5a80";

        readonly SimRider _puppet;
        readonly IGround _ground;
        readonly RiderView _view;

        /// <summary>the ghost under <paramref name="parent"/>, on <paramref name="ground"/> (the ground normal under it)</summary>
        public GhostRider(Transform parent, IGround ground)
        {
            _ground = ground;
            _puppet = new SimRider(ground, null);
            _view = new RiderView(parent, Materials()) { Ragdoll = false };
            _view.Group.name = "ghost rider";
            _view.Group.gameObject.SetActive(false);
        }

        /// <summary>the body drawn</summary>
        public RiderView View => _view;
        /// <summary>the body's root, at the sample's position</summary>
        public Transform Body => _view.Group;
        public bool Visible => _view.Group.gameObject.activeSelf;

        /// <summary>
        /// The outfit made see-through: each colour 60 % of the way to the tint (three lerps linear values), with a blue
        /// glow, on the transparent template that puts its shader variants in a player.
        /// </summary>
        static Material[] Materials()
        {
            var template = Resources.Load<Material>("RiderGhost");
            var outfit = RiderRig.DefaultMaterials();
            var mats = new Material[outfit.Length];
            Color tint = Hex(Tint);
            for (int i = 0; i < outfit.Length; i++)
            {
                var o = outfit[i];
                var m = new Material(template) { name = o.name + " ghost" };
                var c = Color.Lerp(o.GetColor("_BaseColor").linear, tint.linear, TintShare).gamma;
                c.a = Opacity;
                m.SetColor("_BaseColor", c);
                m.SetFloat("_Smoothness", o.GetFloat("_Smoothness"));
                m.SetFloat("_Metallic", o.GetFloat("_Metallic"));
                m.SetColor("_EmissionColor", Hex(Glow));
                mats[i] = m;
                RiderRig.Gone(o);
            }
            return mats;
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        /// <summary>the ghost at <paramref name="s"/> for a frame of <paramref name="dt"/> s, or hidden with null</summary>
        public void Show(GhostSample s, float dt)
        {
            var go = _view.Group.gameObject;
            if (s == null) { if (go.activeSelf) go.SetActive(false); return; }
            if (!go.activeSelf) go.SetActive(true);
            var r = _puppet;
            r.X = s.x; r.Y = s.y; r.Z = s.z;
            r.Heading = r.BoardYaw = s.h;
            r.LateralG = s.lg;
            r.EdgeAngle = s.e;
            // no steer is recorded: the edge ahead is the edge now (PredictEdge with no target gap)
            r.EdgeTarget = r.Edge;
            r.Switch = (s.f & 8) != 0;
            r.Goofy = (s.f & 16) != 0;
            r.OnGround = (s.f & 1) != 0;
            r.Crashed = (s.f & 4) != 0 ? 1 : 0;
            _ground.groundNormal(s.x, s.y, r.Normal);
            _view.Update(r, dt, (s.f & 2) != 0, false);
        }

        public void Destroy() => _view.Destroy();
    }
}

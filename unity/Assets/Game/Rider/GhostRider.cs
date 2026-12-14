using SnowboardAnywhere.Sim;
using UnityEngine;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// The time trial's ghost: the rider's body posed from the best run's samples, in its style's aura (the see-through
    /// body with a rim and a glow, particles off it and a trail on the snow, <see cref="GhostLook"/>). A private sim rider
    /// carries each sample to the body, which reads only the fields set here. Port of the ghost half of
    /// game/src/world/TrialWorld.ts.
    /// </summary>
    public sealed class GhostRider
    {
        readonly SimRider _puppet;
        readonly IGround _ground;
        readonly RiderView _view;
        /// <summary>the outfit's own colours, which each style tints</summary>
        readonly Color[] _outfit;

        /// <summary>the ghost under <paramref name="parent"/>, on <paramref name="ground"/> (the ground normal under it)</summary>
        public GhostRider(Transform parent, IGround ground)
        {
            _ground = ground;
            _puppet = new SimRider(ground, null);
            var outfit = RiderRig.DefaultMaterials();
            _outfit = new Color[outfit.Length];
            var mats = new Material[outfit.Length];
            for (int i = 0; i < outfit.Length; i++)
            {
                _outfit[i] = outfit[i].GetColor("_BaseColor");
                mats[i] = new Material(GhostMaterials.Body) { name = outfit[i].name + " ghost" };
                RiderRig.Gone(outfit[i]);
            }
            _view = new RiderView(parent, mats) { Ragdoll = false };
            _view.Group.name = "ghost rider";
            _view.Group.gameObject.SetActive(false);
            Aura = new GhostAura(_view.Group, parent, GhostMaterials.Glow);
            Trail = new GhostTrail(parent, ground, GhostMaterials.Glow);
            Materials = mats;
            Style = GhostStyle.Ice;
        }

        /// <summary>the body drawn</summary>
        public RiderView View => _view;
        /// <summary>the body's root, at the sample's position</summary>
        public Transform Body => _view.Group;
        public bool Visible => _view.Group.gameObject.activeSelf;
        public GhostAura Aura { get; }
        public GhostTrail Trail { get; }
        /// <summary>the body's materials, in RiderRig's M order</summary>
        public Material[] Materials { get; }
        /// <summary>the pose shown now (pack metres), or null while hidden</summary>
        public GhostSample Pose { get; private set; }
        public GhostLook Look { get; private set; }

        GhostStyle _style = (GhostStyle)(-1);

        /// <summary>the aura, switched live: the body, the particles and the trail take the style's palette</summary>
        public GhostStyle Style
        {
            get => _style;
            set
            {
                if (value == _style) return;
                _style = value;
                Look = GhostLook.Of(value);
                Color tint = Look.Tint.linear;
                for (int i = 0; i < Materials.Length; i++)
                {
                    var c = Color.Lerp(_outfit[i].linear, tint, Look.TintShare).gamma;
                    c.a = Look.Opacity;
                    var m = Materials[i];
                    m.SetColor("_BaseColor", c);
                    m.SetColor("_EmissionColor", Look.Glow);
                    m.SetColor("_RimColor", Look.Rim);
                    m.SetFloat("_RimPower", Look.RimPower);
                }
                Aura.Apply(Look);
                Trail.Apply(Look);
            }
        }

        /// <summary>the ghost at <paramref name="s"/> for a frame of <paramref name="dt"/> s, or hidden with null</summary>
        public void Show(GhostSample s, float dt)
        {
            var go = _view.Group.gameObject;
            Pose = s;
            if (s == null)
            {
                Aura.Show(null);
                Trail.Hide();
                if (go.activeSelf) go.SetActive(false);
                return;
            }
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
            Aura.Show(_view.Rig[RiderRig.B.Head]);
        }

        /// <summary>
        /// the trail behind the pose shown, from <paramref name="best"/>'s samples up to run time
        /// <paramref name="time"/>
        /// </summary>
        public void ShowTrail(Best best, double time) => Trail.Show(best, time, Pose);

        public void Destroy()
        {
            Aura.Destroy();
            Trail.Destroy();
            _view.Destroy();
        }
    }
}

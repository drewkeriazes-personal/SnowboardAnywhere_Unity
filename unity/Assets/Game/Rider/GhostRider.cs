using SnowboardAnywhere.Game.World;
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
            Fire = new GhostFire(_view.Group, parent, ground, GhostMaterials.Glow);
            Trail = new GhostTrail(parent, ground, GhostMaterials.Glow);
            Banks = new GhostBanks(parent, ground, GhostMaterials.Glow);
            Wake = new GhostWake(_view.Group, parent, ground, GhostMaterials.Glow);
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
        /// <summary>Ice's banks of snow either side of its path</summary>
        public GhostBanks Banks { get; }
        /// <summary>what each style leaves in the air and on the snow round it (sparkles, a light pillar, smoke, a dark pool)</summary>
        public GhostWake Wake { get; }
        /// <summary>how the ghost's lasting path rides, for the player's rider (the rider's SnowPatch)</summary>
        public GhostPatch Patch { get; } = new GhostPatch();
        bool Freezes => Look.Ability == GhostAbility.Freeze;
        /// <summary>Challenge (Settings > Time trial): the trail changes the ride (and Ice's banks stand); off (Speed), looks only</summary>
        public bool Abilities
        {
            get => _abilities;
            set
            {
                if (value == _abilities) return;
                _abilities = value;
                if (!value) Melt?.Hide(); // the burned path stays, lying on unmelted snow
            }
        }
        bool _abilities;
        /// <summary>Fire's flames, light and glow on the snow (its ability, with <see cref="Melt"/>)</summary>
        public GhostFire Fire { get; }
        /// <summary>Fire's melt along the trail, once the snow's deformation is handed in (<see cref="MeltInto"/>), else null</summary>
        public GhostMelt Melt { get; private set; }
        bool Melts => Look.Ability == GhostAbility.Melt;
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
                if (!Melts) { Fire.Hide(); Melt?.Hide(); }
                if (!Freezes) Banks.Hide();
                Wake.Apply(Look);
                Patch.Set(Trail, Look.Ability);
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
                Banks.Hide();
                Wake.Hide();
                Fire.Hide();
                Melt?.Hide();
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
            _view.Cloth = Near(WorldFrame.ToUnity(s.x, s.y, s.z));
            _view.Update(r, dt, (s.f & 2) != 0, false);
            Aura.Show(_view.Rig[RiderRig.B.Head]);
            if (Melts) Fire.Show(s.x, s.y, s.t);
            Wake.Show(s.x, s.y, s.t);
        }

        /// <summary>the clothes swing on their chains only this close to the camera (m): further, nobody sees a hem (taste call)</summary>
        public const float ClothRange = 15;

        /// <summary>within <see cref="ClothRange"/> of the main camera; no camera, none</summary>
        static bool Near(Vector3 at)
        {
            var cam = Camera.main;
            return cam != null && (cam.transform.position - at).sqrMagnitude < ClothRange * ClothRange;
        }

        /// <summary>the melt stamps into <paramref name="deform"/> with the tracks' <paramref name="stamp"/> material</summary>
        public void MeltInto(Snow.SnowDeform deform, Material stamp) => Melt = new GhostMelt(_ground, deform, stamp);

        /// <summary>
        /// the trail behind the pose shown, from <paramref name="best"/>'s samples up to run time
        /// <paramref name="time"/>
        /// </summary>
        public void ShowTrail(Best best, double time)
        {
            Trail.Show(best, time, Pose);
            if (Melts && _abilities && Trail.Visible) Melt?.Show(Trail.Points, Trail.HalfWidths);
            else Melt?.Hide();
            if (Freezes && Abilities && Trail.Visible) Banks.Show(Trail);
            else Banks.Hide();
        }

        public void Destroy()
        {
            Aura.Destroy();
            Trail.Destroy();
            Banks.Destroy();
            Wake.Destroy();
            Fire.Destroy();
            Melt?.Destroy();
            _view.Destroy();
        }
    }
}

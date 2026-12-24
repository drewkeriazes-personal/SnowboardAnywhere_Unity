using System.Collections.Generic;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Game.World.Built;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Pose = SnowboardAnywhere.Game.RiderBody.Pose;

namespace SnowboardAnywhere.Game.People
{
    /// <summary>
    /// Draws the <see cref="Crowd"/> with no rig per rider: per outfit, meshes baked on first use (riding in the player's
    /// neutral and carve poses, or stopped: a skier standing, a snowboarder sitting), instanced as each camera starts, so
    /// the crowd stays drawn under the pause menu and the lift riders sit in their chairs as placed this frame (the
    /// carriers move in App.LateUpdate). Each instance stands on the snow's normal, faces its travel and leans into its
    /// turn. With the lifts given, the crowd's <see cref="LiftRiders"/> too, seated in the chairs and cabins drawn, in the
    /// player's seated pose. Shadows only near the player (the lift riders: near the camera).
    /// </summary>
    public sealed class CrowdView : MonoBehaviour
    {
        enum Look { Ride, CarveToe, CarveHeel, Stopped, Chair, Cabin }

        /// <summary>riders this near the player cast shadows (m)</summary>
        const double ShadowR = 80;
        /// <summary>a lean past this (rad) shows the carve pose for that edge</summary>
        const double CarveFrom = 0.12;

        sealed class Batch
        {
            public Mesh Mesh;
            public Material[] Mats;
            public readonly List<Matrix4x4> Near = new List<Matrix4x4>(), Far = new List<Matrix4x4>();
        }

        Crowd _crowd;
        LiftNetwork _lifts;
        LiftRiders _liftRiders;
        readonly List<LiftSeat> _seats = new List<LiftSeat>();
        int _gathered = -1;
        PeopleBake _bake;
        RiderModel _model;
        readonly Dictionary<(bool skis, Look look, int outfit), Batch> _batches = new Dictionary<(bool, Look, int), Batch>();
        (bool, int, int, int, int) _logged = (false, -1, -1, -1, -1);
        float _logIn;

        /// <summary>riders handed to the GPU last frame (the grounded ones; the camera may still cull them)</summary>
        public int Drawn { get; private set; }
        /// <summary>riders seated on the lifts handed to the GPU last frame</summary>
        public int Seated { get; private set; }

        /// <summary>
        /// the view of <paramref name="crowd"/> under <paramref name="parent"/> (null: a root object), and of its riders
        /// on <paramref name="lifts"/> (null: none)
        /// </summary>
        public static CrowdView Create(Crowd crowd, Transform parent, LiftNetwork lifts = null)
        {
            var go = new GameObject("crowd");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<CrowdView>();
            view._crowd = crowd;
            view._bake = new PeopleBake(go.transform);
            if (lifts == null) return view;
            view._lifts = lifts;
            view._liftRiders = new LiftRiders(lifts.All, crowd.Lines);
            return view;
        }

        /// <summary>the body the crowd wears (Settings > Rider model): a change bakes every mesh again on its next use</summary>
        public RiderModel Model
        {
            get => _model;
            set
            {
                if (value == _model) return;
                _model = value;
                DropMeshes();
                _bake.Model = value;
            }
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += OnCamera;

        void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnCamera;

        void LateUpdate()
        {
            if (_crowd != null) Log();
        }

        /// <summary>each game and scene camera as it starts: the frame's riders gathered once, then drawn for it</summary>
        void OnCamera(ScriptableRenderContext ctx, Camera cam)
        {
            using var mark = FrameMarks.Of("crowd: draw");
            if (_crowd == null || (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView)) return;
            if (_gathered != Time.frameCount) Gather(cam.transform.position);
            foreach (var kv in _batches)
            {
                var b = kv.Value;
                if (b.Near.Count + b.Far.Count == 0) continue;
                if (b.Mesh == null) Bake(kv.Key, b);
                Draw(b, b.Near, ShadowCastingMode.On, cam);
                Draw(b, b.Far, ShadowCastingMode.Off, cam);
            }
        }

        /// <summary>this frame's riders into the batches: the crowd on the snow, then those seated on the lifts round `eye`</summary>
        void Gather(Vector3 eye)
        {
            _gathered = Time.frameCount;
            Drawn = Seated = 0;
            foreach (var b in _batches.Values) { b.Near.Clear(); b.Far.Clear(); }
            if (!_crowd.Enabled) return;
            foreach (var g in _crowd.Riders)
            {
                if (!g.Grounded) continue;
                Drawn++;
                bool near = Geom2D.Length(g.X - _crowd.PlayerX, g.Y - _crowd.PlayerY) < ShadowR;
                Add((g.Skis, LookOf(g), g.Outfit), near, Frame(g));
            }
            if (_lifts != null) GatherLifts(eye);
        }

        /// <summary>
        /// the riders on each lift whose carriers draw (hidden with a lift waiting for its ground, or by the perf
        /// ablation) and reach within LiftRiders.DrawR of `eye`, each on its carrier's pose as drawn
        /// </summary>
        void GatherLifts(Vector3 eye)
        {
            var (fx, fy, _) = WorldFrame.ToPack(eye);
            float reach = (float)LiftRiders.DrawR;
            var all = _lifts.All;
            for (int i = 0; i < all.Count; i++)
            {
                var l = all[i];
                if (!_lifts.DrawsCarriers(l) || _lifts.CarrierBounds(l).SqrDistance(eye) > reach * reach) continue;
                _liftRiders.Fill(i, _lifts.Clock, _lifts.HiddenCarrier(l), fx, fy, _crowd, StaticPeople.OUTFITS.Length, _seats);
                var poses = _lifts.CarrierPoses(l);
                foreach (var s in _seats)
                {
                    Seated++;
                    // the bake faces +z and a carrier's front is its -z: a half turn seats a rider facing up the line
                    var seat = Matrix4x4.TRS(new Vector3(s.X, s.Y, s.Z), s.FacesBack ? Quaternion.identity : HalfTurn, Vector3.one);
                    Add((s.Skis, s.Cabin ? Look.Cabin : Look.Chair, s.Outfit), s.Distance < ShadowR, poses[s.Carrier] * seat);
                }
            }
        }

        static readonly Quaternion HalfTurn = Quaternion.Euler(0, 180, 0);

        void Add((bool skis, Look look, int outfit) key, bool near, Matrix4x4 frame)
        {
            if (!_batches.TryGetValue(key, out var b)) _batches[key] = b = new Batch();
            (near ? b.Near : b.Far).Add(frame);
        }

        /// <summary>
        /// a Player.log line when the crowd's numbers change, at most once a second, so a playtest tells a crowd that never
        /// spawns from one that never shows
        /// </summary>
        void Log()
        {
            _logIn -= Time.unscaledDeltaTime;
            var now = (_crowd.Enabled, _crowd.Target, _crowd.Riders.Count, Drawn, Seated);
            if (now == _logged || _logIn > 0) return;
            _logged = now;
            _logIn = 1;
            Debug.Log(now.Enabled
                ? $"[crowd] target {now.Target}, live {now.Count}, drawn {now.Drawn}, on lifts {now.Seated}" : "[crowd] off");
        }

        static Look LookOf(CrowdRider g) =>
            g.State == CrowdState.Stand ? Look.Stopped
            : g.Lean > CarveFrom ? Look.CarveToe
            : g.Lean < -CarveFrom ? Look.CarveHeel
            : Look.Ride;

        /// <summary>on the snow's normal, facing its travel, rolled by its lean (+ to its right); stopped, upright</summary>
        static Matrix4x4 Frame(CrowdRider g)
        {
            var pos = WorldFrame.ToUnity(g.X, g.Y, g.Z);
            var face = Quaternion.LookRotation(new Vector3((float)g.Hx, 0, (float)g.Hy));
            if (g.State == CrowdState.Stand) return Matrix4x4.TRS(pos, face, Vector3.one);
            var up = new Vector3((float)g.Nx, (float)g.Nz, (float)g.Ny);
            var lean = Quaternion.AngleAxis(-(float)(g.Lean * Mathf.Rad2Deg), Vector3.forward);
            var q = Quaternion.FromToRotation(Vector3.up, up) * face * lean;
            return Matrix4x4.TRS(pos, q, Vector3.one);
        }

        void Bake((bool skis, Look look, int outfit) key, Batch b)
        {
            var outfit = StaticPeople.OUTFITS[key.outfit];
            var table = key.skis ? Poses.Ski : Poses.Board;
            if (key.look == Look.Chair || key.look == Look.Cabin)
                _bake.Seated(Matrix4x4.identity, outfit, key.skis, key.look == Look.Cabin);
            else if (key.look == Look.Stopped)
            {
                if (key.skis) _bake.Skier(Matrix4x4.identity, outfit, 0, 1, 0);
                else _bake.Sitter(Matrix4x4.Rotate(Quaternion.Euler(0, -90, 0)), outfit, 0); // the sitter faces +x: turn it to +z
            }
            else
            {
                Pose pose = key.look == Look.CarveToe ? table.carveToe : key.look == Look.CarveHeel ? table.carveHeel : table.neutral;
                _bake.Riding(Matrix4x4.identity, outfit, key.skis, pose);
            }
            b.Mesh = _bake.Take($"crowd {(key.skis ? "skier" : "snowboarder")} {key.look} {outfit.name}", out b.Mats);
            // RenderMeshInstanced throws without it; a build has the instanced variants because RiderLit.mat asks for them
            foreach (var m in b.Mats) m.enableInstancing = true;
        }

        void Draw(Batch b, List<Matrix4x4> frames, ShadowCastingMode shadows, Camera cam)
        {
            if (frames.Count == 0) return;
            for (int sub = 0; sub < b.Mesh.subMeshCount; sub++)
            {
                var rp = new RenderParams(b.Mats[sub])
                {
                    camera = cam, shadowCastingMode = shadows, receiveShadows = true, layer = gameObject.layer,
                };
                // the lifts can seat more than one draw holds
                for (int start = 0; start < frames.Count; start += BuiltInstances.MaxPerDraw)
                    Graphics.RenderMeshInstanced(rp, b.Mesh, sub, frames, Mathf.Min(BuiltInstances.MaxPerDraw, frames.Count - start), start);
            }
        }

        void DropMeshes()
        {
            foreach (var b in _batches.Values)
                if (b.Mesh != null) { RiderRig.Gone(b.Mesh); b.Mesh = null; }
        }

        void OnDestroy()
        {
            DropMeshes();
            _bake?.Destroy();
        }
    }
}

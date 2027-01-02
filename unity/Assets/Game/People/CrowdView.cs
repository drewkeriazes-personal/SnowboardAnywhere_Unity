using System;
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
    /// Draws the <see cref="Crowd"/> with no rig per rider: meshes baked on first use (riding in the player's neutral and
    /// carve poses, or stopped: a skier standing, a snowboarder sitting), each for everybody: one instanced draw for the
    /// bodies and one for each head and hand piece, an instance's row of the wardrobe picking its colours
    /// (<see cref="PeopleBake"/>). Drawn as each camera starts, so the crowd stays drawn
    /// under the pause menu and the lift riders sit in their chairs as placed this frame (the
    /// carriers move in App.LateUpdate). A park's riders go through their jump in a few such meshes a pose. Each instance stands
    /// on the snow's normal, faces its travel and leans into its
    /// turn. With the lifts given, the crowd's <see cref="LiftRiders"/> too, seated in the chairs and cabins drawn, in the
    /// player's seated pose. Shadows only near the player (the lift riders: near the camera).
    /// </summary>
    [ExecuteAlways] // the still tools draw it in the Editor
    public sealed class CrowdView : MonoBehaviour
    {
        enum Look { Ride, CarveToe, CarveHeel, Stopped, Chair, Cabin, Park }

        /// <summary>riders this near the player cast shadows (m)</summary>
        const double ShadowR = 80;
        /// <summary>a lean past this (rad) shows the carve pose for that edge</summary>
        const double CarveFrom = 0.12;

        sealed class Batch
        {
            public Mesh Mesh;
            /// <summary>the piece each of the mesh's submeshes is</summary>
            public PersonPiece[] Pieces;
            /// <summary>this frame's riders by a piece they wear, those near enough for a shadow apart</summary>
            public readonly Dictionary<(PersonPiece piece, bool near), Wearers> Worn = new Dictionary<(PersonPiece, bool), Wearers>();
        }

        sealed class Wearers
        {
            public readonly List<Matrix4x4> Frames = new List<Matrix4x4>();
            /// <summary>how far down the palette each one's row is (0 to 1)</summary>
            public readonly List<float> Rows = new List<float>();
        }

        Crowd _crowd;
        LiftNetwork _lifts;
        LiftRiders _liftRiders;
        readonly List<LiftSeat> _seats = new List<LiftSeat>();
        int _gathered = -1;
        PeopleBake _bake;
        RiderModel _model;
        readonly Dictionary<(bool skis, Look look, ParkBody body), Batch> _batches = new Dictionary<(bool, Look, ParkBody), Batch>();
        static readonly int PaletteRow = Shader.PropertyToID("_PaletteRow");
        MaterialPropertyBlock _block;
        readonly float[] _rows = new float[BuiltInstances.MaxPerDraw];
        /// <summary>the park's meshes still to bake, and the tricks they are asked for already: one a frame, before he needs them</summary>
        readonly Queue<(bool skis, Look look, ParkBody body)> _toBake = new Queue<(bool, Look, ParkBody)>();
        readonly HashSet<(bool, ParkAir, int)> _asked = new HashSet<(bool, ParkAir, int)>();
        bool _askedFallen;
        /// <summary>knocked down he lies with his arms out and his knees bent, as he flies</summary>
        static readonly ParkBody Fallen = ParkBody.InAir(0.5, 1.4, default);
        readonly Pose _pose = new Pose();
        (bool, int, int, int, int) _logged = (false, -1, -1, -1, -1);
        float _logIn;
        bool _loggedPark;

        /// <summary>riders handed to the GPU last frame (the grounded ones; the camera may still cull them)</summary>
        public int Drawn { get; private set; }
        /// <summary>riders seated on the lifts handed to the GPU last frame</summary>
        public int Seated { get; private set; }

        /// <summary>instanced draws the last camera asked for (the sun's shadow maps draw the near riders' again)</summary>
        public int Draws { get; private set; }

        /// <summary>the meshes baked so far: how many, their triangles and what they take on the GPU (bytes)</summary>
        public (int count, long triangles, long bytes) Baked()
        {
            int count = 0;
            long triangles = 0, bytes = 0;
            foreach (var b in _batches.Values)
            {
                if (b.Mesh == null) continue;
                count++;
                long corners = 0;
                for (int sub = 0; sub < b.Mesh.subMeshCount; sub++) corners += b.Mesh.GetIndexCount(sub);
                triangles += corners / 3;
                bytes += (long)b.Mesh.vertexCount * b.Mesh.GetVertexBufferStride(0) + corners * (b.Mesh.indexFormat == IndexFormat.UInt16 ? 2 : 4);
            }
            return (count, triangles, bytes);
        }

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
            view._block = new MaterialPropertyBlock();
            if (lifts == null) return view;
            view._lifts = lifts;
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
            if (_crowd == null) return;
            Log();
            BakeAhead();
        }

        /// <summary>
        /// a jump goes by in two seconds, and a mesh baked on its way would be a hitch: a straight air's are ready before he drops in, and
        /// a trick's as soon as he has picked it, well above the lip
        /// </summary>
        void BakeAhead()
        {
            if (!_crowd.Enabled) return;
            if (!_askedFallen)
            {
                _askedFallen = true;
                _toBake.Enqueue((true, Look.Park, Fallen));
                _toBake.Enqueue((false, Look.Park, Fallen));
            }
            foreach (var g in _crowd.Riders)
                if (g.Park != null && _asked.Add((g.Skis, g.Park.Trick.Air, Math.Sign(g.Park.Trick.Spin))))
                    foreach (var body in ParkBody.Through(g.Park.Trick.Air, g.Park.Trick.Spin))
                        _toBake.Enqueue((g.Skis, Look.Park, body));
            if (_toBake.Count == 0) return;
            var key = _toBake.Dequeue();
            if (!_batches.TryGetValue(key, out var b)) _batches[key] = b = new Batch();
            if (b.Mesh == null) Bake(key, b);
        }

        /// <summary>each game and scene camera as it starts: the frame's riders gathered once, then drawn for it</summary>
        void OnCamera(ScriptableRenderContext ctx, Camera cam)
        {
            using var mark = FrameMarks.Of("crowd: draw");
            if (_crowd == null || (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView)) return;
            if (_gathered != Time.frameCount) Gather(cam.transform.position);
            Draws = 0;
            foreach (var kv in _batches)
            {
                var b = kv.Value;
                foreach (var worn in b.Worn)
                {
                    if (worn.Value.Frames.Count == 0) continue;
                    if (b.Mesh == null) Bake(kv.Key, b);
                    Draw(b, worn.Key.piece, worn.Value, worn.Key.near, cam);
                }
            }
        }

        /// <summary>this frame's riders into the batches: the crowd on the snow, then those seated on the lifts round `eye`</summary>
        void Gather(Vector3 eye)
        {
            _gathered = Time.frameCount;
            Drawn = Seated = 0;
            foreach (var b in _batches.Values)
                foreach (var w in b.Worn.Values)
                {
                    w.Frames.Clear();
                    w.Rows.Clear();
                }
            if (!_crowd.Enabled) return;
            foreach (var g in _crowd.Riders)
            {
                if (!g.Grounded) continue;
                Drawn++;
                bool near = Geom2D.Length(g.X - _crowd.PlayerX, g.Y - _crowd.PlayerY) < ShadowR;
                Add(KeyOf(g), g.Row, near, Frame(g) * Matrix4x4.Scale(Vector3.one * (float)g.Height));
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
            _liftRiders ??= new LiftRiders(all, _crowd.Lines); // only once the crowd is on: its lines take a moment to make
            for (int i = 0; i < all.Count; i++)
            {
                var l = all[i];
                if (!_lifts.DrawsCarriers(l) || _lifts.CarrierBounds(l).SqrDistance(eye) > reach * reach) continue;
                _liftRiders.Fill(i, _lifts.Clock, _lifts.HiddenCarrier(l), fx, fy, _crowd, _seats);
                var poses = _lifts.CarrierPoses(l);
                foreach (var s in _seats)
                {
                    Seated++;
                    // the bake faces +z and a carrier's front is its -z: a half turn seats a rider facing up the line
                    var seat = Matrix4x4.TRS(new Vector3(s.X, s.Y, s.Z), s.FacesBack ? Quaternion.identity : HalfTurn, Vector3.one);
                    var key = (s.Skis, s.Cabin ? Look.Cabin : Look.Chair, default(ParkBody));
                    Add(key, Wardrobe.Row(s.Outfit, s.Who), s.Distance < ShadowR, poses[s.Carrier] * seat * Sized(Wardrobe.Height(s.Who)));
                }
            }
        }

        /// <summary>somebody seated, taller or shorter from the seat up and down: he stays on it</summary>
        static Matrix4x4 Sized(double height)
        {
            var seat = new Vector3(0, (float)LiftRuntime.SEAT_TOP, 0);
            return Matrix4x4.TRS(seat * (float)(1 - height), Quaternion.identity, Vector3.one * (float)height);
        }

        static readonly Quaternion HalfTurn = Quaternion.Euler(0, 180, 0);

        void Add((bool skis, Look look, ParkBody body) key, int row, bool near, Matrix4x4 frame)
        {
            if (!_batches.TryGetValue(key, out var b)) _batches[key] = b = new Batch();
            var o = Wardrobe.Worn(row);
            float down = (float)row / Wardrobe.Rows;
            Wear(PersonPiece.Body);
            Wear(o.HeadPiece == HeadPiece.Beanie ? PersonPiece.Beanie : PersonPiece.Helmet);
            Wear(o.HandPiece == HandPiece.Mitts ? PersonPiece.Mitts : PersonPiece.Gloves);

            void Wear(PersonPiece piece)
            {
                if (!b.Worn.TryGetValue((piece, near), out var w)) b.Worn[(piece, near)] = w = new Wearers();
                w.Frames.Add(frame);
                w.Rows.Add(down);
            }
        }

        /// <summary>
        /// a Player.log line when the crowd's numbers change, at most once a second, so a playtest tells a crowd that never
        /// spawns from one that never shows
        /// </summary>
        void Log()
        {
            if (_crowd.Enabled && !_loggedPark && _crowd.Park != null)
            {
                _loggedPark = true;
                Debug.Log(_crowd.Park.Routes.Text());
                foreach (var p in _crowd.Park.Routes.Problems) Debug.LogWarning("[park riders] " + p);
            }
            _logIn -= Time.unscaledDeltaTime;
            var now = (_crowd.Enabled, _crowd.Target, _crowd.Riders.Count, Drawn, Seated);
            if (now == _logged || _logIn > 0) return;
            _logged = now;
            _logIn = 1;
            Debug.Log(now.Enabled
                ? $"[crowd] target {now.Target}, live {now.Count}, drawn {now.Drawn}, on lifts {now.Seated}" : "[crowd] off");
        }

        static (bool skis, Look look, ParkBody body) KeyOf(CrowdRider g) =>
            g.State == CrowdState.Down && g.Fallen > 0.5 ? (g.Skis, Look.Park, Fallen)
            : g.Park != null && !Sits(g) && !(g.Park.Body.From == ParkPose.Ride && g.Park.Body.To == ParkPose.Ride)
                ? (g.Skis, Look.Park, g.Park.Body)
                : (g.Skis, LookOf(g), default);

        static bool Sits(CrowdRider g) => g.Park != null && g.Park.Sits;

        static Look LookOf(CrowdRider g) =>
            g.State == CrowdState.Stand || (g.State == CrowdState.Down && g.Stood) || Sits(g) ? Look.Stopped
            : Math.Abs(g.Lean) < CarveFrom ? Look.Ride
            : g.Lean > 0 == Math.Abs(g.Turned) < 90 ? Look.CarveToe // riding switch, the edges change sides
            : Look.CarveHeel;

        /// <summary>on the snow's normal, facing its travel, rolled by its lean (+ to its right); stopped, upright</summary>
        static Matrix4x4 Frame(CrowdRider g)
        {
            var pos = WorldFrame.ToUnity(g.X, g.Y, g.Z);
            var face = Quaternion.LookRotation(new Vector3((float)g.Hx, 0, (float)g.Hy));
            if (g.State == CrowdState.Stand || Sits(g)) return Matrix4x4.TRS(pos, face, Vector3.one);
            var up = new Vector3((float)g.Nx, (float)g.Nz, (float)g.Ny);
            float over = g.State == CrowdState.Down ? Mathf.SmoothStep(0, 1, (float)g.Fallen) : 0;
            if (g.State == CrowdState.Down && g.Stood) up = Vector3.Slerp(Vector3.up, up, over);
            var lean = Quaternion.AngleAxis(-(float)(g.Lean * Mathf.Rad2Deg), Vector3.forward);
            var q = Quaternion.FromToRotation(Vector3.up, up) * face * lean;
            if (g.State != CrowdState.Down) return Turned(pos, q, (float)g.Turned, (float)g.Flipped, (float)g.Tipped);
            return Turned(pos - up * (LiesM * over), q, (float)g.Turned, 0, FlatDeg * over * (float)g.FallSide);
        }

        /// <summary>a rider at `pos` travelling `q`'s way, turned round his length, flipped and tipped about his middle (deg)</summary>
        public static Matrix4x4 Turned(Vector3 pos, Quaternion q, float turned, float flipped, float tipped = 0)
        {
            var turn = q * Quaternion.AngleAxis(flipped, Vector3.right) * Quaternion.AngleAxis(tipped, Vector3.forward)
                * Quaternion.AngleAxis(turned, Vector3.up);
            var middle = Vector3.up * MiddleM;
            return Matrix4x4.TRS(pos + q * middle - turn * middle, turn, Vector3.one);
        }

        /// <summary>a folded rider's middle over the board's base (m)</summary>
        const float MiddleM = 0.6f;
        /// <summary>how far over a fallen rider lies (deg), and how much lower his middle is then (m)</summary>
        const float FlatDeg = 82, LiesM = 0.35f;

        void Bake((bool skis, Look look, ParkBody body) key, Batch b)
        {
            var table = key.skis ? Poses.Ski : Poses.Board;
            if (key.look == Look.Chair || key.look == Look.Cabin)
                _bake.Seated(Matrix4x4.identity, null, key.skis, key.look == Look.Cabin);
            else if (key.look == Look.Stopped)
            {
                if (key.skis) _bake.Skier(Matrix4x4.identity, null, 0, 1, 0);
                else _bake.Sitter(Matrix4x4.Rotate(Quaternion.Euler(0, -90, 0)), null, 0); // the sitter faces +x: turn it to +z
            }
            else if (key.look == Look.Park)
                _bake.Riding(Matrix4x4.identity, null, key.skis, ParkPoses.Of(key.skis, key.body, _pose), key.body);
            else
            {
                Pose pose = key.look == Look.CarveToe ? table.carveToe : key.look == Look.CarveHeel ? table.carveHeel : table.neutral;
                _bake.Riding(Matrix4x4.identity, null, key.skis, pose);
            }
            string look = key.look == Look.Park ? $"{key.look} {key.body}" : key.look.ToString();
            b.Mesh = _bake.TakePieces($"crowd {(key.skis ? "skier" : "snowboarder")} {look}", out b.Pieces);
        }

        void Draw(Batch b, PersonPiece piece, Wearers worn, bool near, Camera cam)
        {
            int sub = Array.IndexOf(b.Pieces, piece);
            if (sub < 0) return;
            var frames = worn.Frames;
            var rp = new RenderParams(_bake.Material)
            {
                matProps = _block,
                camera = cam, shadowCastingMode = near ? ShadowCastingMode.On : ShadowCastingMode.Off, receiveShadows = true,
                layer = gameObject.layer,
            };
            // the lifts can seat more than one draw holds
            for (int start = 0; start < frames.Count; start += BuiltInstances.MaxPerDraw)
            {
                int n = Mathf.Min(BuiltInstances.MaxPerDraw, frames.Count - start);
                worn.Rows.CopyTo(start, _rows, 0, n);
                _block.SetFloatArray(PaletteRow, _rows);
                Draws++;
                Graphics.RenderMeshInstanced(rp, b.Mesh, sub, frames, n, start);
            }
        }

        void DropMeshes()
        {
            foreach (var b in _batches.Values)
                if (b.Mesh != null) { RiderRig.Gone(b.Mesh); b.Mesh = null; }
            _toBake.Clear();
            _asked.Clear();
            _askedFallen = false;
        }

        void OnDestroy()
        {
            DropMeshes();
            _bake?.Destroy();
        }
    }
}

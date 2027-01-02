using System.Collections.Generic;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.UI
{
    /// <summary>
    /// Riders dropping lines behind the main menu: each take's replay poses a full rider body in its outfit (board or
    /// skis, goofy turned round), on <see cref="AttractGhost"/>'s clock and window. A take that starts or ends in frame
    /// fades there; a ghost behind the terrain is neither drawn nor posed; further out a ghost is posed less often and
    /// draws fewer meshes. Port of game/src/world/AttractGhosts.ts.
    /// </summary>
    public sealed class AttractGhosts
    {
        /// <summary>the ghost's size for the in-frame tests (m, a sphere round the rider)</summary>
        const float GhostR = 3;
        /// <summary>posed every frame inside NearM, every 2nd to LodM, every FarEvery-th beyond (m from the camera)</summary>
        const float NearM = 80, LodM = 250;
        const int FarEvery = 4;
        /// <summary>
        /// the renderers kept far out, by object name (RiderRig): the board or skis and the body's jacket and pants meshes; at
        /// mid distance also the head and the poles. The bindings go first: under a few px they can't be seen. TS drops
        /// the head, hands and feet far out too; here the hands and feet are submeshes of the limbs, so they stay. A
        /// modelled rider's "body far" (Rider_LOD1) stays at both: its LODGroup draws only that body once the rider is
        /// small on screen, so hiding it here left a far ghost as a bare board
        /// </summary>
        static readonly string[] FarKeep = { "deck", "ski ", "body core", "body limbs", "body far", "boots" };
        static readonly string[] MidKeep = { "deck", "ski ", "body core", "body limbs", "body far", "boots", "body head", "pole " };

        sealed class Ghost
        {
            public AttractGhost Take;
            public SimRider Rider;
            public RiderView View;
            public Material[] Mats;
            /// <summary>the rig the fade, the shadow and the LOD below were set on; a new look or gear builds another</summary>
            public RiderRig Rig;
            public float Alpha = -1;
            public bool Hidden, Posed, Shadow = true;
            public double Px, Py, Pz, Skipped;
            public int Lod = -1;
        }

        readonly Transform _root;
        readonly IGround _ground;
        /// <summary>the resort's rails, boxes and pipes, which a take ridden on one finds by place (null: none)</summary>
        readonly IReadOnlyList<JibShape> _jibs;
        readonly IReadOnlyList<PipeShape> _pipes;
        readonly List<Ghost> _ghosts = new List<Ghost>();
        readonly Plane[] _planes = new Plane[6];
        readonly List<string> _presets = new List<string>(Settings.OUTFIT_PRESETS.Keys);
        /// <summary>the body picked in the settings, one for all of them (RiderRig's shared body)</summary>
        RiderLook _look;
        Camera _cam;
        double _t;
        int _frame;

        /// <summary>
        /// the takes' riders on <paramref name="ground"/> (the ground normal under a pose, and the terrain in the way), on the
        /// body <paramref name="s"/> picks (the default one without), among the park features of <paramref name="park"/>, the resort's rider
        /// </summary>
        public AttractGhosts(List<AttractGhost> takes, IGround ground, Settings s = null, SimRider park = null)
        {
            _ground = ground;
            _jibs = park?.Jibs; _pipes = park?.Pipes;
            _look = s == null ? RiderLook.Default : Body(s);
            _root = new GameObject("Attract ghosts").transform;
            foreach (var t in takes) Add(t);
        }

        /// <summary>
        /// one more take's rider, hidden until the next <see cref="Restart"/> fits its window (TS add: the replay viewer's
        /// saved take rides behind the menu at once), built once, on the picked body and in the take's gear
        /// </summary>
        public void Add(AttractGhost ghost)
        {
            int i = _ghosts.Count;
            var take = ghost.take;
            var rider = new SimRider(_ground, null)
            {
                Discipline = take.discipline == "ski" ? Discipline.Ski : Discipline.Board, Goofy = take.stance == "goofy",
                Jibs = _jibs, Pipes = _pipes,
            };
            var mats = Materials();
            var view = new RiderView(_root, mats, _look, rider.Discipline, rider.Goofy, shared: true)
            {
                Ragdoll = false, Cloth = false, // the backdrop is far from the camera
            };
            view.Group.name = $"Ghost {i} ({ghost.file})";
            // an unknown outfit picks a preset by the ghost's place, as TS's build
            string outfit = Settings.OUTFIT_PRESETS.ContainsKey(take.outfit ?? "") ? take.outfit : _presets[i % _presets.Count];
            var o = Settings.OUTFIT_PRESETS[outfit];
            view.SetOutfit(o["jacket"], o["pants"], o["helmet"], o["board"], o["gloves"]);
            view.SetLens(Settings.OUTFIT_LENS[outfit]); // the lens that outfit comes with
            view.Group.gameObject.SetActive(false);
            _ghosts.Add(new Ghost { Take = ghost, Rider = rider, View = view, Mats = mats });
        }

        /// <summary>the ghosts ride on the body the player picked in Settings > Rider > Outfit > Rider model, in their own outfits</summary>
        public void Dress(Settings s)
        {
            _look = Body(s);
            foreach (var g in _ghosts) g.View.SetLook(_look);
        }

        static RiderLook Body(Settings s) =>
            RiderLook.Default.WithModel(RiderPeople.Crowd(RiderLook.FromOutfit(s.Outfit).Model));

        /// <summary>
        /// the outfit on the see-through template, opaque until a fade: it writes depth as an opaque body does (three.js
        /// keeps depth writes on a transparent material), and is see-through from the start so a fade needs no new variant
        /// </summary>
        static Material[] Materials()
        {
            var mats = RiderRig.DefaultMaterials("RiderGhost");
            foreach (var m in mats)
            {
                m.SetFloat("_ZWrite", 1);
                m.SetColor("_EmissionColor", Color.black);
            }
            return mats;
        }

        public int count => _ghosts.Count;
        /// <summary>the ghosts drawn now</summary>
        public int shown { get { int n = 0; foreach (var g in _ghosts) if (g.View.Group.gameObject.activeSelf) n++; return n; } }
        /// <summary>a ghost's body and its fade now (tests and stills)</summary>
        public RiderView View(int i) => _ghosts[i].View;
        public float Alpha(int i) => _ghosts[i].Alpha;

        /// <summary>a ghost drawn and showing in `cam`'s frame (TS anyInView): the menu keeps its still only without one</summary>
        public bool AnyInView(Camera cam)
        {
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            foreach (var g in _ghosts)
                if (g.View.Group.gameObject.activeSelf && g.Alpha > 0.05f
                    && GeometryUtility.TestPlanesAABB(_planes, new Bounds(g.View.Group.position + Vector3.up, Vector3.one * (2 * GhostR))))
                    return true;
            return false;
        }

        /// <summary>every take from its start, its window fitted to the camera on the shot's start pose</summary>
        public void Restart(Camera cam)
        {
            _cam = cam;
            GeometryUtility.CalculateFrustumPlanes(cam, _planes);
            foreach (var g in _ghosts)
            {
                g.Take.fitWindow(s => GeometryUtility.TestPlanesAABB(_planes, new Bounds(WorldFrame.ToUnity(s.x, s.y, s.z + 1),
                    Vector3.one * (2 * GhostR))));
                g.Posed = g.Hidden = false;
            }
            _t = 0;
            Update(0);
        }

        public void Update(double dt)
        {
            _t += dt;
            _frame++;
            for (int i = 0; i < _ghosts.Count; i++) Step(_ghosts[i], i, dt);
        }

        void Step(Ghost g, int i, double dt)
        {
            var go = g.View.Group.gameObject;
            double lt = g.Take.localTime(_t);
            var s = g.Take.poseAt(_t);
            if (s == null) { Show(go, false); g.Posed = g.Hidden = false; return; }
            var c = _cam != null ? WorldFrame.ToPack(_cam.transform.position) : (s.x, s.y, s.z);
            double d = Length(s.x - c.x, s.y - c.y, s.z - c.z);
            bool far = d > LodM;
            int every = far ? FarEvery : d > NearM ? 2 : 1;
            bool beat = every == 1 || (_frame + i) % every == 0;
            // checked on the ghost's beat, and once for one just into its window, but not every frame while behind the terrain
            if (_cam != null && (beat || (!g.Posed && !g.Hidden))) g.Hidden = BehindTerrain(c, s);
            Show(go, !g.Hidden);
            if (g.Hidden) { g.Posed = false; return; }
            g.Skipped += dt;
            bool pose = beat || !g.Posed;
            if (pose)
            {
                g.Take.take.replay.overlay(g.Rider, s, _ground);
                g.View.Update(g.Rider, (float)g.Skipped, (s.f & 2) != 0, s.trick?.Grab == true);
                g.Skipped = 0; g.Posed = true;
            }
            // between full updates further out: slide by the change of position
            else g.View.Group.position += WorldFrame.Dir(s.x - g.Px, s.y - g.Py, s.z - g.Pz);
            g.Px = s.x; g.Py = s.y; g.Pz = s.z;
            // a rig not seen yet, the first or another body's: every renderer on and casting, its board solid
            if (g.Rig != g.View.Rig) { g.Rig = g.View.Rig; g.Alpha = g.Lod = -1; g.Shadow = true; }
            Fade(g, (float)g.Take.alpha(lt), far);
            if (pose) Lod(g, far ? 2 : d > NearM ? 1 : 0);
        }

        static double Length(double x, double y, double z) => System.Math.Sqrt(x * x + y * y + z * z);

        static void Show(GameObject go, bool on) { if (go.activeSelf != on) go.SetActive(on); }

        /// <summary>
        /// the take's in-frame fade on every material, a modelled rider's textures over them too (they fade by a dither,
        /// RiderKit.hlsl), and no shadow while fading or far out
        /// </summary>
        static void Fade(Ghost g, float a, bool far)
        {
            if (a != g.Alpha)
            {
                g.Alpha = a;
                foreach (var m in g.Mats) { var col = m.GetColor("_BaseColor"); col.a = a; m.SetColor("_BaseColor", col); }
                g.View.Rig.Paint();
            }
            bool shadow = a >= 1 && !far;
            if (shadow == g.Shadow) return;
            g.Shadow = shadow;
            var mode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            foreach (var r in g.View.Group.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = mode;
        }

        /// <summary>the distance LOD (0 all, 1 mid, 2 far): the meshes off its keep list hidden</summary>
        static void Lod(Ghost g, int lod)
        {
            if (lod == g.Lod) return;
            g.Lod = lod;
            var keep = lod == 2 ? FarKeep : MidKeep;
            foreach (var r in g.View.Group.GetComponentsInChildren<Renderer>(true))
            {
                bool on = lod == 0;
                foreach (var k in keep) on |= r.name.StartsWith(k);
                r.enabled = on;
            }
        }

        /// <summary>
        /// the rider's head behind the terrain from the camera: a march along the sight line, a sample per 25 m or so
        /// (8 to 40)
        /// </summary>
        bool BehindTerrain((double x, double y, double z) c, ReplaySample s)
        {
            double hz = s.z + 1.8;
            int n = System.Math.Max(8, System.Math.Min(40, (int)System.Math.Round(Length(s.x - c.x, s.y - c.y, hz - c.z) / 25)));
            for (int i = 1; i < n; i++)
            {
                double k = (double)i / n, x = c.x + (s.x - c.x) * k, y = c.y + (s.y - c.y) * k, z = c.z + (hz - c.z) * k;
                double h = _ground.groundHeight(x, y, z);
                if (!double.IsNaN(h) && !double.IsInfinity(h) && h > z + 0.3) return true;
            }
            return false;
        }

        public bool visible { set => _root.gameObject.SetActive(value); }

        /// <summary>the riders' objects, meshes and materials gone</summary>
        public void Destroy()
        {
            foreach (var g in _ghosts) g.View.Destroy();
            _ghosts.Clear();
            RiderRig.Gone(_root.gameObject);
        }
    }
}

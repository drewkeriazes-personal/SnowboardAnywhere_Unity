using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.Audio;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Local;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The gear room in the scene, made on opening and destroyed on closing: the shell, its lights, its camera, its sounds
    /// and the rider standing in it in your gear, all on a layer of their own that no other camera draws and that is all
    /// this one draws. The light is motivated: a warm key from the stove, a cool one through the window, the lamp over
    /// the board's stand. Its camera is <see cref="GearCamera"/>.
    /// </summary>
    sealed class GearStage : IDisposable
    {
        /// <summary>the layer GearRoom in TagManager.asset</summary>
        const int Layer = 8;
        /// <summary>s he lags the way he should face</summary>
        const float TurnLag = 0.3f;
        /// <summary>
        /// a change turns him this far (rad), each the other way from the last, for so long (s), no faster than TurnRate
        /// (rad/s)
        /// </summary>
        const float ShowTurn = 0.65f, ShowSeconds = 1.8f, TurnRate = 3, DipSeconds = 0.45f, Dip = 0.3f;

        const float FireLight = 9.5f;

        /// <summary>the room's eye, and the camera it is</summary>
        public GearCamera Eye { get; }
        public Camera Camera => Eye.Camera;
        public RoomSounds Sounds { get; }
        /// <summary>the yeti by the stove (null until placed)</summary>
        public GearYeti Yeti { get; private set; }
        /// <summary>the local at his beer, his desk, a game or the bench (null until placed)</summary>
        public GearLocal Local { get; private set; }
        /// <summary>the local's friends: one at the bar, one at a game on the floor</summary>
        GearFriend _friend;
        GearGamer _gamer;
        public LocalScene Scene { get; }
        /// <summary>there is music to hear: the one at the bar nods to it</summary>
        public bool Music { private get; set; }

        readonly Transform _root;
        readonly float _standX;
        readonly GearRoomShell _shell;
        readonly GearWall _wall;
        readonly Light _lamp, _fill;
        GearStand _stand;
        readonly Material[] _riderMats;
        readonly RiderView _view;
        readonly Rider _rider;
        readonly Light _stove;
        readonly Follow _heading = new Follow();
        readonly Saved _saved = Saved.Now();
        RiderRig _layered;
        GearStop _stop;
        GearPart _part;
        float _facing, _turned, _time, _changedAt = -10, _side = 1;

        /// <summary>Settings > Reduce motion: the camera cuts, he stays facing you and the fire does not flicker</summary>
        public bool Still
        {
            get => Eye.Still;
            set => Eye.Still = value;
        }

        /// <summary>everything but the shell, which <see cref="Place"/> uploads; the camera is off until the room is shown</summary>
        public GearStage(GearRoomShell shell)
        {
            _shell = shell;
            Scene = shell.Scene;
            _standX = GearShots.StandX(Scene);
            _root = new GameObject("Gear room").transform;
            _root.position = WorldFrame.ToUnity(0, 0, 0); // his ground is the pack's zero

            Eye = new GearCamera(Child("Gear room camera").gameObject, Layer, Scene);

            Sun();
            var fire = GearRoomShell.Fire + GearRoomShell.FireFacing * 0.12f + Vector3.up * 0.12f;
            _stove = Spot("stove", fire, new Vector3(_standX, 1, 0.2f), 150, FireLight, new Color(1, 0.5f, 0.18f));
            Glow("bar glow", LocalSpot.Bar.P(0, 1.95f, 0.75f), 2.2f, new Color(1, 0.72f, 0.42f));
            Glow("stove glow", GearRoomShell.Fire + GearRoomShell.FireFacing * 0.5f + Vector3.up * 0.4f, 1.6f, new Color(1, 0.5f, 0.2f));
            // its shade throws the light down; a little comes back up off the floor and the boards
            _lamp = Spot("lamp", GearStand.LampFrom, GearStand.LampTo, 52, 0, new Color(1, 0.84f, 0.62f));
            _lamp.shadowNearPlane = GearStand.ShadowFrom;
            Glow("lamp glow", GearRoomShell.Lantern + new Vector3(-0.9f, -0.1f, 0.3f), 0.45f, new Color(1, 0.76f, 0.5f));
            Glow("rack glow", new Vector3(2.3f, 2.15f, -1.75f), 0.75f, new Color(1, 0.78f, 0.54f));
            // from over your shoulder, for the board's face: the lamp above only grazes it
            _fill = Spot("board fill", new Vector3(-0.5f, 2.1f, -2), GearRoomShell.Stand + Vector3.up, 42, 0, new Color(1, 0.86f, 0.7f));
            _fill.shadows = LightShadows.None;
            Lights();
            // most of it from well outside, or it burns whoever is by the sill
            float sill = Scene >= LocalScene.Wax ? 0.1f : 0.7f; // he faces it at the bench: not between the two
            Glow("sill", GearRoomShell.Window - Vector3.forward * sill, 0.9f, new Color(0.6f, 0.76f, 1));
            Glow("window", GearRoomShell.Window + Vector3.forward * 1.6f, 5.5f, new Color(0.6f, 0.76f, 1));

            // plain Lit, never the ride's RiderSnow, whose snow, wind and hands are global shader values
            _riderMats = RiderRig.DefaultMaterials();
            _wall = new GearWall(_root, _riderMats, Scene);
            _view = new RiderView(_root, _riderMats) { Ground = new PlaneGround(0) };
            _rider = new Rider(new PlaneGround(0), null);
            Aim();
            _rider.Reset(_standX, GearShots.StandZ, _facing);
            _rider.Z = 0;
            _rider.IsOnFoot = true;
            _heading.Snap(_facing);

            Sounds = Child("Room sounds").gameObject.AddComponent<RoomSounds>();
            Eye.Snap();
        }

        Transform Child(string name)
        {
            var t = new GameObject(name) { layer = Layer }.transform;
            t.SetParent(_root, false);
            return t;
        }

        /// <summary>the shell onto the GPU, a step a frame, then the rider posed and everything on the room's layer</summary>
        public IEnumerable<string> Place(Texture view, Texture mountain, string resort)
        {
            foreach (string step in _shell.Place(_root, view, mountain, resort)) yield return step;
            foreach (string step in _wall.Hang()) yield return step;
            _stand = new GearStand(_root, _shell.Built, _lamp, _fill);
            Yeti = new GearYeti(_root, _shell.Mug, Camera);
            for (int i = 0; i < 40; i++) Yeti.Frame(1 / 30f, true, _root.position); // his hair hangs still, his face at ease
            yield return "yeti";
            int seed = (int)Rng.freshSeed();
            Local = new GearLocal(_root, Scene, _shell, Sounds.Mix, seed);
            Local.Frame(0, true, Camera.transform.position, Yeti);
            yield return "local";
            _friend = new GearFriend(_root, _shell.FriendsPint, seed + 1);
            _friend.Frame(0, true, Camera.transform.position, Local, null, false);
            yield return "friend";
            _gamer = new GearGamer(_root, _shell, seed + 2);
            _gamer.Frame(0, true, Camera.transform.position, 0);
            yield return "gamer";
            for (int i = 0; i < 40; i++) _view.Update(_rider, 1 / 30f, false, false); // settled before anyone sees him
            foreach (var t in _root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            _layered = _view.Rig;
            yield return "rider";
        }

        // ---------------------------------------------------------------- the light

        /// <summary>colours linear; the intensity is the light on a white wall 1 m away</summary>
        Light Lamp(string name, Vector3 at, float intensity, Color c, LightType type)
        {
            var l = Child(name).gameObject.AddComponent<Light>();
            l.type = type;
            l.transform.localPosition = at;
            l.color = c.gamma;
            l.intensity = intensity;
            l.range = 14;
            l.shadows = LightShadows.None;
            return l;
        }

        void Glow(string name, Vector3 at, float intensity, Color c) => Lamp(name, at, intensity, c, LightType.Point);

        Light Spot(string name, Vector3 at, Vector3 to, float angle, float intensity, Color c)
        {
            var l = Lamp(name, at, intensity, c, LightType.Spot);
            l.transform.localRotation = Quaternion.LookRotation(to - at);
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.5f;
            l.shadows = LightShadows.Soft;
            l.shadowNearPlane = 0.1f;
            return l;
        }

        /// <summary>the desk's screens, the lamp on the bench and the game on the floor</summary>
        void Lights()
        {
            Glow("game", GearRoomShell.GameGlow, 0.16f, new Color(0.55f, 0.75f, 1));
            // the lamps over the rack only graze the two on the floor: this one fills their faces and fronts
            Glow("floor glow", LocalSpot.Television.P(0.1f, 1.35f, 0.5f), 0.4f, new Color(1, 0.84f, 0.66f));
            Glow("laptop", LocalSpot.Bar.P(-0.15f, 1.17f, 0.36f), 0.05f, new Color(0.75f, 0.82f, 1));
            Glow("screens", GearRoomShell.ScreenGlow, 0.16f, new Color(0.62f, 0.78f, 1));
            var lamp = Spot("bench lamp", GearRoomShell.BenchLamp, GearRoomShell.BenchBoard, 120, 0.18f, new Color(1, 0.8f, 0.56f));
            lamp.shadows = LightShadows.None;
            Glow("bench glow", GearRoomShell.BenchBoard + new Vector3(0, 0.45f, 0.2f), 0.16f, new Color(1, 0.8f, 0.56f));
        }

        /// <summary>the day through the window, high and to the left, falling across the floor to his feet</summary>
        void Sun() =>
            Spot("daylight", new Vector3(-1.6f, 4.4f, 7.6f), new Vector3(0.1f, 0.7f, 0.6f), 46, 105, new Color(0.72f, 0.85f, 1));

        /// <summary>
        /// The ride's fog, ambient and reflections put aside for the room's. Every frame, after the ride scene's, since the
        /// sky writes its own whenever the day moves or a setting is applied.
        /// </summary>
        public void Ambient()
        {
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            Color sky = new Color(0.03f, 0.032f, 0.042f), wall = new Color(0.034f, 0.03f, 0.03f);
            var floor = new Color(0.044f, 0.03f, 0.022f);
            RenderSettings.ambientSkyColor = sky.gamma;
            RenderSettings.ambientEquatorColor = wall.gamma;
            RenderSettings.ambientGroundColor = floor.gamma;
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(wall);
            probe.AddDirectionalLight(Vector3.down, floor - wall, 1);
            RenderSettings.ambientProbe = probe;
            RenderSettings.reflectionIntensity = 0.15f; // the sky's own, dimmed: a little sheen on the iron and the goggles
        }

        readonly struct Saved
        {
            readonly bool _fog;
            readonly AmbientMode _mode;
            readonly Color _sky, _wall, _floor;
            readonly SphericalHarmonicsL2 _probe;
            readonly float _reflections;

            Saved(bool fog, AmbientMode mode, Color sky, Color wall, Color floor, SphericalHarmonicsL2 probe, float reflections) =>
                (_fog, _mode, _sky, _wall, _floor, _probe, _reflections) = (fog, mode, sky, wall, floor, probe, reflections);

            public static Saved Now() => new Saved(RenderSettings.fog, RenderSettings.ambientMode, RenderSettings.ambientSkyColor,
                RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor, RenderSettings.ambientProbe,
                RenderSettings.reflectionIntensity);

            public void Restore()
            {
                RenderSettings.fog = _fog;
                RenderSettings.ambientMode = _mode;
                (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) =
                    (_sky, _wall, _floor);
                RenderSettings.ambientProbe = _probe;
                RenderSettings.reflectionIntensity = _reflections;
            }
        }

        // ---------------------------------------------------------------- the gear

        /// <summary>the settings onto him, the board on the wall and the lens</summary>
        public void Dress(Settings s, RideScene ride)
        {
            ride.Dress(_view, s);
            _rider.Goofy = s.str("stance") == "goofy";
            _rider.Discipline = s.str("discipline") == "ski" ? Discipline.Ski : Discipline.Board;
            Eye.Wear(ride.WearLens);
            _wall.Dress(s);
            _stand.Wear(RiderLook.BoardOf(s.Outfit), _rider.Discipline == Discipline.Ski, _wall, Still);
            Aim();
            var who = RiderLook.FromOutfit(s.Outfit).Model; // he can't stand here and sit there
            Local.Here = who != RiderModel.Local;
            _friend.Here = who != RiderModel.Friend;
            _gamer.Here = who != RiderModel.Mate;
        }

        /// <summary>a piece changed: he dips his knees and turns to show it, the other way from the last time</summary>
        public void Changed()
        {
            Eye.Director.Touch(true);
            _changedAt = _time;
            _side = -_side;
            Yeti?.Notice();
            Local?.Notice();
            _friend?.Notice();
            _gamer?.Notice();
            Sounds.Mix.Rustle();
        }

        /// <summary>what a click there (0..1 across and up the screen) picks off the walls, or null</summary>
        public (string row, string value)? At(Vector2 share, Settings s)
        {
            var ray = Camera.ViewportPointToRay(share);
            var him = new Bounds(_root.TransformPoint(_standX, 0.95f, GearShots.StandZ), new Vector3(0.5f, 1.9f, 0.5f));
            float near = him.IntersectRay(ray, out float d) ? d : float.MaxValue;
            return _wall.At(ray, Mathf.Min(near, _stand.Before(ray) ?? near), s);
        }

        /// <summary>he or the board turned by hand (rad), he until the camera moves to another stop</summary>
        public void Turn(float by)
        {
            if (_stop == GearStop.Board && _rider.Discipline != Discipline.Ski) _stand.Turn(by);
            else _turned += by;
        }

        public void Look(GearStop stop, GearPart part)
        {
            Eye.Director.Touch(true);
            bool same = stop == _stop;
            (_stop, _part) = (stop, part);
            if (!Aim() && same) return;
            if (!same)
            {
                _turned = 0;
                Yeti?.Pass();
            }
            _stand.Near = stop == GearStop.Board;
            Sounds.Mix.Swing();
        }

        /// <summary>the camera and he to where the stop wants them</summary>
        bool Aim()
        {
            var (view, facing) = GearShots.Stop(_stop, _part, Scene, _rider.Discipline == Discipline.Ski);
            _facing = facing;
            return Eye.Go(view, _stop == GearStop.Goggles);
        }

        // ---------------------------------------------------------------- the frame

        /// <param name="hold">the camera stays at its stop: someone is at the menu, or it is going</param>
        public void Frame(float dt, bool hold)
        {
            _time += dt;
            Eye.Frame(dt, hold, Local.Toast != null && Local.Toast.Look > 0);

            float since = _time - _changedAt, facing = _facing;
            if (!Still && since < ShowSeconds) facing += _side * ShowTurn;
            _heading.Spring(facing + _turned, TurnLag, dt, TurnRate);
            _rider.Heading = _heading.x;
            _rider.Squat = !Still && since < DipSeconds ? Dip * Mathf.Sin(Mathf.PI * since / DipSeconds) : 0;
            _view.Update(_rider, dt, false, false);
            _stand.Frame(dt, Still);
            var rider = _root.TransformPoint(_standX, 1.6f, GearShots.StandZ);
            Local.Frame(dt, Still, Scene == LocalScene.Game ? Camera.transform.position : rider, Yeti);
            _friend.Frame(dt, Still, rider, Local, Still ? null : Local.Toast, Music);
            _gamer.Frame(dt, Still, Camera.transform.position, Local.Steers);
            if (!Still) _shell.Burn(_time);
            Yeti.Frame(dt, Still, rider, Still ? null : Local.Toast, Local.YetiMeets, Local.Head);
            // new pieces are new objects, made on the default layer
            if (_view.Rig != _layered)
            {
                _layered = _view.Rig;
                foreach (var t in _view.Group.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            }
            if (!Still) _stove.intensity = FireLight * (0.86f + 0.28f * Mathf.PerlinNoise(_time * 5, 0.3f));
        }

        public void Dispose()
        {
            Yeti?.Destroy();
            Local?.Destroy();
            _friend?.Destroy();
            _gamer?.Destroy();
            _stand?.Destroy();
            _view.Destroy();
            _wall.Destroy();
            _shell.Destroy();
            Object.Destroy(_root.gameObject);
            _saved.Restore();
        }
    }
}

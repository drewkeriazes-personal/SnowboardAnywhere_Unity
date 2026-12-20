using System;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The main menu over the live resort (TS AttractState): the eye camera on the backdrop shot, drifting
    /// (<see cref="AttractShot.Pose"/>), and the attract ghosts. While the terrain streams the menu shows its load bar;
    /// once the terrain has settled it goes live (<see cref="Live"/>: the shot and the ghosts from their start).
    /// </summary>
    sealed class MenuFlow
    {
        public MainMenu Menu { get; }
        public AttractGhosts Ghosts { get; }
        /// <summary>the menu has just gone live: the stills and the scripted rides start here</summary>
        public event Action Live;

        readonly AttractShot _shot;
        readonly Camera _cam;
        readonly RideScene _scene;
        readonly PackStream _stream;
        readonly ScreenStill _still;
        /// <summary>seconds on the shot (from the menu going live)</summary>
        double _t;
        /// <summary>the pose the eye camera is held at instead of the drifting shot, or null</summary>
        EyePose? _held;

        /// <summary>this load's steps, which the menu ends with `stream until settled`</summary>
        public LoadLog Load { get; }
        /// <summary>ms from launch to the menu's first frame (TS loadperf's sim ready: the frame loop starting); -1 before it</summary>
        public double SimReadyMs { get; private set; } = -1;
        /// <summary>ms from launch to the menu going live (TS: `menu settle`, RIDE goes from here); -1 before it</summary>
        public double LiveMs { get; private set; } = -1;

        /// <summary>
        /// `packStatus`: the resort's pack status on disk ("preview" shows the card's badge; null without a marker).
        /// `metric`: Settings > Units for the menu's heights, read once as TS reads it when it builds the menu.
        /// `load`: the load's steps so far, timed from launch.
        /// </summary>
        public MenuFlow(Resort resort, int packsBuilt, string packStatus, bool metric, Camera cam, RideScene scene, ScreenStill still,
            LoadLog load)
        {
            Load = load;
            _cam = cam;
            _scene = scene;
            _stream = resort.Stream;
            _still = still;
            var pack = resort.Pack;
            var content = AttractContent.Load(pack);
            _shot = content.Shot(resort.Name, resort.Start.X, resort.Start.Y, resort.Start.Heading);
            AttractDir = content.dir;
            Ghosts = new AttractGhosts(content.ghosts, scene.Session.Ground);
            Debug.Log($"App: {resort.Slug} shot {_shot.id} ({content.dir ?? "no attract folder"}), {Ghosts.count} ghosts");
            var numbers = ResortNumbers.Count(pack.Features);
            var info = MenuInfo.For(pack.Meta, numbers, _shot, packsBuilt, metric);
            info.preview = packStatus == "preview";
            Menu = new MainMenu(info);
        }

        public void Enter()
        {
            Ghosts.visible = true;
            Menu.Show();
            MenuNav.Push(Menu.nav);
            _held = null;
            _t = 0;
            PlaceEye();
            if (Menu.ready) Ghosts.Restart(_cam);
        }

        public void Leave()
        {
            Menu.Hide();
            MenuNav.Pop(Menu.nav);
            Ghosts.visible = false;
        }

        public void Frame(float dt)
        {
            if (!Menu.ready)
            {
                if (SimReadyMs < 0) SimReadyMs = Load.NowMs;
                var terrain = _scene.Terrain;
                int wanted = terrain.Built + terrain.Unbuilt;
                Menu.SetProgress(wanted == 0 ? 0 : 1 - (float)terrain.Unbuilt / wanted, "Loading the resort");
                if (!terrain.Settled) return;
                // live: the shot and the ghosts from their start (TS AttractState.restart)
                _t = 0;
                PlaceEye();
                Ghosts.Restart(_cam);
                Menu.SetReady();
                Load.Add("stream until settled", SimReadyMs);
                LiveMs = Load.NowMs;
                Debug.Log(FormattableString.Invariant(
                    $"App: menu live, the terrain settled; load: sim ready {SimReadyMs:F0} ms, menu live {LiveMs:F0} ms: {Load}"));
                Live?.Invoke();
                return;
            }
            _t += dt;
            PlaceEye();
            Ghosts.Update(dt);
            _still?.Frame(_t, "Menu", $", {Ghosts.shown} of {Ghosts.count} ghosts out");
        }

        /// <summary>the backdrop shot the menu drifts on</summary>
        public AttractShot Shot => _shot;
        /// <summary>the attract folder the shot and the ghosts came from (the game's or the pack's), null for none</summary>
        public string AttractDir { get; }

        /// <summary>The menu and its ghosts away, the eye camera held at this pose (a measured view).</summary>
        public void HoldEye(EyePose pose)
        {
            if (_held == null) Leave();
            _held = pose;
            PlaceEye();
        }

        /// <summary>Settings > Reduce motion: the backdrop holds still at the shot's start (TS AttractState)</summary>
        public bool HoldStill { get; set; }

        void PlaceEye() => EyeCamera.Place(_cam, _held ?? _shot.Pose(HoldStill ? 0 : _t), _stream.GroundNow);
    }
}

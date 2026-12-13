using System;
using System.Collections.Generic;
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

        /// <summary>`packStatus`: the resort's pack status on disk ("preview" shows the card's badge; null without a marker)</summary>
        public MenuFlow(Resort resort, int packsBuilt, string packStatus, Camera cam, RideScene scene, Material figureMaterial, ScreenStill still)
        {
            _cam = cam;
            _scene = scene;
            _stream = resort.Stream;
            _still = still;
            var pack = resort.Pack;
            var content = AttractContent.Load(pack);
            _shot = content.Shot(resort.Name, resort.Start.X, resort.Start.Y, resort.Start.Heading);
            Ghosts = new AttractGhosts(content.ghosts, figureMaterial);
            Debug.Log($"App: {resort.Slug} shot {_shot.id} ({content.dir ?? "no attract folder"}), {Ghosts.count} ghosts");
            var info = Info(pack, _shot, $"Starts at {resort.StartRun}", packsBuilt);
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
                var terrain = _scene.Terrain;
                int wanted = terrain.Built + terrain.Unbuilt;
                Menu.SetProgress(wanted == 0 ? 0 : 1 - (float)terrain.Unbuilt / wanted, "Loading the resort");
                if (!terrain.Settled) return;
                // live: the shot and the ghosts from their start (TS AttractState.restart)
                _t = 0;
                PlaceEye();
                Ghosts.Restart(_cam);
                Menu.SetReady();
                Debug.Log("App: menu live, the terrain settled");
                Live?.Invoke();
                return;
            }
            _t += dt;
            PlaceEye();
            Ghosts.Update(dt);
            _still?.Frame(_t, "Menu", $", {Ghosts.shown} of {Ghosts.count} ghosts out");
        }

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

        /// <summary>the title, facts and the resort card's line, as TS MainMenu builds them (imperial, the TS default)</summary>
        static MenuInfo Info(SnowboardAnywhere.Pack.PackReader pack, AttractShot shot, string startLabel, int built)
        {
            var n = ResortNumbers.Count(pack.Features);
            string H(double m) => Units.Height(m, false);
            var facts = new List<string>();
            if (shot.elev != null) facts.Add($"Elev. {H(shot.elev.Value)} {shot.elevWhere}");
            if (n.runs > 0) facts.Add($"{n.runs} runs");
            if (n.lifts > 0) facts.Add($"{n.lifts} lifts");
            if (n.vertical != null) facts.Add($"{H(n.vertical.Value)} vertical");
            var meta = new List<string>();
            if (n.top != null) meta.Add($"top {H(n.top.Value)}");
            if (n.vertical != null) meta.Add($"{H(n.vertical.Value)} vertical");
            if (n.runs > 0) meta.Add($"{n.runs} runs");
            if (n.lifts > 0) meta.Add($"{n.lifts} lifts");
            return new MenuInfo
            {
                place = shot.place, region = shot.region, facts = string.Join(" · ", facts),
                resortName = pack.Meta.Name ?? pack.Meta.Slug, resortMeta = string.Join(" · ", meta), start = startLabel, built = built,
            };
        }
    }
}

using System;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Lifts;
using SnowboardAnywhere.Game.Props;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using Object = UnityEngine.Object;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.People.EditorTools
{
    /// <summary>
    /// `-withcrowd few`, `normal` or `busy`: the game's own other riders round the eye, on the runs, in the parks and on the lifts,
    /// after `-crowdtime` seconds (40) of riding from a fixed seed, so two builds show the same people. Logs what they cost.
    /// </summary>
    sealed class CrowdStillStep : StillStep
    {
        const uint Seed = 7;
        const double Dt = 1.0 / 30;

        Crowd _crowd;
        CrowdView _view;

        public override int Order => 620;

        public override void BeforeRender(StillScene scene, EyePose eye)
        {
            if (!Enum.TryParse(scene.Args.Get("-withcrowd"), true, out CrowdDensity density)) return;
            var ground = scene.Terrain.Moguls.Ground;
            var features = scene.Stream.Reader.Features;
            // no signs, ropes or trunks: the riders keep off what is built, which is all a still shows
            var parks = scene.Parks == null ? null : ParkGround.Of(features, scene.Parks, scene.Parks.JumpLines, ground,
                Array.Empty<ParkSign>(), Array.Empty<ParkEdge>(), null);
            _crowd = new Crowd(features, ground, null, Seed, parks) { Enabled = true, Density = density };
            var you = new SimRider(ground, scene.Standing.Collider) { X = eye.x, Y = eye.y, Z = ground.groundHeight(eye.x, eye.y) };
            double h = eye.h * Math.PI / 180;
            for (double t = 0; t < scene.Args.Number("-crowdtime", 40); t += Dt) _crowd.Step(Dt, you, Math.Sin(h), Math.Cos(h), false);
            _view = CrowdView.Create(_crowd, null, (LiftNetwork)scene.LiftNetwork);
            _view.Model = RiderModel.V4; // the game's default
        }

        public override void AfterRender(StillScene scene, EyePose eye)
        {
            if (_view == null) return;
            var (meshes, triangles, bytes) = _view.Baked();
            Debug.Log($"StillCapture: crowd at {eye.id}: {_view.Drawn} on the snow, {_view.Seated} on lifts, {_view.Draws} draws, "
                + $"{meshes} meshes of {triangles} triangles, {bytes / 1048576.0:F1} MB");
            Object.DestroyImmediate(_view.gameObject);
            _view = null;
        }
    }
}

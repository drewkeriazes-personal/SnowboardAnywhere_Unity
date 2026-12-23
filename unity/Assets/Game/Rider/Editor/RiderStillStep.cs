using System;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody.EditorTools
{
    /// <summary>
    /// `-withrider`: the rider in a chase view, gliding at the spot the chase camera is behind, so a still shows him on the
    /// snow and among the trees as a ride does. Off by default: the forest check's stills are of the forest alone.
    /// </summary>
    sealed class RiderStillStep : StillStep
    {
        /// <summary>60 Hz frames of the view, long enough for the arms to settle into their carriage (as RiderStills)</summary>
        const int Frames = 60;

        GameObject _root;

        public override int Order => 600;

        public override void BeforeRender(StillScene scene, EyePose pose)
        {
            var at = scene.View;
            if (at.chase is not { } speed || !scene.Args.Has("-withrider")) return;
            double h = at.h * Math.PI / 180, z = scene.Terrain.GroundNow(at.x, at.y);
            var ground = scene.Terrain.Moguls.Ground;
            var rider = new SimRider(ground, null);
            rider.Reset(at.x, at.y, h);
            rider.Z = z;
            rider.Speed = speed;
            (rider.Vx, rider.Vy) = (Math.Sin(h) * speed, Math.Cos(h) * speed);
            ground.groundNormal(at.x, at.y, rider.Normal);
            _root = new GameObject("rider");
            var view = new RiderView(_root.transform);
            for (int i = 0; i < Frames; i++) view.Update(rider, 1 / 60f, false, false);
        }

        public override void AfterRender(StillScene scene, EyePose pose)
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
        }
    }
}

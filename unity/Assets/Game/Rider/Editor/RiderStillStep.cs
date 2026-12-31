using System;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.Sky;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using SimRider = SnowboardAnywhere.Sim.Rider;

namespace SnowboardAnywhere.Game.RiderBody.EditorTools
{
    /// <summary>
    /// `-withrider`: the rider in a chase view, gliding at the spot the chase camera is behind, so a still shows him on the
    /// snow and among the trees as a ride does; `-riderup 2` puts him 2 m over it, off a jump.
    /// Off by default: the forest check's stills are of the forest alone.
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
            double up = Math.Max(0, scene.Args.Number("-riderup", 0));
            rider.Z = z + up;
            if (up > 0) (rider.OnGround, rider.AirTime) = (false, 0.5);
            rider.Speed = speed;
            (rider.Vx, rider.Vy) = (Math.Sin(h) * speed, Math.Cos(h) * speed);
            ground.groundNormal(at.x, at.y, rider.Normal);
            _root = new GameObject("rider");
            var view = new RiderView(_root.transform);
            for (int i = 0; i < Frames; i++) view.Update(rider, 1 / 60f, false, false);

            var snow = WorldFrame.ToUnity(at.x, at.y, z);
            scene.RiderShade = new RiderShade();
            scene.RiderShade.Set(RiderJointsOf.Read(view.Rig), new System.Numerics.Vector3(snow.x, snow.y, snow.z),
                new System.Numerics.Vector3((float)rider.Normal[0], (float)rider.Normal[2], (float)rider.Normal[1]));
        }

        public override void AfterRender(StillScene scene, EyePose pose)
        {
            if (_root != null) UnityEngine.Object.DestroyImmediate(_root);
            scene.RiderShade = null;
        }
    }
}

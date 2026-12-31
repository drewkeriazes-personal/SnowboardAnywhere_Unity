using System;
using System.Collections.Generic;
using SnowboardAnywhere.Game.EditorTools;
using SnowboardAnywhere.Game.RiderBody;
using SnowboardAnywhere.Game.World;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SnowboardAnywhere.Game.People.EditorTools
{
    /// <summary>
    /// `-withpeople`: other riders on the snow ahead of the eye, in the crowd's own bodies and materials, so a still shows how
    /// they are lit, and behind them four on a park jump: folding on the run-in, in the air, grabbing, landing. `-withtricks` stands
    /// up every trick of theirs instead, `-withwardrobe` everybody's outfits, a row of the wardrobe at a time, facing the
    /// eye. Off by default: the compare stills are of the mountain alone.
    /// </summary>
    sealed class PeopleStillStep : StillStep
    {
        /// <summary>m ahead of the eye and to its right, and how far round from its heading each one faces (degrees)</summary>
        static readonly (double ahead, double right, double turn, bool skis)[] Places =
            { (8, -2.2, 20, true), (10, 1.6, -35, false), (16, 0.4, 25, true) };

        /// <summary>the park's: as above, how high off the snow (m), and what the body does</summary>
        static readonly (double ahead, double right, double up, bool skis, ParkBody body)[] Park =
        {
            (12, -4.5, 0, false, ParkBody.OnSnow(0, 100)), (13, -1.5, 1.6, false, ParkBody.InAir(0.5, 1.4, default)),
            (13, 1.5, 1.6, true, ParkBody.InAir(0.8, 1.4, new ParkTrick(ParkTrickKind.Grab, ParkAir.Indy))),
            (12, 4.5, 0, true, ParkBody.OnSnow(double.PositiveInfinity, 0)),
        };

        /// <summary>
        /// the tricks: as above, the way he faces (deg from the eye's heading), the trick and how far into it he is (0 to 1)
        /// </summary>
        static readonly (double ahead, double right, double up, bool skis, double faces, ParkTrick trick, double into)[] Tricks =
        {
            (8, -4.2, 1.2, false, -90, new ParkTrick(ParkTrickKind.Grab, ParkAir.Indy), 0.5),
            (8, -1.4, 1.2, false, 90, new ParkTrick(ParkTrickKind.Grab, ParkAir.Melon), 0.5),
            (8, 1.4, 1.2, false, -90, new ParkTrick(ParkTrickKind.Grab, ParkAir.Mute), 0.5),
            (8, 4.2, 1.2, false, 150, new ParkTrick(ParkTrickKind.Full, ParkAir.Left, -360), 0.4),
            (12, -6, 4.6, true, 150, new ParkTrick(ParkTrickKind.Grab, ParkAir.Indy), 0.5),
            (12, -2, 4.6, true, 150, new ParkTrick(ParkTrickKind.Grab, ParkAir.Mute), 0.5),
            (12, 2, 4.6, true, 150, new ParkTrick(ParkTrickKind.Full, ParkAir.Right, 360), 0.4),
            (12, 5, 4.6, false, 90, new ParkTrick(ParkTrickKind.Flip, ParkAir.Balled, 0, -360), 0.35),
            (5, -3.4, 0, false, 90, new ParkTrick(ParkTrickKind.Full, ParkAir.Left, -360), 0),
            (5, 3.4, 0, true, 150, new ParkTrick(ParkTrickKind.Full, ParkAir.Right, 360), 0),
            (12, 11, 4.6, false, 60, new ParkTrick(ParkTrickKind.Grab, ParkAir.Melon, tweak: 40), 0.5),
            (12, 8, 4.6, true, 90, new ParkTrick(ParkTrickKind.Flip, ParkAir.Balled, 0, -360), 0.5),
        };

        readonly List<Mesh> _meshes = new List<Mesh>();
        GameObject _root;
        PeopleBake _bake;

        public override int Order => 610;

        public override void BeforeRender(StillScene scene, EyePose eye)
        {
            bool tricks = scene.Args.Has("-withtricks"), wardrobe = scene.Args.Has("-withwardrobe");
            if (!tricks && !wardrobe && !scene.Args.Has("-withpeople")) return;
            _root = new GameObject("people");
            _bake = new PeopleBake(_root.transform) { Model = RiderModel.V4 }; // the game's default
            double h = eye.h * Math.PI / 180;
            if (tricks)
            {
                const double whole = 1.7;
                for (int i = 0; i < Tricks.Length; i++)
                {
                    var (ahead, right, up, skis, faces, trick, into) = Tricks[i];
                    var (turned, flipped, tipped) = trick.At(into * whole, whole);
                    Stand(ahead, right, up, faces, skis, i, null, ParkBody.InAir(into * whole, whole, trick), turned, flipped, tipped);
                }
                return;
            }
            if (wardrobe)
            {
                const int across = 6;
                for (int i = 0; i < Wardrobe.All.Count; i++)
                {
                    bool skis = i % 2 == 0;
                    int line = i / across;
                    Stand(6 + 2.6 * line, (i % across - 2.5) * (1.25 + 0.4 * line) + 0.3 * (line % 2), 0, skis ? 170 : 80, skis, i,
                        (skis ? Poses.Ski : Poses.Board).neutral);
                }
                return;
            }
            for (int i = 0; i < Places.Length; i++)
            {
                var (ahead, right, turn, skis) = Places[i];
                Stand(ahead, right, 0, turn, skis, i, (skis ? Poses.Ski : Poses.Board).neutral);
            }
            for (int i = 0; i < Park.Length; i++)
            {
                var (ahead, right, up, skis, body) = Park[i];
                Stand(ahead, right, up, 60, skis, i, null, body);
            }

            void Stand(double ahead, double right, double up, double turn, bool skis, int outfit, RiderBody.Pose pose,
                ParkBody body = default, double turned = 0, double flipped = 0, double tipped = 0)
            {
                double x = eye.x + ahead * Math.Sin(h) + right * Math.Cos(h), y = eye.y + ahead * Math.Cos(h) - right * Math.Sin(h);
                _bake.Riding(Matrix4x4.identity, Wardrobe.Row(outfit % Wardrobe.All.Count, outfit), skis,
                    pose ?? ParkPoses.Of(skis, body, new RiderBody.Pose()), body);
                var mesh = _bake.Take("still rider");
                _meshes.Add(mesh);
                var go = new GameObject("still rider", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(_root.transform, false);
                var frame = CrowdView.Turned(WorldFrame.ToUnity(x, y, scene.Terrain.GroundNow(x, y) + up),
                    Quaternion.Euler(0, (float)(eye.h + turn), 0), (float)turned, (float)flipped, (float)tipped);
                go.transform.SetPositionAndRotation(frame.GetColumn(3), frame.rotation);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterial = _bake.Material;
            }
        }

        public override void AfterRender(StillScene scene, EyePose pose)
        {
            if (_root == null) return;
            _bake.Destroy();
            foreach (var mesh in _meshes) Object.DestroyImmediate(mesh);
            _meshes.Clear();
            Object.DestroyImmediate(_root);
        }
    }
}

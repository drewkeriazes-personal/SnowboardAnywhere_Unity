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
    /// they are lit, and behind them four on a park jump: folding on the run-in, in the air, grabbing, landing. Off by default: the compare stills are of the mountain alone.
    /// </summary>
    sealed class PeopleStillStep : StillStep
    {
        /// <summary>m ahead of the eye and to its right, and how far round from its heading each one faces (degrees)</summary>
        static readonly (double ahead, double right, double turn, bool skis)[] Places =
            { (8, -2.2, 20, true), (10, 1.6, -35, false), (16, 0.4, 25, true) };

        /// <summary>the park's: as above, how high off the snow (m), and what the body does</summary>
        static readonly (double ahead, double right, double up, bool skis, ParkBody body)[] Park =
        {
            (12, -4.5, 0, false, ParkBody.OnSnow(0, 100)), (13, -1.5, 1.6, false, ParkBody.InAir(0.5, 1.4, ParkAir.Open)),
            (13, 1.5, 1.6, true, ParkBody.InAir(0.8, 1.4, ParkAir.Grab)), (12, 4.5, 0, true, ParkBody.OnSnow(double.PositiveInfinity, 0)),
        };

        readonly List<Mesh> _meshes = new List<Mesh>();
        GameObject _root;
        PeopleBake _bake;

        public override int Order => 610;

        public override void BeforeRender(StillScene scene, EyePose pose)
        {
            if (!scene.Args.Has("-withpeople")) return;
            _root = new GameObject("people");
            _bake = new PeopleBake(_root.transform);
            double h = pose.h * Math.PI / 180;
            for (int i = 0; i < Places.Length; i++)
            {
                var (ahead, right, turn, skis) = Places[i];
                Stand(ahead, right, 0, turn, skis, i, (skis ? Poses.Ski : Poses.Board).neutral);
            }
            for (int i = 0; i < Park.Length; i++)
            {
                var (ahead, right, up, skis, body) = Park[i];
                Stand(ahead, right, up, 60, skis, i, CrowdView.PoseOf(skis ? Poses.Ski : Poses.Board, body, new RiderBody.Pose()));
            }

            void Stand(double ahead, double right, double up, double turn, bool skis, int outfit, RiderBody.Pose body)
            {
                double x = pose.x + ahead * Math.Sin(h) + right * Math.Cos(h), y = pose.y + ahead * Math.Cos(h) - right * Math.Sin(h);
                _bake.Riding(Matrix4x4.identity, StaticPeople.OUTFITS[outfit % StaticPeople.OUTFITS.Length], skis, body);
                var mesh = _bake.Take("still rider", out var mats);
                _meshes.Add(mesh);
                var go = new GameObject("still rider", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(_root.transform, false);
                go.transform.position = WorldFrame.ToUnity(x, y, scene.Terrain.GroundNow(x, y) + up);
                go.transform.rotation = Quaternion.Euler(0, (float)(pose.h + turn), 0);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                go.GetComponent<MeshRenderer>().sharedMaterials = mats;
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

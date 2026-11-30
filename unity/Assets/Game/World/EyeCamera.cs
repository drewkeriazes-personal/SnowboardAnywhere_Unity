using System;
using System.Collections.Generic;
using System.IO;
using SnowboardAnywhere.Pack;
using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>
    /// An eye camera pose in the units of spot.json and the TS ?cam=eye link: pack metres x, y; heading h clockwise from
    /// pack (grid) north, pitch up, vertical FOV, all degrees; eye metres above the ground.
    /// </summary>
    public struct EyePose
    {
        public string id;
        public double x, y, h, pitch, fov, eye;
        /// <summary>the view's weather, else the spot's (a TS ?weather= value), or null</summary>
        public string weather;

        public override string ToString() => $"x {x} y {y} h {h} pitch {pitch} fov {fov} eye {eye}";

        /// <summary>
        /// A view of a compare spot (docs/compare/&lt;pack&gt;/&lt;spot&gt;/spot.json), as TS game/tools/shoot_spots.mjs reads
        /// it: the view's saved `eye` pose, else the view's x, y, h, pitch, fov, else the spot's game x, y and the view's
        /// Street View heading; pitch 0, fov 75 and eye 1.7 when absent. The weather is the view's, else the spot's.
        /// </summary>
        public static List<EyePose> FromSpot(string spotJson)
        {
            var spec = (Dictionary<string, object>)Json.Parse(File.ReadAllText(spotJson));
            var game = spec.TryGetValue("game", out var g) ? g as Dictionary<string, object> : null;
            var poses = new List<EyePose>();
            foreach (var o in (List<object>)spec["views"])
            {
                var v = (Dictionary<string, object>)o;
                var e = v.TryGetValue("eye", out var eo) ? eo as Dictionary<string, object> : null;
                poses.Add(new EyePose
                {
                    id = (string)v["id"],
                    x = Num(e, "x") ?? Num(v, "x") ?? Num(game, "x") ?? throw new InvalidDataException($"{spotJson}: view {v["id"]} has no x"),
                    y = Num(e, "y") ?? Num(v, "y") ?? Num(game, "y") ?? throw new InvalidDataException($"{spotJson}: view {v["id"]} has no y"),
                    h = Num(e, "h") ?? Num(v, "h") ?? Num(v, "heading") ?? 0,
                    pitch = Num(e, "pitch") ?? Num(v, "pitch") ?? 0,
                    fov = Num(e, "fov") ?? Num(v, "fov") ?? 75,
                    eye = Num(e, "eye") ?? 1.7,
                    weather = (v.TryGetValue("weather", out var w) ? w : spec.TryGetValue("weather", out w) ? w : null) as string,
                });
            }
            return poses;
        }

        static double? Num(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is double n ? n : (double?)null;
    }

    /// <summary>
    /// FEAT-429 (U-40): the TS eye camera (game/src/world/ChaseCamera.ts setEye / placeEye) on a Unity camera. The eye sits
    /// eye metres (at least 0.3) above the ground under x, y; heading and pitch as <see cref="WorldFrame.View"/>, no roll;
    /// the FOV is vertical in both engines; near 0.5 m and far 300 km as the TS PerspectiveCamera.
    /// </summary>
    public static class EyeCamera
    {
        public const float Near = 0.5f, Far = 300000;
        public const double MinEye = 0.3;

        /// <summary>place <paramref name="cam"/> at a pose over <paramref name="ground"/> (pack metres); the ground height used</summary>
        public static double Place(Camera cam, EyePose p, Func<double, double, double> ground)
        {
            double g = ground(p.x, p.y);
            if (double.IsNaN(g) || double.IsInfinity(g)) g = 0; // as TS: no ground, the eye sits at eye metres
            cam.transform.SetPositionAndRotation(WorldFrame.ToUnity(p.x, p.y, g + Math.Max(MinEye, p.eye)), WorldFrame.View(p.h, p.pitch));
            cam.fieldOfView = (float)p.fov;
            cam.usePhysicalProperties = false;
            cam.nearClipPlane = Near;
            cam.farClipPlane = Far;
            return g;
        }

        /// <summary>the pose a camera is at now, read back through the frame (eye: above <paramref name="ground"/>), and its roll</summary>
        public static (EyePose pose, double roll) Measure(Camera cam, double ground)
        {
            var (x, y, z) = WorldFrame.ToPack(cam.transform.position);
            var (h, pitch, roll) = WorldFrame.HeadingPitchRoll(cam.transform.rotation);
            return (new EyePose { x = x, y = y, h = h, pitch = pitch, fov = cam.fieldOfView, eye = z - ground }, roll);
        }
    }
}

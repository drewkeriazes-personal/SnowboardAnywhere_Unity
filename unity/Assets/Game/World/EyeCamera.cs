using System;
using UnityEngine;

namespace SnowboardAnywhere.Game.World
{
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

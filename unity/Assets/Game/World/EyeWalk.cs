using System;

namespace SnowboardAnywhere.Game.World
{
    /// <summary>One frame of the eye camera's keys, each held or not (TS reads the raw codes, so none of them rebind).</summary>
    public struct EyeKeys
    {
        /// <summary>W / S / A / D: walk along the heading and across it</summary>
        public bool Forward, Back, Left, Right;
        /// <summary>the arrows: turn and look up or down</summary>
        public bool TurnLeft, TurnRight, LookUp, LookDown;
        /// <summary>E / Q: raise or lower the eye; ] / [: widen or narrow the view</summary>
        public bool Rise, Lower, Wider, Narrower;
        /// <summary>left Shift: walk and turn faster</summary>
        public bool Fast;
    }

    /// <summary>
    /// The eye camera nudged by its keys, mouse and right stick, so a view can be matched to a photo or picked as a menu
    /// shot: the pose stays put unless moved. Port of the eye half of game/src/world/ChaseCamera.ts (updateEye, eyePose).
    /// </summary>
    public static class EyeWalk
    {
        /// <summary>radians of turn per mouse pixel</summary>
        const double LookPerPx = 0.002;
        /// <summary>arrow-key turn, rad/s, slow and with Shift</summary>
        const double Turn = 0.12, TurnFast = 0.5;
        /// <summary>the pitch stops short of straight up or down (rad)</summary>
        const double PitchMax = 1.5;
        /// <summary>walk speed, m/s, slow and with Shift</summary>
        const double Walk = 2, WalkFast = 15;
        /// <summary>Q / E speed (m/s), and the highest they raise the eye: a scripted height above it stays</summary>
        const double RiseRate = 2, KeyEyeMax = 200;
        /// <summary>the lowest the keys put the eye, as EyeCamera.MinEye (that file is Unity-side)</summary>
        const double MinEye = 0.3;
        /// <summary>[ / ] in degrees a second, and the FOV's range</summary>
        const double ZoomRate = 20, FovMin = 10, FovMax = 120;

        /// <summary>
        /// The pose after <paramref name="dt"/> seconds of these keys and <paramref name="lookDx"/>, <paramref name="lookDy"/>
        /// mouse pixels (y down). As TS, the pitch and FOV clamps apply every frame, input or not, and the heading comes
        /// back in 0..360. A non-finite input leaves the pose as it was.
        /// </summary>
        public static EyePose Step(EyePose p, double dt, in EyeKeys k, double lookDx, double lookDy)
        {
            if (!Finite(dt) || !Finite(lookDx) || !Finite(lookDy)) return p;
            double turn = dt * (k.Fast ? TurnFast : Turn);
            double yaw = p.h * Math.PI / 180 + lookDx * LookPerPx + Axis(k.TurnRight, k.TurnLeft) * turn;
            double pitch = p.pitch * Math.PI / 180 - lookDy * LookPerPx + Axis(k.LookUp, k.LookDown) * turn;
            pitch = Math.Clamp(pitch, -PitchMax, PitchMax);
            double step = dt * (k.Fast ? WalkFast : Walk);
            double fx = Math.Sin(yaw), fy = Math.Cos(yaw);
            int fwd = Axis(k.Forward, k.Back), side = Axis(k.Right, k.Left);
            p.x += (fx * fwd + fy * side) * step;
            p.y += (fy * fwd - fx * side) * step;
            double rise = Axis(k.Rise, k.Lower) * dt * RiseRate;
            if (rise != 0) p.eye = Math.Clamp(p.eye + rise, MinEye, Math.Max(KeyEyeMax, p.eye));
            p.fov = Math.Clamp(p.fov + Axis(k.Wider, k.Narrower) * dt * ZoomRate, FovMin, FovMax);
            p.h = ((yaw * 180 / Math.PI) % 360 + 360) % 360;
            p.pitch = pitch * 180 / Math.PI;
            return p;
        }

        static int Axis(bool plus, bool minus) => (plus ? 1 : 0) - (minus ? 1 : 0);

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    }
}

using System;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>One frame of camera input, in TS units: look deltas in mouse pixels (y down), free fly -1 to 1.</summary>
    public struct CameraInput
    {
        public bool cycle, fly, glance, looking, flyFast;
        public float lookDx, lookDy;
        public float flyForward, flySide, flyRise;
    }

    /// <summary>a frame of the DualSense's extras for the camera: the tilt's look turn (px of mouse), free look held, a swipe</summary>
    public readonly struct PadLook
    {
        public readonly float Dx, Dy;
        public readonly bool Looking, Cycle;

        public PadLook(float dx, float dy, bool looking, bool cycle)
        {
            Dx = dx;
            Dy = dy;
            Looking = looking;
            Cycle = cycle;
        }
    }

    /// <summary>One frame of the camera actions: presses, holds, the right stick (y up) and the mouse's delta (y up).</summary>
    public struct CameraSnapshot
    {
        public bool CameraPressed, FlyPressed, Glance, Look;
        public bool FlyForward, FlyBack, FlyLeft, FlyRight, FlyDown, FlyUp, FlyFast;
        public float StickX, StickY, MouseDx, MouseDy;
        /// <summary>free fly on a pad: the left stick (y up), and the triggers 0..1</summary>
        public float FlyStickX, FlyStickY, FlyTriggerDown, FlyTriggerUp;
    }

    /// <summary>
    /// The camera's input rules over a <see cref="CameraSnapshot"/>: TS's per-axis stick dead zone, the stick's look rate,
    /// free look while the stick is off centre, and the mouse only while the cursor is locked or free look is held.
    /// <see cref="CameraControls"/> fills the snapshot from the Input System.
    /// </summary>
    public sealed class CameraMapping
    {
        /// <summary>TS padCfg.dead, per axis</summary>
        const float Dead = 0.18f;
        /// <summary>the right stick's full-tilt look rate (mouse px a second; TS Controls)</summary>
        const float StickRateX = 840, StickRateY = 600;

        /// <summary>Settings > Look speed: the right stick's rate times this (TS padCfg.lookSens)</summary>
        public float LookSpeed { get; set; } = 1;
        /// <summary>Settings > Invert look Y: pushing the right stick up looks down</summary>
        public bool InvertY { get; set; }

        static float Axis(float v) => Math.Abs(v) > Dead ? (v - Math.Sign(v) * Dead) / (1 - Dead) : 0;

        /// <summary>a free fly axis: the keys, or the pad squared, so a small push frames a shot and a full one crosses the hill</summary>
        static float Fly(bool plus, bool minus, float pad)
        {
            float v = Axis(pad);
            return Math.Max(-1, Math.Min(1, (plus ? 1 : 0) - (minus ? 1 : 0) + v * Math.Abs(v)));
        }

        /// <summary>
        /// This frame's camera input. <paramref name="pad"/> adds the DualSense's tilt to the look and its swipe to the
        /// camera key (TS onMove, Controls.looking).
        /// </summary>
        public CameraInput Map(in CameraSnapshot s, float dt, bool cursorLocked, in PadLook pad = default)
        {
            float px = Axis(s.StickX) * LookSpeed, py = -Axis(s.StickY) * LookSpeed * (InvertY ? -1 : 1); // TS pad y is down
            bool looking = s.Look || px != 0 || py != 0 || pad.Looking;
            var i = new CameraInput
            {
                cycle = s.CameraPressed || pad.Cycle,
                fly = s.FlyPressed,
                glance = s.Glance,
                looking = looking,
                flyForward = Fly(s.FlyForward, s.FlyBack, s.FlyStickY),
                flySide = Fly(s.FlyRight, s.FlyLeft, s.FlyStickX),
                flyRise = Fly(s.FlyUp, s.FlyDown, s.FlyTriggerUp - s.FlyTriggerDown),
                flyFast = s.FlyFast,
            };
            if (cursorLocked || looking)
            {
                i.lookDx = s.MouseDx;
                i.lookDy = -s.MouseDy; // TS movementY is down
            }
            i.lookDx += px * StickRateX * dt;
            i.lookDy += py * StickRateY * dt;
            i.lookDx += pad.Dx;
            i.lookDy += pad.Dy;
            return i;
        }
    }
}

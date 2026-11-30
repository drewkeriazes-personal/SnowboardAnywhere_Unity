using System;
using SnowboardAnywhere.Sim;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// Keyboard and pad to the sim's Input, as TS game/src/sim/Controls.ts update() builds it with the default keymap
    /// (ui/Settings.ts DEFAULT_KEYS) and pad map (sim/Pad.ts DEFAULT_PAD). The bindings are in Ride.inputactions;
    /// the stick's per-axis dead zone and the trigger travel are TS padCfg's (dead 0.18, trigDead 0.3 by default).
    /// FEAT-455 (U-72): the settings rebind the actions (Game/UI/Settings/Bindings.cs) and set the dead zones and invert steer.
    /// Not here: touch, the riding keys that are not Input (lift, board, camera, map...).
    /// </summary>
    public sealed class RideControls
    {
        /// <summary>Settings > Controls: Stick dead zone, Trigger dead zone, Gameplay > Invert steer</summary>
        public float dead = 0.18f, trigDead = 0.3f;
        public bool invertSteer;

        /// <summary>kept across frames like TS Controls.input: the sim clears jumpReleased when a step consumes it</summary>
        public readonly Input input = new Input();
        readonly InputActionMap map;
        readonly InputAction left, right, tuck, brake, jump, grab, pressNose, pressTail, skate, restart, stickX, stickY;
        bool jumpPrev;

        public RideControls(InputActionAsset asset)
        {
            var m = map = asset.FindActionMap("Ride", true);
            InputAction A(string n) => m.FindAction(n, true);
            left = A("Left"); right = A("Right"); tuck = A("Tuck"); brake = A("Brake"); jump = A("Jump"); grab = A("Grab");
            pressNose = A("PressNose"); pressTail = A("PressTail"); skate = A("Skate"); restart = A("Restart");
            stickX = A("StickX"); stickY = A("StickY");
            m.Enable();
        }

        /// <summary>the map lives on the shared asset, so turn it off when the driver goes</summary>
        public void Dispose() => map.Disable();

        public bool restartPressed => restart.WasPressedThisFrame();

        bool held(InputAction a) => a.ReadValue<float>() > trigDead;

        double ax(InputAction a)
        {
            double v = a.ReadValue<float>();
            return Math.Abs(v) > dead ? (v - Math.Sign(v) * dead) / (1 - dead) : 0;
        }

        /// <summary>
        /// This frame's input for rider `r`. Balancing is what TS main sets: on the board, on the snow, Press balance not
        /// Off, so a held press key turns W / S and the stick's fore-aft into balance.
        /// </summary>
        public Input Read(Rider r)
        {
            bool balancing = !r.onFoot && r.onGround && r.pressMode != PressMode.off;
            var i = input;
            double steer = (held(right) ? 1 : 0) - (held(left) ? 1 : 0);
            bool tk = held(tuck), br = held(brake), jp = held(jump);
            // the left stick steers and leans; up / down past half tuck and brake (Input System y is up, the Gamepad API's down)
            double sx = ax(stickX), padY = ax(stickY);
            if (sx != 0) steer = Math.Max(-1, Math.Min(1, steer + sx));
            if (padY > 0.5) tk = true;
            if (padY < -0.5) br = true;
            if (!jp && jumpPrev) i.jumpReleased = true;
            jumpPrev = jp;
            double lean = (held(pressNose) ? 1 : 0) - (held(pressTail) ? 1 : 0);
            i.steer = steer;
            i.tuck = tk; i.brake = br; i.jumpHeld = jp;
            i.grab = held(grab);
            i.squat = i.grab; // TS: one "get small" key; the separate squat action has no default binding
            i.skate = held(skate);
            // FEAT-112: while charging a jump, W / S lean forward / back instead of tucking or braking
            if (i.jumpHeld && (i.tuck || i.brake))
            {
                lean = (i.tuck ? 1 : 0) - (i.brake ? 1 : 0);
                i.tuck = false; i.brake = false;
            }
            if (invertSteer) i.steer = -i.steer;
            i.lean = lean;
            // FEAT-140: holding a press, weight forward / back balances it
            i.balance = 0;
            if (balancing && lean != 0 && !i.jumpHeld)
            {
                double keys = (held(tuck) ? 1 : 0) - (held(brake) ? 1 : 0);
                i.balance = Math.Max(-1, Math.Min(1, keys + padY));
                i.tuck = false; i.brake = false;
            }
            return i;
        }
    }
}

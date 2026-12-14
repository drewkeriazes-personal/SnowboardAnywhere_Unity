using System;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>One frame of the Ride actions' values (Ride.inputactions): each button's travel 0..1, the left stick's axes.</summary>
    public struct RideSnapshot
    {
        public float Left, Right, Tuck, Brake, Jump, Grab, Squat, PressNose, PressTail, Skate;
        /// <summary>the left stick, y up</summary>
        public float StickX, StickY;
    }

    /// <summary>
    /// The ride's input rules over a <see cref="RideSnapshot"/>, as TS game/src/sim/Controls.ts update() builds the sim's
    /// Input: keys and stick merged, the per-axis stick dead zone and the trigger travel, jump plus tuck or brake turned
    /// into lean, and press balance. <see cref="RideControls"/> fills the snapshot from the Input System.
    /// </summary>
    public sealed class RideMapping
    {
        /// <summary>Settings > Controls: Stick dead zone and Trigger dead zone (TS padCfg dead, trigDead)</summary>
        public float Dead { get; set; } = 0.18f;
        public float TrigDead { get; set; } = 0.3f;
        /// <summary>Settings > Gameplay > Invert steer</summary>
        public bool InvertSteer { get; set; }

        /// <summary>kept across frames like TS Controls.input: the sim clears JumpReleased when a step consumes it</summary>
        public Input Input { get; } = new Input();
        bool _jumpPrev;

        bool Held(float travel) => travel > TrigDead;

        double Axis(float value)
        {
            double v = value;
            return Math.Abs(v) > Dead ? (v - Math.Sign(v) * Dead) / (1 - Dead) : 0;
        }

        /// <summary>
        /// This frame's input for rider `r`. Balancing is what TS main sets: on the board, on the snow, Press balance not
        /// Off, so a held press key turns W / S and the stick's fore-aft into balance.
        /// </summary>
        public Input Map(in RideSnapshot s, Rider r)
        {
            bool balancing = !r.IsOnFoot && r.OnGround && r.PressMode != PressMode.Off;
            var i = Input;
            double steer = (Held(s.Right) ? 1 : 0) - (Held(s.Left) ? 1 : 0);
            bool tk = Held(s.Tuck), br = Held(s.Brake), jp = Held(s.Jump);
            // the left stick steers and leans; up / down past half tuck and brake (Input System y is up, the Gamepad API's down)
            double sx = Axis(s.StickX), padY = Axis(s.StickY);
            if (sx != 0) steer = Math.Max(-1, Math.Min(1, steer + sx));
            if (padY > 0.5) tk = true;
            if (padY < -0.5) br = true;
            if (!jp && _jumpPrev) i.JumpReleased = true;
            _jumpPrev = jp;
            double lean = (Held(s.PressNose) ? 1 : 0) - (Held(s.PressTail) ? 1 : 0);
            i.Steer = steer;
            i.Tuck = tk; i.Brake = br; i.JumpHeld = jp;
            // one "get small" key squats on the snow and grabs in the air; the squat-only slot has no default binding
            i.Grab = Held(s.Grab);
            i.Squat = i.Grab || Held(s.Squat);
            i.Skate = Held(s.Skate);
            // while charging a jump, W / S lean forward / back instead of tucking or braking
            if (i.JumpHeld && (i.Tuck || i.Brake))
            {
                lean = (i.Tuck ? 1 : 0) - (i.Brake ? 1 : 0);
                i.Tuck = false; i.Brake = false;
            }
            if (InvertSteer) i.Steer = -i.Steer;
            i.Lean = lean;
            // holding a press, weight forward / back balances it
            i.Balance = 0;
            if (balancing && lean != 0 && !i.JumpHeld)
            {
                double keys = (Held(s.Tuck) ? 1 : 0) - (Held(s.Brake) ? 1 : 0);
                i.Balance = Math.Max(-1, Math.Min(1, keys + padY));
                i.Tuck = false; i.Brake = false;
            }
            return i;
        }
    }
}

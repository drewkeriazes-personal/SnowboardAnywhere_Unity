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
    /// Restart (held), Trial, Boost, Lift, Board, Piste, Map, Replay and Rewind are keys the app reads. The camera keys are
    /// CameraControls'. Not here: touch.
    /// </summary>
    public sealed class RideControls : IDisposable
    {
        /// <summary>Settings > Controls: Stick dead zone and Trigger dead zone</summary>
        public float Dead { get; set; } = 0.18f;
        public float TrigDead { get; set; } = 0.3f;
        /// <summary>Settings > Gameplay > Invert steer</summary>
        public bool InvertSteer { get; set; }

        /// <summary>kept across frames like TS Controls.input: the sim clears jumpReleased when a step consumes it</summary>
        public Input Input { get; } = new Input();
        readonly InputActionMap _map;
        readonly InputAction _left, _right, _tuck, _brake, _jump, _grab, _squat, _pressNose, _pressTail, _skate;
        readonly InputAction _restart, _trial, _boost, _lift, _board, _piste, _mapKey, _replay, _rewind, _stickX, _stickY;
        bool _jumpPrev;

        public RideControls(InputActionAsset asset)
        {
            var m = _map = asset.FindActionMap("Ride", true);
            InputAction A(string n) => m.FindAction(n, true);
            _left = A("Left"); _right = A("Right"); _tuck = A("Tuck"); _brake = A("Brake"); _jump = A("Jump"); _grab = A("Grab");
            _squat = A("Squat");
            _pressNose = A("PressNose"); _pressTail = A("PressTail"); _skate = A("Skate"); _restart = A("Restart");
            _trial = A("Trial"); _boost = A("Boost"); _lift = A("Lift"); _replay = A("Replay"); _rewind = A("Rewind");
            _board = A("Board"); _piste = A("Piste"); _mapKey = A("Map");
            _stickX = A("StickX"); _stickY = A("StickY");
            m.Enable();
        }

        /// <summary>the map lives on the shared asset, so turn it off when the driver goes</summary>
        public void Dispose() => _map.Disable();

        public bool RestartPressed => _restart.WasPressedThisFrame();
        /// <summary>R held: the ride restarts after a hold (RestartHold); TS 'restart' held</summary>
        public bool RestartHeld => _restart.IsPressed();
        /// <summary>B, or L3 on a pad: strap in or out, anywhere (TS 'board')</summary>
        public bool BoardPressed => _board.WasPressedThisFrame();
        /// <summary>P, or D-pad left: the piste lines on or off (TS 'piste')</summary>
        public bool PistePressed => _piste.WasPressedThisFrame();
        /// <summary>M, or D-pad right or a touchpad click: the map opens, or closes (TS 'map')</summary>
        public bool MapPressed => _mapKey.WasPressedThisFrame();
        /// <summary>T: to the nearest time trial start (TS 'trial')</summary>
        public bool TrialPressed => _trial.WasPressedThisFrame();
        /// <summary>F, or L3 on a pad: Outrun's boost (TS 'boost')</summary>
        public bool BoostPressed => _boost.WasPressedThisFrame();
        /// <summary>E, or Triangle / Y on a pad: board a lift in its zone, skip to the top while riding (TS 'lift', interact)</summary>
        public bool LiftPressed => _lift.WasPressedThisFrame();
        /// <summary>K, or Create / Select on a pad: the replay viewer opens, or closes (TS 'replay')</summary>
        public bool ReplayPressed => _replay.WasPressedThisFrame();
        /// <summary>Backspace held: the practice rewind (TS 'rewind'; no pad button by default)</summary>
        public bool RewindHeld => _rewind.IsPressed();

        bool Held(InputAction a) => a.ReadValue<float>() > TrigDead;

        double Axis(InputAction a)
        {
            double v = a.ReadValue<float>();
            return Math.Abs(v) > Dead ? (v - Math.Sign(v) * Dead) / (1 - Dead) : 0;
        }

        /// <summary>
        /// This frame's input for rider `r`. Balancing is what TS main sets: on the board, on the snow, Press balance not
        /// Off, so a held press key turns W / S and the stick's fore-aft into balance.
        /// </summary>
        public Input Read(Rider r)
        {
            bool balancing = !r.IsOnFoot && r.OnGround && r.PressMode != PressMode.Off;
            var i = Input;
            double steer = (Held(_right) ? 1 : 0) - (Held(_left) ? 1 : 0);
            bool tk = Held(_tuck), br = Held(_brake), jp = Held(_jump);
            // the left stick steers and leans; up / down past half tuck and brake (Input System y is up, the Gamepad API's down)
            double sx = Axis(_stickX), padY = Axis(_stickY);
            if (sx != 0) steer = Math.Max(-1, Math.Min(1, steer + sx));
            if (padY > 0.5) tk = true;
            if (padY < -0.5) br = true;
            if (!jp && _jumpPrev) i.JumpReleased = true;
            _jumpPrev = jp;
            double lean = (Held(_pressNose) ? 1 : 0) - (Held(_pressTail) ? 1 : 0);
            i.Steer = steer;
            i.Tuck = tk; i.Brake = br; i.JumpHeld = jp;
            // one "get small" key squats on the snow and grabs in the air; the squat-only slot has no default binding
            i.Grab = Held(_grab);
            i.Squat = i.Grab || Held(_squat);
            i.Skate = Held(_skate);
            // FEAT-112: while charging a jump, W / S lean forward / back instead of tucking or braking
            if (i.JumpHeld && (i.Tuck || i.Brake))
            {
                lean = (i.Tuck ? 1 : 0) - (i.Brake ? 1 : 0);
                i.Tuck = false; i.Brake = false;
            }
            if (InvertSteer) i.Steer = -i.Steer;
            i.Lean = lean;
            // FEAT-140: holding a press, weight forward / back balances it
            i.Balance = 0;
            if (balancing && lean != 0 && !i.JumpHeld)
            {
                double keys = (Held(_tuck) ? 1 : 0) - (Held(_brake) ? 1 : 0);
                i.Balance = Math.Max(-1, Math.Min(1, keys + padY));
                i.Tuck = false; i.Brake = false;
            }
            return i;
        }
    }
}

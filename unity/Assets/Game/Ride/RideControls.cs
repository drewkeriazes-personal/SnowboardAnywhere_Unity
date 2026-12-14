using System;
using SnowboardAnywhere.Sim;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The Ride actions (Ride.inputactions, rebound by Game/UI/Settings/Bindings.cs) read into a <see cref="RideSnapshot"/>
    /// for <see cref="RideMapping"/>, plus the presses and holds the app reads (Restart, Trial, Boost, Lift, Board, Piste,
    /// Map, Replay, Rewind). The camera keys are CameraControls'. Not here: touch.
    /// </summary>
    public sealed class RideControls : IDisposable
    {
        readonly RideMapping _mapping = new RideMapping();
        /// <summary>Settings > Controls: Stick dead zone and Trigger dead zone</summary>
        public float Dead { get => _mapping.Dead; set => _mapping.Dead = value; }
        public float TrigDead { get => _mapping.TrigDead; set => _mapping.TrigDead = value; }
        /// <summary>Settings > Gameplay > Invert steer</summary>
        public bool InvertSteer { get => _mapping.InvertSteer; set => _mapping.InvertSteer = value; }
        public Input Input => _mapping.Input;
        readonly InputActionMap _map;
        readonly InputAction _left, _right, _tuck, _brake, _jump, _grab, _squat, _pressNose, _pressTail, _skate;
        readonly InputAction _restart, _trial, _boost, _lift, _board, _piste, _mapKey, _replay, _rewind, _stickX, _stickY;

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

        /// <summary>This frame's input for rider `r` (<see cref="RideMapping.Map"/>)</summary>
        public Input Read(Rider r)
        {
            static float V(InputAction a) => a.ReadValue<float>();
            var s = new RideSnapshot
            {
                Left = V(_left), Right = V(_right), Tuck = V(_tuck), Brake = V(_brake), Jump = V(_jump), Grab = V(_grab),
                Squat = V(_squat), PressNose = V(_pressNose), PressTail = V(_pressTail), Skate = V(_skate),
                StickX = V(_stickX), StickY = V(_stickY),
            };
            return _mapping.Map(s, r);
        }
    }
}

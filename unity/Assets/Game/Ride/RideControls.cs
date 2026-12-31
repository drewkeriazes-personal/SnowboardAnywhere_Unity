using System;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace SnowboardAnywhere.Game.Ride
{
    /// <summary>
    /// The Ride actions (Ride.inputactions, rebound by Game/UI/Settings/Bindings.cs) read into a <see cref="RideSnapshot"/>
    /// for <see cref="RideMapping"/>, plus the presses and holds the app reads (Restart, Trial, Boost, Lift, Board, Piste,
    /// Map, Replay, Rewind). The camera keys are CameraControls'. Not here: touch. Controller buttons held through a menu
    /// press read as up until let go (<see cref="MutePad"/>). The hands are read each time the Input System changes them, with
    /// its own time, so <see cref="Step"/> gives each sim step what was held in it (<see cref="StepHands"/>).
    /// </summary>
    public sealed class RideControls : IDisposable
    {
        readonly RideMapping _mapping = new RideMapping();
        /// <summary>Settings > Controls: Stick dead zone and Trigger dead zone</summary>
        public float Dead { get => _mapping.Dead; set => _mapping.Dead = value; }
        public float TrigDead { get => _mapping.TrigDead; set => _mapping.TrigDead = value; }
        /// <summary>Settings > Gameplay > Invert steer</summary>
        public bool InvertSteer { get => _mapping.InvertSteer; set => _mapping.InvertSteer = value; }
        public Sim.Input Input => _mapping.Input;
        readonly InputActionMap _map;
        readonly InputAction _left, _right, _tuck, _brake, _jump, _grab, _squat, _pressNose, _pressTail, _skate, _acrossLeft, _acrossRight;
        readonly InputAction _restart, _trial, _boost, _lift, _board, _piste, _mapKey, _replay, _rewind, _stickX, _stickY;
        readonly PadMute<ButtonControl> _mute = new PadMute<ButtonControl>();
        /// <summary>the Input System update the mute was last let go on</summary>
        uint _released;
        /// <summary>the least a polled pad is read while riding: once a sim step</summary>
        const float PollHz = 120;
        readonly StepHands _hands = new StepHands();
        /// <summary>when the last event the hands have not been read after came in (s); NaN: none</summary>
        double _changed = double.NaN;
        readonly float _polled;
        readonly bool _unmerged;

        public RideControls(InputActionAsset asset)
        {
            var m = _map = asset.FindActionMap("Ride", true);
            InputAction A(string n) => m.FindAction(n, true);
            _left = A("Left"); _right = A("Right"); _tuck = A("Tuck"); _brake = A("Brake"); _jump = A("Jump"); _grab = A("Grab");
            _squat = A("Squat");
            _pressNose = A("PressNose"); _pressTail = A("PressTail"); _skate = A("Skate");
            _acrossLeft = A("AcrossLeft"); _acrossRight = A("AcrossRight"); _restart = A("Restart");
            _trial = A("Trial"); _boost = A("Boost"); _lift = A("Lift"); _replay = A("Replay"); _rewind = A("Rewind");
            _board = A("Board"); _piste = A("Piste"); _mapKey = A("Map");
            _stickX = A("StickX"); _stickY = A("StickY");
            m.Enable();
            _polled = InputSystem.pollingFrequency;
            InputSystem.pollingFrequency = Math.Max(_polled, PollHz);
            // merged, a DualSense's stick reports inside one frame are thrown away but for the last
            _unmerged = InputSystem.settings.disableRedundantEventsMerging;
            InputSystem.settings.disableRedundantEventsMerging = true;
            InputSystem.onEvent += OnEvent;
            MutePad(); // the button that started the ride (Cross on RIDE) is still down
        }

        /// <summary>
        /// Every controller button held now reads as up until it is let go: after a menu press that hands back to the
        /// ride (Resume, the map's close or drop in, a lift pick), so the button that pressed it is not also a jump
        /// </summary>
        public void MutePad()
        {
            var pad = Gamepad.current;
            if (pad == null) return;
            // the stick halves are synthetic buttons over the axes, which TS never mutes
            foreach (var c in pad.allControls)
                if (c is ButtonControl b && !b.synthetic) _mute.Mute(b, b.ReadValue());
        }

        /// <summary>the muted buttons let go are live again, once an Input System update, before anything is read</summary>
        void Release()
        {
            if (!_mute.Any || _released == InputState.updateCount) return;
            _released = InputState.updateCount;
            _mute.Release(b => b.device.added ? b.ReadValue() : 0); // a pad pulled out counts as let go
        }

        /// <summary>
        /// The action's travel, the muted buttons left out. With none muted it is the action's own value; else the largest
        /// unmuted bound control's, which is the same for the Ride map's plain button bindings (RideBindingsTests).
        /// </summary>
        float Value(InputAction a)
        {
            Release();
            if (!_mute.Any) return a.ReadValue<float>();
            float v = 0;
            foreach (var c in a.controls)
                if (c is AxisControl ax && !(c is ButtonControl b && _mute.Muted(b))) v = Math.Max(v, ax.ReadValue());
            return v;
        }

        /// <summary>a stick axis before the Input System's own dead zone, which would come on top of the setting's</summary>
        static float Raw(InputAction a)
        {
            float v = 0;
            foreach (var c in a.controls)
                if (c is AxisControl ax && ax.ReadUnprocessedValue() is var x && Math.Abs(x) > Math.Abs(v)) v = x;
            return v;
        }

        static bool OnKey(InputAction a) => a.activeControl?.device is Keyboard;

        bool Pressed(InputAction a)
        {
            Release();
            if (!_mute.Any) return a.WasPressedThisFrame();
            foreach (var c in a.controls)
                if (c is ButtonControl b && !_mute.Muted(b) && b.wasPressedThisFrame) return true;
            return false;
        }

        bool Held(InputAction a)
        {
            Release();
            if (!_mute.Any) return a.IsPressed();
            foreach (var c in a.controls)
                if (c is ButtonControl b && !_mute.Muted(b) && b.isPressed) return true;
            return false;
        }

        /// <summary>the map lives on the shared asset, so turn it off when the driver goes; the Input System as it was</summary>
        public void Dispose()
        {
            InputSystem.onEvent -= OnEvent;
            InputSystem.pollingFrequency = _polled;
            InputSystem.settings.disableRedundantEventsMerging = _unmerged;
            _map.Disable();
        }

        public bool RestartPressed => Pressed(_restart);
        /// <summary>R held: the ride restarts after a hold (RestartHold); TS 'restart' held</summary>
        public bool RestartHeld => Held(_restart);
        /// <summary>B, or L3 on a pad: strap in or out, anywhere (TS 'board')</summary>
        public bool BoardPressed => Pressed(_board);
        /// <summary>P, or D-pad left: the piste lines on or off (TS 'piste')</summary>
        public bool PistePressed => Pressed(_piste);
        /// <summary>M, or D-pad right or a touchpad click: the map opens, or closes (TS 'map')</summary>
        public bool MapPressed => Pressed(_mapKey);
        /// <summary>T: to the nearest time trial start (TS 'trial')</summary>
        public bool TrialPressed => Pressed(_trial);
        /// <summary>F, or L3 on a pad: Outrun's boost (TS 'boost')</summary>
        public bool BoostPressed => Pressed(_boost);
        /// <summary>E, or Triangle / Y on a pad: board a lift in its zone, skip to the top while riding (TS 'lift', interact)</summary>
        public bool LiftPressed => Pressed(_lift);
        /// <summary>K, or Create / Select on a pad: the replay viewer opens, or closes (TS 'replay')</summary>
        public bool ReplayPressed => Pressed(_replay);
        /// <summary>Backspace held: the practice rewind (TS 'rewind'; no pad button by default)</summary>
        public bool RewindHeld => Held(_rewind);

        /// <summary>what the last <see cref="Read"/> or <see cref="Step"/> found the hands doing</summary>
        public RideSnapshot Now { get; private set; }

        /// <summary>ahead of each event the Input System applies: the hands are still as the one before it left them</summary>
        void OnEvent(InputEventPtr e, InputDevice device)
        {
            if (!(device is Gamepad || device is Keyboard) || !(e.IsA<StateEvent>() || e.IsA<DeltaStateEvent>())) return;
            if (InputState.currentUpdateType == InputUpdateType.Editor || _hands.Away(Time.frameCount)) { _changed = double.NaN; return; }
            Changed(Hands());
            _changed = e.time;
        }

        void Changed(in RideSnapshot hands)
        {
            if (!double.IsNaN(_changed)) _hands.Changed(_changed, hands);
            _changed = double.NaN;
        }

        /// <summary>This frame's hands, for its sim steps to take in turn (<see cref="Step"/>); the input as the last step left it</summary>
        public Sim.Input Read()
        {
            var s = Hands();
            Changed(s);
            _hands.Frame(Time.frameCount, InputState.currentTime, s);
            Now = s;
            return _mapping.Input;
        }

        /// <summary>
        /// <see cref="Input"/> brought up to the sim step that ends `share` (0..1) of the way through this frame, for rider `r`
        /// (<see cref="RideMapping.Map"/>)
        /// </summary>
        public void Step(double share, Rider r)
        {
            Now = _hands.Step(share, TrigDead);
            _mapping.Map(Now, r);
        }

        /// <summary>the hands as the Input System has them now</summary>
        RideSnapshot Hands() => new RideSnapshot
        {
            Left = Value(_left), Right = Value(_right), Tuck = Value(_tuck), Brake = Value(_brake), Jump = Value(_jump),
            Grab = Value(_grab), Squat = Value(_squat), PressNose = Value(_pressNose), PressTail = Value(_pressTail),
            Skate = Value(_skate), AcrossLeft = Value(_acrossLeft), AcrossRight = Value(_acrossRight),
            AcrossKey = OnKey(_acrossLeft) || OnKey(_acrossRight),
            // the sticks are axes: never muted
            StickX = Raw(_stickX), StickY = Raw(_stickY),
        };
    }
}

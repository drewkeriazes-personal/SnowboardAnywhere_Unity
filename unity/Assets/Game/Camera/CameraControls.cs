using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// FEAT-448 (U-59): the camera keys of the README controls table on the Input System, TS defaults (ui/Settings.ts
    /// DEFAULT_KEYS, sim/Pad.ts DEFAULT_PAD): C or D-pad up changes camera, G or R3 held looks behind, Alt or the right
    /// mouse button held (or the right stick) looks around, ` toggles free fly; in free fly W / S / A / D or the arrows,
    /// Q / E down / up, left Shift fast (TS updateFree reads those keys directly), and on a pad, which TS has not, the left
    /// stick, L2 / R2 down / up, L3 fast. The actions are built here, not in an
    /// .inputactions asset, so nothing else owns them. Settings > Controller's look speed and invert look Y scale the right
    /// stick; the DualSense's gyro look and touchpad swipe come from the host as a <see cref="PadLook"/>. Settings > Controls
    /// rebinds the camera, look behind, free look and free fly keys through a <see cref="CameraBindings"/>; the free fly
    /// movement keys stay fixed, as in TS.
    /// </summary>
    public sealed class CameraControls : IDisposable
    {
        public readonly InputAction camera, glance, look, fly, click, mouseDelta, stickX, stickY;
        public readonly InputAction flyForward, flyBack, flyLeft, flyRight, flyDown, flyUp, flyFast;
        public readonly InputAction flyStickX, flyStickY, flyTriggerDown, flyTriggerUp;
        readonly InputAction[] all;

        readonly CameraMapping _mapping = new CameraMapping();
        /// <summary>Settings > Look speed: the right stick's rate times this (TS padCfg.lookSens)</summary>
        public float LookSpeed { get => _mapping.LookSpeed; set => _mapping.LookSpeed = value; }
        /// <summary>Settings > Invert look Y: pushing the right stick up looks down</summary>
        public bool InvertY { get => _mapping.InvertY; set => _mapping.InvertY = value; }

        /// <param name="bindings">the rebindable keys' paths; null: TS's defaults</param>
        public CameraControls(CameraBindings bindings = null)
        {
            var b = bindings ?? CameraBindings.Default;
            camera = Button("Camera", b.Camera);
            glance = Button("Glance", b.Glance);
            // either Alt looks whatever is bound (TS Controls.looking reads both directly)
            look = Button("Look", b.Look.Concat(new[] { "<Keyboard>/leftAlt", "<Keyboard>/rightAlt" }).Distinct());
            fly = Button("Fly", b.Fly);
            click = Button("Click", "<Mouse>/leftButton");
            mouseDelta = new InputAction("MouseDelta", InputActionType.Value, "<Mouse>/delta");
            // per axis, like RideControls' left stick, so the Input System's radial dead zone does not apply on top of TS's
            stickX = new InputAction("LookX", InputActionType.Value, "<Gamepad>/rightStick/x");
            stickY = new InputAction("LookY", InputActionType.Value, "<Gamepad>/rightStick/y");
            flyForward = Button("FlyForward", "<Keyboard>/w", "<Keyboard>/upArrow");
            flyBack = Button("FlyBack", "<Keyboard>/s", "<Keyboard>/downArrow");
            flyLeft = Button("FlyLeft", "<Keyboard>/a", "<Keyboard>/leftArrow");
            flyRight = Button("FlyRight", "<Keyboard>/d", "<Keyboard>/rightArrow");
            flyDown = Button("FlyDown", "<Keyboard>/q");
            flyUp = Button("FlyUp", "<Keyboard>/e");
            flyFast = Button("FlyFast", "<Keyboard>/leftShift", "<Gamepad>/leftStickPress");
            flyStickX = new InputAction("FlyStickX", InputActionType.Value, "<Gamepad>/leftStick/x");
            flyStickY = new InputAction("FlyStickY", InputActionType.Value, "<Gamepad>/leftStick/y");
            flyTriggerDown = new InputAction("FlyTriggerDown", InputActionType.Value, "<Gamepad>/leftTrigger");
            flyTriggerUp = new InputAction("FlyTriggerUp", InputActionType.Value, "<Gamepad>/rightTrigger");
            all = new[]
            {
                camera, glance, look, fly, click, mouseDelta, stickX, stickY, flyForward, flyBack, flyLeft, flyRight, flyDown, flyUp,
                flyFast, flyStickX, flyStickY, flyTriggerDown, flyTriggerUp,
            };
            foreach (var a in all) a.Enable();
        }

        static InputAction Button(string name, params string[] bindings) => Button(name, (IEnumerable<string>)bindings);

        static InputAction Button(string name, IEnumerable<string> bindings)
        {
            var a = new InputAction(name, InputActionType.Button);
            foreach (var b in bindings) a.AddBinding(b);
            return a;
        }

        /// <summary>This frame's camera input (<see cref="CameraMapping.Map"/>)</summary>
        public CameraInput Read(float dt, bool cursorLocked, in PadLook pad = default)
        {
            var d = mouseDelta.ReadValue<UnityEngine.Vector2>();
            var s = new CameraSnapshot
            {
                CameraPressed = camera.WasPressedThisFrame(), FlyPressed = fly.WasPressedThisFrame(),
                Glance = glance.IsPressed(), Look = look.IsPressed(),
                FlyForward = flyForward.IsPressed(), FlyBack = flyBack.IsPressed(), FlyLeft = flyLeft.IsPressed(),
                FlyRight = flyRight.IsPressed(), FlyDown = flyDown.IsPressed(), FlyUp = flyUp.IsPressed(),
                FlyFast = flyFast.IsPressed(),
                FlyStickX = flyStickX.ReadValue<float>(), FlyStickY = flyStickY.ReadValue<float>(),
                FlyTriggerDown = flyTriggerDown.ReadValue<float>(), FlyTriggerUp = flyTriggerUp.ReadValue<float>(),
                StickX = stickX.ReadValue<float>(), StickY = stickY.ReadValue<float>(), MouseDx = d.x, MouseDy = d.y,
            };
            return _mapping.Map(s, dt, cursorLocked, pad);
        }

        public void Dispose()
        {
            foreach (var a in all) a.Dispose();
        }
    }

    /// <summary>
    /// The camera's rebindable keys and buttons as Input System paths (Settings > Controls' camera, glance, look and fly
    /// rows). The host builds them from the settings; <see cref="Default"/> is TS's keymap.
    /// </summary>
    public sealed class CameraBindings
    {
        public IReadOnlyList<string> Camera { get; }
        public IReadOnlyList<string> Glance { get; }
        public IReadOnlyList<string> Look { get; }
        public IReadOnlyList<string> Fly { get; }

        public CameraBindings(IReadOnlyList<string> camera, IReadOnlyList<string> glance, IReadOnlyList<string> look,
            IReadOnlyList<string> fly)
        {
            Camera = camera;
            Glance = glance;
            Look = look;
            Fly = fly;
        }

        public static readonly CameraBindings Default = new CameraBindings(
            new[] { "<Keyboard>/c", "<Gamepad>/dpad/up" }, new[] { "<Keyboard>/g", "<Gamepad>/rightStickPress" },
            new[] { "<Keyboard>/leftAlt", "<Mouse>/rightButton" }, new[] { "<Keyboard>/backquote" });
    }
}

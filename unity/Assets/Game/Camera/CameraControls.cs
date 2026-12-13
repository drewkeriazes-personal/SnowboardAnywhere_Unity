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
    /// Q / E down / up, left Shift fast (TS updateFree reads those keys directly). The actions are built here, not in an
    /// .inputactions asset, so nothing else owns them. Settings > Controller's look speed and invert look Y scale the right
    /// stick; the DualSense's gyro look and touchpad swipe come from the host as a <see cref="PadLook"/>. Settings > Controls
    /// rebinds the camera, look behind, free look and free fly keys through a <see cref="CameraBindings"/>; the free fly
    /// movement keys stay fixed, as in TS.
    /// </summary>
    public sealed class CameraControls : IDisposable
    {
        /// <summary>TS padCfg.dead, per axis</summary>
        const float DEAD = 0.18f;

        public readonly InputAction camera, glance, look, fly, click, mouseDelta, stickX, stickY;
        public readonly InputAction flyForward, flyBack, flyLeft, flyRight, flyDown, flyUp, flyFast;
        readonly InputAction[] all;

        /// <summary>Settings > Look speed: the right stick's rate times this (TS padCfg.lookSens)</summary>
        public float LookSpeed { get; set; } = 1;
        /// <summary>Settings > Invert look Y: pushing the right stick up looks down</summary>
        public bool InvertY { get; set; }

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
            flyFast = Button("FlyFast", "<Keyboard>/leftShift");
            all = new[] { camera, glance, look, fly, click, mouseDelta, stickX, stickY, flyForward, flyBack, flyLeft, flyRight, flyDown, flyUp, flyFast };
            foreach (var a in all) a.Enable();
        }

        static InputAction Button(string name, params string[] bindings) => Button(name, (IEnumerable<string>)bindings);

        static InputAction Button(string name, IEnumerable<string> bindings)
        {
            var a = new InputAction(name, InputActionType.Button);
            foreach (var b in bindings) a.AddBinding(b);
            return a;
        }

        static float Axis(InputAction a)
        {
            float v = a.ReadValue<float>();
            return Math.Abs(v) > DEAD ? (v - Math.Sign(v) * DEAD) / (1 - DEAD) : 0;
        }

        static int Keys(InputAction plus, InputAction minus) => (plus.IsPressed() ? 1 : 0) - (minus.IsPressed() ? 1 : 0);

        /// <summary>
        /// This frame's camera input. The mouse counts while the cursor is locked or free look is held (TS onMove); the right
        /// stick looks at TS's 840 / 600 px a second times the look speed and holds free look while it is off centre (TS
        /// Controls.looking). <paramref name="pad"/> adds the DualSense's tilt to the look and its swipe to the camera key.
        /// </summary>
        public CameraInput Read(float dt, bool cursorLocked, in PadLook pad = default)
        {
            float px = Axis(stickX) * LookSpeed, py = -Axis(stickY) * LookSpeed * (InvertY ? -1 : 1); // TS pad y is down
            bool looking = look.IsPressed() || px != 0 || py != 0 || pad.Looking;
            var i = new CameraInput
            {
                cycle = camera.WasPressedThisFrame() || pad.Cycle,
                fly = fly.WasPressedThisFrame(),
                glance = glance.IsPressed(),
                looking = looking,
                flyForward = Keys(flyForward, flyBack),
                flySide = Keys(flyRight, flyLeft),
                flyRise = Keys(flyUp, flyDown),
                flyFast = flyFast.IsPressed(),
            };
            if (cursorLocked || looking)
            {
                var d = mouseDelta.ReadValue<UnityEngine.Vector2>();
                i.lookDx = d.x;
                i.lookDy = -d.y; // TS movementY is down
            }
            i.lookDx += px * 840 * dt;
            i.lookDy += py * 600 * dt;
            i.lookDx += pad.Dx;
            i.lookDy += pad.Dy;
            return i;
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
}

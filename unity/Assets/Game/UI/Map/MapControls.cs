using System;
using SnowboardAnywhere.Pack;
using PAD = SnowboardAnywhere.Game.UI.Settings.PAD;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>what the map's own keys ask of it this frame</summary>
    public enum MapScreenAction { None, Close, Switch }

    /// <summary>
    /// The input rules the 2D map and the mountain view share: the pad's dead zones (a stick axis past 0.18, the TS
    /// Settings default; the triggers as R2 minus L2 past 0.1) and the keys that close the map or switch its view.
    /// Port of game/src/states/MapState.ts (the keys) and the pad reads in game/src/ui/ResortMap.ts and MountainView.ts.
    /// </summary>
    public static class MapControls
    {
        public const float StickDeadZone = 0.18f, TriggerDeadZone = 0.1f;

        public static float DeadZone(float v) => Math.Abs(v) > StickDeadZone ? v : 0;

        /// <summary>R2 zooms in, L2 out</summary>
        public static float Triggers(in MapInput i)
        {
            float z = i.RightTrigger - i.LeftTrigger;
            return Math.Abs(z) > TriggerDeadZone ? z : 0;
        }

        /// <summary>
        /// Esc, the map key or Circle close the map, mid flight too; V or Triangle switch between the 2D map and the
        /// mountain view, but not while the view flies down to a drop
        /// </summary>
        public static MapScreenAction Screen(in MapInput i, bool flying)
        {
            if (i.Devices.KeyPressed(DeviceKey.Escape) || i.MapKeyPressed || i.Devices.PadPressed(PAD.B)) return MapScreenAction.Close;
            if (!flying && (i.Devices.KeyPressed(DeviceKey.V) || i.Devices.PadPressed(PAD.Y))) return MapScreenAction.Switch;
            return MapScreenAction.None;
        }

        internal static float Held(in MapInput i, DeviceKey k) => i.Devices.KeyHeld(k) ? 1 : 0;

        internal static bool Pressed(in MapInput i, DeviceKey a, DeviceKey b) => i.Devices.KeyPressed(a) || i.Devices.KeyPressed(b);

        /// <summary>Home or 0 (either row) goes back to the whole resort</summary>
        internal static bool ResetPressed(in MapInput i) =>
            Pressed(i, DeviceKey.Home, DeviceKey.Digit0) || i.Devices.KeyPressed(DeviceKey.Numpad0);

        /// <summary>a stick's or a pointer move's length as Unity's Vector2.magnitude takes it, in floats</summary>
        internal static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
    }

    /// <summary>what one frame of the 2D map's keys and pad did</summary>
    public struct FlatMapFrame
    {
        /// <summary>the view moved, or the crosshair came up: draw again</summary>
        public bool Redraw;
        /// <summary>the pad drives the crosshair, so the point under it is the one shown</summary>
        public bool Crosshair;
        /// <summary>Cross went down: the pack point under the crosshair, or null off the map</summary>
        public double[] Pick;
        /// <summary>P or R1 (1), Shift P or L1 (-1): frame the next or the last terrain park; 0 none</summary>
        public int ParkStep;
    }

    /// <summary>
    /// The 2D map's input over its <see cref="MapViewport"/>: + / - zoom 1.5x about the middle, Home or 0 resets, P or R1
    /// (Shift P or L1 back) asks for the next terrain park (<see cref="FlatMapFrame.ParkStep"/>); a drag
    /// past 4 px from where the button went down pans, and a button up with no drag under 0.4 s is a click that picks the
    /// point. Once the pad is used (a stick, a trigger or Cross) a crosshair in the middle takes over until the mouse
    /// moves: the left stick moves it, R2 / L2 zoom (e^(1.6 z) a second), Cross picks under it.
    /// Port of game/src/ui/ResortMap.ts (the mouse handlers and padDrive).
    /// </summary>
    public sealed class FlatMapControls
    {
        const double KeyZoom = 1.5, PadZoomRate = 1.6, ClickSeconds = 0.4;
        const float DragPx = 4;

        readonly MapViewport _view;
        readonly Box _bounds;
        (float x, float y, double time, double centerX, double centerY)? _down;
        bool _dragged;

        /// <param name="bounds">the pack's bounds, which a reset centres on</param>
        public FlatMapControls(MapViewport view, Box bounds)
        {
            _view = view;
            _bounds = bounds;
        }

        /// <summary>the pad drives the crosshair in the middle (TS padDrive's help line)</summary>
        public bool PadActive { get; private set; }

        /// <summary>a button went down on the map and is not up yet</summary>
        public bool Pressed => _down != null;

        /// <summary>zoom 1 over the whole resort</summary>
        public void Reset() => _view.Reset(_bounds);

        /// <summary>the map closed: no button down, no crosshair</summary>
        public void Close()
        {
            _down = null;
            _dragged = false;
            PadActive = false;
        }

        /// <summary>one frame of the keys and the pad on a panel width x height</summary>
        public FlatMapFrame Frame(in MapInput i, float dt, float width, float height)
        {
            bool zoomIn = MapControls.Pressed(i, DeviceKey.Equals, DeviceKey.NumpadPlus);
            bool zoomOut = MapControls.Pressed(i, DeviceKey.Minus, DeviceKey.NumpadMinus);
            bool reset = MapControls.ResetPressed(i);
            if (zoomIn) ZoomAtMiddle(KeyZoom, width, height);
            else if (zoomOut) ZoomAtMiddle(1 / KeyZoom, width, height);
            else if (reset) Reset();
            var f = new FlatMapFrame { Redraw = zoomIn || zoomOut || reset, ParkStep = ParkStep(i) };
            float midX = width / 2, midY = height / 2;
            if (!i.Devices.HasPad) return f;
            float sx = MapControls.DeadZone(i.Devices.StickX), sy = -MapControls.DeadZone(i.Devices.StickY), z = MapControls.Triggers(i);
            bool pick = i.Devices.PadPressed(PAD.A);
            if (!PadActive && sx == 0 && sy == 0 && z == 0 && !pick) return f;
            bool first = !PadActive;
            PadActive = true;
            f.Crosshair = true;
            if (sx != 0 || sy != 0) _view.PadMove(sx, sy, dt, width, height);
            if (z != 0) ZoomAtMiddle(Math.Exp(z * dt * PadZoomRate), width, height);
            if (pick) f.Pick = _view.ToPack(midX, midY, width, height);
            if (first || sx != 0 || sy != 0 || z != 0) f.Redraw = true;
            return f;
        }

        static int ParkStep(in MapInput i)
        {
            if (i.Devices.KeyPressed(DeviceKey.P)) return i.Devices.KeyHeld(DeviceKey.Shift) ? -1 : 1;
            return i.Devices.PadPressed(PAD.RB) ? 1 : i.Devices.PadPressed(PAD.LB) ? -1 : 0;
        }

        void ZoomAtMiddle(double factor, float width, float height) => _view.ZoomAt(width / 2, height / 2, factor, width, height);

        /// <param name="time">seconds on a clock that runs while the game is paused</param>
        public void PointerDown(float x, float y, double time)
        {
            _down = (x, y, time, _view.CenterX, _view.CenterY);
            _dragged = false;
        }

        /// <summary>the mouse moved: past 4 px from where the button went down it drags the map; it takes over from the pad</summary>
        public void PointerMove(float x, float y, float width, float height)
        {
            if (_down is { } d && (_dragged || MapControls.Length(x - d.x, y - d.y) > DragPx))
            {
                _dragged = true;
                _view.Drag(d.centerX, d.centerY, x - d.x, y - d.y, width, height);
            }
            PadActive = false;
        }

        /// <summary>the button up: a click (no drag, under 0.4 s) returns the pack point under it, else null</summary>
        public double[] PointerUp(float x, float y, double time, float width, float height)
        {
            if (_down == null) return null;
            var d = _down.Value;
            bool click = !_dragged && time - d.time < ClickSeconds;
            _down = null;
            _dragged = false;
            return click ? _view.ToPack(x, y, width, height) : null;
        }
    }

    /// <summary>
    /// The mountain view's input over its <see cref="MountainOrbit"/>: the arrows and the right stick turn and tilt,
    /// E / + and R2 zoom in, Q / - and L2 out, WASD and the left stick move, Tab / Shift Tab and R1 / L1 step through the
    /// zones, Home or 0 resets, Enter or Cross picks. A left drag turns and tilts, a right or Shift drag slides the map
    /// (each from 4 px, then on every move), a press with neither is a click, and the wheel zooms. Nothing moves while
    /// the view flies down to a drop. Port of game/src/ui/MountainView.ts (the keys, the pad and the mouse).
    /// </summary>
    public sealed class MountainControls
    {
        const double WheelStep = 0.12;
        const float DragPx = 4;

        readonly MountainOrbit _orbit;
        (float x, float y, bool pan, bool moved)? _down;

        public MountainControls(MountainOrbit orbit) => _orbit = orbit;

        /// <summary>the pad is in use from its last press or push until a key or the mouse (TS Controls.usingPad)</summary>
        public bool UsingPad { get; private set; }

        /// <summary>
        /// One frame: notes the input in use, then, unless flying, steers the orbit, steps through the zones and resets.
        /// True when Enter or Cross went down, for the caller to pick the zone stepped to or under the cursor.
        /// </summary>
        public bool Frame(in MapInput i, float dt)
        {
            TrackDevice(i);
            if (_orbit.Flight != null) return false;
            float turn = MapControls.DeadZone(i.RightStickX) + MapControls.Held(i, DeviceKey.Right) - MapControls.Held(i, DeviceKey.Left);
            float tilt = MapControls.DeadZone(i.RightStickY) + MapControls.Held(i, DeviceKey.Up) - MapControls.Held(i, DeviceKey.Down);
            float zoomIn = Math.Max(MapControls.Held(i, DeviceKey.E),
                Math.Max(MapControls.Held(i, DeviceKey.Equals), MapControls.Held(i, DeviceKey.NumpadPlus)));
            float zoomOut = Math.Max(MapControls.Held(i, DeviceKey.Q),
                Math.Max(MapControls.Held(i, DeviceKey.Minus), MapControls.Held(i, DeviceKey.NumpadMinus)));
            float zoom = MapControls.Triggers(i) + zoomIn - zoomOut;
            float panX = MapControls.DeadZone(i.Devices.StickX) + MapControls.Held(i, DeviceKey.D) - MapControls.Held(i, DeviceKey.A);
            float panY = MapControls.DeadZone(i.Devices.StickY) + MapControls.Held(i, DeviceKey.W) - MapControls.Held(i, DeviceKey.S);
            _orbit.Steer(turn, tilt, zoom, panX, panY, dt);
            int step = i.Devices.KeyPressed(DeviceKey.Tab) ? (i.Devices.KeyHeld(DeviceKey.Shift) ? -1 : 1)
                : i.Devices.PadPressed(PAD.RB) ? 1 : i.Devices.PadPressed(PAD.LB) ? -1 : 0;
            if (step != 0) _orbit.Cycle(step);
            if (MapControls.ResetPressed(i)) _orbit.Reset();
            return MapControls.Pressed(i, DeviceKey.Enter, DeviceKey.NumpadEnter) || i.Devices.PadPressed(PAD.A);
        }

        /// <summary>a pad that sent a push past the dead zone or a press marks it in use; any key or a mouse move ends that</summary>
        void TrackDevice(in MapInput i)
        {
            bool pushed = MapControls.Length(i.Devices.StickX, i.Devices.StickY) > MapControls.StickDeadZone
                || MapControls.Length(i.RightStickX, i.RightStickY) > MapControls.StickDeadZone
                || MapControls.Triggers(i) != 0 || i.PadAnyPressed;
            if (i.Devices.HasPad && i.PadUpdated && pushed) UsingPad = true;
            if (i.Devices.AnyKeyPressed || i.MouseMoved) UsingPad = false;
        }

        /// <param name="pan">the right button or Shift: the drag slides the map instead of turning</param>
        public void PointerDown(float x, float y, bool pan) => _down = (x, y, pan, false);

        /// <summary>
        /// The mouse moved on a panel <paramref name="height"/> px tall. With a button down it drags once 4 px from the
        /// press, then on every move, each step from the last. True when it is a free move (no button, no flight) that
        /// may hover a zone.
        /// </summary>
        public bool PointerMove(float x, float y, float height)
        {
            if (_orbit.Flight != null) return false;
            if (_down == null) return true;
            var d = _down.Value;
            float dx = x - d.x, dy = y - d.y;
            if (!d.moved && MapControls.Length(dx, dy) < DragPx) return false;
            _down = (x, y, d.pan, true);
            _orbit.Drag(dx, dy, height, d.pan);
            return false;
        }

        /// <summary>the button up: true for a click (no drag, not a pan, not in flight) that picks the zone under it</summary>
        public bool PointerUp()
        {
            var was = _down;
            _down = null;
            return _orbit.Flight == null && was != null && !was.Value.moved && !was.Value.pan;
        }

        /// <summary>the view closed: no button down</summary>
        public void Release() => _down = null;

        /// <summary>a wheel notch down zooms out, up in, not while flying</summary>
        public void Wheel(float deltaY)
        {
            if (_orbit.Flight == null) _orbit.ZoomBy(Math.Exp(Math.Sign(deltaY) * WheelStep));
        }
    }
}

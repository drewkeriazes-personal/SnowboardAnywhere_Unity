using System;
using System.Collections.Generic;
using System.Linq;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.UI.Map
{
    /// <summary>what the mountain view asks of the game</summary>
    public sealed class MountainParts
    {
        public PackReader pack;
        public Camera cam;
        public List<MapLift> lifts;
        public List<DropZone> zones;
        /// <summary>pack height at x, y (what is loaded)</summary>
        public Func<double, double, double> ground;
        /// <summary>the ground round the camera is still streaming or building</summary>
        public Func<bool> busy;
        /// <summary>why a drop-in can't happen now ("during Outrun"), or null</summary>
        public Func<string> blocked;
        /// <summary>the rider, pack metres</summary>
        public Func<Vector3> rider;
        public Func<bool> metric;
        /// <summary>where the rider lands at a zone, [x, y, heading], once the ground and the trees there are in</summary>
        public Func<DropZone, double[]> spot;
        public Action onToggle;
        /// <summary>the view turned on (true) or off: the game draws its weather for a view from km out (SkyRig.Overview)</summary>
        public Action<bool> overview;
        /// <summary>put the rider down at (x, y) facing h; the map closes</summary>
        public Action<DropZone, double, double, double> drop;
    }

    /// <summary>
    /// FEAT-453 (U-70): the map's 3D mode, the mountain view (TS ui/MountainView.ts, FEAT-054). The main camera orbits the
    /// whole resort over the terrain (the U-11 spike's ChunkTerrain until U-41, which follows the main camera), with the
    /// lifts, peaks, mountain lodges, runs (near), you and the drop zones (<see cref="DropZones"/>) marked. Drag turns, right
    /// or Shift drag and WASD move, scroll and Q / E (or - / +) zoom, the arrows turn and tilt, Home or 0 resets, Tab / Shift
    /// Tab step through the zones, Enter or a click picks one. On a pad: the left stick moves, the right turns and tilts, R2 /
    /// L2 zoom, L1 / R1 step, Cross picks the zone nearest the middle. A pick flies down to the zone, waits for the ground
    /// there, finds the spot on the snow, lands in the chase camera's pose behind it and hands the drop to the game.
    /// The piste lines (P) are not drawn: not ported yet.
    /// </summary>
    public sealed class MountainView : IMountainHost
    {
        const float PICK_PX = MountainMarks.PickPx;

        public readonly VisualElement el;
        public bool on { get; private set; }
        /// <summary>the orbit: the point looked at (pack m), the distance (m), yaw and pitch (rad)</summary>
        public double tx { get => orbit.TargetX; set => orbit.TargetX = value; }
        public double ty { get => orbit.TargetY; set => orbit.TargetY = value; }
        public double dist { get => orbit.Distance; set => orbit.Distance = value; }
        public double yaw { get => orbit.Yaw; set => orbit.Yaw = value; }
        public double pitch { get => orbit.Pitch; set => orbit.Pitch = value; }
        public MountainFlight flight => orbit.Flight;
        public DropZone hover { get; private set; }
        public int focus => orbit.Focus;
        public bool usingPad { get; private set; }

        readonly MountainParts p;
        readonly MountainOrbit orbit;
        readonly MountainMarks marks;
        readonly VisualElement canvas;
        readonly LabelLayer labels = new LabelLayer();
        readonly Label info;
        string msg = "";
        int frame;
        (Vector2 at, bool pan, bool moved)? down;

        public MountainView(MountainParts parts)
        {
            p = parts;
            var pack = p.pack;
            orbit = new MountainOrbit(this, pack.Meta.Bounds, pack.Meta.StartX, pack.Meta.StartY, p.lifts, p.zones);
            marks = new MountainMarks(pack.Meta.Bounds, pack.Features, p.zones, orbit.Lifts);

            el = new VisualElement { name = "mountain-view" };
            el.AddToClassList("map-fill");
            el.style.display = DisplayStyle.None;
            canvas = new VisualElement { pickingMode = PickingMode.Ignore };
            canvas.AddToClassList("map-fill");
            canvas.generateVisualContent += Paint;
            info = new Label { pickingMode = PickingMode.Ignore, enableRichText = true };
            info.AddToClassList("map-info");
            info.style.right = 140;
            var btn = new Button(() => p.onToggle()) { text = "2D MAP", name = "to2d" };
            btn.AddToClassList("map-view-toggle");
            el.Add(canvas); el.Add(labels.el); el.Add(info); el.Add(btn);
            Listen();
        }

        public IReadOnlyList<DropZone> zones => p.zones;

        /// <summary>the overview over the whole resort (Home)</summary>
        public void Reset() => orbit.Reset();

        public void Enter()
        {
            if (on) return;
            on = true; msg = ""; orbit.Focus = -1; hover = null;
            el.style.display = DisplayStyle.Flex;
            p.overview?.Invoke(true);
            Place(orbit.Pose());
        }

        /// <summary>back to the 2D map or to riding (the game puts its own camera back), the flight dropped</summary>
        public void Leave()
        {
            if (!on) return;
            on = false; orbit.CancelFlight(); down = null;
            el.style.display = DisplayStyle.None;
            p.overview?.Invoke(false);
        }

        /// <summary>one frame: the keys, the pad and the mouse move the orbit (or the flight moves the camera), then the marks</summary>
        public void Update(float dt)
        {
            if (!on) return;
            ReadDevice();
            if (flight != null) { Fly(dt); if (on) { HelpLine(); Draw(); } return; }
            float H(Key k) => MapDraw.Held(k) ? 1 : 0;
            var pad = MapDraw.pad;
            Vector2 ls = pad != null ? pad.leftStick.ReadValue() : Vector2.zero, rs = pad != null ? pad.rightStick.ReadValue() : Vector2.zero;
            double dyaw = MapDraw.Dz(rs.x) + H(Key.RightArrow) - H(Key.LeftArrow);
            double dpitch = MapDraw.Dz(rs.y) + H(Key.UpArrow) - H(Key.DownArrow);
            double dzoom = MapDraw.Trig() + Math.Max(H(Key.E), Math.Max(H(Key.Equals), H(Key.NumpadPlus))) - Math.Max(H(Key.Q), Math.Max(H(Key.Minus), H(Key.NumpadMinus)));
            double panX = MapDraw.Dz(ls.x) + H(Key.D) - H(Key.A), panY = MapDraw.Dz(ls.y) + H(Key.W) - H(Key.S);
            orbit.Steer(dyaw, dpitch, dzoom, panX, panY, dt);
            int cycle = MapDraw.Pressed(Key.Tab) ? (MapDraw.Shift ? -1 : 1) : MapDraw.PadPressed(g => g.rightShoulder) ? 1 : MapDraw.PadPressed(g => g.leftShoulder) ? -1 : 0;
            if (cycle != 0) orbit.Cycle(cycle);
            if (MapDraw.Pressed(Key.Home) || MapDraw.Pressed(Key.Digit0) || MapDraw.Pressed(Key.Numpad0)) Reset();
            // a controller picks the zone nearest the middle of the screen
            if (usingPad) hover = Nearest(Size / 2, PICK_PX * 3);
            var at = focus >= 0 ? p.zones[focus] : hover;
            bool pick = MapDraw.Pressed(Key.Enter) || MapDraw.Pressed(Key.NumpadEnter) || MapDraw.PadPressed(g => g.buttonSouth);
            if (pick && at != null) Pick(at);
            if (flight == null) Place(orbit.Pose());
            HelpLine();
            Draw();
        }

        /// <summary>the pad is in use from its last press or push until a key or the mouse (TS Controls.usingPad)</summary>
        void ReadDevice()
        {
            var pad = MapDraw.pad;
            if (pad != null && (pad.wasUpdatedThisFrame && (pad.leftStick.ReadValue().magnitude > 0.18f || pad.rightStick.ReadValue().magnitude > 0.18f || MapDraw.Trig() != 0
                || AnyPressed(pad)))) usingPad = true;
            if ((Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) || (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0)) usingPad = false;
        }

        static bool AnyPressed(Gamepad pad)
        {
            foreach (var c in pad.allControls)
                if (c is UnityEngine.InputSystem.Controls.ButtonControl b && b.wasPressedThisFrame) return true;
            return false;
        }

        /// <summary>fly down to a zone (a click on it, Enter or Cross on the picked one)</summary>
        public void Pick(DropZone zone)
        {
            string why = p.blocked?.Invoke();
            if (why != null) { msg = $"No drop-ins {why}"; return; }
            orbit.Pick(zone);
        }

        void Fly(double dt)
        {
            var step = orbit.Fly(dt);
            if (step == FlightStep.Moved) return;
            var f = flight;
            msg = $"Dropping in at {f.Zone.name}...";
            if (step != FlightStep.Landed) return;
            double x = f.Spot[0], y = f.Spot[1], h = f.Spot[2];
            Leave();
            p.drop(f.Zone, x, y, h);
        }

        // ---------------------------------------------------------------- the camera
        double IMountainHost.Ground(double x, double y) => p.ground(x, y);
        bool IMountainHost.Busy => p.busy();
        double[] IMountainHost.Spot(DropZone z) => p.spot(z);
        CameraPose IMountainHost.Camera => PoseNow();
        void IMountainHost.Place(CameraPose pose) => Place(pose);

        CameraPose PoseNow()
        {
            var (x, y, z) = WorldFrame.ToPack(p.cam.transform.position);
            var (h, pt, _) = WorldFrame.HeadingPitchRoll(p.cam.transform.rotation);
            return new CameraPose { X = x, Y = y, Z = z, Yaw = h * Math.PI / 180, Pitch = pt * Math.PI / 180 };
        }

        void Place(CameraPose q) => EyeCamera.Place(p.cam, new EyePose
        {
            x = q.X, y = q.Y, h = q.Yaw * 180 / Math.PI, pitch = q.Pitch * 180 / Math.PI, fov = MountainOrbit.Fov, eye = q.Z - orbit.Ground(q.X, q.Y),
        }, orbit.Ground);

        Vector2 Size => new Vector2(el.layout.width > 0 ? el.layout.width : Screen.width, el.layout.height > 0 ? el.layout.height : Screen.height);

        /// <summary>a pack point on the panel, or null behind the camera or past its far plane</summary>
        bool Project(double x, double y, double z, out Vector2 s)
        {
            var w = WorldFrame.ToUnity(x, y, z);
            var v = p.cam.WorldToViewportPoint(w);
            s = default;
            if (v.z <= p.cam.nearClipPlane || v.z > p.cam.farClipPlane) return false;
            var S = Size;
            s = new Vector2(v.x * S.x, (1 - v.y) * S.y);
            return true;
        }

        /// <summary>the drop zone drawn nearest a panel point, within `px`</summary>
        public DropZone Nearest(Vector2 at, float px = PICK_PX) => marks.Nearest(at.x, at.y, px);

        /// <summary>the panel point a zone's marker is drawn at (its flag's middle for a trial start), or null when not shown</summary>
        public Vector2? MarkerAt(DropZone z)
        {
            var at = marks.MarkerAt(z);
            return at == null ? (Vector2?)null : new Vector2(at.Value.x, at.Value.y);
        }

        string Height(double z) => p.metric() ? $"{z:F0} m" : $"{z * 3.28084:F0} ft";

        void HelpLine()
        {
            string help = usingPad
                ? "L stick move · R stick turn · R2 L2 zoom · L1 R1 drop zones · Cross drop in · Triangle 2D map · Circle close"
                : "click a drop zone to drop in · drag to turn · right drag or WASD to move · scroll or Q / E to zoom · Tab, Enter: drop zones · Home resets · V 2D map · M or Esc to close";
            var z = focus >= 0 ? p.zones[focus] : hover;
            string what = "";
            if (z != null)
            {
                string kind = z.kind == DropKind.lift ? "top of the lift" : z.kind == DropKind.peak ? "peak" : z.kind == DropKind.run ? "top of the run" : "time trial start";
                string also = z.also.Count > 0 ? $" · also {string.Join(", ", z.also.Take(4))}{(z.also.Count > 4 ? $" +{z.also.Count - 4}" : "")}" : "";
                what = $"\n<b>{z.name}</b> · {kind} · {Height(z.z)}{also}";
            }
            info.text = $"<b>{p.pack.Meta.Name}</b> · {help}{what}{(msg != "" ? "\n" + msg : "")}";
        }

        // ---------------------------------------------------------------- the marks
        /// <summary>after the camera has moved: the marks over it, ranked and kept clear of each other</summary>
        public void Draw()
        {
            if (!on) return;
            var cp = WorldFrame.ToPack(p.cam.transform.position);
            bool recheck = frame++ % 4 == 0; // sight lines at 15 Hz
            foreach (var m in marks.All)
            {
                if (!Project(m.X, m.Y, m.Z + 3, out var s)) { m.ScreenX = float.NaN; continue; }
                m.ScreenX = s.x; m.ScreenY = s.y;
                if (MountainMarks.TooFar(m, dist)) m.Seen = false;
                else if (recheck) m.Seen = SightLine.Clear(p.pack, cp.x, cp.y, cp.z, m.X, m.Y, m.Z + 3);
            }
            var target = flight?.Zone ?? (focus >= 0 ? p.zones[focus] : hover);
            labels.Begin();
            var rv = p.rider();
            if (Project(rv.x, rv.y, rv.z + 2, out var rs)) Label("You", rs.x, rs.y - 8, MapRaster.Hex(0xffd0cc), 13, true, true);
            foreach (var m in marks.Arrange(target, cp.x, cp.y, dist))
            {
                bool hot = m.Hot;
                string alt = m.Kind == MarkKind.Zone || m.Kind == MarkKind.Peak ? $" {Height(m.Z)}" : "";
                int color = m.Kind == MarkKind.Zone ? (hot ? 0xffe08a : 0xffffff) : m.Kind == MarkKind.Peak ? 0xf5dd8c
                    : m.Kind == MarkKind.Lift ? 0xffb3bd : m.Kind == MarkKind.Lodge ? 0xf1d2ab : 0xcfe0ff;
                Label(m.Name + alt, m.ScreenX, m.ScreenY - 8, MapRaster.Hex(color), hot ? 15 : m.Kind == MarkKind.Run ? 11 : 12, hot || m.Kind != MarkKind.Run, hot);
            }
            labels.End();
            riderAt = Project(rv.x, rv.y, rv.z + 2, out rs) ? rs : (Vector2?)null;
            canvas.MarkDirtyRepaint();
        }

        Vector2? riderAt;

        void Label(string text, float x, float y, Color color, float size, bool bold, bool force)
        {
            float w = LabelLayer.Width(text, size);
            var box = new Rect(x - w / 2 - 2, y - 16, w + 4, 18);
            if (!force && !labels.Free(box)) return;
            labels.Put(text, new Rect(box.x, box.y - 2, box.width, 20), size, color, bold, new Color(10 / 255f, 14 / 255f, 24 / 255f, 0.85f));
        }

        void Paint(MeshGenerationContext mgc)
        {
            var g = mgc.painter2D;
            // lifts: red lines station to station
            foreach (var l in orbit.Lifts)
                if (Project(l.bottom[0], l.bottom[1], l.bottom[2] + 10, out var a) && Project(l.top[0], l.top[1], l.top[2] + 10, out var b))
                    MapDraw.Line(g, a, b, MapRaster.Hex(0xd7263d, 0.95f), 2.5f);
            if (riderAt != null) MapDraw.Dot(g, riderAt.Value, 7, MapRaster.Hex(0xff3b30), Color.white);
            float pulse = 14 + 2 * Mathf.Sin(Time.realtimeSinceStartup * 1000 / 160);
            foreach (var m in marks.Drawn)
            {
                bool hot = m.Hot;
                var at = new Vector2(m.ScreenX, m.ScreenY);
                if (m.Zone != null)
                {
                    if (m.Zone.kind == DropKind.trial) MapDraw.Flag(g, at, 16, 11);
                    else MapDraw.Dot(g, at, hot ? 8 : 5.5f, MapRaster.Hex(m.Zone.kind == DropKind.lift ? 0x38bdf8 : m.Zone.kind == DropKind.peak ? 0xe8b931 : 0xa78bfa), Color.white);
                    if (hot) MapDraw.Ring(g, at, pulse, MapRaster.Hex(0xffe08a), 2.5f);
                }
                else if (m.Kind == MarkKind.Peak)
                {
                    g.BeginPath(); g.MoveTo(at + new Vector2(0, -7)); g.LineTo(at + new Vector2(6, 3)); g.LineTo(at + new Vector2(-6, 3)); g.ClosePath();
                    g.fillColor = MapRaster.Hex(0xe8b931); g.Fill();
                }
                else if (m.Kind == MarkKind.Lodge)
                {
                    g.BeginPath(); g.MoveTo(at + new Vector2(-4, -4)); g.LineTo(at + new Vector2(4, -4)); g.LineTo(at + new Vector2(4, 4)); g.LineTo(at + new Vector2(-4, 4)); g.ClosePath();
                    g.fillColor = MapRaster.Hex(0xc08a4b); g.Fill();
                }
            }
        }

        // ---------------------------------------------------------------- the mouse
        void Listen()
        {
            el.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target != el) return;
                down = (e.localPosition, e.button == 1 || e.shiftKey, false);
                el.CapturePointer(e.pointerId);
            });
            el.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!on || flight != null) return;
                Vector2 at = e.localPosition;
                if (down != null)
                {
                    var d = down.Value;
                    var delta = at - d.at;
                    if (!d.moved && delta.magnitude < 4) return;
                    down = (at, d.pan, true);
                    // left drag turns round the point (and tilts), right or Shift drag slides the map under the cursor
                    orbit.Drag(delta.x, delta.y, Size.y, d.pan);
                    return;
                }
                hover = Nearest(at);
                if (hover != null) orbit.Focus = -1;
            });
            el.RegisterCallback<PointerUpEvent>(e =>
            {
                var was = down; down = null;
                if (el.HasPointerCapture(e.pointerId)) el.ReleasePointer(e.pointerId);
                if (!on || flight != null) return;
                if (was != null && !was.Value.moved && !was.Value.pan) { var z = Nearest(e.localPosition); if (z != null) Pick(z); }
            });
            el.RegisterCallback<WheelEvent>(e => { if (flight == null) orbit.ZoomBy(Math.Exp(Math.Sign(e.delta.y) * 0.12)); e.StopPropagation(); });
        }
    }
}

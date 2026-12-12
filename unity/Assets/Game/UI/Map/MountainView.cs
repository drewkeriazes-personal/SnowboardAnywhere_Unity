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
    public sealed class MountainView
    {
        const float FOV = 50;
        const double PITCH_MIN = -1.45, PITCH_MAX = -0.2, DIST_MIN = 250, CAM_CLEAR = 40;
        const double HOVER_DIST = 220, HOVER_PITCH = -0.95;
        const double CHASE_BACK = 5.5, CHASE_UP = 4.2, CHASE_LOOK = 1.2;
        const double LAND_S = 1.2, WAIT_MAX_S = 8;
        const float PICK_PX = 18, MARK_PX = 18, FLAG_DX = 5, FLAG_DY = 12;
        const double RUN_NAMES_DIST = 3500, LODGE_ABOVE = 100, LODGE_NEAR_RUN = 120, HOME_PITCH = -0.7;

        public struct Pose { public double x, y, z, yaw, pitch; }
        public enum Phase { fly, wait, land, wait2 }
        public sealed class Flight { public DropZone zone; public Phase phase; public double t, dur; public Pose from, to; public int quiet; public double[] spot; }
        enum MarkKind { zone, peak, lift, lodge, run }
        sealed class Mark { public string name; public MarkKind kind; public double x, y, z; public DropZone zone; public bool seen = true, shown; public float sx = float.NaN, sy;
            // Draw's sort keys, set each frame
            public bool hot; public int rank, order; public double near; }

        public readonly VisualElement el;
        public bool on { get; private set; }
        /// <summary>the orbit: the point looked at (pack m), the distance (m), yaw and pitch (rad)</summary>
        public double tx, ty, dist, yaw, pitch = HOME_PITCH;
        public Flight flight { get; private set; }
        public DropZone hover { get; private set; }
        public int focus { get; private set; } = -1;
        public bool usingPad { get; private set; }

        readonly MountainParts p;
        readonly List<Mark> marks = new List<Mark>();
        readonly List<MapLift> lifts;
        readonly (double tx, double ty, double dist, double yaw) home;
        readonly double maxDist;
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
            // the orbit's home: over the lifts, from the base side looking up the mountain, all of them in view
            lifts = p.lifts.Where(l => l.kind != LiftKind.carpet).ToList();
            var pts = lifts.Count > 0 ? lifts.SelectMany(l => new[] { l.bottom, l.top }).ToList() : new List<double[]> { new[] { pack.Meta.StartX, pack.Meta.StartY, 0 } };
            double x0 = pts.Min(q => q[0]), x1 = pts.Max(q => q[0]), y0 = pts.Min(q => q[1]), y1 = pts.Max(q => q[1]);
            double ux = lifts.Sum(l => l.top[0] - l.bottom[0]), uy = lifts.Sum(l => l.top[1] - l.bottom[1]);
            double r = Math.Max(800, Geom2D.Length(x1 - x0, y1 - y0) / 2);
            home = ((x0 + x1) / 2, (y0 + y1) / 2, r / Math.Tan(FOV * Math.PI / 360) * 0.8, lifts.Count > 0 ? Math.Atan2(ux, uy) : 0);
            maxDist = home.dist * 2.5;
            Reset();
            // labelled: the zones, the peaks inside the resort, the mountain lodges, the named runs (near), the lifts
            foreach (var z in p.zones) marks.Add(new Mark { name = z.name, kind = MarkKind.zone, x = z.x, y = z.y, z = z.z, zone = z });
            var b = pack.Meta.Bounds;
            foreach (var k in pack.Features.Peaks)
                if (!string.IsNullOrEmpty(k.Name) && k.X > b.MinX && k.X < b.MaxX && k.Y > b.MinY && k.Y < b.MaxY && !p.zones.Any(z => z.name == k.Name))
                    marks.Add(new Mark { name = k.Name, kind = MarkKind.peak, x = k.X, y = k.Y, z = k.Z });
            double baseZ = lifts.Count > 0 ? lifts.Min(l => l.bottom[2]) : double.NegativeInfinity;
            foreach (var bld in pack.Features.Buildings)
            {
                if (string.IsNullOrEmpty(bld.Name) || bld.ZBase < baseZ + LODGE_ABOVE || bld.Points == null || bld.Points.Length == 0) continue;
                double cx = bld.Points.Average(q => q[0]), cy = bld.Points.Average(q => q[1]);
                bool nearRun = pack.Features.Runs.Any(run =>
                    run.Points != null && run.Points.Any(q => Geom2D.Length(q[0] - cx, q[1] - cy) < LODGE_NEAR_RUN));
                if (!nearRun) continue;
                marks.Add(new Mark { name = bld.Name, kind = MarkKind.lodge, x = cx, y = cy, z = bld.ZBase + bld.Height });
            }
            var runNames = new HashSet<string>();
            foreach (var run in pack.Features.Runs)
            {
                if (string.IsNullOrEmpty(run.Name) || run.Area || run.Points == null || run.Points.Length < 2 || !runNames.Add(run.Name)) continue;
                var m = run.Points[run.Points.Length / 2];
                marks.Add(new Mark { name = run.Name, kind = MarkKind.run, x = m[0], y = m[1], z = m[2] });
            }
            // a lift's name is on its top's zone; one folded into another zone's is named halfway up its line
            foreach (var l in lifts)
                if (!string.IsNullOrEmpty(l.feature.Name) && !p.zones.Any(z => z.name == l.feature.Name))
                    marks.Add(new Mark { name = l.feature.Name, kind = MarkKind.lift, x = (l.bottom[0] + l.top[0]) / 2, y = (l.bottom[1] + l.top[1]) / 2, z = (l.bottom[2] + l.top[2]) / 2 + 15 });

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
        public void Reset() { tx = home.tx; ty = home.ty; dist = home.dist; yaw = home.yaw; pitch = HOME_PITCH; focus = -1; }

        public void Enter()
        {
            if (on) return;
            on = true; msg = ""; focus = -1; hover = null;
            el.style.display = DisplayStyle.Flex;
            p.overview?.Invoke(true);
            Place(OrbitPose());
        }

        /// <summary>back to the 2D map or to riding (the game puts its own camera back), the flight dropped</summary>
        public void Leave()
        {
            if (!on) return;
            on = false; flight = null; down = null;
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
            yaw += dyaw * dt * 1.2;
            pitch = Math.Max(PITCH_MIN, Math.Min(PITCH_MAX, pitch + dpitch * dt * 0.8));
            ZoomBy(Math.Exp(-dzoom * dt * 1.5));
            if (panX != 0 || panY != 0) Pan(panX * dt * 0.8 * dist, panY * dt * 0.8 * dist);
            int cycle = MapDraw.Pressed(Key.Tab) ? (MapDraw.Shift ? -1 : 1) : MapDraw.PadPressed(g => g.rightShoulder) ? 1 : MapDraw.PadPressed(g => g.leftShoulder) ? -1 : 0;
            if (cycle != 0) Cycle(cycle);
            if (MapDraw.Pressed(Key.Home) || MapDraw.Pressed(Key.Digit0) || MapDraw.Pressed(Key.Numpad0)) Reset();
            // a controller picks the zone nearest the middle of the screen
            if (usingPad) hover = Nearest(Size / 2, PICK_PX * 3);
            var at = focus >= 0 ? p.zones[focus] : hover;
            bool pick = MapDraw.Pressed(Key.Enter) || MapDraw.Pressed(Key.NumpadEnter) || MapDraw.PadPressed(g => g.buttonSouth);
            if (pick && at != null) Pick(at);
            if (flight == null) Place(OrbitPose());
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
            var from = PoseNow();
            var to = OrbitPose(zone.x, zone.y, Math.Max(Ground(zone.x, zone.y), zone.z), HOVER_DIST, yaw, HOVER_PITCH);
            double far = Math.Sqrt((to.x - from.x) * (to.x - from.x) + (to.y - from.y) * (to.y - from.y) + (to.z - from.z) * (to.z - from.z));
            flight = new Flight { zone = zone, phase = Phase.fly, dur = Math.Max(1.6, Math.Min(3.5, 1.4 + far / 5000)), from = from, to = to, spot = new[] { zone.x, zone.y, 0 } };
        }

        void Fly(double dt)
        {
            var f = flight;
            f.t += dt;
            if (f.phase == Phase.fly || f.phase == Phase.land)
            {
                double k = Math.Min(1, f.t / f.dur), e = k * k * (3 - 2 * k);
                double arc = f.phase == Phase.fly ? Math.Sin(Math.PI * k) * 0.12 * Geom2D.Length(f.to.x - f.from.x, f.to.y - f.from.y) : 0;
                double dyaw = Math.Atan2(Math.Sin(f.to.yaw - f.from.yaw), Math.Cos(f.to.yaw - f.from.yaw));
                Place(new Pose { x = f.from.x + (f.to.x - f.from.x) * e, y = f.from.y + (f.to.y - f.from.y) * e, z = f.from.z + (f.to.z - f.from.z) * e + arc, yaw = f.from.yaw + dyaw * e, pitch = f.from.pitch + (f.to.pitch - f.from.pitch) * e });
                if (k >= 1) { f.phase = f.phase == Phase.fly ? Phase.wait : Phase.wait2; f.t = 0; f.quiet = 0; }
                return;
            }
            // waiting: three quiet frames (nothing streaming or building round the camera), or WAIT_MAX_S
            var z = f.zone;
            f.quiet = p.busy() ? 0 : f.quiet + 1;
            msg = $"Dropping in at {z.name}...";
            if (f.quiet < 3 && f.t < WAIT_MAX_S) return;
            if (f.phase == Phase.wait)
            {
                // the ground is in: the spot on the snow, then down to the chase camera's pose behind it
                var s = f.spot = p.spot(z);
                double gz = Ground(s[0], s[1]);
                f.from = PoseNow();
                f.to = new Pose { x = s[0] - Math.Sin(s[2]) * CHASE_BACK, y = s[1] - Math.Cos(s[2]) * CHASE_BACK, z = gz + CHASE_UP, yaw = s[2], pitch = Math.Atan2(CHASE_LOOK - CHASE_UP, CHASE_BACK) };
                f.phase = Phase.land; f.t = 0; f.dur = LAND_S;
                return;
            }
            double x = f.spot[0], y = f.spot[1], h = f.spot[2];
            Leave();
            p.drop(z, x, y, h);
        }

        // ---------------------------------------------------------------- the camera
        double Ground(double x, double y) { double g = p.ground(x, y); return double.IsNaN(g) || double.IsInfinity(g) ? 0 : g; }

        Pose OrbitPose() => OrbitPose(tx, ty, Ground(tx, ty), dist, yaw, pitch);

        Pose OrbitPose(double tx, double ty, double tz, double dist, double yaw, double pitch)
        {
            double c = Math.Cos(pitch), x = tx - Math.Sin(yaw) * c * dist, y = ty - Math.Cos(yaw) * c * dist;
            return new Pose { x = x, y = y, z = Math.Max(tz - Math.Sin(pitch) * dist, Ground(x, y) + CAM_CLEAR), yaw = yaw, pitch = pitch };
        }

        Pose PoseNow()
        {
            var (x, y, z) = WorldFrame.ToPack(p.cam.transform.position);
            var (h, pt, _) = WorldFrame.HeadingPitchRoll(p.cam.transform.rotation);
            return new Pose { x = x, y = y, z = z, yaw = h * Math.PI / 180, pitch = pt * Math.PI / 180 };
        }

        void Place(Pose q) => EyeCamera.Place(p.cam, new EyePose { x = q.x, y = q.y, h = q.yaw * 180 / Math.PI, pitch = q.pitch * 180 / Math.PI, fov = FOV, eye = q.z - Ground(q.x, q.y) }, Ground);

        void ZoomBy(double f) => dist = Math.Max(DIST_MIN, Math.Min(maxDist, dist * f));

        /// <summary>move the point looked at by (right, forward) metres of the view, kept inside the pack</summary>
        void Pan(double right, double fwd)
        {
            var b = p.pack.Meta.Bounds;
            double s = Math.Sin(yaw), c = Math.Cos(yaw);
            tx = Math.Max(b.MinX, Math.Min(b.MaxX, tx + c * right + s * fwd));
            ty = Math.Max(b.MinY, Math.Min(b.MaxY, ty - s * right + c * fwd));
            focus = -1;
        }

        /// <summary>Tab / LB / RB: the next (or previous) zone, the orbit turned to look at it</summary>
        void Cycle(int step)
        {
            int n = p.zones.Count;
            if (n == 0) return;
            focus = ((focus < 0 ? (step > 0 ? -1 : 0) : focus) + step + n) % n;
            var z = p.zones[focus];
            tx = z.x; ty = z.y; dist = Math.Min(dist, 2500);
        }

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
        public DropZone Nearest(Vector2 at, float px = PICK_PX)
        {
            float best = px; DropZone o = null;
            foreach (var m in marks)
            {
                if (m.zone == null || !m.shown) continue;
                var c = m.zone.kind == DropKind.trial ? new Vector2(m.sx + FLAG_DX, m.sy - FLAG_DY) : new Vector2(m.sx, m.sy);
                float d = (c - at).magnitude;
                if (d < best) { best = d; o = m.zone; }
            }
            return o;
        }

        /// <summary>the panel point a zone's marker is drawn at (its flag's middle for a trial start), or null when not shown</summary>
        public Vector2? MarkerAt(DropZone z)
        {
            var m = marks.Find(k => k.zone == z);
            if (m == null || !m.shown) return null;
            return z.kind == DropKind.trial ? new Vector2(m.sx + FLAG_DX, m.sy - FLAG_DY) : new Vector2(m.sx, m.sy);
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
            foreach (var m in marks)
            {
                if (!Project(m.x, m.y, m.z + 3, out var s)) { m.sx = float.NaN; continue; }
                m.sx = s.x; m.sy = s.y;
                if (m.kind == MarkKind.run && dist >= RUN_NAMES_DIST) m.seen = false;
                else if (recheck) m.seen = SightClear(p.pack, cp.x, cp.y, cp.z, m.x, m.y, m.z + 3);
            }
            var target = flight?.zone ?? (focus >= 0 ? p.zones[focus] : hover);
            labels.Begin();
            var rv = p.rider();
            if (Project(rv.x, rv.y, rv.z + 2, out var rs)) Label("You", rs.x, rs.y - 8, MapRaster.Hex(0xffd0cc), 13, true, true);
            ranked.Clear();
            foreach (var m in marks)
            {
                m.shown = false;
                if (float.IsNaN(m.sx) || !m.seen || (m.kind == MarkKind.run && dist >= RUN_NAMES_DIST)) continue;
                m.hot = m.zone != null && m.zone == target;
                m.rank = (int)m.kind * 10 + (m.zone != null ? (int)m.zone.kind : 0);
                m.near = Geom2D.Length(m.x - cp.x, m.y - cp.y);
                m.order = ranked.Count;
                ranked.Add(m);
            }
            ranked.Sort(ByRank);
            dots.Clear(); flags.Clear();
            drawn.Clear();
            foreach (var m in ranked)
            {
                bool hot = m.hot;
                var at = new Vector2(m.sx, m.sy);
                if (m.kind == MarkKind.zone || m.kind == MarkKind.peak || m.kind == MarkKind.lodge)
                {
                    var mine = m.zone?.kind == DropKind.trial ? flags : dots;
                    if (!hot && Crowded(mine, at)) continue;
                    mine.Add(at); m.shown = true;
                }
                drawn.Add((m, hot));
                string alt = m.kind == MarkKind.zone || m.kind == MarkKind.peak ? $" {Height(m.z)}" : "";
                int color = m.kind == MarkKind.zone ? (hot ? 0xffe08a : 0xffffff) : m.kind == MarkKind.peak ? 0xf5dd8c : m.kind == MarkKind.lift ? 0xffb3bd : m.kind == MarkKind.lodge ? 0xf1d2ab : 0xcfe0ff;
                Label(m.name + alt, m.sx, m.sy - 8, MapRaster.Hex(color), hot ? 15 : m.kind == MarkKind.run ? 11 : 12, hot || m.kind != MarkKind.run, hot);
            }
            labels.End();
            riderAt = Project(rv.x, rv.y, rv.z + 2, out rs) ? rs : (Vector2?)null;
            canvas.MarkDirtyRepaint();
        }

        readonly List<(Mark m, bool hot)> drawn = new List<(Mark, bool)>();
        // Draw's buffers, reused each frame
        readonly List<Mark> ranked = new List<Mark>();
        readonly List<Vector2> dots = new List<Vector2>(), flags = new List<Vector2>();
        /// <summary>the hot mark first, then by kind, then nearest; ties keep the marks' order (a stable sort, as LINQ OrderBy)</summary>
        static readonly Comparison<Mark> ByRank = (a, b) => a.hot != b.hot ? (a.hot ? -1 : 1) : a.rank != b.rank ? a.rank.CompareTo(b.rank)
            : a.near != b.near ? a.near.CompareTo(b.near) : a.order.CompareTo(b.order);

        static bool Crowded(List<Vector2> at, Vector2 p)
        {
            foreach (var d in at) if ((d - p).magnitude < MARK_PX) return true;
            return false;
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
            foreach (var l in lifts)
                if (Project(l.bottom[0], l.bottom[1], l.bottom[2] + 10, out var a) && Project(l.top[0], l.top[1], l.top[2] + 10, out var b))
                    MapDraw.Line(g, a, b, MapRaster.Hex(0xd7263d, 0.95f), 2.5f);
            if (riderAt != null) MapDraw.Dot(g, riderAt.Value, 7, MapRaster.Hex(0xff3b30), Color.white);
            float pulse = 14 + 2 * Mathf.Sin(Time.realtimeSinceStartup * 1000 / 160);
            foreach (var (m, hot) in drawn)
            {
                var at = new Vector2(m.sx, m.sy);
                if (m.zone != null)
                {
                    if (m.zone.kind == DropKind.trial) MapDraw.Flag(g, at, 16, 11);
                    else MapDraw.Dot(g, at, hot ? 8 : 5.5f, MapRaster.Hex(m.zone.kind == DropKind.lift ? 0x38bdf8 : m.zone.kind == DropKind.peak ? 0xe8b931 : 0xa78bfa), Color.white);
                    if (hot) MapDraw.Ring(g, at, pulse, MapRaster.Hex(0xffe08a), 2.5f);
                }
                else if (m.kind == MarkKind.peak)
                {
                    g.BeginPath(); g.MoveTo(at + new Vector2(0, -7)); g.LineTo(at + new Vector2(6, 3)); g.LineTo(at + new Vector2(-6, 3)); g.ClosePath();
                    g.fillColor = MapRaster.Hex(0xe8b931); g.Fill();
                }
                else if (m.kind == MarkKind.lodge)
                {
                    g.BeginPath(); g.MoveTo(at + new Vector2(-4, -4)); g.LineTo(at + new Vector2(4, -4)); g.LineTo(at + new Vector2(4, 4)); g.LineTo(at + new Vector2(-4, 4)); g.ClosePath();
                    g.fillColor = MapRaster.Hex(0xc08a4b); g.Fill();
                }
            }
        }

        /// <summary>TS ui/Labels.ts sightClear: no far-set ground more than 15 m over the line from the eye to the point</summary>
        static bool SightClear(PackReader pack, double cx, double cy, double cz, double x, double y, double z)
        {
            var far = pack.Far ?? pack.Mid;
            if (far == null) return true;
            double d = Geom2D.Length(x - cx, y - cy);
            int n = (int)Math.Min(40, Math.Max(6, Math.Floor(d / 1500)));
            for (int i = 1; i < n; i++)
            {
                double t = (double)i / n, h = far.Sample(cx + (x - cx) * t, cy + (y - cy) * t);
                if (double.IsNaN(h)) continue;
                if (h > cz + (z - cz) * t + 15) return false;
            }
            return true;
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
                    var S = Size;
                    // left drag turns round the point (and tilts), right or Shift drag slides the map under the cursor
                    if (d.pan) Pan(-delta.x / S.y * dist, delta.y / S.y * dist);
                    else { yaw -= delta.x * 0.005; pitch = Math.Max(PITCH_MIN, Math.Min(PITCH_MAX, pitch + delta.y * 0.004)); }
                    return;
                }
                hover = Nearest(at);
                if (hover != null) focus = -1;
            });
            el.RegisterCallback<PointerUpEvent>(e =>
            {
                var was = down; down = null;
                if (el.HasPointerCapture(e.pointerId)) el.ReleasePointer(e.pointerId);
                if (!on || flight != null) return;
                if (was != null && !was.Value.moved && !was.Value.pan) { var z = Nearest(e.localPosition); if (z != null) Pick(z); }
            });
            el.RegisterCallback<WheelEvent>(e => { if (flight == null) ZoomBy(Math.Exp(Math.Sign(e.delta.y) * 0.12)); e.StopPropagation(); });
        }
    }
}

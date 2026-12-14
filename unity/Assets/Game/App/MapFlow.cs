using System;
using System.Collections;
using System.IO;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.UI.Map;
using SnowboardAnywhere.Sim;
using UnityEngine;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The full map and the mountain view over the ride (TS MapState), the rider held still. A drop-in moves the
    /// rider there and becomes the resort's start; a trial start's flag rides that course. Outrun picked with "or drop in
    /// from the map" starts once the map has closed (TS outrun.afterMap).
    /// </summary>
    sealed class MapFlow
    {
        public MapScreen Screen { get; }
        /// <summary>the minimap over the ride's corner, on the full map's base image</summary>
        public MiniMap Mini { get; }
        /// <summary>the map has closed (Esc, M, a drop-in): back to riding</summary>
        public event Action Closed;

        readonly RideFlow _rides;
        readonly RideScene _scene;
        readonly Resort _resort;
        readonly Settings _settings;
        LiftRide _dropSpots;
        bool _outrunAfterMap;
        /// <summary>the key that opened the map is not its close key this frame</summary>
        bool _justOpened;
        /// <summary>the piste lines as they were while riding, given back when the mountain view closes</summary>
        bool _pisteWhileRiding;

        public MapFlow(Resort resort, RideFlow rides, RideScene scene, Camera cam, Settings settings)
        {
            _resort = resort;
            _rides = rides;
            _scene = scene;
            _settings = settings;
            var pack = resort.Pack;
            var contract = ShippedContract.Value;
            var lifts = DropZones.Lifts(pack.Features, contract.LiftTowers);
            var courses = Courses.buildCourses(pack.Features, contract.Course);
            double Ground(double x, double y) => pack.DemHeight(x, y);
            var parts = new MountainParts
            {
                pack = pack, cam = cam, lifts = lifts, zones = DropZones.Build(pack, lifts, courses), ground = Ground,
                busy = () => !scene.Terrain.Settled, metric = () => settings.metric, // Settings > Units
                rider = () => rides.Session?.Rider is { } r ? new Vector3((float)r.X, (float)r.Y, (float)r.Z) : Vector3.zero,
                spot = DropSpot,
                overview = Overview,
            };
            var b = pack.Meta.Bounds;
            Func<HeightSet, bool> tilesIn = s => resort.Stream.Request(s, b.MinX, b.MinY, b.MaxX, b.MaxY);
            var map = new ResortMap(pack, Ground, tilesIn);
            Screen = new MapScreen(map, parts, Downhill);
            Mini = new MiniMap(map.raster, pack.Features, tilesIn);
            Screen.Dropped += OnDrop;
            Screen.Closed += OnClosed;
            Screen.blocked = () => rides.OutrunRunning ? "during Outrun" : null;
            Screen.mapKey = () => rides.MapKeyPressed;
        }

        /// <summary>
        /// the mountain view opened (true) or closed: the weather drawn for a view from km out (SkyRig.Overview), and the
        /// piste lines shown over it, then put back as the ride had them (TS MountainView.open and close)
        /// </summary>
        void Overview(bool on)
        {
            _scene.Sky.Overview = on;
            if (on) _pisteWhileRiding = _scene.PisteLines;
            _scene.PisteLines = on || _pisteWhileRiding;
        }

        /// <summary>"or drop in from the map" on the menu: the mode the ride starts in (an Outrun waits for the map to close)</summary>
        public Mode FromMenu(Mode m)
        {
            _outrunAfterMap = m == Mode.outrun;
            if (!_outrunAfterMap) return m;
            _rides.OutrunFor();
            return Mode.free;
        }

        public void Open()
        {
            var m = Screen.map;
            var r = _rides.Session.Rider;
            m.riderX = r.X; m.riderY = r.Y;
            m.metric = _settings.metric;
            var spawn = _rides.SpawnPoint;
            m.spawnPos = spawn != null ? new[] { spawn[0], spawn[1] } : new[] { _resort.Start.X, _resort.Start.Y };
            var ghost = GhostNow();
            m.ghost = ghost.pose; m.ghostColor = ghost.color;
            m.courseStarts.Clear();
            if (_rides.TrialCourses is { } courses) foreach (var c in courses) m.courseStarts.Add((c.start[0], c.start[1], c.name));
            Screen.Open();
            _justOpened = true;
        }

        /// <summary>
        /// once a ride frame (TS RideFrame.hudAndMap's drawMini): the rider, the active course's line (armed or running), the
        /// lift to board, Outrun's base and monsters while it runs, and the ghost
        /// </summary>
        public void MiniFrame()
        {
            var session = _rides.Session;
            if (session == null) return;
            var r = session.Rider;
            var trial = _rides.TrialsOn ? _rides.Trial : null;
            var outrun = _rides.Outrun;
            bool chase = outrun != null && outrun.active;
            _monsters.Clear();
            if (chase) foreach (var mo in outrun.monsters) _monsters.Add(new[] { mo.x, mo.y });
            var ghost = GhostNow();
            Mini.Frame(new MiniMarks
            {
                X = r.X, Y = r.Y, Heading = r.Heading,
                Route = trial != null && trial.state != TrialState.idle ? trial.course?.points : null,
                Lift = session.Lift?.nearby?.bottom, Base = chase ? outrun.@base : null, Monsters = _monsters,
                Ghost = ghost.pose, GhostColor = ghost.color,
            }, Time.unscaledTimeAsDouble);
        }

        readonly System.Collections.Generic.List<double[]> _monsters = new System.Collections.Generic.List<double[]>();

        /// <summary>the trial ghost where it is drawn now (pack x, y), or null</summary>
        (double[] pose, Color color) GhostNow()
        {
            var world = _rides.TrialsOn ? _scene.Trial : null;
            var p = world?.Ghost.Pose;
            return p == null ? (null, default) : (new[] { p.x, p.y }, world.Ghost.Look.Marker);
        }

        /// <summary>leaving the ride: the map shut and no Outrun waiting on it</summary>
        public void Close()
        {
            _outrunAfterMap = false;
            Screen.Close();
        }

        public void Frame(float dt)
        {
            if (_justOpened) _justOpened = false;
            else Screen.Update(dt);
        }

        void OnClosed()
        {
            Closed?.Invoke();
            if (!_outrunAfterMap) return;
            _outrunAfterMap = false;
            _rides.StartOutrunHere();
        }

        void OnDrop(double x, double y, double h, DropZone z)
        {
            // a flag drop wins: the trial for that course, and an Outrun picked from the menu no longer starts once the map
            // closes (TS Modes.rideCourse ends the Outrun before it starts the trial)
            if (z?.course != null) _outrunAfterMap = false;
            _rides.DropIn(x, y, h, z?.course);
        }

        /// <summary>where a zone drops the rider: the ground and the trees there brought in, then TS LiftRide's spot</summary>
        double[] DropSpot(DropZone z)
        {
            var session = _rides.EnsureSession();
            _dropSpots ??= new LiftRide(session.Ground, _resort.Pack.Features.Buildings, null, session.Colliders.Collider.blocked);
            session.Surround(z.x, z.y);
            return DropZones.Spot(z, _dropSpots);
        }

        /// <summary>
        /// TS pickHandler: the 2D map's drop faces downhill there. The fine ground there is read in first, so the heading is
        /// the fine ground's (TS reads whatever set is loaded at the click, often a coarser one, and fetches fine after)
        /// </summary>
        double Downhill(double x, double y)
        {
            var session = _rides.Session;
            session.Surround(x, y);
            var n = session.Ground.groundNormal(x, y, new double[3]);
            return Geom2D.Length(n[0], n[1]) > 0.02 ? Math.Atan2(n[0], n[1]) : 0;
        }

        /// <summary>
        /// `-mapStill dir`: the 2D map from the menu's link (<paramref name="openFromMenu"/>), then the mountain view's
        /// overview once the terrain has settled
        /// </summary>
        public IEnumerator Stills(string dir, Action openFromMenu)
        {
            openFromMenu();
            yield return new WaitForSeconds(2);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "unity-map2d.png"));
            for (int i = 0; i < 3; i++) yield return null;
            Screen.Toggle3d();
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 2 || (!_scene.Terrain.Settled && Time.realtimeSinceStartup - t0 < 120)) yield return null;
            yield return new WaitForSeconds(2);
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "unity-mountain.png"));
            Debug.Log($"App: map stills in {dir}");
            for (int i = 0; i < 3; i++) yield return null;
            Application.Quit();
        }
    }
}

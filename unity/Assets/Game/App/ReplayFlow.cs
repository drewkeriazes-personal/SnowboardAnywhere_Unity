using System;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The session's recording, the replay viewer over it and the practice rewind (TS Session.ts's replay half,
    /// ReplayState and RewindState): what each frame puts on the rider and the scene, the bar, the trackside camera and
    /// the photo. RideFlow decides when they open and close; the clock and keys are the sim's ReplayViewer and Rewind.
    /// </summary>
    public sealed class ReplayFlow
    {
        /// <summary>the trackside camera: ahead along the line, to the side, over the ground, and the rider's distance that moves it on (m)</summary>
        const double TrackAhead = 25, TrackSide = 10, TrackHeight = 1.6, TrackMoveOn = 45, TrackLookUp = 1;
        /// <summary>the trackside camera's field of view: this much under the setting, never under the floor (deg)</summary>
        const float TrackFovUnder = 25, TrackFovFloor = 15;

        public Replay Recording { get; } = new Replay();
        public ReplayViewer Viewer { get; } = new ReplayViewer();
        public Rewind Rewind { get; } = new Rewind();
        public bool ViewerOpen { get; private set; }
        public bool Rewinding { get; private set; }
        /// <summary>a photo is being taken this frame: the HUD stays hidden until it is written</summary>
        public bool TakingPhoto { get; private set; }
        /// <summary>the last photo written (null before one)</summary>
        public string LastPhoto { get; private set; }

        readonly RideScene _scene;
        readonly Hud _hud;
        readonly Settings _settings;
        readonly Camera _cam;
        readonly string _slug, _shotsDir;
        readonly KeyLabels _keys;
        Vector3 _trackPos;
        bool _trackSet;

        public ReplayFlow(RideScene scene, Hud hud, Settings settings, Camera cam, string slug, string shotsDir)
        {
            _scene = scene;
            _hud = hud;
            _settings = settings;
            _cam = cam;
            _slug = slug;
            _shotsDir = shotsDir;
            _keys = new KeyLabels(settings, k => k);
        }

        Rider Rider => _scene.Session.Rider;

        /// <summary>the session's rider recorded at each of its sim steps, with the frame's tuck</summary>
        public void Record(RideSession session) => session.Rider.OnStep += () => Recording.step(session.Rider, _scene.Driver.Tuck);

        /// <summary>why the viewer can't open now, or null (K and the pause menu's Replay both ask)</summary>
        public string Blocked(bool outrunOn) =>
            ReplayViewer.Blocked(outrunOn, _scene.Session.Lift?.riding == true, Rider.Unstrapped, Recording.samples.Count);

        public bool RewindWanted(bool held, bool outrunOn) =>
            Rewind.Wanted(held, outrunOn, _scene.Session.Lift?.riding == true, Recording, Rider);

        /// <summary>the sim's rider back under the replayed pose (after the camera, and at the top of every ride frame)</summary>
        public void Restore() => Recording.restore(Rider);

        // ---------------------------------------------------------------- the viewer

        public void OpenViewer()
        {
            Viewer.Open(Recording, _settings["timeOfDay"] is double h ? h : (double?)null);
            ViewerOpen = true;
            _trackSet = false;
            _scene.CameraOverride = Trackside;
        }

        public void CloseViewer()
        {
            Restore();
            Viewer.Close();
            ViewerOpen = false;
            _hud.replayBar.Hide();
            _hud.Clean(false);
            var rig = _scene.Rig;
            if (rig != null && rig.mode == CameraMode.free) rig.mode = rig.home;
            _scene.SetReplayHour(null);
            _scene.PhotoFov = 0;
            _scene.CameraOverride = null;
        }

        /// <summary>one viewer frame with these keys: the clock, the recorded moment on the rider and the scene, then the bar</summary>
        public void ViewerFrame(double dt, in ReplayKeys keys)
        {
            var change = Viewer.Frame(Recording, dt, keys);
            if ((change & ReplayChange.Camera) != 0) CameraPicked();
            if ((change & ReplayChange.Hour) != 0) _scene.SetReplayHour(Viewer.Hour);
            if ((change & ReplayChange.Photo) != 0) TakePhoto();
            _scene.PhotoFov = (float)Viewer.PhotoFov;
            _hud.Clean(Viewer.Clean);
            Show(Recording.at(Viewer.Time), dt);
            double start = Recording.start;
            _hud.replayBar.Draw(Viewer, Viewer.Time - start, Math.Max(0.01, Recording.end - start), _keys, MenuNav.lastWasPad);
        }

        void CameraPicked()
        {
            _trackSet = false;
            var rig = _scene.Rig;
            if (rig == null) return;
            if (Viewer.Camera == ReplayCamera.Free) rig.EnterFree();
            else rig.mode = rig.home;
        }

        /// <summary>a recorded moment on the rider (none with an empty recording), and the scene's frame on it</summary>
        void Show(ReplaySample s, double dt)
        {
            if (s != null) Recording.overlay(Rider, s, _scene.Session.RiderGround);
            _scene.Replayed(dt, s != null && (s.f & 2) != 0);
        }

        /// <summary>a fixed camera beside the line, moved on ahead once the rider is past it (TS ReplayState.trackside)</summary>
        void Trackside()
        {
            var r = Rider;
            double sp = Geom2D.Length(r.Vx, r.Vy);
            if (sp == 0) sp = 1;
            double ux = r.Vx / sp, uy = r.Vy / sp;
            var (px, py, _) = WorldFrame.ToPack(_trackPos);
            if (!_trackSet || Geom2D.Length(px - r.X, py - r.Y) > TrackMoveOn)
            {
                double tx = r.X + ux * TrackAhead - uy * TrackSide, ty = r.Y + uy * TrackAhead + ux * TrackSide;
                _trackPos = WorldFrame.ToUnity(tx, ty, _scene.Session.RiderGround.groundHeight(tx, ty) + TrackHeight);
                _trackSet = true;
            }
            _cam.transform.position = _trackPos;
            _cam.transform.LookAt(WorldFrame.ToUnity(r.X, r.Y, r.Z + TrackLookUp));
            _cam.fieldOfView = Mathf.Max(TrackFovFloor, (float)_settings.num("fov") - TrackFovUnder + (float)Viewer.PhotoFov);
        }

        /// <summary>
        /// P: the view without the HUD or the bar (TS saves the canvas, under the page's HUD), named from the camera's
        /// spot and bearing, into the user folder's shots/
        /// </summary>
        void TakePhoto()
        {
            if (TakingPhoto) return;
            var (x, y, _) = WorldFrame.ToPack(_cam.transform.position);
            var f = _cam.transform.forward;
            double bearing = (Math.Atan2(f.x, f.z) * 180 / Math.PI + 360) % 360;
            var inv = CultureInfo.InvariantCulture;
            string name = $"{_slug}_{x.ToString("0.0", inv)}_{y.ToString("0.0", inv)}_{bearing.ToString("0", inv)}.png";
            string path = Path.Combine(_shotsDir, name);
            TakingPhoto = true;
            _hud.el.style.visibility = Visibility.Hidden;
            _scene.SaveShot(path, error =>
            {
                TakingPhoto = false;
                if (error == null) LastPhoto = path;
                _hud.Toast(error == null ? $"Saved the shot to {path}" : $"The shot was not saved: {error.Message}");
            });
        }

        // ---------------------------------------------------------------- the rewind

        public void StartRewind() => Rewinding = true;

        /// <summary>one frame held: the rider that far back along the recording</summary>
        public void RewindFrame(double dt) => Show(Rewind.Frame(Recording, dt), dt);

        /// <summary>let go (or Esc): true when the rider is back on the snow at a recorded moment</summary>
        public bool Land()
        {
            Rewinding = false;
            return Rewind.Land(Recording, Rider, _scene.Session.RiderGround);
        }

        // ---------------------------------------------------------------- keys

        /// <summary>the viewer's keys this frame, read from the devices as TS reads raw codes (TS ReplayState.update)</summary>
        public static ReplayKeys ReadKeys(Keyboard kb, Gamepad pad)
        {
            bool K(Key k) => kb != null && kb[k].wasPressedThisFrame;
            bool Held(Key k) => kb != null && kb[k].isPressed;
            bool P(Func<Gamepad, UnityEngine.InputSystem.Controls.ButtonControl> b) => pad != null && b(pad).wasPressedThisFrame;
            bool right = Held(Key.RightArrow) || pad != null && pad.dpad.right.isPressed;
            bool left = Held(Key.LeftArrow) || pad != null && pad.dpad.left.isPressed;
            return new ReplayKeys
            {
                PlayPause = K(Key.Space) || P(g => g.buttonSouth),
                Faster = K(Key.UpArrow) || P(g => g.rightShoulder),
                Slower = K(Key.DownArrow) || P(g => g.leftShoulder),
                Scrub = (right ? 1 : 0) - (left ? 1 : 0),
                NextCamera = K(Key.C) || P(g => g.buttonNorth),
                Clean = K(Key.H) || P(g => g.buttonWest),
                Photo = K(Key.P),
                ZoomOut = K(Key.Minus),
                ZoomIn = K(Key.Equals),
                Earlier = K(Key.Comma),
                Later = K(Key.Period),
            };
        }
    }
}

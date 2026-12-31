using System;
using System.Globalization;
using System.IO;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Options;
using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The session's recording, the replay viewer over it and the practice rewind (TS Session.ts's replay half,
    /// ReplayState and RewindState): what each frame puts on the rider and the scene, the bar, the trackside camera and
    /// the photo, and with -debug the menu take (TS devSaves.saveTake). RideFlow decides when they open and close; the clock
    /// and keys are the sim's ReplayViewer and Rewind.
    /// </summary>
    public sealed class ReplayFlow
    {
        public Replay Recording { get; } = new Replay();
        /// <summary>what he was told on each step of it, made with the session (<see cref="Record"/>)</summary>
        public RunLog Inputs { get; private set; }
        public ReplayViewer Viewer { get; } = new ReplayViewer();
        public Rewind Rewind { get; } = new Rewind();
        public bool ViewerOpen { get; private set; }
        public bool Rewinding { get; private set; }
        /// <summary>a photo is being written: the next P waits for it</summary>
        public bool TakingPhoto { get; private set; }
        /// <summary>the last photo written (null before one)</summary>
        public string LastPhoto { get; private set; }
        /// <summary>
        /// where L writes a take: the game's attract folder, which the menu reads (in the Editor the repo's
        /// StreamingAssets, as TS's dev server wrote game/public/attract; a test points it elsewhere)
        /// </summary>
        public string AttractDir { get; set; } = Path.Combine(Application.streamingAssetsPath, "attract");
        /// <summary>a take was written: it rides behind the menu now (TS ghosts.add)</summary>
        public event Action<AttractGhost> TakeSaved;

        /// <summary>a jump of the replay's clock longer than this (s) cuts the follow camera to the rider instead of flying it there</summary>
        const double CutAfter = 1;
        /// <summary>how long the bar says what was wrong with a landing (s of the recording)</summary>
        const double FaultFor = 2;

        readonly RideScene _scene;
        readonly Hud _hud;
        readonly Settings _settings;
        readonly Camera _cam;
        readonly string _slug, _shotsDir;
        readonly KeyLabels _keys;
        readonly TracksideCamera _trackside = new TracksideCamera();
        /// <summary>recording seconds the follow camera last followed; NaN: it starts again behind the rider</summary>
        double _followed;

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

        /// <summary>the session's rider recorded at each of its sim steps, with the frame's tuck and grab</summary>
        public void Record(RideSession session)
        {
            session.Rider.OnStep += () => Recording.step(session.Rider, _scene.Driver.Tuck, _scene.Driver.Grab);
            session.Rider.Landed += Recording.Mark;
            session.Steps.Log = Inputs = new RunLog(session.Rider, session.Ground);
        }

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
            Viewer.Open(Recording, _scene.Sky.Clock.FixedHour(DateTime.UtcNow)); // the day as it stands, the running clock included
            ViewerOpen = true;
            CameraPicked();
        }

        public void CloseViewer()
        {
            Restore();
            Inputs.Break(); // the overlay leaves the edge and lean he was easing to as it showed them
            Viewer.Close();
            ViewerOpen = false;
            _hud.replayBar.Hide();
            _hud.Clean(false);
            var rig = _scene.Rig;
            if (rig != null && rig.mode == CameraMode.free) rig.mode = rig.home;
            _scene.SetReplayHour(null);
            _scene.Tracks.ShowAt(double.PositiveInfinity);
            _scene.PhotoFov = 0;
            _scene.CameraOverride = null;
            rig?.Snap(); // from the recording back to where he stands
        }

        /// <summary>one viewer frame with these keys: the clock, the recorded moment on the rider and the scene, then the bar</summary>
        public void ViewerFrame(double dt, in ReplayKeys keys)
        {
            var change = Viewer.Frame(Recording, dt, keys);
            if ((change & ReplayChange.Camera) != 0) CameraPicked();
            if ((change & ReplayChange.Hour) != 0) _scene.SetReplayHour(Viewer.Hour);
            if ((change & ReplayChange.Photo) != 0) TakePhoto();
            if ((change & ReplayChange.SaveTake) != 0) SaveTake();
            _scene.PhotoFov = (float)Viewer.PhotoFov;
            _hud.Clean(Viewer.Clean);
            Show(Recording.at(Viewer.Time), dt);
            if (Viewer.Camera == ReplayCamera.Follow)
            {
                if (!(Math.Abs(Viewer.Time - _followed) <= CutAfter)) _scene.Rig?.Snap();
                _followed = Viewer.Time;
            }
            double start = Recording.start;
            _hud.replayBar.Draw(Viewer, Viewer.Time - start, Math.Max(0.01, Recording.end - start), start, _keys, MenuNav.lastWasPad,
                RunOptions.Current.DebugHud,
                Recording.FaultAt(Viewer.Time, FaultFor) is Landing fault ? LandingText.Why(fault, _settings.metric) : null);
        }

        void CameraPicked()
        {
            _trackside.Reset();
            _followed = double.NaN;
            _scene.CameraOverride = Viewer.Camera == ReplayCamera.Trackside ? Trackside : (Action)null;
            var rig = _scene.Rig;
            if (rig == null) return;
            if (Viewer.Camera == ReplayCamera.Free) rig.EnterFree();
            else rig.mode = rig.home;
        }

        /// <summary>a recorded moment on the rider (none with an empty recording), and the scene's frame on it</summary>
        void Show(ReplaySample s, double dt)
        {
            if (s != null) Recording.overlay(Rider, s, _scene.Session.RiderGround);
            _scene.Replayed(dt, s != null && (s.f & 2) != 0, s?.trick?.Grab == true, s?.t ?? double.NaN);
        }

        /// <summary>a fixed camera beside the line, moved on ahead once the rider is past it (TS ReplayState.trackside)</summary>
        void Trackside()
        {
            var p = _trackside.Step(Rider, _scene.Session.RiderGround, _settings.Fov, Viewer.PhotoFov);
            _cam.transform.position = p.Position.ToVector3();
            _cam.transform.LookAt(p.Target.ToVector3());
            _cam.fieldOfView = p.Fov;
        }

        /// <summary>
        /// P: the view without any UI, which stays on the screen (TS saves the canvas, under the page), named from the
        /// camera's spot and bearing, into the user folder's shots/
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
            _scene.SaveShot(path, error =>
            {
                TakingPhoto = false;
                if (error == null) LastPhoto = path;
                _hud.Toast(error == null ? $"Saved the shot to {path}" : $"The shot was not saved: {error.Message}");
            });
        }

        /// <summary>
        /// L: the marked span as a menu take in the player's discipline, stance and outfit, written into
        /// <see cref="AttractDir"/> and ridden behind the menu. TS adds the ghost first and downloads the file when its dev
        /// server fails; here the write is the save, so a failed one leaves no ghost
        /// </summary>
        void SaveTake()
        {
            var span = Viewer.TakeSpan;
            if (span == null)
            {
                _hud.Toast("Mark a span first: I at the start, O at the end");
                return;
            }
            var (from, to) = span.Value;
            var take = AttractTake.Of(Recording, from, to, _slug, _settings.str("discipline"), _settings.str("stance"),
                Settings.PresetName(_settings.Outfit));
            take.run = Inputs.Cut(from, to).ToText();
            string file;
            try { file = TakeFiles.Save(AttractDir, _slug, take.ToJson()); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is Newtonsoft.Json.JsonException)
            {
                _hud.Toast($"The take was not saved: {e.Message}");
                return;
            }
            _hud.Toast($"Saved {file}");
            TakeSaved?.Invoke(new AttractGhost(take, Path.GetFileName(file)));
        }

        // ---------------------------------------------------------------- the rewind

        public void StartRewind() => Rewinding = true;

        /// <summary>one frame held: the rider that far back along the recording</summary>
        public void RewindFrame(double dt) => Show(Rewind.Frame(Recording, dt), dt);

        /// <summary>let go (or Esc): true when the rider is back on the snow at a recorded moment</summary>
        public bool Land()
        {
            Rewinding = false;
            bool landed = Rewind.Land(Recording, Rider, _scene.Session.RiderGround);
            if (landed) { _scene.Tracks.Undo(Recording.t); Inputs.Truncate(Recording.t); }
            else { _scene.Tracks.ShowAt(double.PositiveInfinity); Inputs.Break(); }
            return landed;
        }

        // ---------------------------------------------------------------- keys

        /// <summary>the viewer's keys this frame, read from the devices as TS reads raw codes (TS ReplayState.update)</summary>
        public static ReplayKeys ReadKeys(Keyboard kb, Gamepad pad) =>
            ReplayKeyMap.From(Bindings.ReadDevices(kb, pad), RunOptions.Current.DebugHud);
    }
}

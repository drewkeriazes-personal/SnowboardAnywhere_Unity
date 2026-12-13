using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lens;
using SnowboardAnywhere.Game.Riding;
using SnowboardAnywhere.Game.UI;
using UnityEngine;

namespace SnowboardAnywhere.Game.App
{
    /// <summary>
    /// The screen overlays of the ride frame (TS RideFrame.cameras): the first person goggles (Settings > FP goggles and
    /// Goggle frame, the frame tinted by the worn lens) and the speed lines (Settings > Speed lines, off under Reduce
    /// motion), not on a lift, in free fly, on foot or in the eat.
    /// </summary>
    sealed class RideOverlays
    {
        readonly Hud _hud;
        readonly Settings _settings;
        readonly RideScene _scene;
        readonly Camera _cam;
        GoggleLens _lens;

        public RideOverlays(Hud hud, Settings settings, RideScene scene, Camera cam)
        {
            _hud = hud;
            _settings = settings;
            _scene = scene;
            _cam = cam;
        }

        /// <summary>
        /// after the ride frame; <paramref name="eating"/> while Outrun's eat sequence has the camera, <paramref name="replaying"/>
        /// while the recording drives the rider (no speed lines, TS's `recording` drive)
        /// </summary>
        public void Frame(double dt, bool eating, bool replaying = false)
        {
            var session = _scene.Session;
            if (session == null) return;
            var r = session.Rider;
            bool onLift = session.OnLift;
            var rig = _scene.Rig;
            bool fp = rig != null && rig.mode == CameraMode.fp; // the goggles; the helmet cam is a GoPro (TS cam.mode === 'fp')
            if (_lens == null) _lens = _cam.GetComponent<GoggleLens>();
            string worn = _lens != null ? _lens.Worn : null;
            int? swatch = worn == null || worn == "off" ? (int?)null : Lenses.Swatch(worn);
            var rider = new GoggleRider
            {
                Speed = r.Speed, Skid = r.Skid, LandingShock = r.LandingShock, OnGround = r.OnGround,
                Rock = r.Surface.Rock, Scree = r.Surface.Scree, Groomed = r.Surface.Groomed,
            };
            _hud.goggles.Frame(rider, dt, fp, fp && _settings.on("fpVignette"), onLift, _settings.num("goggleStrength"), swatch);
            _hud.speedLines.lines.Enabled = _settings.on("speedLines") && !_settings.on("reduceMotion");
            _hud.speedLines.Frame(r.Speed, dt, !replaying && !_scene.Detached && !onLift && !eating && !r.IsOnFoot);
        }
    }
}

using System;
using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Lens;
using UnityEngine;

namespace SnowboardAnywhere.Game.Riding
{
    /// <summary>The ride scene's camera: the rig's settings and knobs, who places it each frame, and the lens it looks through.</summary>
    public sealed partial class RideScene
    {
        FirstPersonLens _fpLens = FirstPersonLens.Default;
        /// <summary>a mode's own camera placed the last ride frame, and the pause menu holds its picture</summary>
        bool _modeCamera;

        /// <summary>the ride camera on the driver, run by <see cref="LateFrame"/>, and the goggle lens on it</summary>
        void BuildCamera()
        {
            RideCamera = _cam.gameObject.AddComponent<RideCamera>();
            RideCamera.Target = Driver;
            RideCamera.HostDriven = true;
            RideCamera.CloseView = CloseCamOption();
            RideCamera.GrindView = GrindCamOption();
            _lens = _cam.gameObject.AddComponent<GoggleLens>();
            _lens.ThroughGoggles = false;
        }

        Framing CloseCamOption() => FramingOption("closeCam", _options.CloseCam, ChaseCamera.Close);
        Framing GrindCamOption() => FramingOption("grindCam", _options.GrindCam, ChaseCamera.OnRail);

        /// <summary>a framing option over its camera's framing, or the framing alone when it is absent or does not parse</summary>
        static Framing FramingOption(string name, string text, Framing over) => Knobs(name, text, t => Framing.Parse(t, over), over);

        /// <summary>-fpLens's knobs over the First person field of view setting</summary>
        void ApplyFpLens()
        {
            var set = FirstPersonLens.Default;
            set.Fov = Look().FpFov;
            _fpLens = Knobs("fpLens", _options.FpLens, text => FirstPersonLens.Parse(text, set), set);
        }

        /// <summary>a tool's own lens for first person, until a setting or -fpLens changes</summary>
        public void LookThrough(FirstPersonLens lens) => _fpLens = lens;

        /// <summary>
        /// the camera for this frame, the lens over it and the trees faded before it; true when the view is the rider's, not
        /// the menu's
        /// </summary>
        bool CameraFrame(float dt, RideView view)
        {
            var rig = Rig;
            if (rig != null)
            {
                // Settings > Camera: the rig is made on the first ride frame, so these go on each frame
                float wider = FovBoost + PhotoFov;
                rig.baseFov = _fov + wider;
                rig.fpFov = (float)_fpLens.Vertical(wider);
                rig.speedFov = _speedFov;
                rig.camShake = _camShake;
                rig.fpShake = _fpShake;
                rig.grindCam = _grindCam;
                rig.gaugeRoom = GaugeRoom;
            }
            if (view != RideView.Paused) _modeCamera = false;
            if (view == RideView.Riding)
            {
                RideCamera.Frame(dt);
                _modeCamera = ModeCamera?.Invoke() == true;
                // the held rider is seen whole from the mode's camera (TS draws the eat's own copy of the rider)
                if (_modeCamera) _view.FirstPerson = false;
            }
            else if (view == RideView.Replay)
            {
                if (CameraOverride != null && rig != null && !rig.FirstPerson && !rig.Detached) CameraOverride();
                else RideCamera.Frame(dt, keys: false);
            }
            rig = Rig;
            bool onRider = view != RideView.Menu && rig != null;
            // through the goggles in first person only; the helmet cam is a GoPro, untinted (TS cam.mode === 'fp')
            _lens.ThroughGoggles = onRider && rig.mode == CameraMode.fp && !_modeCamera;
            // the map's mountain view flies this camera, and its markers and clicks read a flat picture
            _lens.Curve = view == RideView.Held ? 0 : (float)_fpLens.Curve;
            var r = Session.Rider;
            // third person only
            bool fades = _seeThroughTrees && onRider && !rig.Detached && !rig.FirstPerson;
            if (onRider) _fade.Update(_cam, r.X, r.Y, r.Z, r.Vx, r.Vy, Driver.GroundHeight, dt, fades);
            else TreeFade.Off();
            return onRider;
        }
    }
}

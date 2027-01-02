using SnowboardAnywhere.Game.Cameras;
using SnowboardAnywhere.Game.Ride;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-450 (U-61): draws the ride's rider. On every `RideDriver.Posed` it poses the RiderView from the sim, with the
    /// render pose (interpolated between the last two steps) applied as TS RideFrame does around riderView.update.
    /// Put it beside the RideDriver, or point `driver` at one. With `rideCamera` set, the body is drawn for first person in
    /// the first person and helmet cameras (U-60, RiderFirstPerson.cs), as TS RideFrame.syncView does.
    /// </summary>
    public sealed class RiderDrawer : MonoBehaviour
    {
        public RideDriver driver;
        public RideCamera rideCamera;
        public RiderView view { get; private set; }

        void OnEnable()
        {
            if (!driver) driver = GetComponent<RideDriver>();
            if (!driver) { Debug.LogError("RiderDrawer needs a RideDriver", this); enabled = false; return; }
            driver.Posed += Draw;
        }

        void OnDisable()
        {
            if (driver) driver.Posed -= Draw;
        }

        void OnDestroy() => view?.Destroy();

        void Draw(RidePose _)
        {
            if (view == null)
            {
                view = new RiderView(transform) { Bumps = new Sim.PackBumps(driver.Session.Ground) };
                driver.BumpAbsorb = view.Absorb;
            }
            var rig = rideCamera != null ? rideCamera.Rig : null;
            view.FirstPerson = rig != null && rig.FirstPerson;
            view.HelmetCam = rig?.mode == CameraMode.helmet;
            var sim = driver.Session.Rider;
            var input = driver.LastInput;
            sim.ApplyRenderPose();
            try { view.Update(sim, Time.deltaTime, input != null && input.Tuck, input != null && input.Grab); }
            finally { sim.RestoreSimPose(); }
        }
    }
}

using SnowboardAnywhere.Game.Ride;
using UnityEngine;

namespace SnowboardAnywhere.Game.RiderBody
{
    /// <summary>
    /// FEAT-450 (U-61): draws the ride's rider. On every `RideDriver.Posed` it poses the RiderView from the sim, with the
    /// render pose (interpolated between the last two steps) applied as TS RideFrame does around riderView.update.
    /// Put it beside the RideDriver, or point `driver` at one.
    /// </summary>
    public sealed class RiderDrawer : MonoBehaviour
    {
        public RideDriver driver;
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
            view ??= new RiderView(transform);
            var sim = driver.session.sim;
            var input = driver.input;
            sim.applyRenderPose();
            try { view.Update(sim, Time.deltaTime, input != null && input.tuck, input != null && input.grab); }
            finally { sim.restoreSimPose(); }
        }
    }
}

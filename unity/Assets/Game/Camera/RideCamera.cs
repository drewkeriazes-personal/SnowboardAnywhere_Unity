using UnityEngine;

namespace SnowboardAnywhere.Game.Cameras
{
    /// <summary>
    /// FEAT-448 (U-59): the ride's camera. Each LateUpdate (after the driver's Update has stepped the sim) it reads the
    /// camera keys and runs one <see cref="CameraRig.Frame"/> on the target. A click in free fly or first person locks the
    /// cursor so the mouse looks round (TS pointer lock); Esc in the Editor frees it.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class RideCamera : MonoBehaviour
    {
        [Tooltip("The ride: a component that implements ICameraTarget (U-29's driver, or the camera harness)")]
        public MonoBehaviour target;
        public CameraMode startMode = CameraMode.chase;

        /// <summary>null until the target has a rider</summary>
        public CameraRig rig { get; private set; }
        CameraControls controls;

        void OnEnable() => controls = new CameraControls();

        void OnDisable()
        {
            controls.Dispose();
            controls = null;
        }

        void LateUpdate()
        {
            if (rig == null)
            {
                if (!(target is ICameraTarget t) || t.Rider == null) return;
                rig = new CameraRig(GetComponent<Camera>(), t) { mode = startMode, home = startMode == CameraMode.free ? CameraMode.chase : startMode };
                rig.Snap();
                if (startMode == CameraMode.free) rig.EnterFree(); // the free pose starts at the snapped camera, as on every other way into free
            }
            float dt = Time.deltaTime;
            var i = controls.Read(dt, Cursor.lockState == CursorLockMode.Locked);
            if (controls.click.WasPressedThisFrame() && (rig.mode == CameraMode.free || rig.FirstPerson)) Cursor.lockState = CursorLockMode.Locked;
            rig.Frame(dt, i);
        }
    }
}
